using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Reading;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;

namespace Mindweave.Infrastructure.Tests.Chat;

public class ReadingStateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ViewerSlotKey Slot => ViewerSlotKey.Primary;

    [Fact]
    public async Task The_newest_value_is_read_from_memory_before_it_is_stored()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await ConversationAsync(h);
        using var slow = new ReadingStateService(h.ReadingStore, new SystemClock(), NullLogger<ReadingStateService>.Instance, new ReadingStateOptions { SaveDelay = TimeSpan.FromHours(1) }, h.Health, h.WorkspaceState);
        var position = new ReadingPosition(answer, 0, "{\"c\":5}", 1);

        slow.SetPosition(conversation, Slot, position);
        slow.SetDraft(conversation, Slot, "还没发的问题");

        Assert.Equal(position, await slow.GetPositionAsync(conversation, Slot, Ct));
        Assert.Equal("还没发的问题", await slow.GetDraftAsync(conversation, Slot, Ct));
        Assert.Null(await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct));

        await slow.FlushAsync();
        Assert.Equal(position, await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct));
        Assert.Equal("还没发的问题", await h.ReadingStore.GetDraftAsync(conversation, Slot, Ct));
    }

    [Fact]
    public async Task Changes_are_saved_shortly_after_and_survive_a_restart()
    {
        using var dir = new TempDataDirectory();
        ConversationId conversation;
        MessageId answer;
        await using (var h = await ChatHarness.StartAsync(directory: dir))
        {
            (conversation, answer) = await ConversationAsync(h);
            h.Reading.SetPosition(conversation, Slot, new ReadingPosition(answer, 0, null, 1));
            h.Reading.SetDraft(conversation, Slot, "草稿");
            await ChatHarness.UntilAsync(async () => (await h.ReadingStore.GetDraftAsync(conversation, Slot, Ct)) == "草稿");
        }

        await using var reopened = await ChatHarness.StartAsync(directory: dir);
        Assert.Equal(answer, (await reopened.Reading.GetPositionAsync(conversation, Slot, Ct))!.Message);
        Assert.Equal("草稿", await reopened.Reading.GetDraftAsync(conversation, Slot, Ct));
    }

    [Fact]
    public async Task An_empty_draft_removes_the_row_and_slots_are_separate()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await ConversationAsync(h);
        var other = new ViewerSlotKey("second");

        h.Reading.SetDraft(conversation, Slot, "甲");
        h.Reading.SetDraft(conversation, other, "乙");
        await h.Reading.FlushAsync();
        h.Reading.SetDraft(conversation, Slot, string.Empty);
        await h.Reading.FlushAsync();

        Assert.Null(await h.ReadingStore.GetDraftAsync(conversation, Slot, Ct));
        Assert.Equal("乙", await h.ReadingStore.GetDraftAsync(conversation, other, Ct));
    }

    [Fact]
    public async Task A_position_in_another_conversations_message_is_not_stored()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await ConversationAsync(h);
        var (_, foreign) = await ConversationAsync(h);

        await h.ReadingStore.SavePositionAsync(conversation, Slot, new ReadingPosition(foreign, 0, null, 1), DateTimeOffset.UtcNow, Ct);

        Assert.Null(await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct));
    }

    [Fact]
    public async Task An_oversized_locator_falls_back_to_the_message()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await ConversationAsync(h);

        h.Reading.SetPosition(conversation, Slot, new ReadingPosition(answer, 0, new string('x', ReadingPosition.MaxLocatorLength + 1), 1));
        await h.Reading.FlushAsync();

        var stored = await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct);
        Assert.Equal(answer, stored!.Message);
        Assert.Null(stored.Locator);
    }

    [Fact]
    public async Task A_draft_whose_write_fails_stays_pending_and_the_next_flush_writes_it()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await ConversationAsync(h);
        var failing = new FailingStore(h.ReadingStore) { Fail = true };
        using var reading = new ReadingStateService(failing, new SystemClock(), NullLogger<ReadingStateService>.Instance, new ReadingStateOptions { SaveDelay = TimeSpan.FromHours(1) }, h.Health, h.WorkspaceState);
        reading.SetDraft(conversation, Slot, "还没发的问题");
        reading.SetPosition(conversation, Slot, new ReadingPosition(answer, 0, null, 1));

        Assert.False(await reading.FlushAsync());
        Assert.Null(await h.ReadingStore.GetDraftAsync(conversation, Slot, Ct));
        Assert.Equal("还没发的问题", await reading.GetDraftAsync(conversation, Slot, Ct));

        failing.Fail = false;
        Assert.True(await reading.FlushAsync());
        Assert.Equal("还没发的问题", await h.ReadingStore.GetDraftAsync(conversation, Slot, Ct));
        Assert.Equal(answer, (await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct))!.Message);
    }

    [Fact]
    public async Task A_failed_position_write_alone_does_not_fail_the_flush_but_stays_pending()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await ConversationAsync(h);
        var failing = new FailingStore(h.ReadingStore) { FailPositions = true };
        using var reading = new ReadingStateService(failing, new SystemClock(), NullLogger<ReadingStateService>.Instance, new ReadingStateOptions { SaveDelay = TimeSpan.FromHours(1) }, h.Health, h.WorkspaceState);
        reading.SetPosition(conversation, Slot, new ReadingPosition(answer, 0, null, 1));

        Assert.True(await reading.FlushAsync());
        Assert.Null(await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct));

        failing.FailPositions = false;
        await reading.FlushAsync();
        Assert.Equal(answer, (await h.ReadingStore.GetPositionAsync(conversation, Slot, Ct))!.Message);
    }

    /// <summary>The real store, whose writes fail on demand as a full or broken disk would.</summary>
    private sealed class FailingStore(IReadingStateStore inner) : IReadingStateStore
    {
        public bool Fail { get; set; }

        public bool FailPositions { get; set; }

        public Task<ReadingPosition?> GetPositionAsync(ConversationId conversation, ViewerSlotKey slot, CancellationToken cancellationToken) =>
            inner.GetPositionAsync(conversation, slot, cancellationToken);

        public Task SavePositionAsync(ConversationId conversation, ViewerSlotKey slot, ReadingPosition position, DateTimeOffset at, CancellationToken cancellationToken) =>
            Fail || FailPositions ? throw new IOException("simulated write failure") : inner.SavePositionAsync(conversation, slot, position, at, cancellationToken);

        public Task<string?> GetDraftAsync(ConversationId conversation, ViewerSlotKey slot, CancellationToken cancellationToken) =>
            inner.GetDraftAsync(conversation, slot, cancellationToken);

        public Task SaveDraftAsync(ConversationId conversation, ViewerSlotKey slot, string text, DateTimeOffset at, CancellationToken cancellationToken) =>
            Fail ? throw new IOException("simulated write failure") : inner.SaveDraftAsync(conversation, slot, text, at, cancellationToken);

        public Task<IReadOnlyList<QuoteBlock>> GetDraftQuotesAsync(ConversationId conversation, ViewerSlotKey slot, CancellationToken cancellationToken) =>
            inner.GetDraftQuotesAsync(conversation, slot, cancellationToken);

        public Task SaveDraftQuotesAsync(ConversationId conversation, ViewerSlotKey slot, IReadOnlyList<QuoteBlock> quotes, DateTimeOffset at, CancellationToken cancellationToken) =>
            Fail ? throw new IOException("simulated write failure") : inner.SaveDraftQuotesAsync(conversation, slot, quotes, at, cancellationToken);
    }

    /// <summary>
    /// Low finding concurrency-8: a change made just before the service is disposed (an in-app restore ends the session)
    /// leaves no write behind that fails on the disposed gate.
    /// </summary>
    [Fact]
    public async Task A_change_just_before_dispose_leaves_no_failing_write_behind()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await ConversationAsync(h);
        var reading = new ReadingStateService(h.ReadingStore, new SystemClock(), NullLogger<ReadingStateService>.Instance, new ReadingStateOptions { SaveDelay = TimeSpan.FromMilliseconds(50) }, h.Health, h.WorkspaceState);
        reading.SetPosition(conversation, Slot, new ReadingPosition(answer, 0, null, 1));
        Assert.True(await reading.FlushAsync());
        reading.SetDraft(conversation, Slot, "还没发的问题");
        reading.Dispose();

        Assert.Empty(await UnobservedFailures.CollectAsync(nameof(ReadingStateService), TimeSpan.FromMilliseconds(300)));
    }

    /// <summary>
    /// V10 after review: the drafts held in memory let go of a deleted workspace's pictures once the delete has happened, so
    /// a failed look must not fail it (resources.md: what follows a deletion does not change its result). The failure is
    /// logged and the drafts stay as they are; Send refuses a picture that is gone.
    /// </summary>
    [Fact]
    public async Task A_failed_look_for_gone_pictures_leaves_the_drafts_and_throws_nothing()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await ConversationAsync(h);
        QuoteBlock[] quotes = [new(1, "达盖尔银版", null) { Picture = new QuotePicture(Core.Resources.ResourceId.New(), "image/png", 68, 1, 1) }];
        h.Reading.SetDraftQuotes(conversation, Slot, quotes);

        var thrown = await Record.ExceptionAsync(() => h.Reading.ForgetGonePicturesAsync(
            (_, _) => Task.FromException<IReadOnlySet<Core.Resources.ResourceId>>(new StorageClosedException())));

        Assert.Null(thrown);
        Assert.Equal(quotes, await h.Reading.GetDraftQuotesAsync(conversation, Slot, Ct));
    }

    private static async Task<(ConversationId, MessageId)> ConversationAsync(ChatHarness h)
    {
        var sent = await h.Conversations.StartAsync(h.Workspace, "问", Ct);
        return (sent.Conversation, (await h.WaitForAnswerAsync(sent.Answer!.Value)).Id);
    }
}
