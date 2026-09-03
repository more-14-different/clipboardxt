using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace ClipboardManager;

/// <summary>
/// Registers the application for the current user's Windows logon.
/// Normal startup uses HKCU Run; elevated startup uses a highest-privilege
/// scheduled task so logon does not depend on an interactive UAC prompt.
/// </summary>
public static class StartupRegistration
{
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LegacyValueName = "ClipboardManager";
    private const string ValueName = "ClipboardX";
    internal const string ScheduledTaskName = "ClipboardX_AutoStart";

    /// <summary>
    /// Debug builds are launched and registered by developer-owned tooling/tasks.
    /// Only Release builds may mutate the application-owned startup registration.
    /// </summary>
    internal static bool ManagesStartupRegistration
    {
        get
        {
#if DEBUG
            return false;
#else
            return true;
#endif
        }
    }

    private static string? ResolveExecutablePathForStartup()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(processPath)) return null;

        // Do not replace a real installed startup registration while running
        // under dotnet run or another managed host.
        if (processPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            return null;

        return File.Exists(processPath)
               && processPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processPath
            : null;
    }

    /// <param name="runAtStartup">Whether the app should start at user logon.</param>
    /// <param name="runAsAdministrator">
    /// When true, use a highest-privilege scheduled task without a logon UAC prompt;
    /// otherwise use HKCU Run.
    /// </param>
    public static void Apply(bool runAtStartup, bool runAsAdministrator)
    {
        if (!ManagesStartupRegistration) return;

        if (!runAtStartup)
        {
            RemoveRunKeyEntry();
            RemoveScheduledTask();
            return;
        }

        var exePath = ResolveExecutablePathForStartup();
        if (string.IsNullOrEmpty(exePath)) return;

        if (runAsAdministrator)
        {
            RemoveRunKeyEntry();
            RegisterScheduledTaskForElevatedStartup(exePath);
        }
        else
        {
            RemoveScheduledTask();
            RegisterRunKeyEntry(exePath);
        }
    }

    public static bool IsRegistered() =>
        ManagesStartupRegistration
        && (IsRunKeyRegistered() || IsScheduledTaskRegistered());

    private static bool IsRunKeyRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: false);
            return key?.GetValue(ValueName) != null
                   || key?.GetValue(LegacyValueName) != null;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsScheduledTaskRegistered() =>
        RunSchtasks(BuildScheduledTaskQueryArguments(), 3000, out _) == 0;

    private static void RegisterRunKeyEntry(string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true);
            if (key == null) return;
            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            key.SetValue(ValueName, $"\"{exePath}\"");
        }
        catch
        {
            // Registry access can be blocked by policy; startup registration is best effort.
        }
    }

    private static void RemoveRunKeyEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true);
            if (key == null) return;
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static void RegisterScheduledTaskForElevatedStartup(string exePath)
    {
        var userIdentity = $"{Environment.UserDomainName}\\{Environment.UserName}";
        var xmlPath = Path.Combine(Path.GetTempPath(), $"ClipboardX-{Guid.NewGuid():N}.xml");

        try
        {
            File.WriteAllText(xmlPath, BuildTaskXml(exePath, userIdentity), Encoding.Unicode);
            RunSchtasks(BuildScheduledTaskCreateArguments(xmlPath), 8000, out _);
        }
        catch
        {
            // Task registration is best effort; never fall back to a command-shell task.
        }
        finally
        {
            try
            {
                File.Delete(xmlPath);
            }
            catch
            {
                // Best-effort temporary file cleanup.
            }
        }
    }

    private static void RemoveScheduledTask() =>
        RunSchtasks(BuildScheduledTaskDeleteArguments(), 8000, out _);

    internal static string BuildTaskXml(string exePath, string userIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(userIdentity);

        var escapedPath = SecurityElement.Escape(exePath)!;
        var escapedUser = SecurityElement.Escape(userIdentity)!;
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Principals><Principal id="Author"><UserId>{escapedUser}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{escapedUser}</UserId></LogonTrigger></Triggers>
              <Actions Context="Author"><Exec><Command>{escapedPath}</Command></Exec></Actions>
            </Task>
            """;
    }

    internal static IReadOnlyList<string> BuildScheduledTaskCreateArguments(string xmlPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xmlPath);

        return ["/Create", "/F", "/TN", ScheduledTaskName, "/XML", xmlPath];
    }

    internal static IReadOnlyList<string> BuildScheduledTaskDeleteArguments() =>
        ["/Delete", "/F", "/TN", ScheduledTaskName];

    internal static IReadOnlyList<string> BuildScheduledTaskQueryArguments() =>
        ["/Query", "/TN", ScheduledTaskName];

    private static int RunSchtasks(
        IReadOnlyList<string> arguments,
        int timeoutMs,
        out string stderr)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            if (process == null)
            {
                stderr = "";
                return -1;
            }

            if (!process.WaitForExit(timeoutMs))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(1000);
                }
                catch
                {
                    // Best-effort timeout cleanup.
                }

                stderr = "schtasks timed out";
                return -1;
            }

            stderr = process.StandardError.ReadToEnd();
            return process.ExitCode;
        }
        catch
        {
            stderr = "";
            return -1;
        }
    }
}
