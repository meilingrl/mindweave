using Microsoft.Extensions.Logging;
using Mindweave.Application.Conversations;
using Mindweave.Application.Exchange;
using Mindweave.Application.Export;
using Mindweave.Application.Import;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Share;

/// <summary>Sharing a thinking path, as the share dialog and the exit use it.</summary>
public interface IShares
{
    /// <summary>What of the workspace can be shared, read afresh.</summary>
    Task<ShareSource> ReadAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    /// <summary>Writes the share to the picked file, read back by the app's own reader first (D-050).</summary>
    /// <exception cref="ExportWriteException">Writing failed; the target is as it was.</exception>
    Task<ShareSaved> SaveAsync(ExchangeDocument document, ExportDestination destination, CancellationToken cancellationToken);

    /// <summary>Completes when every share being written now has ended, successfully or not; never faults (architecture §12.3).</summary>
    Task WhenIdleAsync();

    /// <summary>The exit: see <see cref="FileWrites.StopAsync"/>. A write it cancels fails with <see cref="ExportWriteException"/>.</summary>
    Task<bool> StopForExitAsync(TimeSpan wait);
}

/// <summary>A share written. <paramref name="NotReadBack"/> is why the app's own reader refuses it, when it does (D-050).</summary>
public sealed record ShareSaved(ExportWriteMode Mode, ImportRefusal? NotReadBack = null);

/// <summary>Turns the exchange document into the one file a share is.</summary>
public interface ISharePageWriter
{
    byte[] Encode(ExchangeDocument document);

    /// <summary>
    /// Reads <paramref name="encoded"/> as an import would (health check C4-3): a file the app writes must be one it reads.
    /// Null when this writer has no reader.
    /// </summary>
    SharedFileReading? ReadBack(byte[] encoded) => null;
}

/// <summary>
/// Reads what can be shared and writes the file (docs/design/sharing.md). Reading keeps no message text, quote or summary
/// text beyond the name the app shows for a conversation; what was said is read by <see cref="ShareContentService"/>.
/// Nothing is stored: the app keeps no record of shares (S10).
/// </summary>
public sealed partial class ShareService(
    IConversationStore conversations,
    ISummaryStore summaries,
    ISummaryNetworkStore network,
    ISummaryLinkStore links,
    ISharePageWriter page,
    IExportFileWriter writer,
    ILogger<ShareService> logger) : IShares
{
    private readonly FileWrites _writes = new();

    public Task WhenIdleAsync() => _writes.WhenIdleAsync();

    public Task<bool> StopForExitAsync(TimeSpan wait) => _writes.StopAsync(wait);

    public async Task<ShareSource> ReadAsync(WorkspaceId workspace, CancellationToken cancellationToken)
    {
        var listed = await conversations.ListAsync(workspace, cancellationToken).ConfigureAwait(false);
        var summarized = (await summaries.ListAsync(workspace, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.Node.Conversation);
        var questions = await network.QuestionCountsAsync(workspace, cancellationToken).ConfigureAwait(false);
        var linked = await links.ListAsync(workspace, cancellationToken).ConfigureAwait(false);

        var existing = listed.Select(r => r.Conversation.Id).ToHashSet();
        var offered = new List<ShareableConversation>(listed.Count);
        foreach (var row in listed)
        {
            var id = row.Conversation.Id;
            var summary = summarized.GetValueOrDefault(id);
            var answering = row.LastAnswerState is MessageState.Pending or MessageState.Streaming;
            offered.Add(new ShareableConversation(
                id,
                row.Parent,
                NameOf(row.Conversation.Title, summary),
                row.Conversation.CreatedAt,
                answering ? await AnsweredQuestionsAsync(id, cancellationToken).ConfigureAwait(false) : questions.GetValueOrDefault(id),
                summarized.ContainsKey(id),
                answering)
            {
                ContentName = NameOf(row.Conversation.Title, summary) ?? ConversationNames.Of(null, row.Quote, row.FirstQuestion),
                Title = row.Conversation.Title,

                // A branch deleted since is no one's to tick: it does not hold the summary back (S6).
                SummaryBranches = [.. summary?.CoveredBranches.Where(existing.Contains) ?? []],
            });
        }

        var conversationOf = summarized.Values.ToDictionary(e => e.Node.Id, e => e.Node.Conversation);
        return new ShareSource(
            offered,
            [.. linked.Where(l => conversationOf.ContainsKey(l.NodeA) && conversationOf.ContainsKey(l.NodeB))
                .Select(l => new ExchangeLink(conversationOf[l.NodeA], conversationOf[l.NodeB]))]);
    }

    public async Task<ShareSaved> SaveAsync(ExchangeDocument document, ExportDestination destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destination);
        using var write = _writes.Begin(cancellationToken);
        try
        {
            // The bytes read back are the bytes written. A refusal never stops the save: the page is the share's first use.
            var encoded = page.Encode(document);
            var back = page.ReadBack(encoded);
            var mode = await writer.WriteAsync(destination, encoded, write.Token).ConfigureAwait(false);
            LogShared(logger, document.Kind, document.Conversations.Count, mode);
            if (back?.Refusal is { } refusal)
            {
                LogNotReadBack(logger, refusal, back.Reason ?? "no reason given");
            }

            return new ShareSaved(mode, back?.Refusal);
        }
        catch (OperationCanceledException ex) when (write.StoppedByExit(ex, cancellationToken) is { } stopped)
        {
            throw stopped;
        }
    }

    /// <summary>
    /// The name that leaves: the summary's, as the Mindweave page shows it, else the title. Never the quote or the first
    /// question the app shows for a conversation without a title: both are message text (§6.6, points 1 and 2). While the
    /// summary stays home, the title alone (<see cref="ShareableConversation.NameWith"/>).
    /// </summary>
    private static string? NameOf(string? title, SummaryEntry? summary) =>
        summary is not null ? SummaryRules.ShortTitleOf(summary.Current.Title, summary.Current.ShortTitle) : title;

    /// <summary>
    /// Questions with a finished answer, where the last answer is still being generated (§9: up to the last finished
    /// answer). Only their number is kept.
    /// </summary>
    private async Task<int> AnsweredQuestionsAsync(ConversationId id, CancellationToken cancellationToken)
    {
        var messages = await conversations.GetMessagesAsync(id, cancellationToken).ConfigureAwait(false);
        var lastFinished = messages.LastOrDefault(m => m.Role == MessageRole.Assistant && m.IsFinished);
        return lastFinished is null ? 0 : messages.Count(m => m.Role == MessageRole.User && m.Seq < lastFinished.Seq);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The share was saved, but the app's own reader refuses it ({Refusal}): {Reason}")]
    private static partial void LogNotReadBack(ILogger logger, ImportRefusal refusal, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Saved a share ({Kind}) of {Conversations} conversations ({Mode})")]
    private static partial void LogShared(ILogger logger, string kind, int conversations, ExportWriteMode mode);
}
