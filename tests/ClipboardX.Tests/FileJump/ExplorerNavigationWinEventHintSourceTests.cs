using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerNavigationWinEventHintSourceTests
{
    [Fact]
    public void Start_InstallsNameAndValueHooksForTargetProcess()
    {
        using var fixture = new Fixture();

        fixture.Source.Start(fixture.Target, fixture.OnHint);

        Assert.Equal(
            [Win32.EVENT_OBJECT_NAMECHANGE, Win32.EVENT_OBJECT_VALUECHANGE],
            fixture.Installed.Select(x => x.EventType).ToArray());
        Assert.All(fixture.Installed, x => Assert.Equal((uint)1234, x.ProcessId));
    }

    [Fact]
    public void TargetEventBurst_PostsOneHintAndLaterEventCanPostAgain()
    {
        using var fixture = new Fixture();
        fixture.Source.Start(fixture.Target, fixture.OnHint);
        var callback = fixture.Installed[0].Callback;

        callback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, fixture.Child,
            0, 0, 0, 0);
        callback(IntPtr.Zero, Win32.EVENT_OBJECT_VALUECHANGE, fixture.Child,
            0, 0, 0, 0);

        Assert.Single(fixture.Dispatcher);
        fixture.RunNextDispatch();
        Assert.Equal(1, fixture.HintCount);

        fixture.Tick = 500;
        callback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, fixture.Child,
            0, 0, 0, 0);
        fixture.RunNextDispatch();
        Assert.Equal(2, fixture.HintCount);
    }

    [Fact]
    public void OutsideTargetWrongEventAndRateLimitedEventAreIgnored()
    {
        using var fixture = new Fixture();
        fixture.Source.Start(fixture.Target, fixture.OnHint);
        var callback = fixture.Installed[0].Callback;

        callback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, new IntPtr(999),
            0, 0, 0, 0);
        callback(IntPtr.Zero, Win32.EVENT_OBJECT_FOCUS, fixture.Child,
            0, 0, 0, 0);
        callback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, fixture.Child,
            0, 0, 0, 0);
        fixture.RunNextDispatch();
        fixture.Tick = 50;
        callback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, fixture.Child,
            0, 0, 0, 0);

        Assert.Equal(1, fixture.HintCount);
        Assert.Empty(fixture.Dispatcher);
    }

    [Fact]
    public void Stop_UnhooksBothAndRejectsAlreadyPostedCallback()
    {
        using var fixture = new Fixture();
        fixture.Source.Start(fixture.Target, fixture.OnHint);
        var callback = fixture.Installed[0].Callback;
        callback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, fixture.Child,
            0, 0, 0, 0);

        fixture.Source.Stop();
        fixture.RunNextDispatch();

        Assert.Equal(2, fixture.Unhooked.Count);
        Assert.Equal(0, fixture.HintCount);
    }

    [Fact]
    public void ReplacingTarget_RejectsOldCallbackAndAcceptsNewTarget()
    {
        using var fixture = new Fixture();
        fixture.Source.Start(fixture.Target, fixture.OnHint);
        var oldCallback = fixture.Installed[0].Callback;
        oldCallback(IntPtr.Zero, Win32.EVENT_OBJECT_NAMECHANGE, fixture.Child,
            0, 0, 0, 0);

        fixture.Source.Start(fixture.OtherTarget, fixture.OnHint);
        fixture.RunNextDispatch();
        var newCallback = fixture.Installed[^1].Callback;
        fixture.Tick = 500;
        newCallback(IntPtr.Zero, Win32.EVENT_OBJECT_VALUECHANGE, fixture.OtherChild,
            0, 0, 0, 0);
        fixture.RunNextDispatch();

        Assert.Equal(1, fixture.HintCount);
    }

    [Fact]
    public void Dispose_IsTerminalAndLaterStartDoesNotInstallHooks()
    {
        var fixture = new Fixture();
        fixture.Source.Dispose();

        fixture.Source.Start(fixture.Target, fixture.OnHint);

        Assert.Empty(fixture.Installed);
    }

    private sealed class Fixture : IDisposable
    {
        private long _nextHook = 10;

        public Fixture()
        {
            Source = new ExplorerNavigationWinEventHintSource(
                hwnd => hwnd == Target || hwnd == Child ? 1234u : 5678u,
                (eventType, processId, callback) =>
                {
                    Installed.Add((eventType, processId, callback));
                    return new IntPtr(_nextHook++);
                },
                hook =>
                {
                    Unhooked.Add(hook);
                    return true;
                },
                (target, candidate) =>
                    (target == Target && (candidate == Target || candidate == Child))
                    || (target == OtherTarget && (candidate == OtherTarget || candidate == OtherChild)),
                action => Dispatcher.Enqueue(action),
                () => Tick);
        }

        public IntPtr Target { get; } = new(42);
        public IntPtr Child { get; } = new(43);
        public IntPtr OtherTarget { get; } = new(84);
        public IntPtr OtherChild { get; } = new(85);
        public long Tick { get; set; }
        public int HintCount { get; private set; }
        public List<(uint EventType, uint ProcessId, Win32.WinEventDelegate Callback)> Installed { get; } = [];
        public List<IntPtr> Unhooked { get; } = [];
        public Queue<Action> Dispatcher { get; } = new();
        public ExplorerNavigationWinEventHintSource Source { get; }

        public void OnHint() => HintCount++;
        public void RunNextDispatch() => Dispatcher.Dequeue()();
        public void Dispose() => Source.Dispose();
    }
}
