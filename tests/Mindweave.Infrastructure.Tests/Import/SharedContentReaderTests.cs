using System.Text;
using Mindweave.Application.Exchange;
using Mindweave.Application.Import;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Import;
using Mindweave.Infrastructure.Share;
using Mindweave.Infrastructure.Tests.Share;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Import;

/// <summary>Reading a share with content back: what the page's writer writes, and only what can be true (docs/design/sharing-import.md §1, §7).</summary>
public sealed class SharedContentReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-import-content-reader", Guid.NewGuid().ToString("N"));

    public SharedContentReaderTests() => Directory.CreateDirectory(_dir);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Fixed identities: the theory's data names them, and it is made in another run than the one that reads them.
    private static MessageId Id(int number) => MessageId.Parse($"0190f000-0000-7000-8000-00000000020{number}");

    private static readonly ExchangeMessage Asked = SharedParts.Question(0, "Why </script> & “how” 为什么?", "plan <1>.pdf", null) with { Id = Id(1) };

    private static readonly ExchangeMessage Told = SharedParts.Answer(3, "So [1][2].", MessageState.Interrupted) with
    {
        Id = Id(2),
        Activity = new(1, 2, 3, 4, 5),
        Citations = [new(1, CitationKind.Web, "A page", new Uri("https://example.org/a?b=c&d=%20e")), new(2, CitationKind.Summary, "Steam"), new(3, CitationKind.Attachment), new(4, CitationKind.Material)],
    };

    private static readonly ExchangeMessage Earlier = SharedParts.Answer(1, "Earlier.", MessageState.Failed) with { Id = Id(3), ReplacedBy = Told.Id };

    private static readonly ExchangeConversation Root = SharedParts.Conversation(null, "Trains", null, Asked, Earlier, Told).With(SharedParts.Summary("Trains", 3));
    private static readonly ExchangeConversation Branch = SharedParts.Conversation(Root, null, new(Earlier.Id, "Earlier", new(0, 12), new(1, "livemarkdown-2.5.1/cjk-emphasis-1", "{\"v\":1}")), SharedParts.Question(0, "Branch?"), SharedParts.Answer(1, "Yes.", MessageState.Stopped));
    private static readonly ExchangeConversation Continued = SharedParts.Conversation(Root, "Mine", new(Told.Id, null, null, null), SharedParts.Question(0, "More?"));
    private static readonly ExchangeConversation Empty = SharedParts.Conversation(Branch, "Empty", null);

    private static ExchangeDocument Document => SharedParts.Document(Root, Branch, Continued, Empty) with { Links = [new(Root.Id, Branch.Id) { Note = "关联" }] };

    private static string Html => SharePage.Format(Document, new PlainMarkdown());

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task A_share_with_content_is_read_as_it_was_written()
    {
        var read = await ReadAsync(Html);

        Assert.Null(read.Refusal);
        Assert.Equal(ExchangeDocument.ContentKind, read.Document!.Kind);
        Assert.True(read.Document.SameContents(Document));
    }

    [Fact]
    public async Task Fields_this_version_does_not_know_are_passed_over()
    {
        Assert.True((await ReadAsync(Changed("\"role\":\"answer\"", "\"mood\":{\"x\":[1]},\"role\":\"answer\""))).Document!.SameContents(Document));
    }

    public static TheoryData<string, string> Damage => new()
    {
        { "\"messages\":[", "\"messages\":[7," },
        { "\"messages\":[", "\"said\":[" },
        { $"\"id\":\"{Told.Id}\"", "\"id\":\"1\"" },
        { $"\"id\":\"{Told.Id}\"", "\"id\":\"00000000-0000-0000-0000-000000000000\"" },
        { $"\"id\":\"{Told.Id}\"", $"\"id\":\"{Asked.Id}\"" },
        { "\"seq\":3", "\"seq\":1" },
        { "\"seq\":3", "\"seq\":-3" },
        { "\"seq\":3", "\"seq\":2147483647" },
        { "\"seq\":3", "\"seq\":\"3\"" },
        { "\"role\":\"answer\"", "\"role\":\"Answer\"" },
        { "\"state\":\"interrupted\"", "\"state\":\"cancelled\"" },
        { "\"state\":\"failed\"", "\"state\":null" },
        { "\"text\":\"So [1][2].\"", "\"text\":\" \"" },
        { "\"text\":\"So [1][2].\"", "\"text\":null" },
        { "\"text\":\"So [1][2].\"", "\"text\":\"\\ud800\"" },
        { "\"attachments\":[", "\"attachments\":[7," },
        { "\"web_searches\":3", "\"web_searches\":-1" },
        { "\"web_searches\":3", "\"searches\":3" },
        { "\"number\":1", "\"number\":0" },
        { "\"number\":1", "\"number\":1000" },
        { "\"number\":1", "\"number\":2" },
        { "\"url\":\"https:", "\"url\":\"file:" },
        { "\"url\":\"https:", "\"url\":\"javascript:" },
        { "\"url\":\"https://example.org/a", "\"url\":\"a" },
        { "\"url\":\"https://example.org/a?b=c\\u0026d=%20e\"", "\"url\":\"https://\\u202e/a\"" }, // a host of nothing but a control character: written out it is no address any more
        { $"\"replaced_by\":\"{Told.Id}\"", $"\"replaced_by\":\"{Asked.Id}\"" },
        { $"\"message\":\"{Earlier.Id}\"", $"\"message\":\"{Asked.Id}\"" },
        { $"\"message\":\"{Earlier.Id}\"", "\"message\":\"0190f000-0000-7000-8000-000000000999\"" },
        { "\"quote\":\"Earlier\"", "\"quote\":\" \"" },
        { "\"quote\":\"Earlier\"", "\"quote\":7" },
        { "\"offset\":12", "\"offset\":-1" },
        { "\"block\":0", "\"block\":\"0\"" },
        { "\"to_seq\":3", "\"to_seq\":-1" },
        { "\"to_seq\":3", "\"upto\":3" },
        { "\"body\":\"The text of Trains\"", "\"body\":\"\"" },
        { "\"title\":\"Trains\"", "\"title\":\"\\u0007\"" },
        { "\"note\":\"关联\"", "\"note\":\"more than sixteen characters\"" },
        { "\"at\":\"2026", "\"at\":\"1026" },
    };

    [Theory]
    [MemberData(nameof(Damage))]
    public async Task Damaged_contents_are_refused(string was, string becomes)
    {
        Assert.Equal(ImportRefusal.Damaged, (await ReadAsync(Changed(was, becomes))).Refusal);
    }

    /// <summary>
    /// Health 1.0 P2-3: a newer Mindweave may add a name within the format's version (architecture §16.2), so a kind of
    /// document, a role, a state or a kind of citation this version does not know comes from a newer Mindweave, not from damage.
    /// A name the format has for another place stays damage (a cancelled answer, in <see cref="Damage"/>), and so does a string
    /// no writer makes a name of (a role in capitals).
    /// </summary>
    [Theory]
    [InlineData("\"kind\":\"content\"", "\"kind\":\"later\"")]
    [InlineData("\"role\":\"answer\"", "\"role\":\"later\"")]
    [InlineData("\"state\":\"interrupted\"", "\"state\":\"later\"")]
    [InlineData("\"kind\":\"web\"", "\"kind\":\"later\"")]
    public async Task A_name_this_version_does_not_know_is_from_a_newer_format(string was, string becomes)
    {
        Assert.Equal(ImportRefusal.NewerFormat, (await ReadAsync(Changed(was, becomes))).Refusal);
    }

    [Fact]
    public async Task What_is_over_the_apps_limits_is_damaged()
    {
        ExchangeDocument With(ExchangeConversation conversation) => SharedParts.Document(Root, conversation);
        foreach (var document in new[]
        {
            With(Branch with { Content = Branch.Content! with { Source = SharedParts.From(Told, new string('x', BranchRules.MaxQuoteLength + 1)) } }),
            With(Branch with { Content = Branch.Content! with { Source = Branch.Content.Source! with { Anchor = new(1, "p", new string('1', BranchRules.MaxAnchorLength + 1)) } } }),
            With(Branch.And(SharedParts.Question(2, new string('x', Application.Conversations.ConversationService.MaxQuestionLength + 1)))),
            With(Branch.And(SharedParts.Question(2, "?", [.. Enumerable.Repeat("a", Application.Resources.ResourceLimits.MaxAttachmentsPerMessage + 1)]))),
            With(Branch.And(SharedParts.Question(2, "?"), SharedParts.Answer(3, new string('x', ImportLimits.MaxTextLength + 1)))),
        })
        {
            Assert.Equal(ImportRefusal.Damaged, (await ReadAsync(SharePage.Format(document, new PlainMarkdown()))).Refusal);
        }
    }

    /// <summary>
    /// Versions 0.7.5 to 0.9.1 wrote a quote's passage anchor whole, however long; the writer now leaves one over the limit out
    /// (health 1.0 P2-2). A share made by them is read: the quote keeps its text and its answer, without the anchor. The manual
    /// backup reads a quote's passage through the same <c>ExchangeJson</c> code, so this test stands for both readers. A
    /// branch's anchor keeps the limit (<see cref="What_is_over_the_apps_limits_is_damaged"/>).
    /// </summary>
    [Fact]
    public async Task A_quote_whose_anchor_is_over_the_limit_is_read_without_it()
    {
        var quote = new QuoteBlock(1, "So", null) { Passage = new QuotedPassage(Told.Id, 0, "the-quoted-anchor", 1, "p") };
        var html = SharePage.Format(SharedParts.Document(Root.And(SharedParts.Question(4, "Why [1]?") with { Quotes = [quote] })), new PlainMarkdown());
        Assert.Contains("\"data\":\"the-quoted-anchor\"", html, StringComparison.Ordinal);

        var read = await ReadAsync(html.Replace("the-quoted-anchor", new string('1', BranchRules.MaxAnchorLength + 1), StringComparison.Ordinal));

        Assert.True(read.Refusal is null, $"{read.Refusal}: {read.Reason}");
        Assert.Equal(quote with { Passage = quote.Passage with { AnchorJson = "" } }, read.Document!.Conversations[0].Content!.Messages[^1].Quotes.Single());
    }

    /// <summary>Counts of nothing are no counts: there is no line to show.</summary>
    [Fact]
    public async Task An_answer_that_used_no_tool_has_no_counts()
    {
        var read = await ReadAsync(Changed("\"attachment_searches\":1,\"summary_searches\":2,\"web_searches\":3,\"pages_read\":4,\"other_calls\":5", "\"attachment_searches\":0,\"summary_searches\":0,\"web_searches\":0,\"pages_read\":0,\"other_calls\":0"));
        Assert.Null(read.Document!.Conversations[0].Content!.Messages[^1].Activity);
    }

    /// <summary>A NUL would end a text for the database's own checks; Markdown reads it as U+FFFD.</summary>
    [Fact]
    public async Task A_nul_character_is_replaced()
    {
        var read = await ReadAsync(Changed("\"text\":\"So [1][2].\"", "\"text\":\"\\u0000So\""));
        Assert.Equal("\uFFFDSo", read.Document!.Conversations[0].Content!.Messages[^1].Text);
    }

    private static string Changed(string was, string becomes)
    {
        Assert.Contains(was, Html, StringComparison.Ordinal);
        return Html.Replace(was, becomes, StringComparison.Ordinal);
    }

    private async Task<SharedFileReading> ReadAsync(string html)
    {
        var path = Path.Combine(_dir, "share.html");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(html), Ct);
        return await new SharedFileReader().ReadAsync(path, Ct);
    }
}
