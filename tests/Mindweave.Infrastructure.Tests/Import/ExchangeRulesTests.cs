using Mindweave.Application.Exchange;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Import;

/// <summary>The rules a share and a manual backup share when they are brought in (health check C4-3).</summary>
public sealed class ExchangeRulesTests
{
    private const MessageRole Q = MessageRole.User;
    private const MessageRole A = MessageRole.Assistant;

    [Fact]
    public void Messages_after_the_last_number_here_fit()
    {
        Assert.True(ExchangeRules.FitAtOwnNumbers([(1, Q), (2, A)], [(3, Q), (4, A)]));
        Assert.True(ExchangeRules.FitAtOwnNumbers([], [(1, Q), (2, A)]));
        Assert.True(ExchangeRules.FitAtOwnNumbers([(1, Q), (2, A)], []));
    }

    [Fact]
    public void A_number_that_is_here_is_never_taken()
    {
        Assert.False(ExchangeRules.FitAtOwnNumbers([(1, Q), (2, A)], [(2, A)]));
    }

    [Fact]
    public void Below_the_last_number_only_a_replaced_attempt_arrives()
    {
        // An earlier attempt between the question and the answer that replaced it: no context uses it.
        Assert.True(ExchangeRules.FitAtOwnNumbers([(1, Q), (3, A), (4, Q)], [(2, A)]));

        // A question slipped in below would change what the later turns were asked about.
        Assert.False(ExchangeRules.FitAtOwnNumbers([(1, Q), (2, A), (5, Q)], [(3, Q), (4, A)]));
    }

    /// <summary>
    /// A covered branch the document holds without a message had no finished message: it covers none (null), so a question
    /// asked in it here is later content at once. Its conversation's own coverage keeps the store's floor.
    /// </summary>
    [Fact]
    public void A_covered_branch_held_without_messages_covers_none()
    {
        var root = SharedParts.Conversation(null, "Trains", null, SharedParts.Question(0, "How?"), SharedParts.Answer(1, "Steam."));
        var branch = SharedParts.Conversation(root, "Steam", null);
        var empty = SharedParts.Conversation(null, "Empty", null);
        var version = new ExchangeSummaryVersion(SummaryVersionId.New(), 1, "Trains", null, "Of trains.", 1000, SummaryOrigin.Generated, null, null, SharedParts.Day, null)
        {
            Branches = [new SummaryCoveredBranch(branch.Id, 5, false)],
        };
        ExchangeConversation Summarized(ExchangeConversation c, ExchangeSummaryVersion v) =>
            c with { Content = c.Content! with { History = new(SummaryNodeId.New(), "Trains", NameSource.Base, "Trains", v.Id, SharedParts.Day, [v]) } };

        var document = ExchangeRules.CoverageWithinMessages(SharedParts.Document(Summarized(root, version), branch, Summarized(empty, version with { Id = SummaryVersionId.New(), Branches = [] })));

        var covered = Assert.Single(document.Conversations[0].Content!.History!.Versions);
        Assert.Equal((1, (int?)null), (covered.ToSeq, Assert.Single(covered.Branches).ToSeq));
        Assert.Equal(0, Assert.Single(document.Conversations[2].Content!.History!.Versions).ToSeq);
    }
}
