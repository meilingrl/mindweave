using System.Text.Json;
using Mindweave.Application.Exchange;
using Mindweave.Application.Import;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Storage;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Import;
using Mindweave.Infrastructure.ManualBackup;
using Mindweave.Infrastructure.Share;

namespace Mindweave.Infrastructure.Tests.ManualBackup;

/// <summary>The document of kind device, built from stored records (docs/design/sharing-backup.md §1): the one place that decides.</summary>
public sealed class ManualBackupDocumentTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_received_conversation_says_so_and_what_stays_home_is_not_in_the_document()
    {
        var workspace = new Workspace(WorkspaceId.New(), WorkspaceName.FromStored("Trains"), At);
        var conversation = new Conversation(ConversationId.New(), workspace.Id, "A title the user wrote", TitleSource.Manual, At, At) { IsImported = true };
        var question = new Message(MessageId.New(), conversation.Id, 0, MessageRole.User, [new TextBlock("A question?")], MessageState.Complete, 0, null, null, null, At, null);
        var failed = new Message(MessageId.New(), conversation.Id, 1, MessageRole.Assistant, [new TextBlock("")], MessageState.Failed, 1, null,
            GenerationErrorKind.Network, "PLANTEDDETAIL connecting to https://planted.example/v1", At, At.AddSeconds(2));
        var answer = new Message(MessageId.New(), conversation.Id, 2, MessageRole.Assistant, [new TextBlock("An answer.")], MessageState.Complete, 1, failed.Id, null, null, At, At.AddSeconds(5));
        var run = new RunRecord(answer.Id, [new RunStepRecord(GenerationTaskId.New(), 0, RunStepKind.Model, RunStepState.Completed, At, At.AddSeconds(1), AiRequestId: Guid.CreateVersion7(), ErrorDetail: "PLANTEDSTEPDETAIL") { Target = "PLANTEDHOST.example" }], null);

        var node = SummaryNodeId.New();
        SummaryVersion Version(int seq, string body) => new(SummaryVersionId.New(), node, seq, "Title " + seq, body, 2, SummaryOrigin.Generated, null, null, "summary-model", At.AddMinutes(seq));
        var (older, current, candidate) = (Version(1, "The older body"), Version(2, "The current body"), Version(3, "PLANTEDCANDIDATE body"));
        var summary = new SummaryDetail(
            new SummaryNode(node, workspace.Id, conversation.Id, current.Id, candidate.Id, "Base", "Trains", NameSource.Manual, At, At),
            [older, current, candidate],
            new Dictionary<SummaryVersionId, SummaryReadState> { [older.Id] = new(older.Id, ReadSource.Manual, 0.5, "PLANTEDLOCATOR") },
            new SummaryEditDraft(node, current.Id, "PLANTEDEDITDRAFT", "PLANTEDEDITDRAFT body", At),
            2,
            false);
        var contents = new ManualBackupContents(
            workspace,
            [new ManualBackupConversation(new ConversationSummary(conversation, "A question?", MessageState.Complete), [question, failed, answer], null, summary,
                new Dictionary<MessageId, RunRecord> { [answer.Id] = run }, new Dictionary<MessageId, string> { [answer.Id] = "answer-model" }, new ImportMark("The share's title", At))],
            [],
            new Dictionary<ResourceId, StoredResource>(),
            new Dictionary<ResourceId, StoredDerivative>());

        var document = ManualBackupDocument.Build(contents, At, "0.7.0");
        var json = SharePage.Data(document);

        Assert.DoesNotContain("PLANTED", json, StringComparison.Ordinal);
        Assert.DoesNotContain("planted.example", json, StringComparison.Ordinal);
        Assert.DoesNotContain(candidate.Id.ToString(), json, StringComparison.Ordinal);
        Assert.DoesNotContain(run.Steps[0].AiRequestId!.Value.ToString(), json, StringComparison.Ordinal);
        using var parsed = JsonDocument.Parse(json);
        var stored = parsed.RootElement.GetProperty("conversations")[0];
        Assert.Equal("A title the user wrote", stored.GetProperty("name").GetString());
        Assert.True(stored.GetProperty("title_by_user").GetBoolean());
        Assert.Equal("The share's title", stored.GetProperty("received").GetProperty("title").GetString());
        var messages = stored.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal([0, 1, 2], messages.Select(m => m.GetProperty("seq").GetInt32()));
        Assert.Equal(("network", failed.Id.ToString(), "answer-model"), (messages[1].GetProperty("error").GetString(), messages[2].GetProperty("supersedes").GetString(), messages[2].GetProperty("model").GetString()));
        Assert.Equal("completed", messages[2].GetProperty("run").GetProperty("steps")[0].GetProperty("state").GetString());
        var history = stored.GetProperty("summary_history");
        Assert.Equal(("Trains", "manual", current.Id.ToString()), (history.GetProperty("name").GetString(), history.GetProperty("name_source").GetString(), history.GetProperty("current").GetString()));
        var versions = history.GetProperty("versions").EnumerateArray().ToList();
        Assert.Equal(["The older body", "The current body"], versions.Select(v => v.GetProperty("body").GetString()));
        Assert.Equal("manual", versions[0].GetProperty("read").GetString());
        Assert.False(versions[1].TryGetProperty("read", out _));
        Assert.Equal("summary-model", versions[1].GetProperty("model").GetString());
    }

    /// <summary>
    /// Every name the format chooses from, at its version (health check 1.0, C4-1; health 1.0 P2-3): the stored values, named by
    /// their code names (docs/design/sharing-backup.md), a citation's kind, a message's role and state as a share writes them,
    /// and a document's kind. A reader refuses a name it does not know as made by a newer Mindweave (architecture §16.2), so a
    /// member added, renamed or dropped fails here until its name is written down on purpose. A name added stays within the
    /// version; a change an older reader would read wrongly raises <see cref="ExchangeDocument.Version"/>, and this list is then
    /// the next version's. A rename keeps its old name by a special case in <see cref="SharePage.Name{T}"/>. Every name has the
    /// form a reader tells a newer Mindweave's name by (<see cref="ExchangeJson.IsName"/>); a string of another form is damage.
    /// </summary>
    [Fact]
    public void Stored_values_have_fixed_names_in_the_format()
    {
        Assert.Equal(1, ExchangeDocument.Version);
        var names = new List<string>();
        void Pinned<T>(params string[] expected)
            where T : struct, Enum
        {
            Assert.Equal(expected.Order(StringComparer.Ordinal), Enum.GetValues<T>().Select(SharePage.Name).Order(StringComparer.Ordinal));
            names.AddRange(expected);
        }

        Pinned<GenerationErrorKind>(
            "unauthorized", "quota_or_rate_limited", "context_too_long", "server_error", "network", "timeout", "invalid_response",
            "credential_unavailable", "not_configured", "storage_unavailable", "compression_failed", "output_limit", "content_filtered", "model_not_found");
        Pinned<RunLimit>("model_requests", "tool_calls", "duration", "tokens");
        Pinned<NameSource>("base", "auto", "manual");
        Pinned<SummaryOrigin>("generated", "edited");
        Pinned<ReadSource>("progress", "manual", "edit");
        Pinned<ResourceOrigin>("paste", "file", "image", "tool", "web", "mcp", "capture");
        Pinned<ResourceProvenance>("user", "workspace", "external");
        Pinned<RunStepKind>("model", "tool");
        Pinned<RunStepState>("running", "completed", "failed", "stopped", "denied", "awaiting_approval", "unknown");
        Pinned<ToolRisk>("local_read", "network_read", "side_effect");
        Pinned<Approval>("not_needed", "pending", "approved", "denied");
        Pinned<ToolResultStatus>("succeeded", "failed", "denied", "skipped");
        Pinned<ToolFindingKind>("summary", "resource_part", "web_source");
        Pinned<SummaryLinkOrigin>("user", "confirmed", "recommended");
        Assert.Equal(62, names.Count);

        // A citation's kind has its own map (not derived from the member's name); listed here so every name is in one place.
        string[] citations = ["web", "attachment", "material", "summary"];
        Assert.Equal(citations, new[] { CitationKind.Web, CitationKind.Attachment, CitationKind.Material, CitationKind.Summary }.Select(SharePage.KindOf));
        Assert.Equal(4, Enum.GetValues<CitationKind>().Length);

        // A message's role and state as a share writes them, member by member (an answer not finished is written as failed): a
        // member the writer does not name would fall to its last arm, written as an answer or as failed.
        (MessageRole Role, string Name)[] roles = [(MessageRole.User, "question"), (MessageRole.Assistant, "answer")];
        (MessageState State, string Name)[] states =
        [
            (MessageState.Complete, "complete"), (MessageState.Pending, "failed"), (MessageState.Streaming, "failed"), (MessageState.Stopped, "stopped"),
            (MessageState.Failed, "failed"), (MessageState.Interrupted, "interrupted"), (MessageState.Cancelled, "cancelled"),
        ];
        Assert.Equal(Enum.GetValues<MessageRole>(), roles.Select(r => r.Role).Order());
        Assert.Equal(Enum.GetValues<MessageState>(), states.Select(s => s.State).Order());
        var messages = roles.Select(r => (r.Role, State: MessageState.Complete)).Concat(states.Select(s => (Role: MessageRole.Assistant, s.State)))
            .Select((m, i) => new ExchangeMessage(MessageId.New(), i, m.Role, At, m.State, "A text."));
        var conversation = new ExchangeConversation(ConversationId.New(), null, "Trains", At, 1, false) { Content = new ExchangeContent([.. messages], null, null) };
        using var share = JsonDocument.Parse(SharePage.Data(new ExchangeDocument(ExchangeDocument.ContentKind, "Trains", At, "1.0.0", [conversation], [])));
        var written = share.RootElement.GetProperty("conversations")[0].GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(roles.Select(r => r.Name), written.Take(roles.Length).Select(m => m.GetProperty("role").GetString()));
        Assert.Equal(states.Select(s => s.Name), written.Skip(roles.Length).Select(m => m.GetProperty("state").GetString()));

        // A document's kind: every kind the format declares, so a new one is written down here too.
        string[] kinds = ["content", "device", "structure"];
        Assert.Equal(
            kinds,
            typeof(ExchangeDocument).GetFields().Where(f => f.IsLiteral && f.Name.EndsWith("Kind", StringComparison.Ordinal)).Select(f => (string)f.GetRawConstantValue()!).Order(StringComparer.Ordinal));

        Assert.All<string>([.. names, .. citations, .. roles.Select(r => r.Name), .. states.Select(s => s.Name), .. kinds], name => Assert.True(ExchangeJson.IsName(name), name));
    }

    /// <summary>
    /// Each kind of block has its own form in the format, named by its type in a name's form, at the format's version: a new
    /// kind must be given a form and a name here before a backup can hold it. A reader from before it refuses such a backup as
    /// made by a newer Mindweave (architecture §16.2), so a new kind stays within the version unless an older reader would read
    /// it wrongly.
    /// </summary>
    [Fact]
    public void Every_kind_of_block_has_a_form()
    {
        Assert.Equal(1, ExchangeDocument.Version);
        (ContentBlock Block, string Type)[] forms =
        [
            (new TextBlock("A text."), "text"),
            (new AttachmentBlock(ResourceId.New(), "plan.pdf", "application/pdf", 1, null), "attachment"),
            (new AbsentAttachmentBlock(null), "absent_attachment"),
            (new ToolCallBlock("call", "search", "{}", ToolRisk.LocalRead, "A search."), "tool_call"),
            (new ToolResultBlock("call", ToolResultStatus.Succeeded, "A result.", null, null), "tool_result"),
            (new ActivityCountBlock(0, 0, 0, 0, 0), "activity"),
            (new CitationBlock(1, "A page", null, null, null, 0, 1), "citation"),
            (new QuoteBlock(1, "A quote.", null), "quote"),
        ];
        var kinds = typeof(ContentBlock).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(ContentBlock)) && !t.IsAbstract).Select(t => t.Name).Order();
        Assert.Equal(forms.Select(f => f.Block.GetType().Name).Order(), kinds);
        Assert.All(forms, f => Assert.True(ExchangeJson.IsName(f.Type), f.Type));

        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            ManualBackupJson.Write(json, new ExchangeStoredMessage([.. forms.Select(f => f.Block)], At));
            json.WriteEndObject();
        }

        using var written = JsonDocument.Parse(stream.ToArray());
        Assert.Equal(forms.Select(f => f.Type), written.RootElement.GetProperty("blocks").EnumerateArray().Select(b => b.GetProperty("type").GetString()));
    }
}
