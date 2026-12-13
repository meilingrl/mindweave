using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// A local server and the model for background work (requirements §10.11.2, items 3–5; design ask-anywhere.md, "Several
/// connections and local models", acceptance scenarios 5–7; architecture §7.5).
/// </summary>
public class ModelRolesTests
{
    private const string Local = "http://localhost:11434/v1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<ModelSettings> AddLocalAsync(ChatHarness h, string model = "qwen3:8b", int? window = null) =>
        (await h.Models.SaveAsync(new ModelSettingsInput("Ollama", Local, model, null, window), ModelTarget.NewConnection, Ct)).Saved;

    [Fact]
    public async Task A_server_on_this_machine_is_saved_listed_and_asked_without_a_key()
    {
        await using var h = await ChatHarness.StartAsync();

        var models = await h.Models.DiscoverModelsAsync(null, Local, null, Ct);
        var local = await AddLocalAsync(h);
        await h.Models.SetCurrentAsync(local.ModelConfigId, Ct);
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        Assert.Equal(string.Empty, local.CredentialRef);
        Assert.NotNull(await h.Models.GetActiveSnapshotAsync(Ct));
        Assert.Equal((Local, string.Empty), h.Client.KeysSent.First());
        Assert.Contains((Local, string.Empty), h.Client.KeysSent.Skip(1));
        Assert.DoesNotContain(h.Credentials.Items.Keys, k => k.StartsWith(local.ConnectionId, StringComparison.Ordinal));
        Assert.NotEmpty(models);
    }

    [Fact]
    public async Task A_server_elsewhere_still_needs_its_key()
    {
        await using var h = await ChatHarness.StartAsync();

        var error = await Assert.ThrowsAsync<ModelSettingsException>(() =>
            h.Models.SaveAsync(new ModelSettingsInput("Remote", "https://remote.example/v1", "m", null), ModelTarget.NewConnection, Ct));

        Assert.Equal(ModelSettingsProblem.MissingKey, error.Problem);
    }

    [Fact]
    public async Task A_key_given_to_a_local_server_is_kept_and_sent()
    {
        await using var h = await ChatHarness.StartAsync();

        var (local, _) = await h.Models.SaveAsync(new ModelSettingsInput("LM", "http://127.0.0.1:1234/v1", "m", "lm-key"), ModelTarget.NewConnection, Ct);
        await h.Models.DiscoverModelsAsync(local.ConnectionId, "http://127.0.0.1:1234/v1", null, Ct);

        Assert.Equal("lm-key", h.Credentials.Items[local.CredentialRef]);
        Assert.Equal(("http://127.0.0.1:1234/v1", "lm-key"), h.Client.KeysSent.Last());
    }

    /// <summary>Scenario 6: the server is not running; the answer fails with its reason and nothing else is asked.</summary>
    [Fact]
    public async Task When_the_local_server_cannot_be_reached_the_answer_fails_and_no_other_model_is_used()
    {
        await using var h = await ChatHarness.StartAsync();
        var local = await AddLocalAsync(h);
        await h.Models.SetCurrentAsync(local.ModelConfigId, Ct);
        h.Client.Fail(GenerationErrorKind.Network, "Connection refused (localhost:11434)");

        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, m => m.IsFinished);

        Assert.Equal((MessageState.Failed, GenerationErrorKind.Network), (answer.State, answer.ErrorKind));
        Assert.All(h.Client.Requests.Where(FakeChatClient.IsAnswer), r => Assert.Equal(Local, r.Model.BaseUrl));
    }

    [Fact]
    public async Task The_model_for_background_work_is_the_current_model_until_one_is_chosen()
    {
        await using var h = await ChatHarness.StartAsync();
        var current = (await h.Models.GetAsync(Ct))!;

        Assert.Null(await h.Models.GetBackgroundAsync(Ct));
        Assert.Equal(current.ModelConfigId, (await h.Models.GetSnapshotAsync(ModelRole.Background, Ct))!.ModelConfigId);

        var local = await AddLocalAsync(h);
        await h.Models.SetBackgroundAsync(local.ModelConfigId, Ct);

        Assert.Equal(local.ModelConfigId, (await h.Models.GetBackgroundAsync(Ct))!.ModelConfigId);
        Assert.Equal(local.ModelConfigId, (await h.Models.GetSnapshotAsync(ModelRole.Background, Ct))!.ModelConfigId);
        Assert.Equal(current.ModelConfigId, (await h.Models.GetSnapshotAsync(ModelRole.Current, Ct))!.ModelConfigId);

        await h.Models.SetBackgroundAsync(null, Ct);
        Assert.Null(await h.Models.GetBackgroundAsync(Ct));
    }

    /// <summary>Scenario 7: the title of a new conversation comes from the background model; the statistics tell them apart.</summary>
    [Fact]
    public async Task A_title_is_written_by_the_background_model_and_the_answer_by_the_current_one()
    {
        await using var h = await ChatHarness.StartAsync();
        var local = await AddLocalAsync(h);
        await h.Models.SetBackgroundAsync(local.ModelConfigId, Ct);

        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);

        Assert.Equal("fake-model", Assert.Single(h.Client.Requests, FakeChatClient.IsAnswer).Model.Model);
        Assert.Equal(("qwen3:8b", Local), Assert.Single(h.Client.Requests, FakeChatClient.IsTitle).Model is var m ? (m.Model, m.BaseUrl) : default);
        IReadOnlyList<UsageRow> rows = [];
        await ChatHarness.UntilAsync(async () => (rows = (await h.StatisticsStore.UsageByDayAsync(null, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow.AddDays(1), TimeZoneInfo.Utc, Ct)).Rows).Count >= 2);
        Assert.Contains(rows, r => r.Model == "qwen3:8b" && r.Kind == "title");
        Assert.Contains(rows, r => r.Model == "fake-model" && r.Kind == "answer");
    }

    /// <summary>Nothing switches on its own: a background model that cannot be reached fails the title, and only it.</summary>
    [Fact]
    public async Task A_background_model_that_fails_fails_its_task_and_nothing_switches()
    {
        await using var h = await ChatHarness.StartAsync();
        var local = await AddLocalAsync(h);
        await h.Models.SetBackgroundAsync(local.ModelConfigId, Ct);
        h.Client.Titles.FailNext(GenerationErrorKind.Network);

        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);

        var titles = h.Client.Requests.Where(FakeChatClient.IsTitle).ToList();
        Assert.All(titles, r => Assert.Equal(Local, r.Model.BaseUrl));
        Assert.Equal(local.ModelConfigId, (await h.Models.GetBackgroundAsync(Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task Removing_the_background_models_connection_returns_the_setting_to_the_current_model()
    {
        await using var h = await ChatHarness.StartAsync();
        var local = await AddLocalAsync(h);
        await h.Models.SetBackgroundAsync(local.ModelConfigId, Ct);

        await h.Models.RemoveConnectionAsync(local.ConnectionId, stopRequests: false, Ct);

        Assert.Null(await h.Models.GetBackgroundAsync(Ct));
        Assert.Equal((await h.Models.GetAsync(Ct))!.ModelConfigId, (await h.Models.GetSnapshotAsync(ModelRole.Background, Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task Choosing_a_model_that_is_not_saved_for_background_work_changes_nothing()
    {
        await using var h = await ChatHarness.StartAsync();

        await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetBackgroundAsync("gone", Ct));

        Assert.Null(await h.Models.GetBackgroundAsync(Ct));
    }

    /// <summary>Compression of older context is background work too; the answer itself stays with the current model.</summary>
    [Fact]
    public async Task Older_context_is_compressed_by_the_background_model()
    {
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", ContextWindowTokens: 12_000));
        var local = await AddLocalAsync(h, window: 128_000);
        await h.Models.SetBackgroundAsync(local.ModelConfigId, Ct);
        h.Client.Reply(new string('史', 1_000));
        var sent = await h.Conversations.StartAsync(h.Workspace, "问题 0", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        for (var i = 1; i < 6; i++)
        {
            h.Client.Reply(new string('史', 1_000));
            await h.AskAsync(sent.Conversation, $"问题 {i}");
        }

        var last = await h.AskAsync(sent.Conversation, "最后的问题" + new string('补', 800));

        var summaries = h.Client.Requests.Where(FakeChatClient.IsSummary).ToList();
        Assert.NotEmpty(summaries);
        Assert.All(summaries, r => Assert.Equal(("qwen3:8b", Local), (r.Model.Model, r.Model.BaseUrl)));
        Assert.Equal("fake-model", h.Client.Requests.Last(FakeChatClient.IsAnswer).Model.Model);
        Assert.Contains((Local, string.Empty), h.Client.KeysSent);
        Assert.Equal("qwen3:8b", Assert.Single(await h.Summaries.ListAsync([sent.Conversation], Ct)).Model);
        var rows = (await h.StatisticsStore.UsageByDayAsync(null, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow.AddDays(1), TimeZoneInfo.Utc, Ct)).Rows;
        Assert.Contains(rows, r => r.Model == "qwen3:8b" && r.Kind == "answer");
        _ = last;
    }

    /// <summary>
    /// The context a local server tells (Ollama's default 4,096) with no output limit set: a question is accepted and answered
    /// (Windows check of 8613ba6, 2026-12-01: every question was refused as too long for the model).
    /// </summary>
    [Fact]
    public async Task A_local_model_with_the_servers_small_context_and_no_output_limit_answers()
    {
        await using var h = await ChatHarness.StartAsync();
        var local = await AddLocalAsync(h, window: 4_096);
        await h.Models.SetCurrentAsync(local.ModelConfigId, Ct);

        var sent = await h.Conversations.StartAsync(h.Workspace, "What is 17 times 23?", Ct);

        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        Assert.Equal(MessageState.Complete, (await h.WaitForAnswerAsync(sent.Answer!.Value)).State);
    }
}
