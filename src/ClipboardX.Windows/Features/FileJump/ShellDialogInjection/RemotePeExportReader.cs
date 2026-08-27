using System.Buffers.Binary;
using System.Text;

namespace ClipboardManager;

internal sealed class RemotePeExportReader
{
    private const int DosHeaderSize = 64;
    private const int PeAndCoffHeaderSize = 24;
    private const int ExportDirectorySize = 40;
    private const int MaxOptionalHeaderSize = 4096;
    private const uint MaxExportNames = 65_536;
    private const int MaxAsciiStringBytes = 1024;

    private readonly IRemoteMemoryReader _memoryReader;

    public RemotePeExportReader(IRemoteMemoryReader memoryReader)
    {
        _memoryReader = memoryReader ?? throw new ArgumentNullException(nameof(memoryReader));
    }

    public RemotePeExportLookupResult FindByName(IntPtr moduleBase, string exportName)
    {
        if (moduleBase == IntPtr.Zero || string.IsNullOrEmpty(exportName))
            return Invalid();

        if (!TryRead(moduleBase, DosHeaderSize, out var dosHeader))
            return ReadFailed();
        if (BinaryPrimitives.ReadUInt16LittleEndian(dosHeader) != 0x5A4D)
            return Invalid();

        var peOffset = BinaryPrimitives.ReadInt32LittleEndian(dosHeader.AsSpan(0x3C));
        if (peOffset < 0 || !TryAdd(moduleBase, (uint)peOffset, out var peAddress))
            return Invalid();

        if (!TryRead(peAddress, PeAndCoffHeaderSize, out var peAndCoffHeader))
            return ReadFailed();
        if (BinaryPrimitives.ReadUInt32LittleEndian(peAndCoffHeader) != 0x00004550)
            return Invalid();

        var optionalHeaderSize = BinaryPrimitives.ReadUInt16LittleEndian(
            peAndCoffHeader.AsSpan(20));
        if (optionalHeaderSize == 0 || optionalHeaderSize > MaxOptionalHeaderSize)
            return Invalid();
        if (!TryAdd(peAddress, PeAndCoffHeaderSize, out var optionalHeaderAddress))
            return Invalid();
        if (!TryRead(optionalHeaderAddress, optionalHeaderSize, out var optionalHeader))
            return ReadFailed();

        var magic = BinaryPrimitives.ReadUInt16LittleEndian(optionalHeader);
        var exportDataDirectoryOffset = magic switch
        {
            0x10B => 96,
            0x20B => 112,
            _ => -1,
        };
        if (exportDataDirectoryOffset < 0
            || optionalHeader.Length < exportDataDirectoryOffset + 8)
        {
            return Invalid();
        }

        var exportRva = BinaryPrimitives.ReadUInt32LittleEndian(
            optionalHeader.AsSpan(exportDataDirectoryOffset));
        var exportSize = BinaryPrimitives.ReadUInt32LittleEndian(
            optionalHeader.AsSpan(exportDataDirectoryOffset + 4));
        if (exportRva == 0 || exportSize == 0
            || !TryAdd(moduleBase, exportRva, out var exportAddress))
        {
            return Invalid();
        }

        if (!TryRead(exportAddress, ExportDirectorySize, out var exportDirectory))
            return ReadFailed();

        var numberOfFunctions = BinaryPrimitives.ReadUInt32LittleEndian(
            exportDirectory.AsSpan(20));
        var numberOfNames = BinaryPrimitives.ReadUInt32LittleEndian(
            exportDirectory.AsSpan(24));
        if (numberOfNames == 0)
            return RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.NotFound);
        if (numberOfNames > MaxExportNames || numberOfFunctions == 0)
            return Invalid();

        var functionsRva = BinaryPrimitives.ReadUInt32LittleEndian(exportDirectory.AsSpan(28));
        var namesRva = BinaryPrimitives.ReadUInt32LittleEndian(exportDirectory.AsSpan(32));
        var ordinalsRva = BinaryPrimitives.ReadUInt32LittleEndian(exportDirectory.AsSpan(36));
        if (!TryReadRvaTable(moduleBase, namesRva, numberOfNames, sizeof(uint), out var names)
            || !TryReadRvaTable(moduleBase, ordinalsRva, numberOfNames, sizeof(ushort), out var ordinals))
        {
            return ReadFailed();
        }

        for (var index = 0; index < numberOfNames; index++)
        {
            var nameRva = BinaryPrimitives.ReadUInt32LittleEndian(
                names.AsSpan(index * sizeof(uint)));
            if (!TryAdd(moduleBase, nameRva, out var nameAddress)
                || !TryRead(nameAddress, MaxAsciiStringBytes, out var nameBytes))
            {
                return ReadFailed();
            }

            var terminator = Array.IndexOf(nameBytes, (byte)0);
            if (terminator < 0)
                return Invalid();
            if (!string.Equals(
                    Encoding.ASCII.GetString(nameBytes, 0, terminator),
                    exportName,
                    StringComparison.Ordinal))
            {
                continue;
            }

            var ordinal = BinaryPrimitives.ReadUInt16LittleEndian(
                ordinals.AsSpan(index * sizeof(ushort)));
            if (ordinal >= numberOfFunctions)
                return Invalid();

            var functionEntryOffset = (uint)ordinal * sizeof(uint);
            if (!TryAdd(moduleBase, functionsRva, out var functionsAddress)
                || !TryAdd(functionsAddress, functionEntryOffset, out var functionEntryAddress))
            {
                return Invalid();
            }
            if (!TryRead(functionEntryAddress, sizeof(uint), out var functionEntry))
                return ReadFailed();

            var functionRva = BinaryPrimitives.ReadUInt32LittleEndian(functionEntry);
            return TryAdd(moduleBase, functionRva, out var functionAddress)
                ? RemotePeExportLookupResult.Found(functionAddress)
                : Invalid();
        }

        return RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.NotFound);
    }

    private bool TryReadRvaTable(
        IntPtr moduleBase,
        uint rva,
        uint count,
        int elementSize,
        out byte[] bytes)
    {
        bytes = [];
        if (rva == 0
            || count > int.MaxValue / elementSize
            || !TryAdd(moduleBase, rva, out var address))
        {
            return false;
        }

        return TryRead(address, checked((int)count * elementSize), out bytes);
    }

    private bool TryRead(IntPtr address, int length, out byte[] bytes)
    {
        bytes = new byte[length];
        return _memoryReader.TryRead(address, bytes);
    }

    private static bool TryAdd(IntPtr baseAddress, uint offset, out IntPtr address)
    {
        var baseValue = baseAddress.ToInt64();
        if (baseValue <= 0 || baseValue > long.MaxValue - offset)
        {
            address = IntPtr.Zero;
            return false;
        }

        address = new IntPtr(baseValue + offset);
        return address != IntPtr.Zero;
    }

    private static RemotePeExportLookupResult Invalid() =>
        RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.InvalidImage);

    private static RemotePeExportLookupResult ReadFailed() =>
        RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.ReadFailed);
}
