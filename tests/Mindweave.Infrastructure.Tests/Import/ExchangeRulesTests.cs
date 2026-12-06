using Mindweave.Application.Exchange;
using Mindweave.Core.Conversations;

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
}
