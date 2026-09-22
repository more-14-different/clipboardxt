using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow
{
    private void BeginExplorerQuickFavorite()
    {
        var sourceWindow = Win32.GetForegroundWindow();
        var paths = ExplorerSelectionCollector.Collect(sourceWindow);
        ClipboardDiagnosticsLog.Write(
            $"explorer quick favorite source=0x{sourceWindow.ToInt64():X} count={paths.Count}");
        if (paths.Count == 0)
        {
            LocalizedMessageBox.Show(
                "请先在 Windows 资源管理器或 Everything 中选择要收藏的文件或文件夹。",
                "ClipboardX",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        ExplorerQuickFavoriteRequested?.Invoke(paths);
    }
}
