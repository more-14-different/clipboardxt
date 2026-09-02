namespace ClipboardManager;

/// <summary>
/// Tracks the one remote module reference owned by an injection session. An
/// incomplete remote thread makes the lease intentionally non-releasable because
/// code or payload memory may still be in use inside the target process.
/// </summary>
internal sealed class RemoteModuleLeaseState
{
    public IntPtr Module { get; private set; }
    public IntPtr ReleaseFunction { get; private set; }
    public bool RemoteWorkCompleted { get; private set; } = true;

    public bool ShouldRelease =>
        Module != IntPtr.Zero
        && ReleaseFunction != IntPtr.Zero
        && RemoteWorkCompleted;

    public void Acquire(IntPtr module, IntPtr releaseFunction)
    {
        Module = module;
        ReleaseFunction = releaseFunction;
    }

    public void MarkRemoteWorkIncomplete() => RemoteWorkCompleted = false;

    public void MarkReleased()
    {
        Module = IntPtr.Zero;
        ReleaseFunction = IntPtr.Zero;
    }
}
