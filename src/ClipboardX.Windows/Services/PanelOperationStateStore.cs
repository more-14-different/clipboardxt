namespace ClipboardManager;

/// <summary>
/// 面板关闭后、应用退出前保留的人机交互状态。查询内容只留在内存中，不写入 settings.json。
/// </summary>
internal sealed class PanelOperationStateStore
{
    private readonly Dictionary<FileJumpPanelOperationKind, PanelSearchOperationState?> _fileJump = new();
    private readonly Dictionary<ExplorerQuickFindPanelOperationKind, ExplorerQuickFindOperationState> _quickFind = new();

    public PanelSearchOperationState? GetFileJump(FileJumpPanelOperationKind kind) =>
        _fileJump.GetValueOrDefault(kind);

    public void SetFileJump(FileJumpPanelOperationKind kind, PanelSearchOperationState? state)
    {
        if (state == null)
            _fileJump.Remove(kind);
        else
            _fileJump[kind] = state;
    }

    public ExplorerQuickFindOperationState GetExplorerQuickFind(ExplorerQuickFindPanelOperationKind kind) =>
        _quickFind.GetValueOrDefault(kind) ?? ExplorerQuickFindOperationState.DefaultFor(kind);

    public void SetExplorerQuickFind(
        ExplorerQuickFindPanelOperationKind kind,
        string query,
        int filterMode,
        int locationFilterMode = 0,
        int itemTypeFilterMode = 0) =>
        _quickFind[kind] = new ExplorerQuickFindOperationState(
            query,
            filterMode,
            locationFilterMode,
            itemTypeFilterMode);

    public void Clear()
    {
        _fileJump.Clear();
        _quickFind.Clear();
    }

    public void ClearFileJump(FileJumpPanelOperationKind kind) => _fileJump.Remove(kind);

    public void ClearExplorerQuickFind(ExplorerQuickFindPanelOperationKind kind) => _quickFind.Remove(kind);

}

internal enum FileJumpPanelOperationKind
{
    Manual,
    Automatic,
    TargetFolder,
}

internal enum ExplorerQuickFindPanelOperationKind
{
    Typing,
    Hotkey,
}

internal sealed record PanelSearchOperationState(
    string Text,
    int CaretIndex,
    int SelectionAnchor,
    int FilterMode,
    string? SelectedKey);

internal sealed record ExplorerQuickFindOperationState(
    string Query,
    int FilterMode,
    int LocationFilterMode,
    int ItemTypeFilterMode)
{
    public static ExplorerQuickFindOperationState Empty { get; } = new("", 0, 0, 0);

    public static ExplorerQuickFindOperationState DefaultFor(ExplorerQuickFindPanelOperationKind kind) =>
        kind == ExplorerQuickFindPanelOperationKind.Typing
            ? new("", 0, (int)ExplorerQuickFindLocationFilterMode.CurrentFolder, 0)
            : Empty;
}
