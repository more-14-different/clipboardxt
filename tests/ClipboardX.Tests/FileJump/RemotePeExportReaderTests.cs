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

    [Fact]
    public void Failure_RejectsUnknownStatus()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RemotePeExportLookupResult.Failure((RemotePeExportLookupStatus)99));
    }

    [Fact]
    public void DefaultResult_IsAValidFailureState()
    {
        var result = default(RemotePeExportLookupResult);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
        Assert.Equal(IntPtr.Zero, result.Address);
        Assert.Null(result.Forwarder);
    }

    [Fact]
    public void FindByName_RejectsInvalidDosSignature()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt16(0x00, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsNegativePeOffset()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteInt32(0x3C, -1);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsInvalidPeSignature()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(0x80, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsUnsupportedOptionalHeaderMagic()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt16(0x98, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(4097)]
    public void FindByName_RejectsInvalidOptionalHeaderSize(ushort size)
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt16(0x80 + 20, size);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Theory]
    [InlineData(0x98 + 96)]
    [InlineData(0x98 + 100)]
    public void FindByName_RejectsMissingExportDirectoryRange(int fieldOffset)
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(fieldOffset, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_ReturnsNotFoundForZeroNamedExports()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(0x400 + 24, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.NotFound, result.Status);
    }

    [Theory]
    [InlineData(65_537u)]
    [InlineData(uint.MaxValue)]
    public void FindByName_RejectsExcessiveNameCount(uint count)
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(0x400 + 24, count);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsNamedExportsWithoutFunctions()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(0x400 + 20, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Theory]
    [InlineData(0x400 + 28)]
    [InlineData(0x400 + 32)]
    [InlineData(0x400 + 36)]
    public void FindByName_RejectsZeroExportTableRva(int fieldOffset)
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(fieldOffset, 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Theory]
    [InlineData(0x000)]
    [InlineData(0x080)]
    [InlineData(0x098)]
    [InlineData(0x400)]
    [InlineData(0x500)]
    [InlineData(0x600)]
    [InlineData(0x700)]
    [InlineData(0x800)]
    public void FindByName_ReportsRequiredReadFailure(uint failedRva)
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.FailAtRva(failedRva);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.ReadFailed, result.Status);
    }

    [Fact]
    public void FindByName_RejectsOrdinalOutsideFunctionTable()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt16(0x600, 1);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsUnterminatedExportNameAtLimit()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.Fill(0x800, 1024, (byte)'x');

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RecognizesForwarderInsideExportDirectory()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x450);
        memory.WriteAscii(0x450, "KERNELBASE.TargetExport", nullTerminate: true);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.Forwarded, result.Status);
        Assert.Equal("KERNELBASE.TargetExport", result.Forwarder);
        Assert.Equal(IntPtr.Zero, result.Address);
    }

    [Fact]
    public void FindByName_ReportsForwarderReadFailure()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x450);
        memory.FailAtRva(0x450);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.ReadFailed, result.Status);
    }

    [Fact]
    public void FindByName_RejectsUnterminatedForwarderAtLimit()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x900);
        memory.WriteUInt32(0x98 + 100, 0x1000);
        memory.Fill(0x900, 1024, (byte)'x');

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsOverflowingExportRange()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(0x98 + 96, 0xFFFFFFF0);
        memory.WriteUInt32(0x98 + 100, 0x100);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsOverflowingModuleAddressAddition()
    {
        var memory = BuildImage(
            pe32Plus: false,
            "TargetExport",
            0x2000,
            baseValue: (long)nint.MaxValue - 0x100);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsZeroFunctionRva()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsHeadersOutsideImage()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x80);
        memory.WriteUInt32(0x98 + 56, 0x100);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsExportDirectoryRangeOutsideImage()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x300);
        memory.WriteUInt32(0x98 + 56, 0x480);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsExportTableOutsideImage()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x900);
        memory.WriteUInt32(0x98 + 56, 0x1000);
        memory.WriteUInt32(0x400 + 32, 0x1000);
        memory.WriteUInt32(0x1000, 0x800);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Theory]
    [InlineData(0x300u)]
    [InlineData(uint.MaxValue)]
    public void FindByName_RejectsFunctionTableRangeOutsideImage(uint functionCount)
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x900);
        memory.WriteUInt32(0x98 + 56, 0x1000);
        memory.WriteUInt32(0x400 + 20, functionCount);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsRvaTableRangeCrossingUIntBoundary()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x2000);
        memory.WriteUInt32(0x400 + 32, 0xFFFFFFFE);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_RejectsDirectFunctionOutsideImage()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x4000);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    [Fact]
    public void FindByName_AcceptsTerminatorImmediatelyBeforeUnreadableBoundary()
    {
        var memory = BuildImage(pe32Plus: false, "Boundary", 0x2000);
        memory.WriteUInt32(0x500, 0x8F7);
        memory.WriteAscii(0x8F7, "Boundary", nullTerminate: true);
        memory.SetReadableLength(0x900);

        var result = new RemotePeExportReader(memory)
            .FindByName(memory.ModuleBase, "Boundary");

        Assert.Equal(RemotePeExportLookupStatus.Found, result.Status);
    }

    [Fact]
    public void FindByName_RejectsForwarderTerminatorOutsideExportDirectory()
    {
        var memory = BuildImage(pe32Plus: false, "TargetExport", 0x450);
        memory.WriteUInt32(0x98 + 100, 0x60);
        memory.WriteAscii(0x450, "1234567890ABCDEF", nullTerminate: false);

        var result = FindTarget(memory);

        Assert.Equal(RemotePeExportLookupStatus.InvalidImage, result.Status);
    }

    private static RemotePeExportLookupResult FindTarget(SyntheticRemoteMemory memory) =>
        new RemotePeExportReader(memory).FindByName(memory.ModuleBase, "TargetExport");

    private static SyntheticRemoteMemory BuildImage(
        bool pe32Plus,
        string exportName,
        uint functionRva,
        long baseValue = 0x10000000)
    {
        const int peOffset = 0x80;
        const int optionalHeaderOffset = peOffset + 24;
        var optionalHeaderSize = pe32Plus ? 0xF0 : 0xE0;
        var exportDataDirectoryOffset = pe32Plus ? 112 : 96;

        var memory = new SyntheticRemoteMemory(baseValue);
        memory.WriteUInt16(0x00, 0x5A4D);
        memory.WriteInt32(0x3C, peOffset);
        memory.WriteUInt32(peOffset, 0x00004550);
        memory.WriteUInt16(peOffset + 20, (ushort)optionalHeaderSize);
        memory.WriteUInt16(optionalHeaderOffset, pe32Plus ? (ushort)0x20B : (ushort)0x10B);
        memory.WriteUInt32(optionalHeaderOffset + 56, 0x4000);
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
        private readonly byte[] _image = new byte[0x4000];
        private readonly HashSet<long> _failedAddresses = [];
        private readonly long _baseValue;
        private int _readableLength;

        public SyntheticRemoteMemory(long baseValue)
        {
            _baseValue = baseValue;
            _readableLength = _image.Length;
        }

        public IntPtr ModuleBase => new(_baseValue);

        public bool TryRead(IntPtr address, byte[] destination)
        {
            var absolute = address.ToInt64();
            if (_failedAddresses.Contains(absolute))
                return false;

            var offset = absolute - _baseValue;
            if (offset < 0 || offset > _readableLength - destination.Length)
                return false;

            _image.AsSpan((int)offset, destination.Length).CopyTo(destination);
            return true;
        }

        public void FailAtRva(uint rva) => _failedAddresses.Add(_baseValue + rva);

        public void Fill(int offset, int count, byte value) =>
            _image.AsSpan(offset, count).Fill(value);

        public void SetReadableLength(int length) => _readableLength = length;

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
