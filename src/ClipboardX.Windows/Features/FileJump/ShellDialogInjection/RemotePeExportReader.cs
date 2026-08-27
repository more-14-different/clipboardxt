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
    private const int AsciiReadChunkSize = 64;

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
        if (peOffset < 0
            || !TryAdd(moduleBase, (uint)peOffset, out var peAddress)
            || !HasAddressRange(peAddress, PeAndCoffHeaderSize))
        {
            return Invalid();
        }

        if (!TryRead(peAddress, PeAndCoffHeaderSize, out var peAndCoffHeader))
            return ReadFailed();
        if (BinaryPrimitives.ReadUInt32LittleEndian(peAndCoffHeader) != 0x00004550)
            return Invalid();

        var optionalHeaderSize = BinaryPrimitives.ReadUInt16LittleEndian(
            peAndCoffHeader.AsSpan(20));
        if (optionalHeaderSize < sizeof(ushort)
            || optionalHeaderSize > MaxOptionalHeaderSize
            || !TryAdd(peAddress, PeAndCoffHeaderSize, out var optionalHeaderAddress)
            || !HasAddressRange(optionalHeaderAddress, optionalHeaderSize))
        {
            return Invalid();
        }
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
        if (exportRva == 0
            || exportSize < ExportDirectorySize
            || exportRva > uint.MaxValue - exportSize
            || !TryGetRvaRange(moduleBase, exportRva, ExportDirectorySize, out var exportAddress))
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
            return NotFound();
        if (numberOfNames > MaxExportNames || numberOfFunctions == 0)
            return Invalid();

        var functionsRva = BinaryPrimitives.ReadUInt32LittleEndian(exportDirectory.AsSpan(28));
        var namesRva = BinaryPrimitives.ReadUInt32LittleEndian(exportDirectory.AsSpan(32));
        var ordinalsRva = BinaryPrimitives.ReadUInt32LittleEndian(exportDirectory.AsSpan(36));
        if (functionsRva == 0 || namesRva == 0 || ordinalsRva == 0)
            return Invalid();

        var namesLength = checked((int)numberOfNames * sizeof(uint));
        var ordinalsLength = checked((int)numberOfNames * sizeof(ushort));
        if (!TryGetRvaRange(moduleBase, namesRva, namesLength, out var namesAddress)
            || !TryGetRvaRange(moduleBase, ordinalsRva, ordinalsLength, out var ordinalsAddress))
        {
            return Invalid();
        }
        if (!TryRead(namesAddress, namesLength, out var names)
            || !TryRead(ordinalsAddress, ordinalsLength, out var ordinals))
        {
            return ReadFailed();
        }

        for (var index = 0; index < numberOfNames; index++)
        {
            var nameRva = BinaryPrimitives.ReadUInt32LittleEndian(
                names.AsSpan(index * sizeof(uint)));
            var nameStatus = ReadAsciiString(moduleBase, nameRva, out var candidateName);
            if (nameStatus == AsciiReadStatus.ReadFailed)
                return ReadFailed();
            if (nameStatus == AsciiReadStatus.Invalid)
                return Invalid();
            if (!string.Equals(candidateName, exportName, StringComparison.Ordinal))
                continue;

            var ordinal = BinaryPrimitives.ReadUInt16LittleEndian(
                ordinals.AsSpan(index * sizeof(ushort)));
            if (ordinal >= numberOfFunctions)
                return Invalid();

            var functionEntryOffset = (uint)ordinal * sizeof(uint);
            if (!TryAddRva(functionsRva, functionEntryOffset, out var functionEntryRva)
                || !TryGetRvaRange(
                    moduleBase,
                    functionEntryRva,
                    sizeof(uint),
                    out var functionEntryAddress))
            {
                return Invalid();
            }
            if (!TryRead(functionEntryAddress, sizeof(uint), out var functionEntry))
                return ReadFailed();

            var functionRva = BinaryPrimitives.ReadUInt32LittleEndian(functionEntry);
            if (functionRva == 0)
                return Invalid();

            var exportEnd = exportRva + exportSize;
            if (functionRva >= exportRva && functionRva < exportEnd)
            {
                var forwarderStatus = ReadAsciiString(moduleBase, functionRva, out var forwarder);
                return forwarderStatus switch
                {
                    AsciiReadStatus.Success => RemotePeExportLookupResult.Forwarded(forwarder),
                    AsciiReadStatus.ReadFailed => ReadFailed(),
                    _ => Invalid(),
                };
            }

            return TryAdd(moduleBase, functionRva, out var functionAddress)
                ? RemotePeExportLookupResult.Found(functionAddress)
                : Invalid();
        }

        return NotFound();
    }

    private AsciiReadStatus ReadAsciiString(
        IntPtr moduleBase,
        uint rva,
        out string value)
    {
        value = string.Empty;
        if (rva == 0 || !TryAdd(moduleBase, rva, out var stringAddress))
            return AsciiReadStatus.Invalid;

        var collected = new byte[MaxAsciiStringBytes];
        var chunk = new byte[AsciiReadChunkSize];
        for (var offset = 0; offset < MaxAsciiStringBytes; offset += AsciiReadChunkSize)
        {
            if (!TryAdd(stringAddress, (uint)offset, out var chunkAddress)
                || !HasAddressRange(chunkAddress, chunk.Length))
            {
                return AsciiReadStatus.Invalid;
            }
            if (!_memoryReader.TryRead(chunkAddress, chunk))
                return AsciiReadStatus.ReadFailed;

            for (var index = 0; index < chunk.Length; index++)
            {
                var current = chunk[index];
                if (current == 0)
                {
                    var length = offset + index;
                    if (length == 0)
                        return AsciiReadStatus.Invalid;

                    value = Encoding.ASCII.GetString(collected, 0, length);
                    return AsciiReadStatus.Success;
                }
                if (current > 0x7F)
                    return AsciiReadStatus.Invalid;

                collected[offset + index] = current;
            }
        }

        return AsciiReadStatus.Invalid;
    }

    private bool TryRead(IntPtr address, int length, out byte[] bytes)
    {
        bytes = new byte[length];
        return _memoryReader.TryRead(address, bytes);
    }

    private static bool TryGetRvaRange(
        IntPtr moduleBase,
        uint rva,
        int length,
        out IntPtr address)
    {
        address = IntPtr.Zero;
        if (length <= 0 || !TryAdd(moduleBase, rva, out address))
            return false;

        return HasAddressRange(address, length);
    }

    private static bool HasAddressRange(IntPtr address, int length) =>
        length > 0 && TryAdd(address, (uint)(length - 1), out _);

    private static bool TryAddRva(uint rva, uint offset, out uint result)
    {
        if (rva > uint.MaxValue - offset)
        {
            result = 0;
            return false;
        }

        result = rva + offset;
        return true;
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

    private static RemotePeExportLookupResult NotFound() =>
        RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.NotFound);

    private static RemotePeExportLookupResult Invalid() =>
        RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.InvalidImage);

    private static RemotePeExportLookupResult ReadFailed() =>
        RemotePeExportLookupResult.Failure(RemotePeExportLookupStatus.ReadFailed);

    private enum AsciiReadStatus
    {
        Success,
        Invalid,
        ReadFailed,
    }
}
