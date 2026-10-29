using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow
{
    private bool _firstPresentationWarmUpCompleted;

    /// <summary>
    /// Realize the hidden window's first viewport after startup work settles.
    /// Measuring and transparently showing it moves template, HWND and
    /// compositor initialization out of the first hotkey path.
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
        var previousOpacity = Opacity;
        var nativeWarmUpStarted = false;
        try
        {
            content.Measure(new System.Windows.Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();

            // Measuring a detached visual tree does not initialize the native
            // Window/compositor path.  Perform a real, fully transparent show
            // while idle so the first hotkey does not pay that one-time cost.
            Opacity = 0;
            nativeWarmUpStarted = true;
            Show();
            UpdateLayout();
            Hide();
            Opacity = previousOpacity;
            nativeWarmUpStarted = false;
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
            if (nativeWarmUpStarted)
            {
                try { Hide(); } catch { }
                Opacity = previousOpacity;
            }
            stopwatch.Stop();
            ClipboardDiagnosticsLog.Write(
                $"popup.perf first_presentation_warmup elapsedMs={stopwatch.ElapsedMilliseconds} completed={_firstPresentationWarmUpCompleted}");
        }
    }
}
