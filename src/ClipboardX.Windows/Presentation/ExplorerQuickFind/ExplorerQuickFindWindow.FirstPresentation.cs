using System.Diagnostics;
using System.Windows;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    private bool _firstPresentationWarmUpCompleted;

    internal void WarmUpFirstPresentation()
    {
        if (_firstPresentationWarmUpCompleted
            || IsVisible
            || Content is not FrameworkElement content)
        {
            return;
        }

        var width = double.IsFinite(Width) && Width > 0 ? Width : 540;
        var height = SizeToContent == SizeToContent.Manual
                     && double.IsFinite(Height)
                     && Height > 0
            ? Height
            : double.IsFinite(MaxHeight) && MaxHeight > 0
                ? MaxHeight
                : 520;
        var stopwatch = Stopwatch.StartNew();
        var previousOpacity = Opacity;
        try
        {
            content.Measure(new System.Windows.Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();

            _isPresentationWarmUp = true;
            Opacity = 0;
            Show();
            UpdateLayout();
            Hide();
            Opacity = previousOpacity;
            _isPresentationWarmUp = false;
            _firstPresentationWarmUpCompleted = true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"quickfind.perf first_presentation_warmup_failed {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (_isPresentationWarmUp)
            {
                try { Hide(); } catch { }
                Opacity = previousOpacity;
                _isPresentationWarmUp = false;
            }
            stopwatch.Stop();
            ClipboardDiagnosticsLog.Write(
                $"quickfind.perf first_presentation_warmup elapsedMs={stopwatch.ElapsedMilliseconds} completed={_firstPresentationWarmUpCompleted}");
        }
    }
}
