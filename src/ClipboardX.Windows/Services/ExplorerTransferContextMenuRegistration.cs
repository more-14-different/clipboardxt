using Microsoft.Win32;
using System.IO;

namespace ClipboardManager.Services;

internal static class ExplorerTransferContextMenuRegistration
{
    private const string ClassesRoot = @"Software\Classes";
    private const string CopyVerb = "ClipboardX.CopyTo";
    private const string MoveVerb = "ClipboardX.MoveTo";

    internal static void EnsureForCurrentExecutable()
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable)) return;
        foreach (var shellRoot in new[] { @"*\shell", @"Directory\shell" })
        {
            WriteVerb(shellRoot, CopyVerb, $"ClipboardX {UiLanguage.T("复制到…")}", FileTransferCommand.CopyArgument, executable);
            WriteVerb(shellRoot, MoveVerb, $"ClipboardX {UiLanguage.T("移动到…")}", FileTransferCommand.MoveArgument, executable);
        }
    }

    internal static void Remove()
    {
        foreach (var shellRoot in new[] { @"*\shell", @"Directory\shell" })
        foreach (var verb in new[] { CopyVerb, MoveVerb })
        {
            try
            {
                using var parent = Registry.CurrentUser.OpenSubKey($@"{ClassesRoot}\{shellRoot}", writable: true);
                parent?.DeleteSubKeyTree(verb, throwOnMissingSubKey: false);
            }
            catch { }
        }
    }

    private static void WriteVerb(
        string shellRoot,
        string verb,
        string label,
        string argument,
        string executable)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{ClassesRoot}\{shellRoot}\{verb}", writable: true);
            if (key == null) return;
            key.SetValue("MUIVerb", label);
            key.SetValue("Icon", $"\"{executable}\",0");
            key.SetValue("MultiSelectModel", "Player");
            using var command = key.CreateSubKey("command", writable: true);
            command?.SetValue(null, BuildCommand(executable, argument));
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"context menu registration failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// A legacy static verb is invoked once per selected item. Passing %1 is
    /// therefore required even though adjacent invocations are later combined
    /// by the running ClipboardX instance.
    /// </summary>
    internal static string BuildCommand(string executable, string argument) =>
        $"\"{executable}\" {argument} \"%1\"";
}
