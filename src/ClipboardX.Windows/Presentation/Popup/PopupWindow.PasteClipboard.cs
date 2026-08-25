using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using ClipboardManager.Models;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private static void CleanupOldClipboardExports()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "ClipboardX");
            if (!Directory.Exists(dir)) return;
            var threshold = DateTime.UtcNow.AddHours(-24);
            foreach (var f in Directory.GetFiles(dir, "clip_*.*"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(f) < threshold)
                        File.Delete(f);
                }
                catch { /* ignore */ }
            }
        }
        catch { /* ignore */ }
    }

    private AltVTextPasteSession CreateAltVTextPasteSession() =>
        new(
            _targetWindow,
            EnableExternalClipboardProviderForAltV,
            _appSettings?.PasteSimulationMode ?? PasteSimulationModes.CtrlV,
            TrySetTextLocallyAsync,
            text => TryDirectInsertTextToFocusedEditControl(_targetWindow, text),
            TryDirectTypeTextToTarget,
            SendCtrlVPaste,
            SendShiftInsertPaste);

    internal async Task FileJumpStandalonePasteAsync(string text, IntPtr targetWindow)
    {
        var previousPasteState = _pasteExecution.Capture();
        var previousWriteState = _clipboardWrite.IsWriteActive;
        _pasteExecution.BeginPaste();
        _clipboardWrite.BeginWrite();

        var session = new AltVTextPasteSession(
            targetWindow,
            EnableExternalClipboardProviderForAltV,
            _appSettings?.PasteSimulationMode ?? PasteSimulationModes.CtrlV,
            TrySetTextLocallyAsync,
            txt => TryDirectInsertTextToFocusedEditControl(targetWindow, txt),
            TryDirectTypeTextToTarget,
            SendCtrlVPaste,
            SendShiftInsertPaste);

        try
        {
            PlayPasteStartedSound();
            var result = await session.ExecuteStandaloneClipboardPasteAsync(
                text,
                "filejump_paste",
                maxRetries: 5,
                delayMs: 20,
                markSelfWroteClipboard: MarkSelfWroteClipboard);
            if (result.Success)
                PlayPasteSucceededSound();
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"filejump_paste unexpected {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            _clipboardWrite.RestoreWriteState(previousWriteState);
            _pasteExecution.Restore(previousPasteState);
        }
    }

    /// <summary>文件对话框旁的被动路径面板：Ctrl+Enter / Ctrl+Click 仅复制路径，不向宿主发送粘贴键。</summary>
    internal async Task FileJumpCopyPathAsync(string text)
    {
        _lastCopyStartedSoundTick = Environment.TickCount64;
        PlayCopyStartedSound();

        // 保留普通外部复制一致的 WM_CLIPBOARDUPDATE 流程：成功音及历史入库均由监控器确认。
        if (!await FastClipboardTextWriter.TrySetAsync(_hwnd, text))
            _lastCopyStartedSoundTick = 0;
    }

    private async Task<AltVTextPasteSession.ClipboardWriteResult> TrySetTextLocallyAsync(
        string text,
        int maxRetries,
        int delayMs)
    {
        var directResult = await ClipboardWriteRetry.TrySetDetailedAsync(
            () => System.Windows.Clipboard.SetText(text),
            $"SetText len={text.Length}",
            maxRetries: maxRetries,
            delayMs: delayMs,
            clipNudgeHwnd: _hwnd);
        return new AltVTextPasteSession.ClipboardWriteResult(directResult.Success, directResult.ClipboardLocked);
    }
}

