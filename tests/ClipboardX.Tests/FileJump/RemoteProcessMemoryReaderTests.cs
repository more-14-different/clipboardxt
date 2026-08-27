using System.Diagnostics;
using System.Runtime.InteropServices;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class RemoteProcessMemoryReaderTests
{
    [Fact]
    public void TryRead_CopiesExactBytes_FromNonOwnedProcessHandle()
    {
        var expected = new byte[] { 0x10, 0x20, 0x30, 0x40 };
        var address = Marshal.AllocHGlobal(expected.Length);
        try
        {
            Marshal.Copy(expected, 0, address, expected.Length);
            using var process = Process.GetCurrentProcess();
            var reader = new RemoteProcessMemoryReader(process.Handle);
            var actual = new byte[expected.Length];

            Assert.True(reader.TryRead(address, actual));
            Assert.Equal(expected, actual);
        }
        finally
        {
            Marshal.FreeHGlobal(address);
        }
    }

    [Fact]
    public void TryRead_RejectsZeroProcessHandle()
    {
        var reader = new RemoteProcessMemoryReader(IntPtr.Zero);

        Assert.False(reader.TryRead(new IntPtr(1), new byte[1]));
    }

    [Fact]
    public void TryRead_RejectsZeroAddress()
    {
        using var process = Process.GetCurrentProcess();
        var reader = new RemoteProcessMemoryReader(process.Handle);

        Assert.False(reader.TryRead(IntPtr.Zero, new byte[1]));
    }

    [Fact]
    public void TryRead_RejectsEmptyDestination()
    {
        using var process = Process.GetCurrentProcess();
        var reader = new RemoteProcessMemoryReader(process.Handle);

        Assert.False(reader.TryRead(new IntPtr(1), []));
    }
}
