using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Ai;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Core.Models;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The ready entry for a model server on this machine and the model for background work (requirements §10.11.2, items 3, 5
/// and 10; design ask-anywhere.md, acceptance scenarios 5 and 7).
/// </summary>
[Collection(Text.LanguageTests.Name)] // The gallery switches the language.
public class ModelRolesUiTests
{
    private const string Local = "http://localhost:11434/v1";

    private static ModelSettingsService Models(DesktopHarness app) => app.Services.GetRequiredService<ModelSettingsService>();

    private static async Task<SettingsHomeViewModel> OpenSettingsAsync(DesktopHarness app)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        await settings.Model.Loaded;
        await settings.Connections!.Loaded;
        return settings;
    }

    /// <summary>Scenario 5: the local entry lists the server's models without a key and saves without one.</summary>
    [AvaloniaFact]
    public async Task The_local_server_entry_lists_its_models_without_a_key_and_reads_what_a_model_can_do()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        app.Client.Models = ["qwen3:8b", "llava:7b"];
        app.Client.Describe = name => name == "llava:7b"
            ? new ModelDetails(ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ImageInput = true }, 8192)
            : null;
        var settings = await OpenSettingsAsync(app);
        var form = settings.Model;

        await settings.Connections!.AddLocalServerCommand.ExecuteAsync(null);

        Assert.Equal(Local, form.BaseUrl);
        Assert.Same(ProviderPresets.Ollama, form.SelectedProvider);
        Assert.Equal(UiText.KeyNotNeededPlaceholder, form.KeyPlaceholder);
        Assert.Equal(["qwen3:8b", "llava:7b"], form.AvailableModels);
        Assert.Contains((Local, string.Empty), app.Client.KeysSent);

        form.ChooseModelCommand.Execute("llava:7b");
        await UiWait.UntilAsync(() => form.ContextWindow == "8192");
        Assert.True(form.DeclaresImageInput);
        Assert.False(form.DeclaresToolCalls);
        await form.SaveCommand.ExecuteAsync(null);

        Assert.Equal(UiText.ModelSaved, form.Status);
        await UiWait.UntilAsync(() => settings.Connections.Connections.Count == 2);
        var local = (await Models(app).ListAsync(CancellationToken.None))[1];
        Assert.Equal((string.Empty, 8192, true), (local.CredentialRef, local.Capabilities.ContextWindowTokens, local.Capabilities.ImageInput));
        Assert.Single(app.Credentials.Items);
    }

    /// <summary>With a local model current, nothing says the connection is not set up.</summary>
    [AvaloniaFact]
    public async Task A_local_model_without_a_key_counts_as_set_up()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await Models(app).SaveAsync(new ModelSettingsInput("Ollama", Local, "qwen3:8b", null), CancellationToken.None);

        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await draft.ModelNote!.Checked;
        var settings = await OpenSettingsAsync(app);

        Assert.False(draft.ModelNote.IsShown);
        Assert.Null(settings.Model.Status);
        Assert.Equal(UiText.KeyNotNeededPlaceholder, settings.Model.KeyPlaceholder);
    }

    /// <summary>Scenario 7 and item 3: the background model is chosen in settings, and goes back to the default when removed.</summary>
    [AvaloniaFact]
    public async Task The_model_for_background_work_is_chosen_in_settings_and_returns_to_the_current_model_when_removed()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var (local, _) = await Models(app).SaveAsync(new ModelSettingsInput("Ollama", Local, "qwen3:8b", null), ModelTarget.NewConnection, CancellationToken.None);
        var settings = await OpenSettingsAsync(app);
        var list = settings.Connections!;

        Assert.Equal([UiText.BackgroundModelSame, "fake-model · fake", "qwen3:8b · Ollama"], list.BackgroundChoices.Select(c => c.Label));
        Assert.Null(list.Background!.ModelConfigId);

        list.Background = list.BackgroundChoices[2];
        await list.BackgroundSaved;
        Assert.Equal(local.ModelConfigId, (await Models(app).GetBackgroundAsync(CancellationToken.None))?.ModelConfigId);

        await list.Connections[1].Models[0].EditCommand.ExecuteAsync(null);
        settings.Model.RemoveConnectionCommand.Execute(null);
        await settings.Model.ConfirmRemovalCommand.ExecuteAsync(null);

        await UiWait.UntilAsync(() => list.BackgroundChoices.Count == 2 && list.Background?.ModelConfigId is null);
        Assert.Null(await Models(app).GetBackgroundAsync(CancellationToken.None));
    }

    /// <summary>Before the first connection the ready entry for a local server is offered; the list and its other parts are not.</summary>
    [AvaloniaFact]
    public async Task Before_any_connection_the_settings_offer_a_server_on_this_computer()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 760);
        await app.StartWithWorkspaceAsync("火车");
        var settings = await OpenSettingsAsync(app);
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<SettingsHomeView>().Single();

        Assert.False(settings.Connections!.HasConnections);
        Assert.True(Find<Button>(view, "AddLocalServer").IsEffectivelyVisible);
        Assert.True(Find<TextBlock>(view, "LocalServerHint").IsEffectivelyVisible);
        Assert.False(Find<Button>(view, "AddConnection").IsVisible);
        Assert.False(Find<Control>(view, "BackgroundModelRow").IsVisible);
        Assert.False(Find<Control>(view, "Connections").IsVisible);

        await app.ConfigureModelAsync();
        await UiWait.UntilAsync(() => settings.Connections.HasConnections);
        window.UpdateLayout();
        Assert.True(Find<Button>(view, "AddConnection").IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>
    /// For looking at (MINDWEAVE_SCREENSHOT_DIR, <c>--filter FullyQualifiedName~ModelRolesUiTests.Gallery</c>): roles-1-local and
    /// roles-2-background, in each theme and language.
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
            await Models(app).SaveAsync(new ModelSettingsInput("DeepSeek", "https://api.deepseek.com", "deepseek-flash", "sk-test", 128_000), CancellationToken.None);
            var (local, _) = await Models(app).SaveAsync(new ModelSettingsInput(UiText.ProviderOllama, Local, "qwen3:8b", null, 8192), ModelTarget.NewConnection, CancellationToken.None);
            await Models(app).SetBackgroundAsync(local.ModelConfigId, CancellationToken.None);
            app.Client.Models = ["qwen3:8b", "llava:7b", "deepseek-r1:14b"];
            app.Client.Describe = _ => new ModelDetails(ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true, ReasoningOutput = true }, 4096);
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

            ShowAt("AddConnection", 330);
            Screenshots.Capture(window, $"roles-2-background-{look}");

            await using (var fresh = DesktopHarness.Create())
            {
                var first = fresh.ShowWindow(1100, 760, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
                await fresh.StartWithWorkspaceAsync(language == UiLanguage.English ? "Railways" : "火车");
                await OpenSettingsAsync(fresh);
                var firstView = first.GetVisualDescendants().OfType<SettingsHomeView>().Single();
                var firstScroller = Find<ScrollViewer>(firstView, "Scroller");
                first.UpdateLayout();
                var section = Find<Control>(firstView, "ModelSection");
                firstScroller.Offset = new Vector(0, Math.Max(0, firstScroller.Offset.Y + section.TranslatePoint(default, firstScroller)!.Value.Y));
                first.UpdateLayout();
                Screenshots.Capture(first, $"roles-3-first-run-{look}");
                first.Close();
            }

            await settings.Connections!.AddLocalServerCommand.ExecuteAsync(null);
            settings.Model.ChooseModelCommand.Execute("deepseek-r1:14b");
            await UiWait.UntilAsync(() => settings.Model.ContextWindow == "4096");
            ShowAt("ModelFormHeading", 40);
            Screenshots.Capture(window, $"roles-1-local-{look}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
