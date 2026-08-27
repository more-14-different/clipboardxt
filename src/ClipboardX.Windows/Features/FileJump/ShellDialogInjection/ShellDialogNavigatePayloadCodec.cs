using System.IO;
using System.Text;

namespace ClipboardManager;

/// <summary>
/// Encodes the managed/native payload contract shared with ClipboardXShellNavigate.
/// </summary>
internal static class ShellDialogNavigatePayloadCodec
{
    /// <summary>WCHAR path capacity, including the trailing null.</summary>
    public const int MaxPathChars = 520;

    public static byte[] BuildNavigate(IntPtr hwnd, string fullPath, bool pointer64)
    {
        var pathUtf16 = Encoding.Unicode.GetBytes(fullPath);
        if (pathUtf16.Length > (MaxPathChars - 1) * 2)
            Array.Resize(ref pathUtf16, (MaxPathChars - 1) * 2);

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WritePointer(writer, hwnd, pointer64);
        writer.Write(pathUtf16);
        writer.Write((ushort)0);
        PadToPayloadSize(stream, writer, pointer64);
        return stream.ToArray();
    }

    public static byte[] BuildRead(IntPtr hwnd, bool pointer64)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WritePointer(writer, hwnd, pointer64);
        PadToPayloadSize(stream, writer, pointer64);
        return stream.ToArray();
    }

    public static bool TryDecodeReadFolder(
        ReadOnlySpan<byte> payload,
        bool pointer64,
        out string folder)
    {
        var pathOffset = PointerSize(pointer64);
        var pathByteCount = MaxPathChars * 2;
        if (payload.Length < pathOffset + pathByteCount)
        {
            folder = "";
            return false;
        }

        folder = Encoding.Unicode
            .GetString(payload.Slice(pathOffset, pathByteCount - 2))
            .TrimEnd('\0');
        return folder.Length > 0;
    }

    private static void WritePointer(BinaryWriter writer, IntPtr pointer, bool pointer64)
    {
        if (pointer64)
            writer.Write(pointer.ToInt64());
        else
            writer.Write(pointer.ToInt32());
    }

    private static void PadToPayloadSize(
        MemoryStream stream,
        BinaryWriter writer,
        bool pointer64)
    {
        var total = PointerSize(pointer64) + MaxPathChars * 2;
        while (stream.Length < total)
            writer.Write((byte)0);
    }

    private static int PointerSize(bool pointer64) => pointer64 ? 8 : 4;
}
