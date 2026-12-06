using Mindweave.Application.Tools;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// docs/design/bilingual-ui.md §13 and L9: a long question that refers back to earlier material searches with its
/// context in English as in Chinese (this, that, it, the second one…).
/// </summary>
public class PreSearchReferringTests
{
    [Theory]
    [InlineData("How much did it weigh when it was first put into service on the line?")]
    [InlineData("Why was this design able to raise efficiency so much at the time it was built?")]
    [InlineData("Can you explain in more detail how those engines were maintained back then?")]
    [InlineData("What happened to the second one after the company closed down its factories?")]
    [InlineData("Could you expand on the point mentioned above about boiler pressure limits?")]
    public void A_long_English_question_that_refers_back_searches_with_its_title(string question) =>
        Assert.Equal("Steam engines " + question, WebRun.PreSearchQuery(question, "Steam engines", null, null));

    /// <summary>Words that only contain the letters of a referring word (Italian, within, thatch, item) do not count.</summary>
    [Theory]
    [InlineData("When was the first public railway opened in England and who built the line?")]
    [InlineData("Which Italian cities have an underground railway within the city limits today?")]
    [InlineData("How were thatched stations kept dry, and was a roof an item of the budget?")]
    public void A_long_English_question_without_a_referring_word_searches_alone(string question) =>
        Assert.Equal(question, WebRun.PreSearchQuery(question, "Steam engines", null, null));
}
