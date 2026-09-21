using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using ClipboardManager.Services;

namespace ClipboardManager;

public sealed partial class ExplorerQuickFindController : IDisposable
{
    private static IntPtr StaticHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        var o = s_owner;
        if (o == null) return Win32.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        try
        {
            return o.HookProc(nCode, wParam, lParam);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"native Explorer quick-find keyboard hook exception: {ex}");
            return o.HandleActiveSessionHookFailure(nCode, wParam, lParam);
        }
    }

    /// <summary>
    /// An active NOACTIVATE panel already owns physical keyboard input. If a
    /// future hook-thread regression throws while routing that input, fail
    /// closed instead of delivering the key to Explorer or the app beneath it.
    /// Explicit later overlays keep ownership and therefore still pass through.
    /// </summary>
    private IntPtr HandleActiveSessionHookFailure(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0
            || !_sessionActive
            || _externalLauncherOverlayActive
            || _clipboardOverlayActive
            || _targetFolderOverlayActive)
        {
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        var message = wParam.ToInt32();
        if (message is not (Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN))
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        var kb = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
        if ((kb.flags & Win32.LLKHF_INJECTED) != 0
            || ExternalLauncherHotkeyHelper.IsTriggerKey(kb.vkCode)
            || IsModifierKey(kb.vkCode))
        {
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
    }

    // 用于在分支方法中传递原始钩参数给 CallNextHookEx
    private int _hookNCode;
    private IntPtr _hookWParam;
    private IntPtr _hookLParam;

    /// <summary>
    /// 低级键盘钩回调。设计为 &lt;1ms：仅读 Win32 缓存状态，不做 COM/UIA/UI。
    /// 吞键后通过 BeginInvoke 异步处理。
    /// </summary>
    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || !_settings.ExplorerEverythingQuickFindEnabled)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        var message = wParam.ToInt32();
        var isKeyDown = message is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
        var isKeyUp = message is Win32.WM_KEYUP or Win32.WM_SYSKEYUP;
        if (!isKeyDown && !isKeyUp)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        var kb = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);

        if ((kb.flags & 0x10) != 0) // LLKHF_INJECTED (0x10, not 0x01 which is LLKHF_EXTENDED)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        // 无条件放行完整私有载波，并且必须早于配对 KeyUp 吞键。
        if (ExternalLauncherHotkeyHelper.IsTriggerKey(kb.vkCode))
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        UpdateModifierLatch(kb.vkCode, isKeyDown, isKeyUp);
        if (!IsModifierKey(kb.vkCode))
            _modifierLatch = KeyPassthroughHelper.ReconcileReleasedModifierLatch(_modifierLatch);
        if (isKeyUp && _consumedKeyReleases.TryConsumeKeyUp(
                kb.vkCode,
                out var forwardKeyUpToNextHook))
        {
            if (kb.vkCode is Win32.VK_UP or Win32.VK_DOWN)
                _dispatcher.BeginInvoke(() => EndVerticalNavigationKeyUp(kb.vkCode));
            if (forwardKeyUpToNextHook)
                Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
            return (IntPtr)1;
        }
        if (!isKeyDown)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        var foreground = ReadForegroundContext();
        _hookNCode = nCode;
        _hookWParam = wParam;
        _hookLParam = lParam;

        var controlNow = IsModifierDown(Win32.MOD_CONTROL);
        var altNow = IsModifierDown(Win32.MOD_ALT);
        var shiftNow = IsModifierDown(Win32.MOD_SHIFT);
        var windowsNow = IsModifierDown(Win32.MOD_WIN);
        if (!_sessionActive
            && kb.vkCode == 0x71 // F2
            && !controlNow
            && !altNow
            && !shiftNow
            && !windowsNow)
        {
            var host = foreground.IsDesktop
                ? foreground.ForegroundHwnd
                : foreground.ExplorerFrame;
            Interlocked.Exchange(ref _lastRenameF2Host, host.ToInt64());
            Interlocked.Exchange(ref _lastRenameF2Tick, Environment.TickCount64);
            return PassThrough();
        }

        var initializationDeadline = Volatile.Read(ref _sessionInitializationDeadlineTick);
        if (_sessionActive
            && initializationDeadline != 0
            && Environment.TickCount64 >= initializationDeadline)
        {
            var expiredGeneration = Volatile.Read(ref _sessionRequestGeneration);
            _sessionActive = false;
            _sessionExplorerFrame = IntPtr.Zero;
            Volatile.Write(ref _sessionInitializationDeadlineTick, 0);
            _dispatcher.BeginInvoke(() => ResetExpiredSessionInitialization(expiredGeneration));
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        if (_externalLauncherOverlayActive)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        var panelTrigger = ClipboardXPanelHotkeyMatcher.Match(
            _settings,
            kb.vkCode,
            controlNow,
            altNow,
            shiftNow,
            windowsNow);
        if (panelTrigger != ClipboardXPanelHotkeyKind.None)
        {
            if (_sessionActive)
            {
                var action = PanelFileTransferHotkeyPolicy.Resolve(
                    panelTrigger,
                    canRequestTransfer: _sessionActive
                        && !_clipboardOverlayActive
                        && !_targetFolderOverlayActive
                        && _hasOtherClipboardXPanel?.Invoke() != true);
                switch (action)
                {
                    case PanelFileTransferHotkeyAction.RequestCopy:
                        _dispatcher.BeginInvoke(() => RequestSelectedFileTransfer(ShellFileTransferOperation.Copy));
                        return SuppressPhysicalKeyDown(kb.vkCode);
                    case PanelFileTransferHotkeyAction.RequestMove:
                        _dispatcher.BeginInvoke(() => RequestSelectedFileTransfer(ShellFileTransferOperation.Move));
                        return SuppressPhysicalKeyDown(kb.vkCode);
                    case PanelFileTransferHotkeyAction.Suppress:
                        return SuppressPhysicalKeyDown(kb.vkCode);
                    case PanelFileTransferHotkeyAction.PassThrough:
                        break;
                }
            }
            else
            {
                Volatile.Write(
                    ref _panelTriggerSuppressionUntilTick,
                    Environment.TickCount64 + 1500);
            }
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        if (!_sessionActive
            && Environment.TickCount64 < Volatile.Read(ref _panelTriggerSuppressionUntilTick))
        {
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        // Explicit later children outrank this session while preserving it
        // underneath. Their close paths clear these gates and resume Quick Find.
        if (_clipboardOverlayActive || _targetFolderOverlayActive)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        // A sequential lease is the authoritative top-of-stack input owner.
        // Its parent-context predicate reads the live foreground relationship,
        // so nested Quick Find does not depend on a possibly stale WinEvent snapshot.
        var sequentialParentLease = Volatile.Read(ref _sequentialParentLease);
        if (_sessionActive && sequentialParentLease != null)
        {
            if (sequentialParentLease.OwnsInput)
                return HandleSessionKeyInHook(
                    foreground,
                    kb,
                    sequentialInputOwnerConfirmed: true);

            _dispatcher.BeginInvoke(EndSession);
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        // Generic process-local blockers are only a fallback when there is no
        // explicit sequential child lease. Otherwise the dormant parent is one
        // of the panels reported here and would incorrectly pre-empt its child.
        if (_hasOtherClipboardXPanel?.Invoke() == true)
        {
            if (_sessionActive)
                _dispatcher.BeginInvoke(EndSession);
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        if (foreground.IsOwnProcess)
        {
            // A scoped NOACTIVATE Quick Find may be opened from a ClipboardX
            // settings window or above a dormant Ctrl+G parent. Route both
            // through the active handler so it can validate the exact host root.
            if (ExplorerQuickFindForegroundPolicy.ShouldRouteOwnProcessSessionToActiveHandler(
                    _sessionActive,
                    isExplicitlyScoped: _explicitSessionHostRoot != IntPtr.Zero,
                    isSequentialParentForeground: IsSequentialParentForeground(foreground)))
                return HandleSessionKeyInHook(foreground, kb);

            // 弹窗自身获得前台时，仍需拦截 Escape 关闭会话
            if (_sessionActive && kb.vkCode == Win32.VK_ESCAPE)
            {
                _dispatcher.BeginInvoke(CloseDetailsOrEndSession);
                return SuppressPhysicalKeyDown(kb.vkCode);
            }
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        if (_sessionActive)
            return HandleSessionKeyInHook(foreground, kb);

        return TryStartSessionInHook(foreground, kb);
    }

    private IntPtr SuppressPhysicalKeyDown(
        uint virtualKey,
        bool forwardKeyUpToNextHook = false)
    {
        if (!IsModifierKey(virtualKey))
            _consumedKeyReleases.NoteKeyDown(virtualKey, forwardKeyUpToNextHook);
        return (IntPtr)1;
    }

    /// <summary>已在会话中：快速决策是否吞键。会话期间全面接管键盘，防止 Explorer 处理任何按键。</summary>
    private IntPtr HandleSessionKeyInHook(
        ExplorerQuickFindForegroundContext foreground,
        Win32.KBDLLHOOKSTRUCT kb,
        bool sequentialInputOwnerConfirmed = false)
    {
        if (!sequentialInputOwnerConfirmed && !IsStillTargetExplorer(foreground))
        {
            _dispatcher.BeginInvoke(EndSession);
            return PassThrough();
        }

        if (ExplorerQuickFindForegroundPolicy.ShouldReleaseActiveSessionForTypingContext(
                foreground,
                isExplicitlyScoped: _explicitSessionHostRoot != IntPtr.Zero,
                sequentialInputOwnerConfirmed))
        {
            _dispatcher.BeginInvoke(EndSession);
            return PassThrough();
        }

        if (IsModifierKey(kb.vkCode))
            return PassThrough();

        var ctrl = IsModifierDown(Win32.MOD_CONTROL);
        var alt = IsModifierDown(Win32.MOD_ALT);
        var shift = IsModifierDown(Win32.MOD_SHIFT);
        var win = IsModifierDown(Win32.MOD_WIN);

        if (_window?.IsFileTagEditorOpen == true)
            return HandleFileTagEditorKeyInHook(kb, ctrl, alt, shift, win);

        var panelCommand = ExplorerQuickFindPanelKeyCommandResolver.Resolve(
            kb.vkCode,
            ctrl,
            alt,
            win,
            shift);
        if (panelCommand == ExplorerQuickFindPanelKeyCommandResolver.CommandKind.ToggleDetails)
        {
            _dispatcher.BeginInvoke(() => _window?.ToggleDetailsPopup());
            return SuppressPhysicalKeyDown(kb.vkCode);
        }
        if (panelCommand == ExplorerQuickFindPanelKeyCommandResolver.CommandKind.EditFileTags)
        {
            _dispatcher.BeginInvoke(() => _window?.OpenFileTagEditor());
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }
        if (panelCommand == ExplorerQuickFindPanelKeyCommandResolver.CommandKind.CopySelectedItemsToClipboard)
        {
            _dispatcher.BeginInvoke(() =>
            {
                var paths = _window?.GetSelectedFullPaths();
                if (paths is { Count: > 0 })
                    _ = CopyItemsToClipboardAsync(paths);
            });
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (_window?.ActionMenuController.IsNavigationActive == true)
        {
            if (_window.ActionMenuController.TryHandleMenuKey(kb.vkCode, ctrl, alt, shift, out _))
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && !alt && !win
            && (kb.vkCode is Win32.VK_LEFT or Win32.VK_RIGHT)
            && _window?.ActionMenuController.CanActivateFromMain(kb.vkCode, _searchEditor) == true)
        {
            _dispatcher.BeginInvoke(() => _window?.ActionMenuController.ActivateNavigation());
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (ctrl && !alt && !win && !shift
            && (kb.vkCode is Win32.VK_U or Win32.VK_O))
        {
            var targetSide = kb.vkCode == Win32.VK_U
                ? FloatingItemPopupPlacementCalculator.PopupSide.Left
                : FloatingItemPopupPlacementCalculator.PopupSide.Right;

            if (_window?.ActionMenuController.CanActivateFromMainDirect(targetSide) == true)
            {
                _dispatcher.BeginInvoke(() => _window?.ActionMenuController.ActivateNavigation());
            }
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        // Match Ctrl+G's list ownership: once Quick Find is active, vertical
        // navigation belongs to this panel even when a lower AHK/Quicker hook
        // also observes arrow keys. The owned repeat loop does not depend on
        // suppressed native repeat events continuing to reach this hook.
        if (!ctrl && !alt && !win
            && kb.vkCode is Win32.VK_UP or Win32.VK_DOWN)
        {
            _dispatcher.BeginInvoke(() => BeginVerticalNavigationKeyDown(kb.vkCode, shift));
            return SuppressPhysicalKeyDown(kb.vkCode);
        }

        // Once the session is active, Quick Find is the explicit top input
        // owner. Asking lower hooks for first refusal here lets a dormant
        // ClipboardX parent—or the hook that launched the hotkey—steal the
        // child's first character and violates the sequential-panel stack.
        // External overlays use their explicit overlay gate above; only the
        // pre-session Explorer typing probe may ask downstream hooks first.

        if (ctrl && !alt && !win && kb.vkCode == Win32.VK_RETURN)
        {
            if (_isExplicitSession)
                _dispatcher.BeginInvoke(
                    () => PasteSelectedPaths(PanelPathTextFormat.QuotedFullPath));
            else
                _dispatcher.BeginInvoke(
                    () => _window?.ExecuteCopyPathFormat(PanelPathTextFormat.QuotedFullPath));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (ctrl && !alt && !win && kb.vkCode >= 0x31 && kb.vkCode <= 0x39)
        {
            int idx = (int)(kb.vkCode - 0x31);
            _dispatcher.BeginInvoke(() => QuickSelectAndActivate(idx));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        var filterShortcut = ExplorerQuickFindFilterShortcutResolver.Resolve(
            kb.vkCode,
            ctrl,
            alt,
            shift,
            win);
        if (filterShortcut != null)
        {
            _dispatcher.BeginInvoke(() => SetFilterShortcutFromKeyboard(filterShortcut));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && kb.vkCode == 0x48) // Alt+H: Helix
        {
            _dispatcher.BeginInvoke(OpenSelectedWithHelix);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && kb.vkCode == 0x5A) // Alt+Z: Zed
        {
            _dispatcher.BeginInvoke(OpenSelectedWithZed);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && !shift && kb.vkCode == 0x52) // Alt+R: Rio
        {
            _dispatcher.BeginInvoke(OpenSelectedWithRio);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && shift && kb.vkCode == 0x52) // Alt+Shift+R: Rio Admin
        {
            _dispatcher.BeginInvoke(OpenSelectedWithRioAdmin);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && !shift && kb.vkCode == 0x43) // Alt+C: full path copy / Codex in explicit picker
        {
            if (_isExplicitSession)
                _dispatcher.BeginInvoke(OpenSelectedWithCodexResume);
            else
                _dispatcher.BeginInvoke(
                    () => _window?.ExecuteCopyPathFormat(PanelPathTextFormat.FullPath));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && shift && kb.vkCode == 0x43) // Alt+Shift+C: Codex Resume Admin
        {
            _dispatcher.BeginInvoke(OpenSelectedWithCodexResumeAdmin);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && !shift && kb.vkCode == 0x41) // Alt+A: Agy
        {
            _dispatcher.BeginInvoke(OpenSelectedWithAgy);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && alt && !win && shift && kb.vkCode == 0x41) // Alt+Shift+A: Agy Admin
        {
            _dispatcher.BeginInvoke(OpenSelectedWithAgyAdmin);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && !alt && !win && kb.vkCode == 0x09)
        {
            if (!_consumedKeyReleases.IsKeyDown(kb.vkCode))
                _dispatcher.BeginInvoke(() => CycleFilterMode(shift ? -1 : 1));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (MatchesHotkey(_settings.FileJumpFavoriteHotkeyModifiers, _settings.FileJumpFavoriteHotkeyKey, kb.vkCode, ctrl, alt, shift, win))
        {
            _dispatcher.BeginInvoke(ToggleSelectedFavorite);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        var matchesRemoveRecent = MatchesHotkey(
            _settings.FileJumpRemoveRecentHotkeyModifiers,
            _settings.FileJumpRemoveRecentHotkeyKey,
            kb.vkCode,
            ctrl,
            alt,
            shift,
            win);
        if (matchesRemoveRecent && !(!string.IsNullOrEmpty(_typing) && _settings.FileJumpRemoveRecentHotkeyModifiers == 0))
        {
            _dispatcher.BeginInvoke(RemoveSelectedRecent);
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && !alt && !win && shift && kb.vkCode == Win32.VK_INSERT)
        {
            _dispatcher.BeginInvoke(() => _ = PasteSystemClipboardIntoSearchAsync());
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && !alt && !win && shift && kb.vkCode == Win32.VK_DELETE)
        {
            _dispatcher.BeginInvoke(() => _ = CutSearchSelectionAsync());
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (ctrl && !alt && !win)
        {
            var editCommand = SearchEditKeyCommandResolver.Resolve(kb.vkCode, shift);
            if (editCommand.IsHandled)
            {
                _dispatcher.BeginInvoke(() => ApplySearchEditCommand(editCommand));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            }

            var navigationDelta = KeyboardNavigationKeyResolver.ResolveHjklDelta(kb.vkCode);
            if (navigationDelta.HasValue)
            {
                _dispatcher.BeginInvoke(() => _window?.MoveSelection(
                    navigationDelta.Value,
                    extendSelection: shift));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            }
        }

        if (_window != null && _window.ResultActionMenuView.TryExecuteGesture(kb.vkCode, ctrl, alt, shift))
        {
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (ctrl || alt || win)
        {
            _dispatcher.BeginInvoke(EndSession);
            return PassThrough();
        }

        switch (kb.vkCode)
        {
            case Win32.VK_ESCAPE:
            case Win32.VK_RETURN:
            case Win32.VK_UP:
            case Win32.VK_DOWN:
            case Win32.VK_LEFT:
            case Win32.VK_RIGHT:
            case Win32.VK_BACK:
            case Win32.VK_DELETE:
            case 0x21: // Page Up
            case 0x22: // Page Down
            case 0x24: // Home
            case 0x23: // End
                _dispatcher.BeginInvoke(() => ProcessSessionKey(kb.vkCode, shift));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        CaptureKeyState(ctrl, alt, shift, win, out var keyState);
        if (TryGetChar(kb.vkCode, kb.scanCode, keyState, out var ch) && ch >= ' ')
        {
            _dispatcher.BeginInvoke(() => AppendChar(ch));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
    }

    private IntPtr HandleFileTagEditorKeyInHook(
        Win32.KBDLLHOOKSTRUCT kb,
        bool ctrl,
        bool alt,
        bool shift,
        bool win)
    {
        if (kb.vkCode == Win32.VK_ESCAPE)
        {
            _dispatcher.BeginInvoke(() => _window?.CancelFileTagEdit());
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }
        if (kb.vkCode == Win32.VK_RETURN)
        {
            _dispatcher.BeginInvoke(() => _window?.AcceptFileTagSuggestionOrCommit(commitWhenUnselected: true));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }
        if (kb.vkCode == Win32.VK_TAB)
        {
            _dispatcher.BeginInvoke(() => _window?.AcceptFileTagSuggestionOrCommit(commitWhenUnselected: false));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (!ctrl && !alt && !win && shift && kb.vkCode == Win32.VK_INSERT)
        {
            _dispatcher.BeginInvoke(() => _window?.PasteIntoFileTagEditor());
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (ctrl && !alt && !win)
        {
            var command = SearchEditKeyCommandResolver.Resolve(kb.vkCode, shift);
            if (command.IsHandled)
                _dispatcher.BeginInvoke(() => _window?.HandleFileTagEditorCommand(command));
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        if (ctrl || alt || win)
            return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);

        switch (kb.vkCode)
        {
            case Win32.VK_BACK:
                _dispatcher.BeginInvoke(() => _window?.DeleteFileTagEditorBackward(byUnit: false));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_DELETE:
                _dispatcher.BeginInvoke(() => _window?.DeleteFileTagEditorForward(byUnit: false));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_LEFT:
                _dispatcher.BeginInvoke(() => _window?.MoveFileTagEditorCaretLeft(byUnit: false, shift));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_RIGHT:
                _dispatcher.BeginInvoke(() => _window?.MoveFileTagEditorCaretRight(byUnit: false, shift));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_HOME:
                _dispatcher.BeginInvoke(() => _window?.MoveFileTagEditorCaret(0, shift));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_END:
                _dispatcher.BeginInvoke(() => _window?.MoveFileTagEditorCaret(int.MaxValue, shift));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_UP:
                _dispatcher.BeginInvoke(() => _window?.MoveFileTagSuggestion(-1));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_DOWN:
                _dispatcher.BeginInvoke(() => _window?.MoveFileTagSuggestion(1));
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
            case Win32.VK_PRIOR:
            case Win32.VK_NEXT:
                return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
        }

        CaptureKeyState(ctrl, alt, shift, win, out var keyState);
        if (TryGetChar(kb.vkCode, kb.scanCode, keyState, out var ch) && ch >= ' ')
            _dispatcher.BeginInvoke(() => _window?.InsertFileTagEditorChar(ch));
        return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
    }

    private IntPtr PassThrough()
        => Win32.CallNextHookEx(_hook, _hookNCode, _hookWParam, _hookLParam);

    /// <summary>尝试开始新会话：快速判断是否在资源管理器文件列表上下文。</summary>
    private IntPtr TryStartSessionInHook(
        ExplorerQuickFindForegroundContext foreground,
        Win32.KBDLLHOOKSTRUCT kb)
    {
        // 修饰键、导航键、功能键等不触发会话
        if (kb.vkCode is Win32.VK_ESCAPE or Win32.VK_RETURN or Win32.VK_BACK
            or Win32.VK_UP or Win32.VK_DOWN or Win32.VK_LEFT or Win32.VK_RIGHT
            or Win32.VK_DELETE
            or >= 0x70 and <= 0x87   // F1-F24
            or 0x09                   // Tab
            or 0x91                   // Scroll Lock
            or 0x90                   // Num Lock
            or 0x2C)                  // Print Screen
            return PassThrough();

        if (IsModifierKey(kb.vkCode))
            return PassThrough();

        var ctrl = IsModifierDown(Win32.MOD_CONTROL);
        var alt = IsModifierDown(Win32.MOD_ALT);
        var shift = IsModifierDown(Win32.MOD_SHIFT);
        var win = IsModifierDown(Win32.MOD_WIN);
        var pasteChord = ExplorerQuickFindPasteStartupPolicy.MatchChord(
            kb.vkCode,
            ctrl,
            alt,
            shift,
            win);
        if (pasteChord != ExplorerQuickFindPasteChord.None)
        {
            if (!foreground.CanStartSession || !HasClipboardTextFormat())
            {
                return PassThrough();
            }

            var isDesktopPaste = foreground.IsDesktop;
            var pasteFrame = isDesktopPaste
                ? foreground.ForegroundHwnd
                : foreground.ExplorerFrame;
            if (ExplorerQuickFindRenamePolicy.ShouldSuppressStart(
                    new IntPtr(Interlocked.Read(ref _lastRenameF2Host)),
                    Interlocked.Read(ref _lastRenameF2Tick),
                    pasteFrame,
                    Environment.TickCount64)
                || !QuickCheckFocusAcceptsTextPaste(pasteFrame))
            {
                return PassThrough();
            }

            var pasteGeneration = ClaimSessionInitialization(pasteFrame);
            _dispatcher.BeginInvoke(
                () => BeginClipboardPasteSessionAsync(
                    pasteFrame,
                    isDesktopPaste,
                    pasteGeneration,
                    pasteChord));
            return SuppressPhysicalKeyDown(kb.vkCode);
        }

        if (ctrl || alt || win)
            return PassThrough();

        if (!foreground.CanStartSession)
            return PassThrough();

        var isDesktop = foreground.IsDesktop;
        var frame = isDesktop ? foreground.ForegroundHwnd : foreground.ExplorerFrame;

        CaptureKeyState(ctrl, alt, shift, win, out var keyState);
        if (!TryGetChar(kb.vkCode, kb.scanCode, keyState, out var ch) || ch < ' ')
            return PassThrough();

        if (ExplorerQuickFindRenamePolicy.ShouldSuppressStart(
                new IntPtr(Interlocked.Read(ref _lastRenameF2Host)),
                Interlocked.Read(ref _lastRenameF2Tick),
                frame,
                Environment.TickCount64))
        {
            return PassThrough();
        }

        // AHK command modes and external NOACTIVATE launchers sit lower in the
        // hook chain on some startup orders. Let them claim the first printable
        // key before ClipboardX starts an Explorer quick-find session.
        var downstreamResult = PassThrough();
        if (downstreamResult != IntPtr.Zero)
            return downstreamResult;

        // Focus WinEvents can lag behind the first keystroke in a rename or
        // address editor. Recheck native focus/caret state before claiming it.
        // This does no enumeration, COM, UI Automation, or cross-process messages.
        if (!QuickCheckFocusNotEditBox(frame))
            return downstreamResult;

        // 通过快速检测：吞键，异步启动会话
        var sessionGeneration = Interlocked.Increment(ref _sessionRequestGeneration);
        _sessionActive = true;
        _sessionExplorerFrame = frame;
        Volatile.Write(
            ref _sessionInitializationDeadlineTick,
            Environment.TickCount64 + 2_000);
        _dispatcher.BeginInvoke(
            () => BeginSessionAsync(frame, ch.ToString(), isDesktop, sessionGeneration));
        return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);
    }

    private static bool IsModifierKey(uint vk) => vk is
        0x10 or 0x11 or 0x12 or 0x14           // Shift, Ctrl, Alt, CapsLock
        or 0xA0 or 0xA1 or 0xA2 or 0xA3        // L/R Shift, L/R Ctrl
        or 0xA4 or 0xA5                          // L/R Alt
        or 0x5B or 0x5C;                         // L/R Win

    private void UpdateModifierLatch(uint vk, bool isKeyDown, bool isKeyUp)
    {
        var bit = KeyPassthroughHelper.VkToModifierLatchBit(vk);
        if (bit == 0) return;
        if (isKeyDown) _modifierLatch |= bit;
        else if (isKeyUp) _modifierLatch &= ~bit;
    }

    private bool IsModifierDown(uint bit) =>
        (_modifierLatch & bit) != 0 || KeyPassthroughHelper.IsModifierFamilyPhysicallyDown(bit);

    private static bool MatchesHotkey(
        uint configuredModifiers,
        uint configuredKey,
        uint actualKey,
        bool ctrl,
        bool alt,
        bool shift,
        bool win)
    {
        if (actualKey != configuredKey) return false;
        bool reqCtrl = (configuredModifiers & Win32.MOD_CONTROL) != 0;
        bool reqAlt = (configuredModifiers & Win32.MOD_ALT) != 0;
        bool reqShift = (configuredModifiers & Win32.MOD_SHIFT) != 0;
        bool reqWin = (configuredModifiers & Win32.MOD_WIN) != 0;
        return ctrl == reqCtrl && alt == reqAlt && shift == reqShift && win == reqWin;
    }
}

