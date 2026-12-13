using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Models;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Several connections and the current model (requirements §10.11.2, design ask-anywhere.md "Several connections and local
/// models", acceptance scenarios 1–4 and 11).
/// </summary>
public class ModelConnectionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ModelSettingsInput Input(string baseUrl, string model, string? key = null, string name = "") => new(name, baseUrl, model, key);

    [Fact]
    public async Task The_existing_configuration_is_the_first_connection_and_still_the_current_model()
    {
        await using var h = await ChatHarness.StartAsync();
        var before = (await h.Models.GetAsync(Ct))!;

        var all = await h.Models.ListAsync(Ct);

        Assert.Equal(before, Assert.Single(all));
        Assert.Equal(before.ModelConfigId, (await h.Models.GetActiveSnapshotAsync(Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task A_second_connection_with_its_own_key_and_two_models_is_listed_by_connection()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;

        var (one, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "big", "sk-other", "Other"), ModelTarget.NewConnection, Ct);
        var (two, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "small"), ModelTarget.NewModel(one.ConnectionId), Ct);

        var all = await h.Models.ListAsync(Ct);
        Assert.Equal([first.ModelConfigId, one.ModelConfigId, two.ModelConfigId], all.Select(m => m.ModelConfigId));
        Assert.Equal(one.ConnectionId, two.ConnectionId);
        Assert.Equal(one.CredentialRef, two.CredentialRef);
        Assert.NotEqual(first.CredentialRef, one.CredentialRef);
        Assert.Equal("sk-other", h.Credentials.Items[one.CredentialRef]);
        Assert.Equal(2, h.Credentials.Items.Count);

        // Adding models leaves the current model alone.
        Assert.Equal(first.ModelConfigId, (await h.Models.GetAsync(Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task A_model_name_appears_once_per_connection()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;

        var error = await Assert.ThrowsAsync<ModelSettingsException>(() =>
            h.Models.SaveAsync(Input(first.BaseUrl, first.Model), ModelTarget.NewModel(first.ConnectionId), Ct));

        Assert.Equal(ModelSettingsProblem.DuplicateModel, error.Problem);
        Assert.Single(await h.Models.ListAsync(Ct));
    }

    [Fact]
    public async Task Editing_a_connection_from_one_of_its_models_changes_it_for_all_of_them()
    {
        await using var h = await ChatHarness.StartAsync();
        var (one, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "big", "sk-other", "Other"), ModelTarget.NewConnection, Ct);
        var (two, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "small"), ModelTarget.NewModel(one.ConnectionId), Ct);

        await h.Models.SaveAsync(Input("https://other.example/v2", "small", "sk-newer", "Renamed"), ModelTarget.Existing(two), Ct);

        var big = (await h.Models.ListAsync(Ct)).Single(m => m.ModelConfigId == one.ModelConfigId);
        Assert.Equal(("Renamed", "https://other.example/v2"), (big.ConnectionName, big.BaseUrl));
        Assert.Equal("sk-newer", h.Credentials.Items[big.CredentialRef]);
    }

    [Fact]
    public async Task Switching_the_current_model_sends_new_questions_to_it_in_every_conversation()
    {
        await using var h = await ChatHarness.StartAsync();
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);
        var changes = 0;
        h.Models.Changed += (_, _) => changes++;

        await h.Models.SetCurrentAsync(other.ModelConfigId, Ct);

        Assert.Equal(1, changes);
        Assert.True(await h.Models.ActiveModelHasAsync(ModelCapability.Streaming, Ct));
        var first = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(first.Answer!.Value);
        var second = await h.Conversations.StartAsync(h.Workspace, "蒸汽机呢？", Ct);
        await h.WaitForAnswerAsync(second.Answer!.Value);
        var answers = h.Client.Requests.Where(Testing.FakeChatClient.IsAnswer).ToList();
        Assert.Equal(2, answers.Count);
        Assert.All(answers, r => Assert.Equal(("other-model", "https://other.example/v1"), (r.Model.Model, r.Model.BaseUrl)));
        Assert.Contains(("https://other.example/v1", "sk-other"), h.Client.KeysSent);
    }

    [Fact]
    public async Task An_answer_streaming_while_the_model_is_switched_finishes_on_its_old_model()
    {
        await using var h = await ChatHarness.StartAsync();
        var old = (await h.Models.GetAsync(Ct))!;
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);
        var held = h.Client.Hold("蒸汽");
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5), Ct);

        await h.Models.SetCurrentAsync(other.ModelConfigId, Ct);
        held.Finish();
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        var answer = Assert.Single(h.Client.Requests, Testing.FakeChatClient.IsAnswer);
        Assert.Equal(old.Model, answer.Model.Model);
        Assert.Equal(old.Model, (await h.Models.AnsweredByAsync([sent.Answer!.Value], Ct))[sent.Answer!.Value].Model);
    }

    [Fact]
    public async Task The_model_that_answered_is_named_with_its_connection_even_after_the_connection_is_removed()
    {
        await using var h = await ChatHarness.StartAsync();
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other", "Other"), ModelTarget.NewConnection, Ct);
        await h.Models.SetCurrentAsync(other.ModelConfigId, Ct);
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation); // The title is asked with the same key; removing would stop it.
        var answer = sent.Answer!.Value;

        Assert.Equal(new AnsweringModel("other-model", "Other", "other.example"), (await h.Models.AnsweredByAsync([answer], Ct))[answer]);

        var first = (await h.Models.ListAsync(Ct))[0];
        await h.Models.SetCurrentAsync(first.ModelConfigId, Ct);
        var removal = await h.Models.RemoveConnectionAsync(other.ConnectionId, stopRequests: false, Ct);

        Assert.Equal(ConnectionRemovalOutcome.Removed, removal.Outcome);
        Assert.Equal(new AnsweringModel("other-model", null, "other.example"), (await h.Models.AnsweredByAsync([answer], Ct))[answer]);
    }

    [Fact]
    public async Task Removing_a_connection_deletes_its_key_and_its_models()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);
        await h.Models.SaveAsync(Input("https://other.example/v1", "second"), ModelTarget.NewModel(other.ConnectionId), Ct);
        var changes = 0;
        h.Models.Changed += (_, _) => changes++;

        var removal = await h.Models.RemoveConnectionAsync(other.ConnectionId, stopRequests: false, Ct);

        Assert.Equal(ConnectionRemovalOutcome.Removed, removal.Outcome);
        Assert.Equal(1, changes);
        Assert.Equal(first, Assert.Single(await h.Models.ListAsync(Ct)));
        Assert.False(h.Credentials.Items.ContainsKey(other.CredentialRef));
        Assert.Equal(first, await h.Models.GetAsync(Ct));
    }

    [Fact]
    public async Task The_connection_of_the_current_model_is_removed_only_after_another_is_chosen()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);

        var refused = await h.Models.RemoveConnectionAsync(first.ConnectionId, stopRequests: false, Ct);

        Assert.Equal(ConnectionRemovalOutcome.HoldsCurrentModel, refused.Outcome);
        Assert.Equal(2, (await h.Models.ListAsync(Ct)).Count);
        Assert.True(h.Credentials.Items.ContainsKey(first.CredentialRef));

        await h.Models.SetCurrentAsync(other.ModelConfigId, Ct);
        Assert.Equal(ConnectionRemovalOutcome.Removed, (await h.Models.RemoveConnectionAsync(first.ConnectionId, stopRequests: false, Ct)).Outcome);
        Assert.Equal(other.ModelConfigId, (await h.Models.GetAsync(Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task The_last_connection_can_be_removed_and_then_nothing_is_configured()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;

        var removal = await h.Models.RemoveConnectionAsync(first.ConnectionId, stopRequests: false, Ct);

        Assert.Equal(ConnectionRemovalOutcome.Removed, removal.Outcome);
        Assert.Empty(await h.Models.ListAsync(Ct));
        Assert.Null(await h.Models.GetAsync(Ct));
        Assert.Null(await h.Models.GetActiveSnapshotAsync(Ct));
        Assert.Empty(h.Credentials.Items);

        // A new connection then becomes the current model, as the first one did.
        var (again, _) = await h.Models.SaveAsync(Input("https://again.example/v1", "m", "sk-again"), ModelTarget.NewConnection, Ct);
        Assert.Equal(again.ModelConfigId, (await h.Models.GetAsync(Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task A_connection_whose_key_is_in_use_is_removed_only_when_its_requests_may_be_stopped()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);
        await h.Models.SetCurrentAsync(other.ModelConfigId, Ct);
        var held = h.Client.Hold("蒸汽");
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5), Ct);
        await h.Models.SetCurrentAsync(first.ModelConfigId, Ct);

        var asked = await h.Models.RemoveConnectionAsync(other.ConnectionId, stopRequests: false, Ct);

        Assert.Equal(new ConnectionRemoval(ConnectionRemovalOutcome.KeyInUse, 1), asked);
        Assert.True(h.Credentials.Items.ContainsKey(other.CredentialRef));

        var removed = await h.Models.RemoveConnectionAsync(other.ConnectionId, stopRequests: true, Ct);

        Assert.Equal(ConnectionRemovalOutcome.Removed, removed.Outcome);
        Assert.False(h.Credentials.Items.ContainsKey(other.CredentialRef));
        Assert.False(h.Conversations.HasUnfinishedAnswer(sent.Conversation));
    }

    [Fact]
    public async Task One_model_of_a_connection_is_removed_alone_but_not_its_last_or_the_current_one()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;
        var (second, _) = await h.Models.SaveAsync(Input(first.BaseUrl, "second"), ModelTarget.NewModel(first.ConnectionId), Ct);

        Assert.Equal(ConnectionRemovalOutcome.HoldsCurrentModel, (await h.Models.RemoveModelAsync(first.ModelConfigId, Ct)).Outcome);
        Assert.Equal(ConnectionRemovalOutcome.Removed, (await h.Models.RemoveModelAsync(second.ModelConfigId, Ct)).Outcome);
        Assert.Equal(first, Assert.Single(await h.Models.ListAsync(Ct)));
        Assert.True(h.Credentials.Items.ContainsKey(first.CredentialRef));

        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "only", "sk-other"), ModelTarget.NewConnection, Ct);
        Assert.Equal(ConnectionRemovalOutcome.LastModel, (await h.Models.RemoveModelAsync(other.ModelConfigId, Ct)).Outcome);
    }

    [Fact]
    public async Task Fetching_and_testing_use_the_key_of_the_connection_being_edited()
    {
        await using var h = await ChatHarness.StartAsync();
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);

        await h.Models.DiscoverModelsAsync(other.ConnectionId, "https://other.example/v1", null, Ct);
        await h.Models.TestAsync(other.ConnectionId, "https://other.example/v1", "other-model", null, Ct);

        Assert.All(h.Client.KeysSent, sent => Assert.Equal(("https://other.example/v1", "sk-other"), sent));
        Assert.True(await h.Models.SavedKeyExistsAsync(other.ConnectionId, Ct));

        // A new connection has no saved key, whatever the current model's is.
        var error = await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.DiscoverModelsAsync(null, "https://fake.example/v1", null, Ct));
        Assert.Equal(ModelSettingsProblem.MissingKey, error.Problem);
    }

    [Fact]
    public async Task A_replaced_key_of_any_connection_is_cleaned_up_and_live_keys_of_all_connections_stay()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;
        var (other, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other"), ModelTarget.NewConnection, Ct);

        var (renewed, _) = await h.Models.SaveAsync(Input("https://other.example/v1", "other-model", "sk-other-2"), ModelTarget.Existing(other), Ct);

        Assert.False(h.Credentials.Items.ContainsKey(other.CredentialRef));
        Assert.Equal("sk-other-2", h.Credentials.Items[renewed.CredentialRef]);
        Assert.True(h.Credentials.Items.ContainsKey(first.CredentialRef));
        Assert.Empty(await h.Settings.RetiredCredentialRefsAsync(Ct));
    }

    [Fact]
    public async Task Choosing_a_model_that_does_not_exist_changes_nothing()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = (await h.Models.GetAsync(Ct))!;

        await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetCurrentAsync("gone", Ct));

        Assert.Equal(first, await h.Models.GetAsync(Ct));
    }

    /// <summary>Step 3: a connection speaks Messages; its models share the protocol, and tasks freeze it.</summary>
    [Fact]
    public async Task A_connection_that_speaks_messages_keeps_its_protocol_for_every_model_and_task()
    {
        await using var h = await ChatHarness.StartAsync();
        var (claude, _) = await h.Models.SaveAsync(new ModelSettingsInput("Anthropic", "https://api.anthropic.com/v1", "claude-opus-5-5", "sk-ant") { Protocol = ChatProtocol.Messages }, ModelTarget.NewConnection, Ct);
        var (second, _) = await h.Models.SaveAsync(new ModelSettingsInput("Anthropic", "https://api.anthropic.com/v1", "claude-haiku-5-5", null) { Protocol = ChatProtocol.Messages }, ModelTarget.NewModel(claude.ConnectionId), Ct);
        await h.Models.SetCurrentAsync(second.ModelConfigId, Ct);

        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        Assert.All((await h.Models.ListAsync(Ct)).Where(m => m.ConnectionId == claude.ConnectionId), m => Assert.Equal(ChatProtocol.Messages, m.Protocol));
        Assert.Equal(ChatProtocol.Messages, Assert.Single(h.Client.Requests, Testing.FakeChatClient.IsAnswer).Model.Protocol);
        Assert.Equal(ChatProtocol.Messages, (await h.Models.GetActiveSnapshotAsync(Ct))!.Protocol);
    }

    /// <summary>Caching step 3: the lifetime belongs to the connection, its models share it, and a task freezes it.</summary>
    [Fact]
    public async Task The_cache_lifetime_is_saved_with_the_connection_and_frozen_into_its_tasks()
    {
        await using var h = await ChatHarness.StartAsync();
        var (claude, _) = await h.Models.SaveAsync(new ModelSettingsInput("Anthropic", "https://api.anthropic.com/v1", "claude-opus-5-5", "sk-ant") { Protocol = ChatProtocol.Messages }, ModelTarget.NewConnection, Ct);
        Assert.Equal(CacheLifetime.OneHour, claude.CacheLifetime);
        var (second, _) = await h.Models.SaveAsync(
            new ModelSettingsInput("Anthropic", "https://api.anthropic.com/v1", "claude-haiku-5-5", null) { Protocol = ChatProtocol.Messages, CacheLifetime = CacheLifetime.FiveMinutes },
            ModelTarget.NewModel(claude.ConnectionId),
            Ct);
        await h.Models.SetCurrentAsync(claude.ModelConfigId, Ct);

        Assert.All((await h.Models.ListAsync(Ct)).Where(m => m.ConnectionId == claude.ConnectionId), m => Assert.Equal(CacheLifetime.FiveMinutes, m.CacheLifetime));
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Equal(CacheLifetime.FiveMinutes, Assert.Single(h.Client.Requests, Testing.FakeChatClient.IsAnswer).Model.CacheLifetime);
        _ = second;
    }
}
