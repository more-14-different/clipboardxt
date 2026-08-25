using System.IO;

namespace ClipboardManager.Services;

/// <summary>识别 Explorer 文件剪贴板的复制/剪切提示；剪切项不进入可重放历史。</summary>
internal static class ClipboardFileDropEffectReader
{
    internal const string PreferredDropEffectFormat = "Preferred DropEffect";
    private const int MoveEffect = 2;

    internal static bool IsMove(System.Windows.IDataObject? dataObject)
    {
        if (dataObject == null) return false;
        try
        {
            if (!dataObject.GetDataPresent(PreferredDropEffectFormat)) return false;
            return IsMovePayload(dataObject.GetData(PreferredDropEffectFormat));
        }
        catch
        {
            return false;
        }
    }

    internal static bool IsMovePayload(object? payload)
    {
        byte[]? bytes = payload switch
        {
            byte[] value => value,
            MemoryStream stream => stream.ToArray(),
            Stream stream => ReadStream(stream),
            _ => null,
        };
        return bytes is { Length: >= sizeof(int) }
               && (BitConverter.ToInt32(bytes, 0) & MoveEffect) != 0;
    }

    private static byte[]? ReadStream(Stream stream)
    {
        try
        {
            var originalPosition = stream.CanSeek ? stream.Position : 0;
            if (stream.CanSeek) stream.Position = 0;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            if (stream.CanSeek) stream.Position = originalPosition;
            return copy.ToArray();
        }
        catch
        {
            return null;
        }
    }
}
