using System.Diagnostics;
using System.Windows;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    /// <summary>
    /// Loads and lays out the shared File Jump visual tree while the app is idle.
    /// The real picker remains short-lived because its owner, candidates and
    /// callbacks differ between manual, automatic and transfer modes.
    /// </summary>
    internal static void WarmUpFirstPresentation(AppSettings settings)
    {
        var sw = Stopwatch.StartNew();
        FileDialogJumpPickerWindow? window = null;
        var completed = false;
        try
        {
            window = new FileDialogJumpPickerWindow(
                [],
                -1,
                0,
                0,
                settings,
                IntPtr.Zero,
                standaloneTargetHwnd: new IntPtr(-1),
                isPresentationWarmUp: true);

            if (window.Content is FrameworkElement content)
            {
                var width = Math.Max(1, settings.FileJumpPickerWidth);
                var height = Math.Max(1, settings.FileJumpPickerHeight > 0
                    ? Math.Min(settings.FileJumpPickerHeight, settings.FileJumpPickerMaxHeight)
                    : settings.FileJumpPickerMaxHeight);
                var size = new System.Windows.Size(width, height);
                content.Measure(size);
                content.Arrange(new Rect(size));
                content.UpdateLayout();
            }
            // Creating the native source and running the first Window layout is
            // materially more expensive than measuring a detached visual tree.
            // Opacity remains zero and the warm-up source installs no hooks.
            window.Show();
            window.UpdateLayout();
            window.Hide();
            completed = true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"filejump.perf first_presentation_warmup failed elapsedMs={sw.ElapsedMilliseconds}: {ex.Message}");
        }
        finally
        {
            try { window?.Close(); } catch { }
            sw.Stop();
            ClipboardDiagnosticsLog.Write(
                $"filejump.perf first_presentation_warmup elapsedMs={sw.ElapsedMilliseconds} completed={completed}");
        }
    }
}
