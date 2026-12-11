using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Models;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The model for search by meaning in 设置 › 模型连接 (requirements §10.11.3, items 1 and 2; design ask-anywhere.md §7): an
/// embedding model is added with its kind, chosen under 语义检索, and one elsewhere is turned on only after the user has seen
/// what will be sent.
/// </summary>
[Collection(Text.LanguageTests.Name)]
public class MeaningSearchUiTests
{
    private const string Local = "http://localhost:11434/v1";

    private static ModelSettingsService Models(DesktopHarness app) => app.Services.GetRequiredService<ModelSettingsService>();

    private static async Task<ModelSettings> AddEmbeddingAsync(DesktopHarness app, string url, string? key) =>
        (await Models(app).SaveAsync(new ModelSettingsInput("Embed", url, "bge-m3", key) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, CancellationToken.None)).Saved;

    [AvaloniaFact]
    public async Task An_embedding_model_added_in_the_form_is_listed_as_one_and_never_offered_for_answers()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await app.OpenModelSettingsAsync();
        var form = settings.Model;
        await settings.Connections!.AddConnectionCommand.ExecuteAsync(null);
        Assert.True(form.CanChooseKind);

        form.BaseUrl = Local;
        form.Model = "bge-m3";
        form.IsEmbeddingKind = true;
        Assert.False(form.ShowsChatFields);
        await form.TestCommand.ExecuteAsync(null);
        Assert.Equal(UiText.TestSucceeded, form.Status);
        Assert.Equal(["OK"], Assert.Single(app.Embeddings.Requests).Texts);
        await form.SaveCommand.ExecuteAsync(null);

        Assert.Equal(UiText.EmbeddingModelSaved, form.Status);
        Assert.False(form.CanChooseKind);
        var saved = (await Models(app).ListAsync(CancellationToken.None)).Single(m => m.Model == "bge-m3");
        Assert.Equal(ModelKind.Embedding, saved.Kind);
        Assert.Equal("fake-model", (await Models(app).GetAsync(CancellationToken.None))!.Model);
        await UiWait.UntilAsync(() => settings.Connections.Connections.Count == 2);
        var listed = settings.Connections.Connections.SelectMany(c => c.Models).Single(m => m.Settings.Model == "bge-m3");
        Assert.Equal((UiText.EmbeddingModelSummary, false), (listed.Summary, listed.CanUse));
        Assert.DoesNotContain(settings.Connections.BackgroundChoices, c => c.ModelConfigId == saved.ModelConfigId);
        Assert.Contains(settings.Connections.EmbeddingChoices, c => c.ModelConfigId == saved.ModelConfigId);

        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await draft.Composer.ModelPicker!.Loaded;
        Assert.DoesNotContain(draft.Composer.ModelPicker.Entries, e => e.Text == "bge-m3");
    }

    [AvaloniaFact]
    public async Task Only_a_model_on_a_Chat_Completions_or_Responses_connection_is_offered_and_a_stored_Messages_one_shows_marked()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var offered = await AddEmbeddingAsync(app, Local, null);
        var (messages, _) = await Models(app).SaveAsync(
            new ModelSettingsInput("Claude", "https://api.anthropic.com", "bge-m3", "sk-ant") { Kind = ModelKind.Embedding, Protocol = ChatProtocol.Messages },
            ModelTarget.NewConnection, CancellationToken.None);
        var settings = await app.OpenModelSettingsAsync();
        var connections = settings.Connections!;

        Assert.Equal([null, offered.ModelConfigId], connections.EmbeddingChoices.Select(c => c.ModelConfigId));

        // Artificial setup: stored directly, as an older version could (Settings no longer offer it).
        await Models(app).SetEmbeddingAsync(messages.ModelConfigId, messages.BaseUrl, CancellationToken.None);
        await UiWait.UntilAsync(() => connections.Embedding?.ModelConfigId == messages.ModelConfigId);

        Assert.Equal(UiText.MeaningSearchOnMessages("Claude", "bge-m3"), connections.Embedding!.Label);
        Assert.Equal([null, offered.ModelConfigId, messages.ModelConfigId], connections.EmbeddingChoices.Select(c => c.ModelConfigId));
        Assert.Equal(messages.ModelConfigId, (await Models(app).GetEmbeddingAsync(CancellationToken.None))!.ModelConfigId);
    }

    [AvaloniaFact]
    public async Task The_model_form_does_not_offer_the_embedding_kind_on_a_Messages_connection()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await app.OpenModelSettingsAsync();
        var form = settings.Model;
        await settings.Connections!.AddConnectionCommand.ExecuteAsync(null);
        form.IsEmbeddingKind = true;
        Assert.True(form.CanChooseEmbeddingKind);

        form.SelectedProtocol = form.Protocols.Single(p => p.Value == ChatProtocol.Messages);

        Assert.Equal((false, ModelKind.Chat), (form.CanChooseEmbeddingKind, form.Kind));
        Assert.Equal(UiText.EmbeddingKindOnMessages, form.EmbeddingKindBlockedReason);
        form.SelectedProtocol = form.Protocols.Single(p => p.Value == ChatProtocol.Responses);
        Assert.Equal((true, null), (form.CanChooseEmbeddingKind, form.EmbeddingKindBlockedReason));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_protocol_picker_does_not_enable_Messages_while_the_connection_holds_an_embedding_model(bool fromChatModel)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 760);
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var chatOnly = (await Models(app).GetAsync(CancellationToken.None))!;
        var embedding = await AddEmbeddingAsync(app, Local, null);
        var (chat, _) = await Models(app).SaveAsync(new ModelSettingsInput("Embed", Local, "qwen3", null), ModelTarget.NewModel(embedding.ConnectionId), CancellationToken.None);
        var settings = await app.OpenModelSettingsAsync();
        var form = settings.Model;

        // The form of the embedding model itself, or of a chat model whose save would carry it along to Messages.
        await form.ShowAsync(ModelTarget.Existing(fromChatModel ? chat : embedding));
        var messages = form.Protocols.Single(p => p.Value == ChatProtocol.Messages);
        Assert.Equal((false, UiText.MessagesOnEmbeddingConnection), (messages.IsEnabled, messages.BlockedReason));

        // The real picker, closed on Chat Completions: Down skips Messages to Responses, and Up skips it back.
        window.UpdateLayout();
        var picker = Find<ComboBox>(window, "ProtocolPicker");
        picker.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((false, ChatProtocol.Responses, ChatProtocol.Responses),
            (picker.IsDropDownOpen, Assert.IsType<ProtocolChoice>(picker.SelectedItem).Value, form.Protocol));
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((ChatProtocol.ChatCompletions, ChatProtocol.ChatCompletions), (Assert.IsType<ProtocolChoice>(picker.SelectedItem).Value, form.Protocol));

        // The wheel on the focused, closed picker steps the same way.
        var onPicker = picker.TranslatePoint(new Point(picker.Bounds.Width / 2, picker.Bounds.Height / 2), window)!.Value;
        window.MouseWheel(onPicker, new Vector(0, -1), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((ChatProtocol.Responses, ChatProtocol.Responses), (Assert.IsType<ProtocolChoice>(picker.SelectedItem).Value, form.Protocol));
        window.MouseWheel(onPicker, new Vector(0, 1), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((ChatProtocol.ChatCompletions, ChatProtocol.ChatCompletions), (Assert.IsType<ProtocolChoice>(picker.SelectedItem).Value, form.Protocol));

        // Messages chosen another way: the picker goes back to the protocol kept.
        picker.SelectedItem = messages;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((ChatProtocol.ChatCompletions, ChatProtocol.ChatCompletions), (Assert.IsType<ProtocolChoice>(picker.SelectedItem).Value, form.Protocol));
        form.Model = fromChatModel ? "qwen3.5" : "bge-m4";
        await form.SaveCommand.ExecuteAsync(null);
        Assert.All((await Models(app).ListAsync(CancellationToken.None)).Where(m => m.ConnectionId == embedding.ConnectionId),
            m => Assert.Equal(ChatProtocol.ChatCompletions, m.Protocol));

        // The Anthropic preset speaks Messages, so it is not enabled either, with the same reason; chosen anyway, nothing of it
        // applies and the provider picker goes back to the address's preset.
        var providers = Find<ComboBox>(window, "ProviderPicker");
        providers.IsDropDownOpen = true;
        window.UpdateLayout();
        var anthropic = providers.ContainerFromItem(ProviderPresets.Anthropic)!;
        Assert.Equal((false, UiText.MessagesOnEmbeddingConnection), (anthropic.IsEnabled, ToolTip.GetTip(anthropic)));
        Assert.True(providers.ContainerFromItem(ProviderPresets.OpenAI)!.IsEnabled);
        providers.IsDropDownOpen = false;
        providers.SelectedItem = ProviderPresets.Anthropic;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((ProviderPresets.Ollama, ProviderPresets.Ollama, Local, ChatProtocol.ChatCompletions),
            (providers.SelectedItem, form.SelectedProvider, form.BaseUrl, form.Protocol));

        // A connection with chat models only is not affected.
        await form.ShowAsync(ModelTarget.Existing(chatOnly));
        messages = form.Protocols.Single(p => p.Value == ChatProtocol.Messages);
        Assert.Equal((true, null), (messages.IsEnabled, messages.BlockedReason));
        Assert.Equal((true, null), (form.CanChoosePreset(ProviderPresets.Anthropic), form.PresetBlockedReason(ProviderPresets.Anthropic)));
        form.SelectedProtocol = messages;
        Assert.Equal(ChatProtocol.Messages, form.Protocol);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_model_on_this_computer_is_chosen_at_once_and_the_index_state_is_shown()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var embedding = await AddEmbeddingAsync(app, Local, null);
        var settings = await app.OpenModelSettingsAsync();
        var connections = settings.Connections!;
        Assert.Null(connections.Embedding!.ModelConfigId);

        connections.Embedding = connections.EmbeddingChoices.Single(c => c.ModelConfigId == embedding.ModelConfigId);
        await connections.EmbeddingSaved;

        Assert.Null(connections.MeaningConsent);
        Assert.Equal(embedding.ModelConfigId, (await Models(app).GetEmbeddingAsync(CancellationToken.None))!.ModelConfigId);
        await UiWait.UntilAsync(() => connections.MeaningIndexStatus is not null);
    }

    [AvaloniaFact]
    public async Task A_model_elsewhere_is_turned_on_only_after_what_is_sent_was_shown()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var embedding = await AddEmbeddingAsync(app, "https://embed.example/v1", "sk-embed");
        var settings = await app.OpenModelSettingsAsync();
        var connections = settings.Connections!;
        var choice = connections.EmbeddingChoices.Single(c => c.ModelConfigId == embedding.ModelConfigId);

        connections.Embedding = choice;
        await connections.EmbeddingSaved;
        Assert.Equal(UiText.MeaningSearchConsent("Embed", "embed.example", 0), connections.MeaningConsent);
        Assert.Null(await Models(app).GetEmbeddingAsync(CancellationToken.None));

        connections.CancelMeaningSearchCommand.Execute(null);
        Assert.Null(connections.MeaningConsent);
        Assert.Null(connections.Embedding!.ModelConfigId);
        Assert.Null(await Models(app).GetEmbeddingAsync(CancellationToken.None));
        Assert.Empty(app.Embeddings.Requests);

        connections.Embedding = choice;
        await connections.EmbeddingSaved;
        await connections.ConfirmMeaningSearchCommand.ExecuteAsync(null);

        Assert.Null(connections.MeaningConsent);
        Assert.Equal(embedding.ModelConfigId, (await Models(app).GetEmbeddingAsync(CancellationToken.None))!.ModelConfigId);

        connections.Embedding = connections.EmbeddingChoices[0];
        await connections.EmbeddingSaved;
        Assert.Null(await Models(app).GetEmbeddingAsync(CancellationToken.None));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_statement_waiting_in_the_list_is_withdrawn_once_its_model_moves_to_another_service_or_to_Messages(bool toMessages)
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var embedding = await AddEmbeddingAsync(app, "https://a.example/v1", "sk-a");
        var settings = await app.OpenModelSettingsAsync();
        var connections = settings.Connections!;
        connections.Embedding = connections.EmbeddingChoices.Single(c => c.ModelConfigId == embedding.ModelConfigId);
        await connections.EmbeddingSaved;
        Assert.Equal(UiText.MeaningSearchConsent("Embed", "a.example", 0), connections.MeaningConsent);

        if (toMessages)
        {
            // The model's connection is switched to Messages meanwhile, which has no embeddings (requirements §10.11.3, item 1).
            // Artificial setup: saved directly, since the form no longer offers Messages for a connection with an embedding model.
            await Models(app).SaveAsync(new ModelSettingsInput("Embed", embedding.BaseUrl, embedding.Model, "sk-a") { Kind = ModelKind.Embedding, Protocol = ChatProtocol.Messages },
                ModelTarget.Existing(embedding), CancellationToken.None);
        }
        else
        {
            // The statement names a.example; the form moves the model's connection to b.example meanwhile.
            await settings.Model.ShowAsync(ModelTarget.Existing(embedding));
            settings.Model.BaseUrl = "https://b.example/v1";
            settings.Model.ApiKey = "sk-b";
            await settings.Model.SaveCommand.ExecuteAsync(null);
        }

        await UiWait.UntilAsync(() => connections.Connections.SelectMany(c => c.Models).Any(m => m.Settings.ModelConfigId == embedding.ModelConfigId
                                                                                                && (m.Settings.Protocol, m.Settings.BaseUrl) != (embedding.Protocol, embedding.BaseUrl)));

        Assert.Null(connections.MeaningConsent);
        await connections.ConfirmMeaningSearchCommand.ExecuteAsync(null);
        Assert.Null(await Models(app).GetEmbeddingAsync(CancellationToken.None));
    }

    [AvaloniaFact]
    public async Task A_model_chosen_in_the_list_while_the_form_moves_it_elsewhere_is_turned_off_and_the_form_says_why()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var embedding = await AddEmbeddingAsync(app, Local, null);
        var settings = await app.OpenModelSettingsAsync();
        var connections = settings.Connections!;
        await settings.Model.ShowAsync(ModelTarget.Existing(embedding));
        settings.Model.BaseUrl = "https://embed.example/v1";
        settings.Model.ApiKey = "sk-embed";

        // Not chosen when the form asks, so the form asks nothing; the user chooses it in the list while the key write waits.
        app.Credentials.WhileWriting = () => Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
        {
            connections.Embedding = connections.EmbeddingChoices.Single(c => c.ModelConfigId == embedding.ModelConfigId);
            await connections.EmbeddingSaved;
        });
        await settings.Model.SaveCommand.ExecuteAsync(null);
        app.Credentials.WhileWriting = null;

        Assert.Null(await Models(app).GetEmbeddingAsync(CancellationToken.None));
        Assert.Equal(UiText.MeaningSearchTurnedOff("embed.example"), settings.Model.Status);
    }

    [AvaloniaTheory]
    [InlineData(UiLanguage.English, "conversation")]
    [InlineData(UiLanguage.Chinese, "会话")]
    public async Task The_statement_before_a_model_elsewhere_is_turned_on_names_the_conversations_it_sends(UiLanguage language, string conversations)
    {
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            await using var app = DesktopHarness.Create();
            await app.StartWithWorkspaceAsync("火车");
            await app.ConfigureModelAsync();
            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            draft.Composer.Text = "火车是怎么发明的？";
            await draft.Composer.SendCommand.ExecuteAsync(null);
            var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await page.Loaded;
            await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].CanBranch);

            var embedding = await AddEmbeddingAsync(app, "https://embed.example/v1", "sk-embed");
            var settings = await app.OpenModelSettingsAsync();
            var connections = settings.Connections!;
            connections.Embedding = connections.EmbeddingChoices.Single(c => c.ModelConfigId == embedding.ModelConfigId);
            await connections.EmbeddingSaved;
            var consent = connections.MeaningConsent!;

            // No summary and no attachment: everything counted is the conversation's question and answer.
            Assert.NotEqual(UiText.MeaningSearchConsent("Embed", "embed.example", 0), consent);
            Assert.Contains(conversations, consent, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    /// <summary>
    /// For looking at (MINDWEAVE_SCREENSHOT_DIR, <c>--filter FullyQualifiedName~MeaningSearchUiTests.Gallery</c>):
    /// meaning-1-setting (chosen, index ready), meaning-1-set-aside (ready, one question the service refused set aside),
    /// meaning-2-consent (a model elsewhere, before it is turned on),
    /// meaning-3-form (adding an embedding model), meaning-4-move (the statement before a save moves the chosen model
    /// elsewhere), meaning-5-turned-off (that save, declined), meaning-6-form-messages (adding a model on a Messages
    /// connection), meaning-7-stored-on-messages (a stored choice on one, marked) and meaning-8-protocol-picker (a saved
    /// embedding model's protocol picker, Messages not enabled), in each theme and language.
    /// </summary>
    [AvaloniaTheory]
    [Trait("Category", "Gallery")]
    [InlineData("Light", UiLanguage.English)]
    [InlineData("Dark", UiLanguage.English)]
    [InlineData("Light", UiLanguage.Chinese)]
    [InlineData("Dark", UiLanguage.Chinese)]
    public async Task Gallery(string theme, UiLanguage language)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 760, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            var look = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";
            var workspace = await app.StartWithWorkspaceAsync(language == UiLanguage.English ? "Railways" : "火车");
            await Models(app).SaveAsync(new ModelSettingsInput("DeepSeek", "https://api.deepseek.com", "deepseek-flash", "sk-test", 128_000), CancellationToken.None);

            // A long attachment sent with a question, so the statement counts tens of thousands of characters.
            var pasted = await app.Services.GetRequiredService<Application.Resources.ResourceService>().AttachPasteAsync(
                DraftSlot.NewExploration(workspace.Id), string.Join("\n\n", Enumerable.Repeat("第一段讲铁路的修建，第二段讲蒸汽机的发明。", 600)), CancellationToken.None);
            Assert.True(pasted.IsCreated);
            var conversations = app.Services.GetRequiredService<Application.Conversations.ConversationService>();
            var sent = await conversations.StartAsync(workspace.Id, "这份材料讲了什么？", [pasted.Resource!.Resource.Id], null, CancellationToken.None);
            await UiWait.UntilAsync(() => conversations.LoadAsync(sent.Conversation, CancellationToken.None).Result!.Messages.All(m => m.IsFinished));
            var marks = app.Services.GetRequiredService<Application.Conversations.ConversationMarksService>();
            await UiWait.UntilAsync(() => marks.IsUnread(sent.Conversation));
            marks.MarkSeen(sent.Conversation);
            await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
            var (local, _) = await Models(app).SaveAsync(new ModelSettingsInput(UiText.ProviderOllama, Local, "bge-m3", null) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, CancellationToken.None);
            var (remote, _) = await Models(app).SaveAsync(new ModelSettingsInput("OpenAI", "https://api.openai.com/v1", "text-embedding-3-small", "sk-test") { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, CancellationToken.None);
            var settings = await app.OpenModelSettingsAsync();
            var connections = settings.Connections!;
            var view = window.GetVisualDescendants().OfType<SettingsHomeView>().Single();
            var scroller = Find<ScrollViewer>(view, "Scroller");

            void ShowAt(string name, double above)
            {
                window.UpdateLayout();
                var target = Find<Control>(view, name);
                scroller.Offset = new Vector(0, Math.Max(0, scroller.Offset.Y + target.TranslatePoint(default, scroller)!.Value.Y - above));
                window.UpdateLayout();
            }

            connections.Embedding = connections.EmbeddingChoices.Single(c => c.ModelConfigId == local.ModelConfigId);
            await connections.EmbeddingSaved;
            await UiWait.UntilAsync(() => connections.MeaningIndexStatus is not null);
            ShowAt("MeaningSearchRow", 300);
            Screenshots.Capture(window, $"meaning-1-setting-{look}");

            // A question whose text the service refuses every time (health check P8-5), not its answer (the fake echoes the
            // question): set aside and counted under the setting.
            app.Embeddings.Refuse = texts => texts.Any(t => t.EndsWith("服务不接受。", StringComparison.Ordinal) && !t.Contains("答：", StringComparison.Ordinal))
                ? new Application.Ai.ChatClientException(Core.Conversations.GenerationErrorKind.ContextTooLong, "HTTP 400: the input is longer than the model allows", httpStatus: 400)
                : null;
            var refused = await conversations.StartAsync(workspace.Id, "这一段服务不接受。", CancellationToken.None);
            await UiWait.UntilAsync(() => marks.IsUnread(refused.Conversation));
            marks.MarkSeen(refused.Conversation);
            var index = app.Services.GetRequiredService<Application.MeaningSearch.IMeaningIndex>();
            await UiWait.UntilAsync(() => index.State is { Phase: Application.MeaningSearch.MeaningIndexPhase.Ready, SetAside: 1 } && connections.MeaningIndexStatus == UiText.MeaningIndexStatus(index.State));
            await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
            app.Embeddings.Refuse = null;
            ShowAt("MeaningSearchRow", 300);
            Screenshots.Capture(window, $"meaning-1-set-aside-{look}");

            connections.Embedding = connections.EmbeddingChoices.Single(c => c.ModelConfigId == remote.ModelConfigId);
            await connections.EmbeddingSaved;
            ShowAt("MeaningSearchRow", 300);
            Screenshots.Capture(window, $"meaning-2-consent-{look}");
            connections.CancelMeaningSearchCommand.Execute(null);

            await connections.AddConnectionCommand.ExecuteAsync(null);
            settings.Model.SelectedProvider = ProviderPresets.Ollama;
            settings.Model.Model = "bge-m3";
            settings.Model.IsEmbeddingKind = true;
            ShowAt("ModelFormHeading", 40);
            Screenshots.Capture(window, $"meaning-3-form-{look}");

            await settings.Model.ShowAsync(ModelTarget.Existing(local));
            settings.Model.Name = "SiliconFlow";
            settings.Model.BaseUrl = "https://api.siliconflow.cn/v1";
            settings.Model.ApiKey = "sk-test";
            await settings.Model.SaveCommand.ExecuteAsync(null);
            Assert.True(settings.Model.IsConfirmingMeaningMove);
            ShowAt("MeaningMoveConfirm", 420);
            Screenshots.Capture(window, $"meaning-4-move-{look}");
            await settings.Model.SaveTurningMeaningSearchOffCommand.ExecuteAsync(null);
            ShowAt("ModelStatus", 420);
            Screenshots.Capture(window, $"meaning-5-turned-off-{look}");

            // Adding a model on a Messages connection: the embedding kind is not enabled.
            await connections.AddConnectionCommand.ExecuteAsync(null);
            settings.Model.SelectedProvider = ProviderPresets.Anthropic;
            ShowAt("ModelFormHeading", 40);
            Screenshots.Capture(window, $"meaning-6-form-messages-{look}");

            // A stored choice on a Messages connection (artificial setup): shown as stored, marked. The fake refuses it as the
            // embeddings client does, so the index line under it is the one the real app shows.
            app.Embeddings.Refuse = _ => new Application.Ai.ChatClientException(Core.Conversations.GenerationErrorKind.InvalidResponse,
                "The Messages protocol has no embeddings. Choose an embedding model on a connection that speaks Chat Completions or Responses.");
            var (messages, _) = await Models(app).SaveAsync(
                new ModelSettingsInput("Claude", "https://api.anthropic.com", "bge-m3", "sk-test") { Kind = ModelKind.Embedding, Protocol = ChatProtocol.Messages },
                ModelTarget.NewConnection, CancellationToken.None);
            await Models(app).SetEmbeddingAsync(messages.ModelConfigId, messages.BaseUrl, CancellationToken.None);
            await UiWait.UntilAsync(() => connections.Embedding?.OnMessages == true && index.State is { Phase: Application.MeaningSearch.MeaningIndexPhase.Paused, Model: "bge-m3" }
                                          && connections.MeaningIndexStatus == UiText.MeaningIndexStatus(index.State));
            ShowAt("MeaningSearchRow", 300);
            Screenshots.Capture(window, $"meaning-7-stored-on-messages-{look}");

            // The form of a saved embedding model, its protocol picker open: Messages is not enabled.
            await settings.Model.ShowAsync(ModelTarget.Existing(local));
            ShowAt("ModelFormHeading", 40);
            var picker = Find<ComboBox>(view, "ProtocolPicker");
            picker.IsDropDownOpen = true;
            window.UpdateLayout();
            Assert.False(picker.ContainerFromIndex(1)!.IsEnabled);
            Screenshots.Capture(window, $"meaning-8-protocol-picker-{look}");
            picker.IsDropDownOpen = false;
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
