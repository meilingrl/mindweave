using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Context;
using MessageState = Mindweave.Core.Conversations.MessageState;
using TextBlock = Avalonia.Controls.TextBlock;
using Mindweave.Core.Models;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Several connections, the list in 设置 › 模型连接 and the picker beside the input (requirements §10.11.2; design
/// ask-anywhere.md, "Several connections and local models", acceptance scenarios 1–4, 8 and 11).
/// </summary>
[Collection(Text.LanguageTests.Name)] // The gallery switches the language.
public class ModelConnectionsUiTests
{
    private static ModelCapabilities Caps(bool images = false, bool tools = false) =>
        ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ImageInput = images, ToolCalls = tools };

    private static ModelSettingsService Models(DesktopHarness app) => app.Services.GetRequiredService<ModelSettingsService>();

    private static async Task<ModelSettings> AddConnectionAsync(DesktopHarness app, string name, string url, string model, ModelCapabilities? caps = null) =>
        (await Models(app).SaveAsync(new ModelSettingsInput(name, url, model, "sk-" + name, null, caps), ModelTarget.NewConnection, CancellationToken.None)).Saved;

    private static async Task<SettingsHomeViewModel> OpenSettingsAsync(DesktopHarness app)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        await settings.Model.Loaded;
        await settings.Connections!.Loaded;
        return settings;
    }

    /// <summary>Scenario 1: the configuration that existed is the first connection and the current model; the form shows it.</summary>
    [AvaloniaFact]
    public async Task The_existing_configuration_is_listed_as_the_current_model_and_shown_in_the_form()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();

        var settings = await OpenSettingsAsync(app);

        var connection = Assert.Single(settings.Connections!.Connections);
        Assert.Equal("fake", connection.Name);
        var model = Assert.Single(connection.Models);
        Assert.Equal(("fake-model", true, true), (model.Name, model.IsCurrent, model.IsEditing));
        Assert.Equal(UiText.EditingHeading("fake", "fake-model"), settings.Model.Heading);
        Assert.Equal("fake-model", settings.Model.Model);
        Assert.False(settings.Model.CanRemoveModel);
    }

    /// <summary>Scenario 2: a second connection with its own key and two models; the current model stays.</summary>
    [AvaloniaFact]
    public async Task A_connection_added_from_the_list_and_a_second_model_on_it_leave_the_current_model_as_it_was()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await OpenSettingsAsync(app);
        var list = settings.Connections!;

        await list.AddConnectionCommand.ExecuteAsync(null);
        var form = settings.Model;
        Assert.Equal(UiText.NewConnectionHeading, form.Heading);
        Assert.Equal((string.Empty, string.Empty, string.Empty), (form.Name, form.BaseUrl, form.Model));
        Assert.Equal(UiText.KeyMissingPlaceholder, form.KeyPlaceholder);
        Assert.DoesNotContain(list.Connections.SelectMany(c => c.Models), m => m.IsEditing);
        form.Name = "Other";
        form.BaseUrl = "https://other.example/v1";
        form.ApiKey = "sk-other";
        form.Model = "big";
        await form.SaveCommand.ExecuteAsync(null);

        Assert.Equal(UiText.ModelSaved, form.Status);
        Assert.Equal(UiText.EditingHeading("Other", "big"), form.Heading);
        await UiWait.UntilAsync(() => list.Connections.Count == 2);
        var other = list.Connections[1];
        Assert.True(other.Models[0].IsEditing);
        Assert.False(other.Models[0].IsCurrent);

        await other.AddModelCommand.ExecuteAsync(null);
        Assert.Equal(UiText.NewModelHeading("Other"), form.Heading);
        Assert.Equal(("Other", "https://other.example/v1", string.Empty), (form.Name, form.BaseUrl, form.Model));
        Assert.Equal(UiText.KeySavedPlaceholder, form.KeyPlaceholder);
        form.Model = "small";
        await form.SaveCommand.ExecuteAsync(null);

        await UiWait.UntilAsync(() => list.Connections.Count == 2 && list.Connections[1].Models.Count == 2);
        Assert.Equal(["big", "small"], list.Connections[1].Models.Select(m => m.Name));
        Assert.Equal(2, app.Credentials.Items.Count);
        Assert.Equal("fake-model", (await Models(app).GetAsync(CancellationToken.None))!.Model);
        Assert.True(form.CanRemoveModel);

        // Editing the first one again shows its own fields.
        await list.Connections[0].Models[0].EditCommand.ExecuteAsync(null);
        Assert.Equal(("fake", "https://fake.example/v1", "fake-model"), (form.Name, form.BaseUrl, form.Model));
        Assert.True(list.Connections[0].Models[0].IsEditing);
    }

    /// <summary>
    /// The list is shown whole or not at all: while a slow read (here the model for background work) is still under way, the
    /// rows of the new list are not there yet, so a row never shows without its marks (CI run 46287980932, 0.6.44: the new
    /// connection's row was found unmarked as the one being edited).
    /// </summary>
    [AvaloniaFact]
    public async Task A_slow_read_never_shows_the_new_rows_without_their_marks()
    {
        var store = new RefusingSettingsStore();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IModelSettingsStore>(sp => store.Wrap(sp.GetRequiredService<Infrastructure.Sqlite.SqliteDatabase>())));
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await OpenSettingsAsync(app);
        var list = settings.Connections!;
        await list.AddConnectionCommand.ExecuteAsync(null);
        var form = settings.Model;
        form.Name = "Other";
        form.BaseUrl = "https://other.example/v1";
        form.ApiKey = "sk-other";
        form.Model = "big";
        store.RoleReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await form.SaveCommand.ExecuteAsync(null);
        for (var i = 0; i < 20; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
            Assert.True(list.Connections.Count == 1 || list.Connections[1].Models[0].IsEditing, "A row of the new list showed before its marks.");
        }

        store.RoleReadGate.TrySetResult();
        await UiWait.UntilAsync(() => list.Connections.Count == 2);
        Assert.True(list.Connections[1].Models[0].IsEditing);
        Assert.False(list.Connections[1].Models[0].IsCurrent);
        Assert.Equal(3, list.BackgroundChoices.Count);
    }

    /// <summary>Scenario 3: switched in the picker, the next answer — in this and another conversation — is by the new model.</summary>
    [AvaloniaFact]
    public async Task The_picker_switches_the_current_model_and_each_answer_names_the_model_that_wrote_it()
    {
        await using var app = DesktopHarness.Create();
        var workspace = await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var other = await AddConnectionAsync(app, "Other", "https://other.example/v1", "other-model");
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        var picker = draft.Composer.ModelPicker!;
        await picker.Loaded;

        Assert.Equal("fake-model", picker.CurrentName);
        Assert.Equal(UiText.ModelPickerTip("fake", "fake.example"), picker.Tip);
        Assert.Equal(
            [("fake", true, false), ("fake-model", false, true), ("Other", true, false), ("other-model", false, false)],
            picker.Entries.Select(e => (e.Text, e.IsHeading, e.IsCurrent)));

        await picker.ChooseCommand.ExecuteAsync(other.ModelConfigId);

        Assert.Equal("other-model", picker.CurrentName);
        Assert.Equal(UiText.ModelPickerTip("Other", "other.example"), picker.Tip);
        draft.Composer.Text = "火车从哪里来？";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = await ForAsync(() => app.Workbench.CurrentPage as ConversationViewModel);
        await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].State == MessageState.Complete && page.Messages[1].AnsweredBy is not null);
        Assert.Equal("other-model", page.Messages[1].AnsweredByText);
        Assert.Equal(UiText.AnsweredByTip("other-model", "Other", "other.example"), page.Messages[1].AnsweredByTip);

        // The same current model in a second conversation, and on its own picker.
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var second = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await second.Composer.ModelPicker!.Loaded;
        Assert.Equal("other-model", second.Composer.ModelPicker.CurrentName);
        Assert.All(app.Client.Requests.Where(Testing.FakeChatClient.IsAnswer), r => Assert.Equal("other-model", r.Model.Model));
        _ = workspace;
    }

    /// <summary>Scenario 4: an answer streaming while the model is switched finishes on its old model, and says so.</summary>
    [AvaloniaFact]
    public async Task An_answer_streaming_while_the_model_is_switched_finishes_on_its_old_model()
    {
        await using var app = DesktopHarness.Create();
        var workspace = await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var other = await AddConnectionAsync(app, "Other", "https://other.example/v1", "other-model");
        var held = app.Client.Hold("蒸汽");
        var sent = await app.Services.GetRequiredService<Application.Conversations.IConversations>().StartAsync(workspace.Id, "火车从哪里来？", CancellationToken.None);
        await held.Started.Task.WaitAsync(TestWaits.Seconds(5));

        await Models(app).SetCurrentAsync(other.ModelConfigId, CancellationToken.None);
        held.Finish();

        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Any(i => i.Id == sent.Conversation));
        app.ShellPage.Conversations.OpenCommand.Execute(app.ShellPage.Conversations.Items.Single(i => i.Id == sent.Conversation));
        var page = await ForAsync(() => app.Workbench.CurrentPage as ConversationViewModel);
        await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].State == MessageState.Complete && page.Messages[1].AnsweredBy is not null);
        Assert.Equal("fake-model", page.Messages[1].AnsweredByText);
        Assert.Equal("other-model", page.Composer.ModelPicker!.CurrentName);
    }

    /// <summary>Scenario 8: a model without image input in a conversation that has an image.</summary>
    [AvaloniaFact]
    public async Task Switching_to_a_model_without_images_greys_out_the_option_and_the_context_details_say_the_image_goes_as_text()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await Models(app).SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "seeing", "sk-test", null, Caps(images: true)), CancellationToken.None);
        var blind = await AddConnectionAsync(app, "Blind", "https://blind.example/v1", "text-only", Caps());
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = await ForAsync(() => app.Workbench.CurrentPage is NewConversationViewModel { Composer.CanAttachImages: true } p ? p : null);
        await draft.Composer.AttachImageAsync(AttachmentUiTests.Png(), "机车.png");
        await UiWait.UntilAsync(() => draft.Composer.Attachments.All(c => c.IsReady));
        draft.Composer.Text = "这是什么机车？";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = await ForAsync(() => app.Workbench.CurrentPage as ConversationViewModel);
        await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].State == MessageState.Complete);
        await UiWait.UntilAsync(() => page.Composer.CanAttachImages);

        await page.Composer.ModelPicker!.ChooseCommand.ExecuteAsync(blind.ModelConfigId);

        await UiWait.UntilAsync(() => !page.Composer.CanAttachImages && page.Composer.HistoryImagesUnseen);
        Assert.Equal(UiText.ImagesUnavailable, page.Composer.ImageUnavailableReason);
        page.Composer.Text = "它是哪年造的？";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[3].State == MessageState.Complete);

        // The earlier image goes as text with every later question, so the context details say it, not each answer (§10.4.3).
        Assert.False(page.Messages[3].HasAttachmentNote);
        await UiWait.UntilAsync(() => page.ContextUsage is { Attachments.Count: 1 });
        Assert.Equal(ResourceForm.ImageUnsupported, page.ContextUsage!.Attachments[0].Form);
        var row = Assert.Single(new ContextUsageDetails(page.ContextUsage).Rows, r => r.Kind == Mindweave.Application.Conversations.ContextUsageKind.Attachments);
        Assert.Equal("· 1 个未发原件", row.DetailText);
        Assert.Equal("《机车.png》：图片，当前模型不能查看，以文字说明代替", row.Tip);
        await UiWait.UntilAsync(() => page.Messages[3].AnsweredByText == "text-only");
        var last = app.Client.Requests.Last(Testing.FakeChatClient.IsAnswer);
        Assert.Equal("text-only", last.Model.Model);
        Assert.DoesNotContain(last.Turns, t => t.HasImages);
    }

    /// <summary>Scenario 11 and item 9: removing asks first; the current model's connection waits for another choice.</summary>
    [AvaloniaFact]
    public async Task Removing_from_the_form_asks_first_and_the_current_models_connection_waits_for_another_choice()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var other = await AddConnectionAsync(app, "Other", "https://other.example/v1", "other-model");
        var settings = await OpenSettingsAsync(app);
        var form = settings.Model;
        var list = settings.Connections!;

        // The current model's connection: refused, with the way out.
        form.RemoveConnectionCommand.Execute(null);
        Assert.Equal(UiText.RemoveConnectionQuestion("fake", 1), form.RemovalQuestion);
        await form.ConfirmRemovalCommand.ExecuteAsync(null);
        Assert.Equal(UiText.ConnectionHoldsCurrentModel, form.Status);
        Assert.True(form.StatusIsError);
        Assert.Equal(2, (await Models(app).ListAsync(CancellationToken.None)).Count);

        // Another connection: asked, then removed with its key; the form goes back to the current model.
        await list.Connections[1].Models[0].EditCommand.ExecuteAsync(null);
        form.RemoveConnectionCommand.Execute(null);
        form.CancelRemovalCommand.Execute(null);
        Assert.False(form.IsConfirmingRemoval);
        Assert.True(app.Credentials.Items.ContainsKey(other.CredentialRef));
        form.RemoveConnectionCommand.Execute(null);
        await form.ConfirmRemovalCommand.ExecuteAsync(null);

        Assert.Equal(UiText.ConnectionRemoved, form.Status);
        Assert.False(app.Credentials.Items.ContainsKey(other.CredentialRef));
        Assert.Equal(UiText.EditingHeading("fake", "fake-model"), form.Heading);
        await UiWait.UntilAsync(() => list.Connections.Count == 1);
    }

    /// <summary>Use in the list makes a model current; the picker on an open page follows, and so do 设置 › 工具.</summary>
    [AvaloniaFact]
    public async Task Use_in_the_list_makes_a_model_current_and_the_tools_settings_follow_its_capabilities()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        await AddConnectionAsync(app, "Tools", "https://tools.example/v1", "caller", Caps(tools: true));
        var settings = await OpenSettingsAsync(app);
        var list = settings.Connections!;
        await settings.Tools!.RefreshAvailabilityAsync();
        Assert.False(settings.Tools.IsAvailable);

        await list.Connections[1].Models[0].UseCommand.ExecuteAsync(null);

        Assert.True(list.Connections[1].Models[0].IsCurrent);
        Assert.False(list.Connections[1].Models[0].CanUse);
        Assert.Equal("caller", (await Models(app).GetAsync(CancellationToken.None))!.Model);
        await UiWait.UntilAsync(() => settings.Tools.IsAvailable);
    }

    /// <summary>The picker in a window: the current model's name in the composer, and its menu by connection.</summary>
    [AvaloniaFact]
    public async Task The_picker_shows_the_current_model_beside_the_input_and_its_menu_lists_the_models()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1000, 700);
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        await AddConnectionAsync(app, "Other", "https://other.example/v1", "other-model");
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await draft.Composer.ModelPicker!.Loaded;
        window.UpdateLayout();

        var button = Find<Button>(window, "ModelPickerButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("fake-model", Find<TextBlock>(window, "ModelPickerName").Text);
        var items = OpenMenu(window, button);
        Assert.Equal(["fake", "fake-model", "Other", "other-model"], items.Select(i => i.Header as string));
        Assert.False(items[0].IsEnabled);
        Assert.NotNull(items[1].Icon);
        Assert.Null(items[3].Icon);
        button.Flyout!.Hide();
        window.Close();
    }

    /// <summary>Without any saved model the picker is not shown.</summary>
    [AvaloniaFact]
    public async Task Without_a_saved_model_the_picker_is_hidden()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1000, 700);
        await app.StartWithWorkspaceAsync("火车");
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await draft.Composer.ModelPicker!.Loaded;
        window.UpdateLayout();

        Assert.False(draft.Composer.ModelPicker.HasModels);
        Assert.False(Find<Button>(window, "ModelPickerButton").IsVisible);
        window.Close();
    }

    private static async Task<T> ForAsync<T>(Func<T?> find)
        where T : class
    {
        T? found = null;
        await UiWait.UntilAsync(() => (found = find()) is not null);
        return found!;
    }

    private static void CaptureTopLevel(TopLevel top, string name)
    {
        var target = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(top);
        frame?.Save(Path.Combine(target, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static List<MenuItem> OpenMenu(Window window, Button button)
    {
        button.Flyout!.ShowAt(button);
        for (var pass = 0; pass < 3; pass++)
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        return [.. ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>()];
    }

    /// <summary>
    /// For looking at (MINDWEAVE_SCREENSHOT_DIR, <c>--filter FullyQualifiedName~ModelConnectionsUiTests.Gallery</c>):
    /// connections-1-list, connections-2-new, connections-3-remove, connections-4-picker and connections-5-answer, in each theme
    /// and language.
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
            await app.StartWithWorkspaceAsync(language == UiLanguage.English ? "Railways" : "火车");
            await Models(app).SaveAsync(new ModelSettingsInput("DeepSeek", "https://api.deepseek.com", "deepseek-flash", "sk-test", 128_000, Caps(images: true, tools: true) with { ReasoningOutput = true }), CancellationToken.None);
            var kimi = await AddConnectionAsync(app, "Moonshot", "https://api.moonshot.cn/v1", "kimi-k3", Caps(images: true, tools: true));
            await Models(app).SaveAsync(new ModelSettingsInput("Moonshot", "https://api.moonshot.cn/v1", "kimi-k2-turbo", null, 256_000, Caps(tools: true)), ModelTarget.NewModel(kimi.ConnectionId), CancellationToken.None);
            var settings = await OpenSettingsAsync(app);
            var view = window.GetVisualDescendants().OfType<SettingsHomeView>().Single();
            var scroller = Find<ScrollViewer>(view, "Scroller");

            void ShowAt(string name, double above)
            {
                window.UpdateLayout();
                var target = Find<Control>(view, name);
                scroller.Offset = new Vector(0, Math.Max(0, scroller.Offset.Y + target.TranslatePoint(default, scroller)!.Value.Y - above));
                window.UpdateLayout();
            }

            ShowAt("ModelSection", 0);
            Screenshots.Capture(window, $"connections-1-list-{look}");

            await settings.Connections!.Connections[1].AddModelCommand.ExecuteAsync(null);
            ShowAt("ModelFormHeading", 260);
            Screenshots.Capture(window, $"connections-2-new-model-{look}");

            await settings.Connections.Connections[1].Models[1].EditCommand.ExecuteAsync(null);
            settings.Model.RemoveConnectionCommand.Execute(null);
            ShowAt("ModelRemovals", 360);
            Screenshots.Capture(window, $"connections-3-remove-{look}");

            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            await draft.Composer.ModelPicker!.Loaded;
            window.UpdateLayout();
            var button = Find<Button>(window, "ModelPickerButton");
            var items = OpenMenu(window, button);
            Screenshots.Capture(window, $"connections-4-picker-{look}");

            // The menu is a popup of its own, outside the window's frame.
            if (TopLevel.GetTopLevel(items[0]) is { } menu && menu != window)
            {
                CaptureTopLevel(menu, $"connections-4b-picker-menu-{look}");
            }

            button.Flyout!.Hide();

            app.Client.Reply(language == UiLanguage.English ? "Steam locomotives came first, in the early 1800s." : "最早是蒸汽机车，十九世纪初出现。");
            draft.Composer.Text = language == UiLanguage.English ? "Where did trains come from?" : "火车是怎么来的？";
            await draft.Composer.SendCommand.ExecuteAsync(null);
            var page = await ForAsync(() => app.Workbench.CurrentPage as ConversationViewModel);
            await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].State == MessageState.Complete && page.Messages[1].AnsweredBy is not null);
            await UiWait.AnswersRenderedAsync(window);
            Screenshots.Capture(window, $"connections-5-answer-{look}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
