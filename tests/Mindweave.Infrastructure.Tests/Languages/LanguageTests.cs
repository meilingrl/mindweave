namespace Mindweave.Infrastructure.Tests.Languages;

/// <summary>Tests that change the process-wide language run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LanguageTests
{
    public const string Name = "Language";
}
