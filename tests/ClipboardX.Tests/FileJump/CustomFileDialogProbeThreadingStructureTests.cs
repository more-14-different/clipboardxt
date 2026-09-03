using System.IO;

namespace ClipboardX.Tests;

public sealed class CustomFileDialogProbeThreadingStructureTests
{
    [Fact]
    public void Wizard_AwaitsProbeOnDedicatedStaThreadInsteadOfDispatcher()
    {
        var source = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "ClipboardX.Windows", "App", "App.FileDialogTools.cs"))
            .ReplaceLineEndings("\n");
        var wizard = Slice(source,
            "internal async void StartCustomFileDialogWizard()",
            "private string? ResolveCustomDialogProbePath()");
        var worker = Slice(source,
            "private static Task<bool> RunCustomFileDialogProbeAsync(",
            "private string? ResolveCustomDialogProbePath()");

        Assert.Contains("await RunCustomFileDialogProbeAsync(", wizard);
        Assert.DoesNotContain("Dispatcher.Invoke(() =>\n            FileDialogJumpHelper.TryProbeCustomStrategies", wizard);
        Assert.Contains("new Thread(", worker);
        Assert.Contains("SetApartmentState(ApartmentState.STA)", worker);
        Assert.Contains("TaskCreationOptions.RunContinuationsAsynchronously", worker);
    }

    private static string Slice(string source, string startMarker, string endMarker)
    {
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        var end = source.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Start marker not found: {startMarker}");
        Assert.True(end > start, $"End marker not found after: {startMarker}");
        return source[start..end];
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
