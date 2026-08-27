using System.Runtime.InteropServices;

namespace ClipboardManager;

internal sealed class RemoteProcessMemoryReader : IRemoteMemoryReader
{
    private readonly IntPtr _processHandle;

    public RemoteProcessMemoryReader(IntPtr processHandle)
    {
        _processHandle = processHandle;
    }

    public bool TryRead(IntPtr address, byte[] destination)
    {
        if (_processHandle == IntPtr.Zero
            || address == IntPtr.Zero
            || destination.Length == 0)
        {
            return false;
        }

        return ReadProcessMemory(
                _processHandle,
                address,
                destination,
                (nuint)destination.Length,
                out var bytesRead)
            && bytesRead.ToUInt64() == (ulong)destination.Length;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(
        IntPtr hProcess,
        IntPtr lpBaseAddress,
        byte[] lpBuffer,
        nuint nSize,
        out UIntPtr lpNumberOfBytesRead);
}
