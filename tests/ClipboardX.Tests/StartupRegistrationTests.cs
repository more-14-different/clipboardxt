using ClipboardManager;
using System.Xml.Linq;

namespace ClipboardX.Tests;

public sealed class StartupRegistrationTests
{
    [Fact]
    public void ManagesStartupRegistration_OnlyInReleaseBuilds()
    {
#if DEBUG
        Assert.False(StartupRegistration.ManagesStartupRegistration);
#else
        Assert.True(StartupRegistration.ManagesStartupRegistration);
#endif
    }

    [Fact]
    public void BuildTaskXml_UsesCurrentUserHighestRunLevelAndPlainCommand()
    {
        var xml = StartupRegistration.BuildTaskXml(
            @"C:\Program Files\ClipboardXt\ClipboardX.exe",
            @"WORKSTATION\Test & User");
        var document = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal("HighestAvailable", document.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("InteractiveToken", document.Descendants(ns + "LogonType").Single().Value);
        Assert.Equal(@"WORKSTATION\Test & User", document.Descendants(ns + "UserId").First().Value);
        Assert.Equal(@"C:\Program Files\ClipboardXt\ClipboardX.exe", document.Descendants(ns + "Command").Single().Value);
    }

    [Fact]
    public void BuildTaskXml_DisablesTimeAndBatteryTermination()
    {
        var document = XDocument.Parse(StartupRegistration.BuildTaskXml(
            @"C:\ClipboardXt\ClipboardX.exe", @"WORKSTATION\User"));
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal("PT0S", document.Descendants(ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("false", document.Descendants(ns + "DisallowStartIfOnBatteries").Single().Value);
        Assert.Equal("false", document.Descendants(ns + "StopIfGoingOnBatteries").Single().Value);
        Assert.Equal("true", document.Descendants(ns + "StartWhenAvailable").Single().Value);
    }

    [Fact]
    public void BuildScheduledTaskCreateArguments_UsesXmlWithoutLegacyTaskArguments()
    {
        const string xmlPath = @"C:\Temp\ClipboardX.xml";

        var arguments = StartupRegistration.BuildScheduledTaskCreateArguments(xmlPath);

        Assert.Equal(
            new[] { "/Create", "/F", "/TN", StartupRegistration.ScheduledTaskName, "/XML", xmlPath },
            arguments);
        Assert.DoesNotContain("/TR", arguments);
        Assert.DoesNotContain("/RU", arguments);
    }

    [Fact]
    public void BuildScheduledTaskDeleteArguments_DeletesExpectedTask()
    {
        Assert.Equal(
            new[] { "/Delete", "/F", "/TN", StartupRegistration.ScheduledTaskName },
            StartupRegistration.BuildScheduledTaskDeleteArguments());
    }

    [Fact]
    public void BuildScheduledTaskQueryArguments_QueriesExpectedTask()
    {
        Assert.Equal(
            new[] { "/Query", "/TN", StartupRegistration.ScheduledTaskName },
            StartupRegistration.BuildScheduledTaskQueryArguments());
    }
}
