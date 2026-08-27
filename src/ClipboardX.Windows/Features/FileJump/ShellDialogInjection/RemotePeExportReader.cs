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

        var sizeOfImage = BinaryPrimitives.ReadUInt32LittleEndian(optionalHeader.AsSpan(56));
        var headersEnd = (ulong)(uint)peOffset
            + PeAndCoffHeaderSize
            + optionalHeaderSize;
        if (sizeOfImage < DosHeaderSize || headersEnd > sizeOfImage)
            return Invalid();

        var exportRva = BinaryPrimitives.ReadUInt32LittleEndian(
            optionalHeader.AsSpan(exportDataDirectoryOffset));
        var exportSize = BinaryPrimitives.ReadUInt32LittleEndian(
            optionalHeader.AsSpan(exportDataDirectoryOffset + 4));
        if (exportRva == 0
            || exportSize < ExportDirectorySize
            || !IsRvaRange(exportRva, exportSize, sizeOfImage)
            || !TryGetRvaRange(
                moduleBase,
                exportRva,
                ExportDirectorySize,
                sizeOfImage,
                out var exportAddress))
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

        var functionsLength = (ulong)numberOfFunctions * sizeof(uint);
        if (functionsLength > uint.MaxValue
            || !IsRvaRange(functionsRva, (uint)functionsLength, sizeOfImage))
        {
            return Invalid();
        }

        var namesLength = checked((int)numberOfNames * sizeof(uint));
        var ordinalsLength = checked((int)numberOfNames * sizeof(ushort));
        if (!TryGetRvaRange(
                moduleBase,
                namesRva,
                namesLength,
                sizeOfImage,
                out var namesAddress)
            || !TryGetRvaRange(
                moduleBase,
                ordinalsRva,
                ordinalsLength,
                sizeOfImage,
                out var ordinalsAddress))
        {
            return Invalid();
        }
        if (!TryRead(namesAddress, namesLength, out var names)
            || !TryRead(ordinalsAddress, ordinalsLength, out var ordinals))
        {
            return ReadFailed();
        }

        if (exportName.Any(character => character > 0x7F))
            return NotFound();

        var expectedName = Encoding.ASCII.GetBytes(exportName);
        var asciiBytes = new byte[MaxAsciiStringBytes];
        var asciiReadChunk = new byte[AsciiReadChunkSize];
        var singleByteRead = new byte[1];

        for (var index = 0; index < numberOfNames; index++)
        {
            var nameRva = BinaryPrimitives.ReadUInt32LittleEndian(
                names.AsSpan(index * sizeof(uint)));
            var nameStatus = ReadAsciiBytes(
                moduleBase,
                nameRva,
                sizeOfImage,
                MaxAsciiStringBytes,
                asciiBytes,
                asciiReadChunk,
                singleByteRead,
                out var candidateLength);
            if (nameStatus == AsciiReadStatus.ReadFailed)
                return ReadFailed();
            if (nameStatus == AsciiReadStatus.Invalid)
                return Invalid();
            if (candidateLength != expectedName.Length
                || !asciiBytes.AsSpan(0, candidateLength).SequenceEqual(expectedName))
            {
                continue;
            }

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
                    sizeOfImage,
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
                var forwarderMaxBytes = (int)Math.Min(
                    (uint)MaxAsciiStringBytes,
                    exportEnd - functionRva);
                var forwarderStatus = ReadAsciiBytes(
                    moduleBase,
                    functionRva,
                    sizeOfImage,
                    forwarderMaxBytes,
                    asciiBytes,
                    asciiReadChunk,
                    singleByteRead,
                    out var forwarderLength);
                return forwarderStatus switch
                {
                    AsciiReadStatus.Success => RemotePeExportLookupResult.Forwarded(
                        Encoding.ASCII.GetString(asciiBytes, 0, forwarderLength)),
                    AsciiReadStatus.ReadFailed => ReadFailed(),
                    _ => Invalid(),
                };
            }

            return IsRvaRange(functionRva, 1, sizeOfImage)
                && TryAdd(moduleBase, functionRva, out var functionAddress)
                ? RemotePeExportLookupResult.Found(functionAddress)
                : Invalid();
        }

        return NotFound();
    }

    private AsciiReadStatus ReadAsciiBytes(
        IntPtr moduleBase,
        uint rva,
        uint sizeOfImage,
        int maxBytes,
        byte[] collected,
        byte[] readChunk,
        byte[] singleByteRead,
        out int length)
    {
        length = 0;
        if (rva == 0
            || maxBytes <= 0
            || !IsRvaRange(rva, 1, sizeOfImage)
            || !TryAdd(moduleBase, rva, out var stringAddress))
            return AsciiReadStatus.Invalid;

        var readableBytes = (int)Math.Min((uint)maxBytes, sizeOfImage - rva);
        for (var offset = 0; offset < readableBytes;)
        {
            var remaining = readableBytes - offset;
            if (!TryAdd(stringAddress, (uint)offset, out var chunkAddress))
                return AsciiReadStatus.Invalid;

            if (remaining >= readChunk.Length
                && HasAddressRange(chunkAddress, readChunk.Length)
                && _memoryReader.TryRead(chunkAddress, readChunk))
            {
                var status = ConsumeAsciiBytes(
                    readChunk,
                    collected,
                    offset,
                    out var consumed,
                    out length);
                if (status != AsciiReadStatus.Continue)
                    return status;

                offset += consumed;
                continue;
            }

            var fallbackLength = Math.Min(readChunk.Length, remaining);
            for (var index = 0; index < fallbackLength; index++)
            {
                if (!TryAdd(chunkAddress, (uint)index, out var byteAddress))
                    return AsciiReadStatus.Invalid;
                if (!_memoryReader.TryRead(byteAddress, singleByteRead))
                    return AsciiReadStatus.ReadFailed;

                var status = ConsumeAsciiByte(
                    singleByteRead[0],
                    collected,
                    offset + index,
                    out length);
                if (status != AsciiReadStatus.Continue)
                    return status;
            }

            offset += fallbackLength;
        }

        return AsciiReadStatus.Invalid;
    }

    private static AsciiReadStatus ConsumeAsciiBytes(
        byte[] source,
        byte[] destination,
        int destinationOffset,
        out int consumed,
        out int length)
    {
        consumed = 0;
        length = 0;
        for (var index = 0; index < source.Length; index++)
        {
            var status = ConsumeAsciiByte(
                source[index],
                destination,
                destinationOffset + index,
                out length);
            consumed++;
            if (status != AsciiReadStatus.Continue)
                return status;
        }

        return AsciiReadStatus.Continue;
    }

    private static AsciiReadStatus ConsumeAsciiByte(
        byte current,
        byte[] destination,
        int offset,
        out int length)
    {
        length = 0;
        if (current == 0)
        {
            length = offset;
            return length == 0
                ? AsciiReadStatus.Invalid
                : AsciiReadStatus.Success;
        }
        if (current > 0x7F)
            return AsciiReadStatus.Invalid;

        destination[offset] = current;
        return AsciiReadStatus.Continue;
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
        uint sizeOfImage,
        out IntPtr address)
    {
        address = IntPtr.Zero;
        if (length <= 0
            || !IsRvaRange(rva, (uint)length, sizeOfImage)
            || !TryAdd(moduleBase, rva, out address))
            return false;

        return HasAddressRange(address, length);
    }

    private static bool HasAddressRange(IntPtr address, int length) =>
        length > 0 && TryAdd(address, (uint)(length - 1), out _);

    private static bool IsRvaRange(uint rva, uint length, uint sizeOfImage) =>
        length > 0
        && rva < sizeOfImage
        && (ulong)rva + length <= sizeOfImage;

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
        var maxNativeAddress = IntPtr.Size == sizeof(int)
            ? int.MaxValue
            : long.MaxValue;
        if (baseValue <= 0 || baseValue > maxNativeAddress - offset)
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
        Continue,
        Success,
        Invalid,
        ReadFailed,
    }
}
