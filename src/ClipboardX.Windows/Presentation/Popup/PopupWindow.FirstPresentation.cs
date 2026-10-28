using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow
{
    private bool _firstPresentationWarmUpCompleted;

    /// <summary>
    /// Realize the hidden window's first viewport after startup work settles.
    /// The HWND already exists at this point; measuring the content here moves
    /// template creation and list virtualization out of the first hotkey path.
    /// </summary>
    private void ScheduleFirstPresentationWarmUp()
    {
        Dispatcher.BeginInvoke(
            WarmUpFirstPresentation,
            DispatcherPriority.ApplicationIdle);
    }

    private void WarmUpFirstPresentation()
    {
        if (_firstPresentationWarmUpCompleted
            || _isPopupOpening
            || _isPopupVisible
            || Content is not FrameworkElement content)
        {
            return;
        }

        var width = double.IsFinite(Width) && Width > 0 ? Width : 420;
        var height = double.IsFinite(MaxHeight) && MaxHeight > 0 ? MaxHeight : 560;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            content.Measure(new System.Windows.Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();
            _firstPresentationWarmUpCompleted = true;
        }
        catch (Exception ex)
        {
            // Warm-up is opportunistic; normal Show() remains the fallback.
            ClipboardDiagnosticsLog.Write(
                $"popup.perf first_presentation_warmup_failed {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            stopwatch.Stop();
            ClipboardDiagnosticsLog.Write(
                $"popup.perf first_presentation_warmup elapsedMs={stopwatch.ElapsedMilliseconds} completed={_firstPresentationWarmUpCompleted}");
        }
    }
}
