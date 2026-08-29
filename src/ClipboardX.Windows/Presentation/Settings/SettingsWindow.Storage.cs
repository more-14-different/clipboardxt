using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace ClipboardManager;

public partial class SettingsWindow
{
    internal string RequestedConfigRoot { get; private set; } = "";
    internal string RequestedDataRoot { get; private set; } = "";

    private void InitializeStorageLocations()
    {
        RequestedConfigRoot = AppPaths.ConfigRoot;
        RequestedDataRoot = AppPaths.DataRoot;
        ConfigRootBox.Text = RequestedConfigRoot;
        DataRootBox.Text = RequestedDataRoot;
        BootstrapPathText.Text = UiLanguage.T("位置索引：") + AppPaths.BootstrapFile;
    }

    private bool TryCaptureStorageLocations(out string? error)
    {
        try
        {
            var locations = AppPaths.NormalizeAndValidate(ConfigRootBox.Text, DataRootBox.Text);
            RequestedConfigRoot = locations.ConfigRoot;
            RequestedDataRoot = locations.DataRoot;
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void BrowseConfigRoot_Click(object sender, RoutedEventArgs e) =>
        BrowseRoot(ConfigRootBox, "选择 ClipboardX 配置目录");

    private void BrowseDataRoot_Click(object sender, RoutedEventArgs e) =>
        BrowseRoot(DataRootBox, "选择 ClipboardX 数据目录");

    private void BrowseRoot(System.Windows.Controls.TextBox textBox, string title)
    {
        var dialog = new OpenFolderDialog
        {
            Title = UiLanguage.T(title),
            Multiselect = false,
        };
        try
        {
            if (Directory.Exists(textBox.Text)) dialog.InitialDirectory = textBox.Text;
        }
        catch { /* invalid manual value: let the picker choose a valid path */ }

        if (dialog.ShowDialog(this) == true)
            textBox.Text = dialog.FolderName;
    }
}
