namespace ClipboardManager;

internal enum RemotePeExportLookupStatus
{
    Found,
    Forwarded,
    NotFound,
    InvalidImage,
    ReadFailed,
}

internal readonly record struct RemotePeExportLookupResult
{
    public RemotePeExportLookupStatus Status { get; }
    public IntPtr Address { get; }
    public string? Forwarder { get; }

    private RemotePeExportLookupResult(
        RemotePeExportLookupStatus status,
        IntPtr address,
        string? forwarder)
    {
        Status = status;
        Address = address;
        Forwarder = forwarder;
    }

    public static RemotePeExportLookupResult Found(IntPtr address) =>
        address == IntPtr.Zero
            ? throw new ArgumentOutOfRangeException(nameof(address))
            : new(RemotePeExportLookupStatus.Found, address, null);

    public static RemotePeExportLookupResult Forwarded(string forwarder) =>
        string.IsNullOrEmpty(forwarder)
            ? throw new ArgumentException("Forwarder is required.", nameof(forwarder))
            : new(RemotePeExportLookupStatus.Forwarded, IntPtr.Zero, forwarder);

    public static RemotePeExportLookupResult Failure(RemotePeExportLookupStatus status)
    {
        if (status is not (RemotePeExportLookupStatus.NotFound
            or RemotePeExportLookupStatus.InvalidImage
            or RemotePeExportLookupStatus.ReadFailed))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        return new(status, IntPtr.Zero, null);
    }
}
