using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using WpfClipboard = System.Windows.Clipboard;
using WpfDataFormats = System.Windows.DataFormats;
using WpfTextDataFormat = System.Windows.TextDataFormat;

namespace ClipboardManager;

internal static partial class ClipboardSearchTextReader
{
    internal static string? TryRead()
    {
        if (WpfClipboard.ContainsText(WpfTextDataFormat.UnicodeText))
            return WpfClipboard.GetText(WpfTextDataFormat.UnicodeText);
        if (WpfClipboard.ContainsText(WpfTextDataFormat.Text))
            return WpfClipboard.GetText(WpfTextDataFormat.Text);
        if (WpfClipboard.ContainsText(WpfTextDataFormat.Html))
            return HtmlToText(WpfClipboard.GetText(WpfTextDataFormat.Html));
        if (WpfClipboard.ContainsText(WpfTextDataFormat.Rtf))
            return RtfToText(WpfClipboard.GetText(WpfTextDataFormat.Rtf));
        return null;
    }

    internal static string HtmlToText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var start = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
        var end = html.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
        if (start >= 0 && end > start)
        {
            start += "<!--StartFragment-->".Length;
            html = html[start..end];
        }

        html = BlockBreakRegex().Replace(html, " ");
        html = TagRegex().Replace(html, "");
        return WebUtility.HtmlDecode(html).TrimEnd('\0');
    }

    private static string RtfToText(string rtf)
    {
        if (string.IsNullOrEmpty(rtf)) return "";
        try
        {
            var document = new FlowDocument();
            var range = new TextRange(document.ContentStart, document.ContentEnd);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(rtf));
            range.Load(stream, WpfDataFormats.Rtf);
            return range.Text.TrimEnd('\r', '\n', '\0');
        }
        catch
        {
            return "";
        }
    }

    [GeneratedRegex("<(?:br|/p|/div|/li)\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockBreakRegex();

    [GeneratedRegex("<[^>]+>", RegexOptions.Singleline)]
    private static partial Regex TagRegex();
}
