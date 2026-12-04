using Xunit;

namespace ClipboardX.Tests.Navigation;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class InteractiveUiTestCollection
{
    public const string Name = "Interactive UI";
}
