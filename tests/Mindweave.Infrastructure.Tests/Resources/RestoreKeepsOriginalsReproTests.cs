using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Credentials;
using Mindweave.Application.Startup;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;

namespace Mindweave.Infrastructure.Tests.Resources;

/// <summary>
/// Reproduction for health-0.7 finding P1-1: restoring an older backup from the storage page, then restoring the
/// "before restore" backup the dialog promises as the way back, must bring attachments back with their originals.
/// Real database, real blob folder, real resource service and the real start-up coordinator, called the way
/// <c>BackupRestoreViewModel.HandOverAsync</c> and <c>AppStartup.RestoreInPlaceAsync</c> call them.
/// </summary>
public sealed class RestoreKeepsOriginalsReproTests
{
    private static readonly ModelSnapshot Model =
        new("m", "https://fake.example/v1", ChatProtocol.ChatCompletions, "fake-model", "ref", null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions));

    /// <summary>A real 1×1 PNG: an image has no extracted text, so without its original nothing of it is left.</summary>
    private static readonly byte[] PngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The whole user flow: restore an older backup, then restore the "before restore" backup to get back.</summary>
    [Fact]
    public async Task The_before_restore_backup_brings_a_newer_attachment_back_with_its_original()
    {
        await using var h = await ChatHarness.StartAsync(configure: false);
        using var keys = Keys(h);
        var startup = Startup(h, keys);

        // An older backup (an upgrade backup here), made before the attachment existed.
        var olderPath = await h.Database.BackupAsync(BackupReason.Migration, Ct);

        // Later the user sends an image.
        var image = await FileAsync(h, "new.png", PngBytes);
        var (conversation, question) = await AskAsync(h, h.Workspace, new TextBlock("看看这张图"), new AttachmentBlock(image, null, "", 0, null));
        var hash = (await h.ResourceService.GetAsync(image, Ct))!.Resource.Hash;
        var file = Path.Combine(h.Paths.ResourceDirectory, hash.Hex[..2], hash.Hex);
        Assert.True(File.Exists(file));

        // Storage page: restore the older backup. The current data is first kept as a "before restore" backup.
        var kept = await h.Database.BackupAsync(BackupReason.BeforeRestore, Ct);
        var first = await startup.RestoreInPlaceAsync(h.Database.ListBackups().Single(b => b.Path == olderPath), kept, Ct);
        Assert.True(first.Result.Restored, $"{first.Result.Failure}: {first.Result.Detail}");
        Assert.IsType<StartupOutcome.ReadyToWork>(first.Outcome);
        Assert.Null(await h.ResourceService.GetAsync(image, Ct)); // the older data does not have the attachment

        // The clean-up the coordinator has just started in the background, awaited here so the test does not race it.
        await h.ResourceService.CleanUpAsync(Ct);

        // Storage page again: restore the "before restore" backup, as the first dialog said one can.
        var keptAgain = await h.Database.BackupAsync(BackupReason.BeforeRestore, Ct);
        var keptInfo = h.Database.ListBackups().Single(b => b.Path == kept);
        Assert.Equal(BackupReason.BeforeRestore, keptInfo.Reason);
        var back = await startup.RestoreInPlaceAsync(keptInfo, keptAgain, Ct);
        Assert.True(back.Result.Restored, $"{back.Result.Failure}: {back.Result.Detail}");

        // The rows are back: the conversation shows the attachment again.
        var message = (await h.Store.GetMessagesAsync(conversation, Ct)).Single(m => m.Id == question);
        Assert.Equal(image, Assert.IsType<AttachmentBlock>(message.Blocks[1]).Resource);
        var resource = (await h.ResourceService.GetAsync(image, Ct))!.Resource;

        // What the user should get: the original too, not 原件缺失.
        Assert.True(await h.ResourceService.HasOriginalAsync(resource), $"原件缺失 after restoring the \"before restore\" backup: {file} is gone and no backup keeps a copy.");
        await using var original = await h.ResourceService.OpenOriginalAsync(image, Ct);
        Assert.NotNull(original);
        using var copy = new MemoryStream();
        await original.CopyToAsync(copy, Ct);
        Assert.Equal(PngBytes, copy.ToArray());
    }

    /// <summary>
    /// The same first restore with nothing called by hand: the coordinator's own background clean-up is what removes the
    /// file. The "before restore" backup names it, so it should stay.
    /// </summary>
    [Fact]
    public async Task An_in_app_restore_leaves_the_originals_its_before_restore_backup_names()
    {
        await using var h = await ChatHarness.StartAsync(configure: false);
        using var keys = Keys(h);
        var startup = Startup(h, keys);
        var olderPath = await h.Database.BackupAsync(BackupReason.Migration, Ct);
        var image = await FileAsync(h, "new.png", PngBytes);
        await AskAsync(h, h.Workspace, new AttachmentBlock(image, null, "", 0, null));
        var hash = (await h.ResourceService.GetAsync(image, Ct))!.Resource.Hash;
        var file = Path.Combine(h.Paths.ResourceDirectory, hash.Hex[..2], hash.Hex);

        var kept = await h.Database.BackupAsync(BackupReason.BeforeRestore, Ct);
        var first = await startup.RestoreInPlaceAsync(h.Database.ListBackups().Single(b => b.Path == olderPath), kept, Ct);

        Assert.True(first.Result.Restored, $"{first.Result.Failure}: {first.Result.Detail}");
        Assert.Empty(h.Database.ListLeftovers()); // the replaced database was dropped: only the backup file names the original now
        await ChatHarness.StaysAsync(() => File.Exists(file), 3000);
    }

    /// <summary>
    /// Control: the same restore when the replaced database stays (no kept copy, as after a recovery-page restore). The
    /// sweep reads it, so the original stays. This passes; the difference from the tests above is only the dropped database.
    /// </summary>
    [Fact]
    public async Task Control_a_restore_that_keeps_the_replaced_database_keeps_its_originals()
    {
        await using var h = await ChatHarness.StartAsync(configure: false);
        using var keys = Keys(h);
        var startup = Startup(h, keys);
        var olderPath = await h.Database.BackupAsync(BackupReason.Migration, Ct);
        var image = await FileAsync(h, "new.png", PngBytes);
        await AskAsync(h, h.Workspace, new AttachmentBlock(image, null, "", 0, null));
        var hash = (await h.ResourceService.GetAsync(image, Ct))!.Resource.Hash;
        var file = Path.Combine(h.Paths.ResourceDirectory, hash.Hex[..2], hash.Hex);

        var kept = await h.Database.BackupAsync(BackupReason.BeforeRestore, Ct);
        File.Delete(kept);
        var first = await startup.RestoreInPlaceAsync(h.Database.ListBackups().Single(b => b.Path == olderPath), kept, Ct);

        Assert.True(first.Result.Restored, $"{first.Result.Failure}: {first.Result.Detail}");
        Assert.Single(h.Database.ListLeftovers());
        await h.ResourceService.CleanUpAsync(Ct);
        Assert.True(File.Exists(file));
    }

    /// <summary>
    /// The finding's second case: a start that finds no database file makes an empty one; the backups in the folder still
    /// name the originals, so they should stay for the restore the user will do next.
    /// </summary>
    [Fact]
    public async Task A_start_that_finds_no_database_leaves_the_originals_the_backups_name()
    {
        await using var h = await ChatHarness.StartAsync(configure: false);
        using var keys = Keys(h);
        var startup = Startup(h, keys);
        var image = await FileAsync(h, "a.png", PngBytes);
        await AskAsync(h, h.Workspace, new AttachmentBlock(image, null, "", 0, null));
        var hash = (await h.ResourceService.GetAsync(image, Ct))!.Resource.Hash;
        var file = Path.Combine(h.Paths.ResourceDirectory, hash.Hex[..2], hash.Hex);
        var backup = await h.Database.BackupAsync(BackupReason.Migration, Ct);

        await h.Database.CloseAsync();
        foreach (var path in new[] { h.DatabasePath, h.DatabasePath + "-wal", h.DatabasePath + "-shm" })
        {
            File.Delete(path);
        }

        var outcome = await startup.StartAsync(Ct);
        Assert.IsType<StartupOutcome.NeedsFirstWorkspace>(outcome); // an empty database, reported as a normal first start
        await h.ResourceService.CleanUpAsync(Ct);

        Assert.True(File.Exists(backup));
        Assert.True(File.Exists(file), $"The original {file} is gone, while the backup {Path.GetFileName(backup)} still names it.");
    }

    private static KeySweep Keys(ChatHarness h) =>
        new(h.RetiredKeys, h.Credentials, h.Settings, h.Store, h.Preferences, new SystemClock(), NullLogger<KeySweep>.Instance);

    private static StartupCoordinator Startup(ChatHarness h, KeySweep keys) =>
        new(h.Database, h.Workspaces, h.Store, new SystemClock(), new SqliteLocationStore(h.Database, new SystemClock()),
            NullLogger<StartupCoordinator>.Instance, h.ResourceService, keys);

    private static async Task<ResourceId> FileAsync(ChatHarness h, string name, byte[] content)
    {
        var path = Path.Combine(h.DataDirectory, name);
        await File.WriteAllBytesAsync(path, content, Ct);
        var created = await h.ResourceService.CreateFromFileAsync(h.Workspace, null, path, Ct);
        Assert.True(created.IsCreated, created.Status.ToString());
        return created.Resource!.Resource.Id;
    }

    /// <summary>A new conversation whose question is <paramref name="blocks"/>, answered, so nothing in it still runs.</summary>
    private static async Task<(ConversationId Conversation, MessageId Question)> AskAsync(ChatHarness h, Core.Workspaces.WorkspaceId workspace, params ContentBlock[] blocks)
    {
        var now = DateTimeOffset.UtcNow;
        var conversation = new Conversation(ConversationId.New(), workspace, null, TitleSource.None, now, now);
        var question = new Message(MessageId.New(), conversation.Id, 0, MessageRole.User, blocks, MessageState.Complete, 0, null, null, null, now, now);
        var answer = new Message(MessageId.New(), conversation.Id, 1, MessageRole.Assistant, ContentBlocks.FromText(string.Empty), MessageState.Pending, 0, null, null, null, now, null);
        var task = new GenerationTaskRecord(GenerationTaskId.New(), GenerationTaskKind.Answer, conversation.Id, answer.Id, Model, [question.Id], now);
        await h.Store.CreateAsync(conversation, question, answer, task, null, Ct);
        Assert.True(await h.Store.FinishAnswerAsync(task.Id, answer.Id, ContentBlocks.FromText("答"), 1, MessageState.Complete, null, null, now, Ct));
        return (conversation.Id, question.Id);
    }
}

