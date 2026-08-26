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

            return ExplorerSelectionReadResult.Available(
                ShellItemArrayPathReader.Read(selection));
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
