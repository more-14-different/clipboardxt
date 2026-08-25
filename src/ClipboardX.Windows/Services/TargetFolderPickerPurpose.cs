namespace ClipboardManager.Services;

public enum TargetFolderPickerPurpose
{
    Navigate,
    Export,
    Copy,
    Move,
}

internal static class TargetFolderPickerPurposeExtensions
{
    internal static string ActionLabel(this TargetFolderPickerPurpose purpose) => purpose switch
    {
        TargetFolderPickerPurpose.Export => UiLanguage.T("导出到此处"),
        TargetFolderPickerPurpose.Copy => UiLanguage.T("复制到此处"),
        TargetFolderPickerPurpose.Move => UiLanguage.T("移动到此处"),
        _ => UiLanguage.T("跳转到文件夹"),
    };

    internal static string WindowTitle(this TargetFolderPickerPurpose purpose) => purpose switch
    {
        TargetFolderPickerPurpose.Export => UiLanguage.T("ClipboardX — 导出到文件夹"),
        TargetFolderPickerPurpose.Copy => UiLanguage.T("ClipboardX — 复制到文件夹"),
        TargetFolderPickerPurpose.Move => UiLanguage.T("ClipboardX — 移动到文件夹"),
        _ => UiLanguage.T("ClipboardX — 跳转到文件夹"),
    };
}
