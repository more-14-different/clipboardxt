namespace ClipboardManager.Services;

internal interface IDesktopShellSelectionSource : IShellItemArrayPathSource, IDisposable;

internal interface IDesktopShellSelectionSourceProvider
{
    bool TryOpen(out IDesktopShellSelectionSource? selection);
}

internal sealed class DesktopShellSelectionReader(IDesktopShellSelectionSourceProvider sourceProvider)
{
    internal ExplorerSelectionReadResult Read()
    {
        IDesktopShellSelectionSource? selection = null;
        try
        {
            if (!sourceProvider.TryOpen(out selection) || selection == null)
                return ExplorerSelectionReadResult.Unavailable();

            var rawSelectionCount = selection.Count;
            var paths = ShellItemArrayPathReader.Read(selection);
            return rawSelectionCount > 0 && paths.Count == 0
                ? ExplorerSelectionReadResult.Unavailable()
                : ExplorerSelectionReadResult.Available(paths);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"Explorer desktop native selection failed: {ex.GetType().Name}: {ex.Message}");
            return ExplorerSelectionReadResult.Unavailable();
        }
        finally
        {
            selection?.Dispose();
        }
    }
}
