using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public sealed partial class ExplorerQuickFindController
{
    private readonly HashSet<uint> _verticalNavigationKeysDown = [];
    private readonly Dictionary<uint, bool> _verticalNavigationShiftStates = [];
    private DispatcherTimer? _verticalNavigationRepeatTimer;
    private uint _verticalNavigationRepeatKey;

    private void BeginVerticalNavigationKeyDown(uint virtualKey, bool extendSelection)
    {
        if (!_session || virtualKey is not (Win32.VK_UP or Win32.VK_DOWN))
            return;

        _verticalNavigationShiftStates[virtualKey] = extendSelection;
        if (!_verticalNavigationKeysDown.Add(virtualKey))
            return;

        StartVerticalNavigationRepeat(virtualKey, moveImmediately: true);
    }

    private void EndVerticalNavigationKeyUp(uint virtualKey)
    {
        _verticalNavigationKeysDown.Remove(virtualKey);
        _verticalNavigationShiftStates.Remove(virtualKey);
        if (_verticalNavigationRepeatKey != virtualKey)
            return;

        foreach (var stillDown in _verticalNavigationKeysDown)
        {
            StartVerticalNavigationRepeat(stillDown, moveImmediately: true);
            return;
        }

        StopVerticalNavigationRepeat();
    }

    private void StartVerticalNavigationRepeat(uint virtualKey, bool moveImmediately)
    {
        StopVerticalNavigationRepeat(clearHeldKeys: false);
        _verticalNavigationRepeatKey = virtualKey;

        if (moveImmediately)
            ProcessSessionKey(virtualKey, ExtendSelectionForVerticalNavigation(virtualKey));

        _verticalNavigationRepeatTimer = new DispatcherTimer(
            DispatcherPriority.Input,
            _dispatcher)
        {
            Interval = GetVerticalNavigationInitialRepeatDelay(),
        };
        _verticalNavigationRepeatTimer.Tick += VerticalNavigationRepeatTimer_Tick;
        _verticalNavigationRepeatTimer.Start();
    }

    private void VerticalNavigationRepeatTimer_Tick(object? sender, EventArgs e)
    {
        var repeatTimer = _verticalNavigationRepeatTimer;
        if (repeatTimer == null
            || sender != repeatTimer
            || !_session
            || _clipboardOverlayActive
            || _targetFolderOverlayActive
            || _externalLauncherOverlayActive
            || !_verticalNavigationKeysDown.Contains(_verticalNavigationRepeatKey))
        {
            StopVerticalNavigationRepeat();
            return;
        }

        repeatTimer.Interval = GetVerticalNavigationRepeatInterval();
        ProcessSessionKey(
            _verticalNavigationRepeatKey,
            ExtendSelectionForVerticalNavigation(_verticalNavigationRepeatKey));
    }

    private bool ExtendSelectionForVerticalNavigation(uint virtualKey) =>
        _verticalNavigationShiftStates.TryGetValue(virtualKey, out var extendSelection)
        && extendSelection;

    private void StopVerticalNavigationRepeat(bool clearHeldKeys = true)
    {
        if (_verticalNavigationRepeatTimer != null)
        {
            _verticalNavigationRepeatTimer.Stop();
            _verticalNavigationRepeatTimer.Tick -= VerticalNavigationRepeatTimer_Tick;
            _verticalNavigationRepeatTimer = null;
        }

        _verticalNavigationRepeatKey = 0;
        if (!clearHeldKeys)
            return;

        _verticalNavigationKeysDown.Clear();
        _verticalNavigationShiftStates.Clear();
    }

    internal static TimeSpan GetVerticalNavigationInitialRepeatDelay(int? keyboardDelay = null)
    {
        var delaySetting = Math.Clamp(keyboardDelay ?? SystemParameters.KeyboardDelay, 0, 3);
        return TimeSpan.FromMilliseconds((delaySetting + 1) * 250d);
    }

    internal static TimeSpan GetVerticalNavigationRepeatInterval(int? keyboardSpeed = null)
    {
        var speedSetting = Math.Clamp(keyboardSpeed ?? SystemParameters.KeyboardSpeed, 0, 31);
        var repeatsPerSecond = 2.5d + speedSetting * (27.5d / 31d);
        return TimeSpan.FromMilliseconds(1000d / repeatsPerSecond);
    }
}
