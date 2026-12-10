using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.Import;
using Mindweave.Application.Models;
using Mindweave.Application.Quotes;
using Mindweave.Application.Share;
using Mindweave.Application.Workspaces;
using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Import;
using Mindweave.Infrastructure.Tests.Import;
using Mindweave.Infrastructure.Tests.ManualBackup;
using Mindweave.Infrastructure.Tests.Share;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Quoting step 3 through the real stores (requirements §10.11.1): a rectangle of the screen waits as a picture with its
/// recognized text, a resource of the workspace in use; sent, it goes to a model that sees images as an image and otherwise as
/// its text; it travels in a manual backup with its picture and in a shared file as its text.
/// </summary>
public sealed class PictureQuoteTests : IDisposable
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private static readonly QuoteSource Preview = new("Preview", "Gauges.pdf");

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-pictures", Guid.NewGuid().ToString("N"));

    public PictureQuoteTests() => Directory.CreateDirectory(_dir);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task A_picture_waits_as_a_resource_of_the_workspace_until_it_is_no_longer_waiting()
    {
        await using var h = await ChatHarness.StartAsync();
        var quotes = h.Get<PendingQuotes>();

        Assert.Equal(PendingQuoteOutcome.Kept, await quotes.AddPictureAsync(h.Workspace, Png, "  Standard gauge: 1435 mm  ", Preview, "the table", Ct));
        Assert.Equal(PendingQuoteOutcome.Empty, await quotes.AddPictureAsync(h.Workspace, [1, 2, 3], "not a picture", Preview, null, Ct));

        // A fresh list reads it back, as after quitting and starting again.
        var again = h.Create<PendingQuotes>();
        await again.LoadAsync(Ct);
        var quote = Assert.Single(again.Quotes);
        Assert.Equal(("Standard gauge: 1435 mm", "the table", Preview), (quote.Text, quote.Note, quote.From));
        var picture = quote.Picture!;
        Assert.Equal((MediaTypes.Png, Png.Length, 1, 1), (picture.MediaType, picture.Size, picture.Width, picture.Height));

        // The resource is the workspace's, no conversation's yet, external, with the recognized text as its derived form.
        var stored = (await h.Resources.GetAsync(picture.Resource, Ct))!;
        Assert.Equal((h.Workspace, (ConversationId?)null, ResourceOrigin.Capture, ResourceProvenance.External),
            (stored.Resource.WorkspaceId, stored.Resource.ConversationId, stored.Resource.Origin, stored.Resource.Provenance));
        var ocr = await h.Resources.GetDerivativesAsync([picture.Resource], DerivativeKind.Ocr, null, Ct);
        Assert.Equal("Standard gauge: 1435 mm", ocr[picture.Resource].Derivative.Text);

        // The clean-up at startup leaves a waiting picture, and takes it once it no longer waits.
        await h.ResourceService.CleanUpAsync(Ct);
        Assert.NotNull(await h.Resources.GetAsync(picture.Resource, Ct));
        Assert.True(await again.ChangeAsync(_ => [], Ct));
        await h.ResourceService.CleanUpAsync(Ct);
        Assert.Null(await h.Resources.GetAsync(picture.Resource, Ct));
    }

    [Fact]
    public async Task A_picture_goes_as_its_text_to_a_model_that_cannot_see_and_is_refused_when_it_has_none()
    {
        await using var h = await ChatHarness.StartAsync();
        var withText = await KeepAsync(h, "Standard gauge: 1435 mm");
        var withoutText = await KeepAsync(h, string.Empty);

        // No text and no eyes: refused, and nothing is stored.
        var refused = await h.Conversations.StartAsync(h.Workspace, new Question("What is [1]?") { Quotes = [withoutText] }, Ct);
        Assert.Equal(SendRejection.ImagesNotSupported, refused.Rejection);
        Assert.Empty(h.Client.Requests);

        h.Client.Reply("It is the standard gauge.");
        var sent = await h.Conversations.StartAsync(h.Workspace, new Question("What is [1]?") { Quotes = [withText] }, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        var turn = FakeChatClient.Dialogue(h.Client.Requests.Single(FakeChatClient.IsAnswer))[^1];
        Assert.Null(turn.Images);
        Assert.Contains("[图片：引用 [1] 的图片，当前模型不能查看]", turn.Content, StringComparison.Ordinal);
        Assert.Contains("> Standard gauge: 1435 mm", turn.Content, StringComparison.Ordinal);
        Assert.Contains("识别", turn.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_picture_goes_as_an_image_to_a_model_that_sees_and_joins_the_conversation()
    {
        await using var h = await ChatHarness.StartAsync();
        await SeeImagesAsync(h);
        var quote = await KeepAsync(h, string.Empty);

        h.Client.Reply("A table of gauges.");
        var sent = await h.Conversations.StartAsync(h.Workspace, new Question("What is [1]?") { Quotes = [quote] }, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        var turn = FakeChatClient.Dialogue(h.Client.Requests.Single(FakeChatClient.IsAnswer))[^1];
        var part = Assert.Single(turn.Images!);
        Assert.Equal(MediaTypes.Png, part.MediaType);
        Assert.Equal(Png, part.Data);
        Assert.Contains("引用 [1] 的图片", turn.Content, StringComparison.Ordinal);
        Assert.Contains("图片中没有识别出文字", turn.Content, StringComparison.Ordinal);

        // Stored as the quote with its picture, now the conversation's.
        var question = (await h.Store.GetMessagesAsync(sent.Conversation, Ct)).First(m => m.Role == MessageRole.User);
        var stored = Assert.IsType<QuoteBlock>(question.Blocks[0]);
        Assert.Equal(quote.Picture, stored.Picture);
        Assert.Equal(Preview, stored.From);
        Assert.Equal(sent.Conversation, (await h.Resources.GetAsync(quote.Picture!.Resource, Ct))!.Resource.ConversationId);
    }

    [Fact]
    public async Task A_picture_sent_to_another_workspace_or_a_second_time_goes_as_a_copy()
    {
        await using var h = await ChatHarness.StartAsync();
        var quote = await KeepAsync(h, "Standard gauge: 1435 mm");
        var other = (await h.WorkspaceService.CreateAsync(WorkspaceName.FromStored("Trains"), Ct)).Id;

        h.Client.Reply("It is the standard gauge.");
        var there = await h.Conversations.StartAsync(other, new Question("What is [1]?") { Quotes = [quote] }, Ct);
        Assert.True(there.Accepted, there.Rejection?.ToString());
        await h.WaitForAnswerAsync(there.Answer!.Value);
        var copy = StoredPicture(await h.Store.GetMessagesAsync(there.Conversation, Ct));
        Assert.NotEqual(quote.Picture!.Resource, copy.Resource);
        var copied = (await h.Resources.GetAsync(copy.Resource, Ct))!;
        Assert.Equal((other, (ConversationId?)there.Conversation), (copied.Resource.WorkspaceId, copied.Resource.ConversationId));
        Assert.Equal("Standard gauge: 1435 mm", (await h.Resources.GetDerivativesAsync([copy.Resource], DerivativeKind.Ocr, null, Ct))[copy.Resource].Derivative.Text);

        // The original, still the waiting quote's, goes once to its own workspace; again, it is copied.
        h.Client.Reply("Again, the standard gauge.");
        var here = await h.Conversations.StartAsync(h.Workspace, new Question("And [1]?") { Quotes = [quote] }, Ct);
        await h.WaitForAnswerAsync(here.Answer!.Value);
        Assert.Equal(quote.Picture.Resource, StoredPicture(await h.Store.GetMessagesAsync(here.Conversation, Ct)).Resource);
        h.Client.Reply("Still the standard gauge.");
        var again = await h.Conversations.StartAsync(h.Workspace, new Question("Once more [1]?") { Quotes = [quote] }, Ct);
        await h.WaitForAnswerAsync(again.Answer!.Value);
        Assert.NotEqual(quote.Picture.Resource, StoredPicture(await h.Store.GetMessagesAsync(again.Conversation, Ct)).Resource);
    }

    /// <summary>Health check P7-1: a waiting picture goes with the workspace it was kept in, and the list lets it go.</summary>
    [Fact]
    public async Task Deleting_the_workspace_of_a_waiting_picture_leaves_a_list_that_still_takes_quotes()
    {
        await using var h = await ChatHarness.StartAsync();
        var other = (await h.WorkspaceService.CreateAsync(WorkspaceName.FromStored("Trains"), Ct)).Id;
        var quotes = h.Get<PendingQuotes>();
        Assert.Equal(PendingQuoteOutcome.Kept, await quotes.AddPictureAsync(other, Png, "Standard gauge: 1435 mm", Preview, null, Ct));

        Assert.Equal(WorkspaceDeleteStatus.Deleted, (await h.WorkspaceDeletion.DeleteAsync(other, Ct)).Status);

        // A later quote is kept, or at least refused as not saved; nothing escapes the list.
        PendingQuoteOutcome? outcome = null;
        var thrown = await Record.ExceptionAsync(async () => outcome = await quotes.AddAsync("A later quote", Preview, null, Ct));
        Assert.Null(thrown);
        Assert.Equal(PendingQuoteOutcome.Kept, outcome);
        Assert.Equal(["A later quote"], quotes.Quotes.Select(q => q.Text));
    }

    /// <summary>
    /// Health check P7-1, a composer's form: a picture taken into a composer stays where it was kept until it is sent, so a
    /// composer may quote a picture of another workspace. Once that workspace is deleted, the draft held in memory lets it go,
    /// so the page opened again does not show it (V10), and a composer that still holds it still saves its other quotes.
    /// </summary>
    [Fact]
    public async Task A_composer_quoting_a_picture_of_a_deleted_workspace_still_saves_its_other_quotes()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Reply("It began in 1825.");
        var sent = await h.Conversations.StartAsync(h.Workspace, "How did railways begin?", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);
        var other = (await h.WorkspaceService.CreateAsync(WorkspaceName.FromStored("Trains"), Ct)).Id;
        var quotes = h.Get<PendingQuotes>();
        Assert.Equal(PendingQuoteOutcome.Kept, await quotes.AddPictureAsync(other, Png, "Standard gauge: 1435 mm", Preview, null, Ct));
        var picture = quotes.Quotes[0];

        // Taken into the composer as the offer above the input takes it: out of the waiting list, into the draft's quotes.
        h.Reading.SetDraftQuotes(sent.Conversation, ViewerSlotKey.Primary, [picture]);
        Assert.True(await h.Reading.FlushAsync());
        Assert.True(await quotes.ChangeAsync(_ => [], Ct));

        Assert.Equal(WorkspaceDeleteStatus.Deleted, (await h.WorkspaceDeletion.DeleteAsync(other, Ct)).Status);
        Assert.Empty(await h.Reading.GetDraftQuotesAsync(sent.Conversation, ViewerSlotKey.Primary, Ct));

        // A composer still holds the picture quote when a text quote is added after it.
        h.Reading.SetDraftQuotes(sent.Conversation, ViewerSlotKey.Primary, [picture, new QuoteBlock(2, "A later quote", null) { From = Preview }]);
        Assert.True(await h.Reading.FlushAsync());
        Assert.Equal(["A later quote"], (await h.ReadingStore.GetDraftQuotesAsync(sent.Conversation, ViewerSlotKey.Primary, Ct)).Select(q => q.Text));
    }

    [Fact]
    public async Task A_picture_quote_survives_a_manual_backup_and_a_share_carries_its_text_as_from_the_screen()
    {
        await using var a = await ChatHarness.StartAsync();
        await SeeImagesAsync(a);
        var quotes = new[] { await KeepAsync(a, "Standard gauge: 1435 mm"), await KeepAsync(a, string.Empty) with { Number = 2 } };
        a.Client.Reply("A table of gauges.");
        var sent = await a.Conversations.StartAsync(a.Workspace, new Question("Compare [1] and [2].") { Quotes = quotes }, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        await a.WaitForAnswerAsync(sent.Answer!.Value);
        await a.TitleEndedAsync(sent.Conversation);
        var question = (await a.Store.GetMessagesAsync(sent.Conversation, Ct)).First(m => m.Role == MessageRole.User);

        // A manual backup carries each picture: the quotes arrive as they were, with their pictures.
        var path = Path.Combine(_dir, "a.mwbackup");
        var all = (await a.Workspaces.ListAsync(Ct)).Select(w => w.Id).ToList();
        await ManualBackupFlowTests.Backups(a).SaveAsync(all, new ExportDestination("backup", path, null), null, Ct);
        await using (var b = await ChatHarness.StartAsync())
        {
            var read = await ManualBackupImportFlowTests.Importer(b).ReadAsync(path, Ct);
            Assert.Null(read.Refusal);
            Assert.Equal(Application.ManualBackup.ManualBackupImportStatus.Imported, (await ManualBackupImportFlowTests.Importer(b).ImportAsync(read.File!, Ct)).Status);
            var there = (await b.Store.GetMessagesAsync(sent.Conversation, Ct)).Single(m => m.Id == question.Id);
            Assert.Equal(question.Blocks, there.Blocks);
            foreach (var quote in there.Blocks.OfType<QuoteBlock>())
            {
                Assert.NotNull(await b.ResourceService.OpenOriginalAsync(quote.Picture!.Resource, Ct));
            }
        }

        // A shared file carries the recognized text, or says a picture was left out, as from the screen. These pictures were
        // kept as earlier versions kept a rectangle, with the window that was in front: that window does not leave, and the
        // reader's model is not told the screen is an application.
        var source = await ImportContentFlowTests.Shares(a).ReadAsync(a.Workspace, Ct);
        var document = await ShareContentFlowTests.Contents(a).BuildAsync("Rails", a.Workspace, source, ShareSelection.Exploration(source.Parents, sent.Conversation), SharedParts.Day, "0.7.9", Ct);
        var share = Path.Combine(_dir, "share.html");
        await ImportContentFlowTests.Shares(a).SaveAsync(document, new ExportDestination("share.html", share, null), Ct);
        var shared = (await new SharedFileReader().ReadAsync(share, Ct)).Document!.Conversations.Single().Content!.Messages.Single(m => m.Id == question.Id);
        Assert.Equal(["Standard gauge: 1435 mm", ExchangeJson.PictureLeftOut], shared.Quotes.Select(q => q.Text));
        Assert.All(shared.Quotes, q => Assert.Equal((PictureSource.Screen, (QuotePicture?)null), (q.From, q.Picture)));
        Assert.DoesNotContain("其他应用", Application.Languages.ModelPhrases.Chinese.QuoteOrigin(shared.Quotes[0]), StringComparison.Ordinal);
    }

    private static async Task<QuoteBlock> KeepAsync(ChatHarness h, string recognized)
    {
        var quotes = h.Get<PendingQuotes>();
        Assert.Equal(PendingQuoteOutcome.Kept, await quotes.AddPictureAsync(h.Workspace, Png, recognized, Preview, null, Ct));
        return quotes.Quotes[^1] with { Number = 1 };
    }

    private static async Task SeeImagesAsync(ChatHarness h)
    {
        var settings = (await h.Models.GetActiveSnapshotAsync(Ct))!;
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", null, null, settings.Capabilities with { ImageInput = true }), Ct);
    }

    private static QuotePicture StoredPicture(IReadOnlyList<Message> messages) =>
        Assert.IsType<QuoteBlock>(messages.First(m => m.Role == MessageRole.User).Blocks[0]).Picture!;
}
