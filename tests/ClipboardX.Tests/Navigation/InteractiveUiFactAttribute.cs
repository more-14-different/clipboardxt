using System;
using Xunit;

namespace ClipboardX.Tests.Navigation;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class InteractiveUiFactAttribute : FactAttribute
{
    public const string EnableEnvironmentVariable = "CLIPBOARDX_RUN_INTERACTIVE_UI_TESTS";

    public InteractiveUiFactAttribute()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable(EnableEnvironmentVariable),
                "1",
                StringComparison.Ordinal))
        {
            Skip = $"Set {EnableEnvironmentVariable}=1 to run desktop-interactive tests.";
        }
    }
}
