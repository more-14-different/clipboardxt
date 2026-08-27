using System;

namespace ClipboardManager.Services;

internal enum FileJumpCommitKind
{
    TargetFolderOperation,
    TransferText,
    OpenFolder,
    NavigateDialog,
}

internal readonly record struct FileJumpCommitIntent(
    FileJumpCommitKind Kind,
    string RequestedPath,
    string NormalizedPath)
{
    internal string ActionPath => Kind is FileJumpCommitKind.TargetFolderOperation
        or FileJumpCommitKind.OpenFolder
        ? NormalizedPath
        : RequestedPath;
}

internal sealed class FileJumpCommitIntentResolver
{
    internal FileJumpCommitIntent Resolve(
        TargetFolderPickerPurpose purpose,
        bool pasteText,
        IntPtr dialogHwnd,
        string requestedPath,
        string normalizedPath)
    {
        var kind = purpose != TargetFolderPickerPurpose.Navigate
            ? FileJumpCommitKind.TargetFolderOperation
            : pasteText
                ? FileJumpCommitKind.TransferText
                : dialogHwnd == IntPtr.Zero
                    ? FileJumpCommitKind.OpenFolder
                    : FileJumpCommitKind.NavigateDialog;

        return new FileJumpCommitIntent(kind, requestedPath, normalizedPath);
    }
}
