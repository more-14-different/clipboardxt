using ClipboardManager.Services;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private string PickerSourceTag => _purpose switch
    {
        TargetFolderPickerPurpose.Export => "cx-e",
        TargetFolderPickerPurpose.Copy => "cx-d",
        TargetFolderPickerPurpose.Move => "cx-m",
        _ => "cx-g",
    };

    private void RecordPickerFolderUse(
        string path,
        string? sourceOverride = null,
        bool isKnownExistingDirectory = true)
    {
        var source = string.IsNullOrWhiteSpace(sourceOverride) ? PickerSourceTag : sourceOverride;
        if (isKnownExistingDirectory)
            _settings.RecordProjectFolderUse(path, source);
        else
            _settings.RecordRecentFolderUse(path, source);
    }
}
