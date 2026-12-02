using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Exchange;
using Mindweave.Application.Export;
using Mindweave.Application.Import;
using Mindweave.Application.Models;
using Mindweave.Application.Share;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Export;
using Mindweave.Infrastructure.Import;
using Mindweave.Infrastructure.Share;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Infrastructure.Tests.Share;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Import;

/// <summary>
/// Health check 0.7, finding P2-2: a share with content of an exploration whose branch was made with 新建分支 from an answer
/// that has no text. The file the app itself saves must be one the app can read.
/// </summary>
public sealed class ReproP22Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-repro-p2-2", Guid.NewGuid().ToString("N"));

    public ReproP22Tests() => Directory.CreateDirectory(_dir);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>The reviewer's case: the only answer failed before its first word, then 新建分支 and a question in the branch.</summary>
    [Fact]
    public async Task A_share_whose_branch_left_from_a_failed_answer_without_text_can_be_read()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Titles.FailNext(GenerationErrorKind.Unauthorized, 20);
        h.Client.Fail(GenerationErrorKind.Unauthorized, "HTTP 401: refused");
        var sent = await h.Conversations.StartAsync(h.Workspace, "How did trains begin?", Ct);
        var failed = await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Equal((MessageState.Failed, string.Empty), (failed.State, failed.Text));

        var branch = await h.Conversations.ContinueInBranchAsync(sent.Conversation, Ct);
        Assert.True(branch.Accepted, branch.Rejection?.ToString());
        Assert.Equal(failed.Id, (await h.Conversations.GetSourceAsync(branch.Child, Ct))!.SourceMessage);
        h.Client.Reply("With steam engines on rails.");
        await h.AskAsync(branch.Child, "Once more: how did trains begin?");

        var read = await SaveAndReadAsync(h, await ShareAsync(h, sent.Conversation));

        Assert.Null(read.Refusal);
    }

    /// <summary>The same after the failed answer was tried again, so the parent looks like any other conversation.</summary>
    [Fact]
    public async Task A_share_whose_branch_left_from_a_failed_answer_that_was_tried_again_later_can_be_read()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Titles.FailNext(GenerationErrorKind.Unauthorized, 20);
        h.Client.Reply("With steam engines on rails.");
        var (root, _) = await h.RootWithAnswerAsync("How did trains begin?");
        h.Client.Fail(GenerationErrorKind.Unauthorized, "HTTP 401: refused");
        var failed = await h.AskAsync(root, "And then?");
        Assert.Equal((MessageState.Failed, string.Empty), (failed.State, failed.Text));

        var branch = (await h.Conversations.ContinueInBranchAsync(root, Ct)).Child;
        h.Client.Reply("Walking pace.");
        await h.AskAsync(branch, "How slow were they?");
        h.Client.Reply("Then came electricity.");
        var retried = await h.Conversations.RetryAsync(root, failed.Id, Ct);
        Assert.Equal(MessageState.Complete, (await h.WaitForAnswerAsync(retried.Answer!.Value)).State);

        var read = await SaveAndReadAsync(h, await ShareAsync(h, root));

        Assert.Null(read.Refusal);
    }

    /// <summary>
    /// The control, which passes: the same exploration is read when the branch is left out, and a 新建分支 from an answer with
    /// text is read. So the refusal above is about the source of that one branch, and not about the failed answer in the
    /// parent or about 新建分支 as such.
    /// </summary>
    [Fact]
    public async Task Control_the_same_share_is_read_without_that_branch_and_with_a_branch_from_an_answer_with_text()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Titles.FailNext(GenerationErrorKind.Unauthorized, 20);
        h.Client.Reply("With steam engines on rails.");
        var (root, _) = await h.RootWithAnswerAsync("How did trains begin?");
        var fromText = (await h.Conversations.ContinueInBranchAsync(root, Ct)).Child;
        h.Client.Reply("Newcomen did.");
        await h.AskAsync(fromText, "Who built one?");
        h.Client.Fail(GenerationErrorKind.Unauthorized, "HTTP 401: refused");
        var failed = await h.AskAsync(root, "And then?");
        Assert.Equal((MessageState.Failed, string.Empty), (failed.State, failed.Text));
        var fromNoText = (await h.Conversations.ContinueInBranchAsync(root, Ct)).Child;
        h.Client.Reply("Walking pace.");
        await h.AskAsync(fromNoText, "How slow were they?");

        var source = await Shares(h).ReadAsync(h.Workspace, Ct);
        var without = await ShareContentFlowTests.Contents(h).BuildAsync("Trains", h.Workspace, source, ShareSelection.Exploration(source.Parents, root).Untick(fromNoText), SharedParts.Day, "0.7.0", Ct);
        var read = await SaveAndReadAsync(h, without);

        Assert.Null(read.Refusal);
        Assert.Equal(new HashSet<ConversationId> { root, fromText }, read.Document!.Conversations.Select(c => c.Id).ToHashSet());

        // With the branch ticked, the failed attempt stays out, and the branch leaves from the question before it (fixed in
        // 0.6.55; at 0.6.54 the file named the failed attempt, which is not among the parent's messages in it).
        var with = await ShareAsync(h, root);
        var parent = with.Conversations.Single(c => c.Id == root).Content!.Messages.ToDictionary(m => m.Id);
        Assert.Contains(with.Conversations.Single(c => c.Id == fromText).Content!.Source!.Message, parent.Keys);
        Assert.DoesNotContain(failed.Id, parent.Keys);
        var left = with.Conversations.Single(c => c.Id == fromNoText).Content!.Source!;
        Assert.Equal((MessageRole.User, "And then?", (string?)null), (parent[left.Message].Role, parent[left.Message].Text, left.Quote));
        Assert.Null((await SaveAndReadAsync(h, with)).Refusal);
    }

    private async Task<SharedFileReading> SaveAndReadAsync(ChatHarness h, ExchangeDocument document)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".html");
        await Shares(h).SaveAsync(document, new ExportDestination("share.html", path, null), Ct);
        return await new SharedFileReader().ReadAsync(path, Ct);
    }

    private static async Task<ExchangeDocument> ShareAsync(ChatHarness h, ConversationId root)
    {
        var source = await Shares(h).ReadAsync(h.Workspace, Ct);
        return await ShareContentFlowTests.Contents(h).BuildAsync("Trains", h.Workspace, source, ShareSelection.Exploration(source.Parents, root), SharedParts.Day, "0.7.0", Ct);
    }

    private static ShareService Shares(ChatHarness h) =>
        new(h.Store, h.SummaryNodes, new SqliteSummaryNetworkStore(h.Database), new SqliteSummaryLinkStore(h.Database), new SharePageWriter(new PlainMarkdown()), new AtomicFileWriter(NullLogger<AtomicFileWriter>.Instance), NullLogger<ShareService>.Instance);
}

