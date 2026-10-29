using System.Windows;
using System.Windows.Media;

namespace ClipboardManager;

/// <summary>
/// Records the same presentation milestones for every resident overlay.  The
/// Rendering callback is the first WPF composition callback after Show; it is
/// intentionally named as such rather than claiming that DWM has presented the
/// frame to the display.
/// </summary>
internal sealed class PanelPresentationTrace
{
    private readonly string _panel;
    private readonly string _requestKind;
    private readonly long _startedTick;
    private int _firstRenderingObserved;
    private int _actionReadyObserved;

    internal PanelPresentationTrace(
        string panel,
        string requestKind,
        long? startedTick = null)
    {
        _panel = panel;
        _requestKind = requestKind;
        _startedTick = startedTick ?? Environment.TickCount64;
        Mark("request_received");
    }

    internal long ElapsedMilliseconds =>
        Math.Max(0, Environment.TickCount64 - _startedTick);

    internal void Mark(string stage, string? detail = null)
    {
        ClipboardDiagnosticsLog.Write(
            $"panel.perf panel={_panel} request={_requestKind} stage={stage} " +
            $"elapsedMs={ElapsedMilliseconds}" +
            (string.IsNullOrWhiteSpace(detail) ? "" : $" {detail}"));
    }

    internal void ObserveFirstRendering(Window window, Action? afterRendering = null)
    {
        EventHandler? handler = null;
        DependencyPropertyChangedEventHandler? visibilityHandler = null;
        void Detach()
        {
            CompositionTarget.Rendering -= handler;
            window.IsVisibleChanged -= visibilityHandler;
        }

        handler = (_, _) =>
        {
            if (!window.IsVisible) return;
            Detach();
            if (Interlocked.Exchange(ref _firstRenderingObserved, 1) != 0) return;
            Mark("first_rendering");
            afterRendering?.Invoke();
        };
        visibilityHandler = (_, args) =>
        {
            if (args.NewValue is false)
                Detach();
        };
        CompositionTarget.Rendering += handler;
        window.IsVisibleChanged += visibilityHandler;

        window.Closed += (_, _) => Detach();
    }

    internal void MarkActionReady(string? detail = null)
    {
        if (Interlocked.Exchange(ref _actionReadyObserved, 1) == 0)
            Mark("action_ready", detail);
    }
}
