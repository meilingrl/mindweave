using Mindweave.Application.Languages;
using Mindweave.Core.Summaries;

namespace Mindweave.Desktop.Tests.Text;

/// <summary>
/// A summary version's coverage line says when the earlier part of its conversation reached the model as context summaries
/// (health check P5-1), between the coverage and the time, in both languages; other versions read as before.
/// </summary>
[Collection(LanguageTests.Name)]
public class SummaryVersionTextTests
{
    private static readonly SummaryVersion Plain = new(
        SummaryVersionId.New(), SummaryNodeId.New(), 1, "火车", "正文", 29, SummaryOrigin.Generated, null, null, "fake-model", DateTimeOffset.UnixEpoch);

    private static readonly SummaryVersion Compressed = Plain with { MadeFromContextSummaries = true };

    [Fact]
    public void The_coverage_line_names_context_summaries_in_Chinese()
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        var time = UiText.VersionCoverage(Plain)[UiText.VersionCoverage(Plain).IndexOf(" · ", StringComparison.Ordinal)..];

        Assert.Equal("覆盖到第 30 条消息" + time, UiText.VersionCoverage(Plain));
        Assert.Equal("覆盖到第 30 条消息 · 较早的对话按压缩摘要读入" + time, UiText.VersionCoverage(Compressed));
    }

    [Fact]
    public void The_coverage_line_names_context_summaries_in_English()
    {
        try
        {
            CurrentLanguage.Set(UiLanguage.English);
            var time = UiText.VersionCoverage(Plain)[UiText.VersionCoverage(Plain).IndexOf(" · ", StringComparison.Ordinal)..];

            Assert.Equal("Covers up to message 30" + time, UiText.VersionCoverage(Plain));
            Assert.Equal("Covers up to message 30 · earlier messages read as compressed summaries" + time, UiText.VersionCoverage(Compressed));
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }
}
