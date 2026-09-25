using ClipboardManager.Services;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private string PickerSourceTag => _purpose switch
    {
        TargetFolderPickerPurpose.Export => "e",
        TargetFolderPickerPurpose.Copy => "d",
        TargetFolderPickerPurpose.Move => "m",
        _ => "g",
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
