namespace ClipboardManager;

internal interface IRemoteMemoryReader
{
    bool TryRead(IntPtr address, byte[] destination);
}
