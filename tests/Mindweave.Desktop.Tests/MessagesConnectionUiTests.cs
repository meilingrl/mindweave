using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Core.Models;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>A connection that speaks Messages (requirements §10.11.2, items 1 and 6; design ask-anywhere.md, step 3).</summary>
[Collection(Text.LanguageTests.Name)] // The gallery switches the language.
public class MessagesConnectionUiTests
{
    private static async Task<SettingsHomeViewModel> OpenSettingsAsync(DesktopHarness app)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        await settings.Model.Loaded;
        await settings.Connections!.Loaded;
        return settings;
    }

    [AvaloniaFact]
    public async Task The_anthropic_preset_speaks_messages_where_a_claude_model_reasons_and_caches()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await OpenSettingsAsync(app);
        var form = settings.Model;
        await settings.Connections!.AddConnectionCommand.ExecuteAsync(null);
        Assert.Equal(ChatProtocol.ChatCompletions, form.Protocol);

        form.SelectedProvider = ProviderPresets.Anthropic;
        form.ApiKey = "sk-ant-test";
        form.Model = "claude-opus-5-5";

        Assert.Equal((ChatProtocol.Messages, "https://api.anthropic.com/v1"), (form.Protocol, form.BaseUrl));
        Assert.True(form.DeclaresToolCalls);
        Assert.True(form.DeclaresImageInput);
        await form.SaveCommand.ExecuteAsync(null);

        var saved = (await app.Services.GetRequiredService<ModelSettingsService>().ListAsync(CancellationToken.None))[1];
        Assert.Equal(ChatProtocol.Messages, saved.Protocol);
        Assert.True(saved.Capabilities is { ReasoningOutput: true, PromptCaching: true, ToolCalls: true, ImageInput: true });
        await UiWait.UntilAsync(() => settings.Connections.Connections.Count == 2);
        Assert.Contains("Messages", settings.Connections.Connections[1].Details, StringComparison.Ordinal);

        // The same model over the compatible protocol loses reasoning and caching (model-capabilities.md).
        form.SelectedProtocol = form.Protocols.Single(p => p.Value == ChatProtocol.ChatCompletions);
        Assert.Equal(ChatProtocol.ChatCompletions, form.Protocol);

        // Shown again, the saved connection's protocol comes back.
        await settings.Connections.Connections[1].Models[0].EditCommand.ExecuteAsync(null);
        Assert.Equal(ChatProtocol.Messages, form.Protocol);
    }

    /// <summary>Caching step 3: the lifetime is offered under 高级设置 for Messages only, one hour by default, and saved.</summary>
    [AvaloniaFact]
    public async Task The_cache_lifetime_is_chosen_under_advanced_settings_for_a_messages_connection()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await OpenSettingsAsync(app);
        var form = settings.Model;
        form.IsAdvancedOpen = true;
        Assert.False(form.ShowsCacheLifetime);

        await settings.Connections!.AddConnectionCommand.ExecuteAsync(null);
        form.SelectedProvider = ProviderPresets.Anthropic;
        form.ApiKey = "sk-ant-test";
        form.Model = "claude-opus-5-5";
        form.IsAdvancedOpen = true;
        Assert.True(form.ShowsCacheLifetime);
        Assert.Equal(CacheLifetime.OneHour, form.SelectedCacheLifetime.Value);

        form.SelectedCacheLifetime = form.CacheLifetimes.Single(c => c.Value == CacheLifetime.FiveMinutes);
        await form.SaveCommand.ExecuteAsync(null);

        var saved = (await app.Services.GetRequiredService<ModelSettingsService>().ListAsync(CancellationToken.None))[1];
        Assert.Equal(CacheLifetime.FiveMinutes, saved.CacheLifetime);
        await settings.Connections.Connections[0].Models[0].EditCommand.ExecuteAsync(null);
        Assert.Equal(CacheLifetime.OneHour, form.CacheLifetime);
    }

    /// <summary>Step 4: Responses is offered for any address; a GPT-6 model there is preset with tools and reasoning.</summary>
    [AvaloniaFact]
    public async Task Responses_is_offered_and_a_gpt_6_model_on_it_calls_tools()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var settings = await OpenSettingsAsync(app);
        var form = settings.Model;
        await settings.Connections!.AddConnectionCommand.ExecuteAsync(null);

        Assert.Equal([ChatProtocol.ChatCompletions, ChatProtocol.Messages, ChatProtocol.Responses], form.Protocols.Select(p => p.Value));
        form.Name = "Relay";
        form.BaseUrl = "https://relay.example.com/v1";
        form.ApiKey = "sk-relay";
        form.Model = "gpt-6.1-sol";
        Assert.False(form.DeclaresToolCalls); // Chat Completions: GPT-6 calls tools only through Responses.
        form.SelectedProtocol = form.Protocols.Single(p => p.Value == ChatProtocol.Responses);
        Assert.True(form.DeclaresToolCalls);
        Assert.True(form.DeclaresImageInput);
        Assert.False(form.ShowsCacheLifetime);
        await form.SaveCommand.ExecuteAsync(null);

        var saved = (await app.Services.GetRequiredService<ModelSettingsService>().ListAsync(CancellationToken.None))[1];
        Assert.Equal(ChatProtocol.Responses, saved.Protocol);
        Assert.True(saved.Capabilities is { ToolCalls: true, ReasoningOutput: true });
        await UiWait.UntilAsync(() => settings.Connections.Connections.Count == 2);
        Assert.Contains("Responses", settings.Connections.Connections[1].Details, StringComparison.Ordinal);
    }

    /// <summary>
    /// For looking at (MINDWEAVE_SCREENSHOT_DIR, <c>--filter FullyQualifiedName~MessagesConnectionUiTests.Gallery</c>):
    /// messages-1-form, in each theme and language.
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
            await app.Services.GetRequiredService<ModelSettingsService>().SaveAsync(
                new ModelSettingsInput("Anthropic", "https://api.anthropic.com/v1", "claude-opus-5-5", "sk-ant-test", 1_000_000,
                    ModelCapabilities.DefaultsFor(ChatProtocol.Messages) with { ToolCalls = true, ImageInput = true, ReasoningOutput = true, PromptCaching = true })
                { Protocol = ChatProtocol.Messages },
                CancellationToken.None);
            await OpenSettingsAsync(app);
            var view = window.GetVisualDescendants().OfType<SettingsHomeView>().Single();
            var scroller = Find<ScrollViewer>(view, "Scroller");
            window.UpdateLayout();
            var target = Find<Control>(view, "ModelFormHeading");
            scroller.Offset = new Vector(0, Math.Max(0, scroller.Offset.Y + target.TranslatePoint(default, scroller)!.Value.Y - 40));
            window.UpdateLayout();
            Screenshots.Capture(window, $"messages-1-form-{look}");

            // 高级设置 open: the capabilities, the output limit and how long the cache is kept.
            var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
            settings.Model.IsAdvancedOpen = true;
            window.UpdateLayout();
            var lifetime = Find<Control>(view, "CacheLifetimePicker");
            scroller.Offset = new Vector(0, Math.Max(0, scroller.Offset.Y + lifetime.TranslatePoint(default, scroller)!.Value.Y - 420));
            window.UpdateLayout();
            Screenshots.Capture(window, $"messages-2-cache-lifetime-{look}");

            // Step 4: a relay connection that speaks Responses.
            await settings.Connections!.AddConnectionCommand.ExecuteAsync(null);
            settings.Model.Name = "Relay";
            settings.Model.BaseUrl = "https://relay.example.com/v1";
            settings.Model.Model = "gpt-6.1-sol";
            settings.Model.SelectedProtocol = settings.Model.Protocols.Single(p => p.Value == ChatProtocol.Responses);
            settings.Model.IsAdvancedOpen = false;
            window.UpdateLayout();
            var heading = Find<Control>(view, "ModelFormHeading");
            scroller.Offset = new Vector(0, Math.Max(0, scroller.Offset.Y + heading.TranslatePoint(default, scroller)!.Value.Y - 40));
            window.UpdateLayout();
            Screenshots.Capture(window, $"messages-3-responses-{look}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
