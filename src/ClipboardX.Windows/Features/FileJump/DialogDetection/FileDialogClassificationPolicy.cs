namespace ClipboardManager;

/// <summary>
/// Classifies file-dialog title, executable and window signals without reading
/// process or HWND state.
/// </summary>
internal sealed class FileDialogClassificationPolicy
{
    /// <summary>
    /// Passive picker opening must be conservative: untitled popups are commonly
    /// generic modal windows rather than file dialogs. Explicit Ctrl+G handling does
    /// not use this policy and remains available for those windows.
    /// </summary>
    public bool IsEligibleForPassivePicker(string? title) =>
        !string.IsNullOrWhiteSpace(title);

    public bool IsKnownNonFileDialogTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        var normalized = title.Trim().ToLowerInvariant();

        if (title.Contains("打开文件", StringComparison.Ordinal)
            && title.Contains("安全警告", StringComparison.Ordinal))
            return true;
        if (normalized.Contains("open file", StringComparison.Ordinal)
            && normalized.Contains("security warning", StringComparison.Ordinal))
            return true;

        if (normalized.Contains("save changes", StringComparison.Ordinal)) return true;
        if (normalized.Contains("unsaved changes", StringComparison.Ordinal)) return true;
        if (normalized.Contains("do you want to save", StringComparison.Ordinal)) return true;
        if (normalized.Contains("confirm save", StringComparison.Ordinal)) return true;

        if (title.Contains("保存更改", StringComparison.Ordinal)) return true;
        if (title.Contains("是否保存", StringComparison.Ordinal)) return true;
        if (title.Contains("保存修改", StringComparison.Ordinal)) return true;
        if (title.Contains("未保存", StringComparison.Ordinal)) return true;
        return false;
    }

    public bool IsFileDialogTitle(string title)
    {
        if (string.IsNullOrEmpty(title) || IsKnownNonFileDialogTitle(title))
            return false;

        var normalized = title.ToLowerInvariant();
        return title.Contains("打开", StringComparison.Ordinal)
               || title.Contains("另存", StringComparison.Ordinal)
               || title.Contains("保存", StringComparison.Ordinal)
               || normalized.Contains("open file", StringComparison.Ordinal)
               || normalized.Contains("open folder", StringComparison.Ordinal)
               || normalized.Equals("open", StringComparison.Ordinal)
               || normalized.Contains("save as", StringComparison.Ordinal)
               || normalized.Equals("save", StringComparison.Ordinal)
               || normalized.Contains("browse", StringComparison.Ordinal);
    }

    public bool IsWpsSuiteExecutable(string executableBaseName) =>
        executableBaseName is "wps" or "et" or "wpp" or "pdf" or "ksolaunch";

    public bool IsWpsSuiteFileDialog(
        string executableBaseName,
        string className,
        string title,
        Func<bool> hasOwner,
        Func<bool> hasFileDialogishChildren,
        Func<WpsWindowShape> getWindowShape)
    {
        ArgumentNullException.ThrowIfNull(hasOwner);
        ArgumentNullException.ThrowIfNull(hasFileDialogishChildren);
        ArgumentNullException.ThrowIfNull(getWindowShape);
        if (!IsWpsSuiteExecutable(executableBaseName))
            return false;

        if (className.Equals("#32770", StringComparison.Ordinal))
            return IsFileDialogTitle(title) || hasFileDialogishChildren();

        if (IsWpsFileDialogTitle(title))
        {
            if (!IsWpsQtLikeWindowClass(className))
                return true;
        }

        if (!IsWpsQtLikeWindowClass(className))
            return false;

        if (className.Contains("ToolSaveBits", StringComparison.OrdinalIgnoreCase))
            return false;

        var shape = getWindowShape();
        if (!shape.Visible || !shape.Enabled || shape.Width < 360 || shape.Height < 240)
            return false;

        if (!string.IsNullOrEmpty(title)
            && (title.Contains("打开", StringComparison.Ordinal)
                || title.Contains("另存", StringComparison.Ordinal)
                || title.Contains("保存", StringComparison.Ordinal)))
        {
            return true;
        }

        return string.IsNullOrEmpty(title) && hasOwner();
    }

    public bool ShouldExcludeIdmMainWindow(
        string executableBaseName,
        bool hasOwner,
        string title) =>
        executableBaseName == "idman"
        && !hasOwner
        && !IsFileDialogTitle(title);

    private static bool IsWpsFileDialogTitle(string title)
    {
        if (string.IsNullOrEmpty(title)) return false;
        if (title.Contains("打开文件", StringComparison.Ordinal)) return true;
        if (title.Contains("打开文档", StringComparison.Ordinal)) return true;
        if (title.Contains("打开工作簿", StringComparison.Ordinal)) return true;
        if (title.Contains("打开演示", StringComparison.Ordinal)) return true;
        if (title.Contains("另存文件", StringComparison.Ordinal)) return true;
        if (title.Contains("保存文件", StringComparison.Ordinal)) return true;
        if (title.Contains("选择文件", StringComparison.Ordinal)) return true;
        if (title.Contains("选取文件", StringComparison.Ordinal)) return true;
        if (title.Contains("浏览文件夹", StringComparison.Ordinal)) return true;
        if (title.Equals("另存为", StringComparison.Ordinal)) return true;
        if (title.Equals("保存", StringComparison.Ordinal)) return true;
        if (title.Equals("打开", StringComparison.Ordinal)) return true;
        if (title.StartsWith("打开(", StringComparison.Ordinal)) return true;
        if (title.StartsWith("另存为(", StringComparison.Ordinal)) return true;

        var normalized = title.ToLowerInvariant();
        if (normalized.Contains("save as")) return true;
        if (normalized.Contains("open file")) return true;
        if (normalized.Contains("browse")) return true;
        if (normalized.Contains("select file")) return true;
        return normalized is "open" or "save";
    }

    private static bool IsWpsQtLikeWindowClass(string className)
    {
        if (string.IsNullOrEmpty(className)) return false;
        return className.Contains("Qt", StringComparison.Ordinal)
               || className.Contains("QWindow", StringComparison.Ordinal);
    }
}
