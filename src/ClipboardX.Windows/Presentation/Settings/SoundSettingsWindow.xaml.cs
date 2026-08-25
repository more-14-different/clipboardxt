using System.IO;
using System.Windows;
using System.Windows.Controls;
using ClipboardManager.Services;
using Microsoft.Win32;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using TextBox = System.Windows.Controls.TextBox;

namespace ClipboardManager;

public partial class SoundSettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Dictionary<string, TextBox> _pathBoxes;

    public SoundSettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        Icon = App.GetWindowIconSource();
        _settings = settings;
        _pathBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal)
        {
            ["CopyStarted"] = CopyStartedPathBox,
            ["CopySucceeded"] = CopySucceededPathBox,
            ["PasteStarted"] = PasteStartedPathBox,
            ["PasteSucceeded"] = PasteSucceededPathBox,
            ["NormalMode"] = NormalModePathBox,
            ["FifoMode"] = FifoModePathBox,
            ["LifoMode"] = LifoModePathBox
        };
        LoadPaths();
    }

    private void LoadPaths()
    {
        CopyStartedPathBox.Text = _settings.CopyStartedSoundPath;
        CopySucceededPathBox.Text = _settings.CopySucceededSoundPath;
        PasteStartedPathBox.Text = _settings.PasteStartedSoundPath;
        PasteSucceededPathBox.Text = _settings.PasteSucceededSoundPath;
        NormalModePathBox.Text = _settings.NormalModeSoundPath;
        FifoModePathBox.Text = _settings.FifoModeSoundPath;
        LifoModePathBox.Text = _settings.LifoModeSoundPath;
    }

    private TextBox? GetPathBox(object sender) =>
        sender is FrameworkElement { Tag: string key } && _pathBoxes.TryGetValue(key, out var box)
            ? box
            : null;

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var box = GetPathBox(sender);
        if (box == null) return;
        var dialog = new OpenFileDialog
        {
            Title = UiLanguage.T("选择提示声音"),
            Filter = UiLanguage.T("声音文件|*.wav;*.mp3;*.wma;*.m4a|所有文件|*.*"),
            CheckFileExists = true
        };
        var resolved = NotificationSoundPlayer.ResolvePath(box.Text);
        if (resolved != null)
        {
            dialog.InitialDirectory = Path.GetDirectoryName(resolved);
            dialog.FileName = Path.GetFileName(resolved);
        }
        if (dialog.ShowDialog(this) == true)
            box.Text = dialog.FileName;
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        var box = GetPathBox(sender);
        if (box != null)
            NotificationSoundPlayer.Play(box.Text);
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        var box = GetPathBox(sender);
        if (box != null) box.Clear();
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        CopyStartedPathBox.Text = AppSettings.DefaultCopyStartedSoundPath;
        CopySucceededPathBox.Text = AppSettings.DefaultCopySucceededSoundPath;
        PasteStartedPathBox.Text = AppSettings.DefaultPasteStartedSoundPath;
        PasteSucceededPathBox.Text = AppSettings.DefaultPasteSucceededSoundPath;
        NormalModePathBox.Text = AppSettings.DefaultNormalModeSoundPath;
        FifoModePathBox.Text = AppSettings.DefaultFifoModeSoundPath;
        LifoModePathBox.Text = AppSettings.DefaultLifoModeSoundPath;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settings.CopyStartedSoundPath = CopyStartedPathBox.Text.Trim();
        _settings.CopySucceededSoundPath = CopySucceededPathBox.Text.Trim();
        _settings.PasteStartedSoundPath = PasteStartedPathBox.Text.Trim();
        _settings.PasteSucceededSoundPath = PasteSucceededPathBox.Text.Trim();
        _settings.NormalModeSoundPath = NormalModePathBox.Text.Trim();
        _settings.FifoModeSoundPath = FifoModePathBox.Text.Trim();
        _settings.LifoModeSoundPath = LifoModePathBox.Text.Trim();
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
