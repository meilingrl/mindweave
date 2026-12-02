using System.Text.Json;
using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Tests.Chat;

namespace Mindweave.Infrastructure.Tests.ManualBackup;

/// <summary>
/// Review health-0.7, finding P2-1: a branch's answer that cites material of the conversation it branched from, saved in a
/// manual backup and imported again.
/// </summary>
public sealed class ManualBackupParentCitationReproTests : IDisposable
{
    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "backup-model-1", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-backup-parent-citation", Guid.NewGuid().ToString("N"));

    public ManualBackupParentCitationReproTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>The user's case: the backup is imported into an empty folder, and the branch's citation still opens the attachment.</summary>
    [Fact]
    public async Task A_backup_whose_branch_answer_cites_the_parents_attachment_is_imported_into_an_empty_folder()
    {
        await using var a = await ChatHarness.StartAsync(model: ToolModel);
        var root = await RootAsync(a);
        var made = await BranchAsync(a, root, cite: true);

        // The state the finding starts from, reached through the real run: the branch's answer holds a citation of a
        // resource that belongs to the root.
        var citation = Assert.Single(made.Answer.Blocks.OfType<CitationBlock>());
        Assert.Equal(root.File, citation.Resource);
        Assert.Equal(root.Id, (await a.Resources.GetAsync(root.File, Ct))!.Resource.ConversationId);
        Assert.NotEqual(root.Id, made.Branch);

        var package = await SaveAsync(a, "a");

        await using var b = await ChatHarness.StartAsync(model: ToolModel);
        var read = await ManualBackupImportFlowTests.Importer(b).ReadAsync(package, Ct);
        Assert.Null(read.Refusal);
        var imported = await ManualBackupImportFlowTests.Importer(b).ImportAsync(read.File!, Ct);
        Assert.Equal(ManualBackupImportStatus.Imported, imported.Status);
        var there = (await b.Store.GetMessagesAsync(made.Branch, Ct)).SelectMany(m => m.Blocks).OfType<CitationBlock>().Single();
        Assert.Equal(root.File, there.Resource);
        Assert.Contains("1435 millimetres", (await b.Resources.GetAsync(there.Resource!.Value, Ct))!.Text, StringComparison.Ordinal);
    }

    /// <summary>Control: the same folder, the same tool call, the answer without the [1]. Only the citation differs.</summary>
    [Fact]
    public async Task Control_the_same_backup_without_the_citation_is_imported()
    {
        await using var a = await ChatHarness.StartAsync(model: ToolModel);
        var root = await RootAsync(a);
        var made = await BranchAsync(a, root, cite: false);
        Assert.Empty(made.Answer.Blocks.OfType<CitationBlock>());
        Assert.Single(made.Answer.Blocks.OfType<ToolResultBlock>());
        var package = await SaveAsync(a, "a");

        await using var b = await ChatHarness.StartAsync(model: ToolModel);
        var read = await ManualBackupImportFlowTests.Importer(b).ReadAsync(package, Ct);
        Assert.Null(read.Refusal);
        Assert.Equal(ManualBackupImportStatus.Imported, (await ManualBackupImportFlowTests.Importer(b).ImportAsync(read.File!, Ct)).Status);
        Assert.NotEmpty(await b.Store.GetMessagesAsync(made.Branch, Ct));
    }

    /// <summary>
    /// The finding's second point: the other device already holds the parent (from an earlier backup), and a later backup
    /// brings the branch whose answer cites the parent's attachment. The branch should arrive.
    /// </summary>
    [Fact]
    public async Task A_later_backup_brings_the_branch_that_cites_the_parents_attachment_to_a_folder_that_holds_the_parent()
    {
        await using var a = await ChatHarness.StartAsync(model: ToolModel);
        var root = await RootAsync(a);
        await using var b = await ChatHarness.StartAsync(model: ToolModel);
        var first = await ManualBackupImportFlowTests.ReadAsync(b, await SaveAsync(a, "a"));
        Assert.Equal(ManualBackupImportStatus.Imported, (await ManualBackupImportFlowTests.Importer(b).ImportAsync(first, Ct)).Status);

        var made = await BranchAsync(a, root, cite: true);
        Assert.Equal(root.File, Assert.Single(made.Answer.Blocks.OfType<CitationBlock>()).Resource);
        var later = await SaveAsync(a, "a2");

        var read = await ManualBackupImportFlowTests.Importer(b).ReadAsync(later, Ct);
        Assert.Null(read.Refusal);
        var plan = (await ManualBackupImportFlowTests.Importer(b).PlanAsync(read.File!, Ct)).Workspaces.Single();
        Assert.Equal(ManualBackupFit.New, plan.Conversations.Single(c => c.Conversation.Id == made.Branch).Fit);
        Assert.Equal(ManualBackupImportStatus.Imported, (await ManualBackupImportFlowTests.Importer(b).ImportAsync(read.File!, Ct)).Status);
        var there = (await b.Store.GetMessagesAsync(made.Branch, Ct)).SelectMany(m => m.Blocks).OfType<CitationBlock>().Single();
        Assert.Equal(root.File, there.Resource);
    }

    private sealed record Root(ConversationId Id, Message Answer, ResourceId File);

    /// <summary>A conversation with an attached file, answered.</summary>
    private async Task<Root> RootAsync(ChatHarness h)
    {
        var path = Path.Combine(_dir, "gauge-table.txt");
        await File.WriteAllTextAsync(path, "Stephenson chose a gauge of 1435 millimetres for the railway.", Ct);
        var file = (await h.ResourceService.AttachFileAsync(DraftSlot.NewExploration(h.Workspace), path, Ct)).Resource!;
        h.Client.Reply("The standing answer about the file.");
        var sent = await h.Conversations.StartAsync(h.Workspace, "What is in the file?", [file.Resource.Id], null, new SendOptions(WebSearchMode.Off), Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);
        return new Root(sent.Conversation, answer, file.Resource.Id);
    }

    /// <summary>A branch from the root's answer; its answer searches the attachments, finds the root's file, and cites it or not.</summary>
    private static async Task<(ConversationId Branch, Message Answer)> BranchAsync(ChatHarness h, Root root, bool cite)
    {
        var branch = (await h.Conversations.CreateBranchAsync(root.Id, BranchFlowTests.Selection(root.Answer, "standing answer"), Ct)).Child;
        h.Client.CallTool(SearchAttachmentsTool.ToolName, JsonSerializer.Serialize(new { query = "gauge" }));
        h.Client.Reply(cite ? "The gauge is 1435 millimetres[1]." : "The gauge is 1435 millimetres.");
        var asked = await h.Conversations.AskAsync(branch, "How wide is the gauge?", [], new SendOptions(WebSearchMode.Off), Ct);
        Assert.True(asked.Accepted, asked.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(asked.Answer!.Value);
        await h.TitleEndedAsync(branch);
        return (branch, answer);
    }

    private async Task<string> SaveAsync(ChatHarness h, string name)
    {
        var path = Path.Combine(_dir, name + ".mwbackup");
        var all = (await h.Workspaces.ListAsync(Ct)).Select(w => w.Id).ToList();
        await ManualBackupFlowTests.Backups(h).SaveAsync(all, new ExportDestination("backup", path, null), null, Ct);
        return path;
    }
}
