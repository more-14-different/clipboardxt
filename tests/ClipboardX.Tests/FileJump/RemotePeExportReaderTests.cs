using System.Buffers.Binary;
using System.Text;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class RemotePeExportReaderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindByName_ReturnsDirectAddress_ForPe32AndPe32Plus(bool pe32Plus)
    {
        var memory = BuildImage(pe32Plus, "TargetExport", 0x2000);
        var reader = new RemotePeExportReader(memory);

        var result = reader.FindByName(memory.ModuleBase, "TargetExport");

        Assert.Equal(RemotePeExportLookupStatus.Found, result.Status);
        Assert.Equal(new IntPtr(memory.ModuleBase.ToInt64() + 0x2000), result.Address);
        Assert.Null(result.Forwarder);
    }

    [Fact]
    public void FindByName_UsesCaseSensitiveExportNames()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        var reader = new RemotePeExportReader(memory);

        var result = reader.FindByName(memory.ModuleBase, "targetexport");

        Assert.Equal(RemotePeExportLookupStatus.NotFound, result.Status);
        Assert.Equal(IntPtr.Zero, result.Address);
        Assert.Null(result.Forwarder);
    }

    [Fact]
    public void Found_RejectsZeroAddress()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RemotePeExportLookupResult.Found(IntPtr.Zero));
    }

    [Fact]
    public void Forwarded_RejectsEmptyTarget()
    {
        Assert.Throws<ArgumentException>(
            () => RemotePeExportLookupResult.Forwarded(string.Empty));
    }

    [Fact]
    public void Failure_RejectsFoundStatus()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.Found));
    }

    [Fact]
    public void Failure_RejectsForwardedStatus()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.Forwarded));
    }

    private static SyntheticRemoteMemory BuildImage(
        bool pe32Plus,
        string exportName,
        uint functionRva)
    {
        const int peOffset = 0x80;
        const int optionalHeaderOffset = peOffset + 24;
        var optionalHeaderSize = pe32Plus ? 0xF0 : 0xE0;
        var exportDataDirectoryOffset = pe32Plus ? 112 : 96;

        var memory = new SyntheticRemoteMemory();
        memory.WriteUInt16(0x00, 0x5A4D);
        memory.WriteInt32(0x3C, peOffset);
        memory.WriteUInt32(peOffset, 0x00004550);
        memory.WriteUInt16(peOffset + 20, (ushort)optionalHeaderSize);
        memory.WriteUInt16(optionalHeaderOffset, pe32Plus ? (ushort)0x20B : (ushort)0x10B);
        memory.WriteUInt32(optionalHeaderOffset + exportDataDirectoryOffset, 0x400);
        memory.WriteUInt32(optionalHeaderOffset + exportDataDirectoryOffset + 4, 0x100);

        memory.WriteUInt32(0x400 + 20, 1);
        memory.WriteUInt32(0x400 + 24, 1);
        memory.WriteUInt32(0x400 + 28, 0x700);
        memory.WriteUInt32(0x400 + 32, 0x500);
        memory.WriteUInt32(0x400 + 36, 0x600);
        memory.WriteUInt32(0x500, 0x800);
        memory.WriteUInt16(0x600, 0);
        memory.WriteUInt32(0x700, functionRva);
        memory.WriteAscii(0x800, exportName, nullTerminate: true);
        return memory;
    }

    private sealed class SyntheticRemoteMemory : IRemoteMemoryReader
    {
        private const long BaseValue = 0x10000000;
        private readonly byte[] _image = new byte[0x4000];
        private readonly HashSet<long> _failedAddresses = [];

        public IntPtr ModuleBase => new(BaseValue);

        public bool TryRead(IntPtr address, byte[] destination)
        {
            var absolute = address.ToInt64();
            if (_failedAddresses.Contains(absolute))
                return false;

            var offset = absolute - BaseValue;
            if (offset < 0 || offset > _image.Length - destination.Length)
                return false;

            _image.AsSpan((int)offset, destination.Length).CopyTo(destination);
            return true;
        }

        public void FailAtRva(uint rva) => _failedAddresses.Add(BaseValue + rva);

        public void WriteUInt16(int offset, ushort value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(_image.AsSpan(offset, sizeof(ushort)), value);

        public void WriteUInt32(int offset, uint value) =>
            BinaryPrimitives.WriteUInt32LittleEndian(_image.AsSpan(offset, sizeof(uint)), value);

        public void WriteInt32(int offset, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(_image.AsSpan(offset, sizeof(int)), value);

        public void WriteAscii(int offset, string value, bool nullTerminate)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            bytes.CopyTo(_image, offset);
            if (nullTerminate)
                _image[offset + bytes.Length] = 0;
        }
    }
}
