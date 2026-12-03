using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Models;
using Mindweave.Core.Models;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A key or secret longer than the system's store holds in one item (Windows Credential Manager: 2,560 bytes) is refused
/// with the limit named on every page that saves one, never "try again later": trying again cannot help. Found by the
/// Windows candidate run of 2026-12-03, where an MCP header of 3,000 characters was refused with the generic line.
/// </summary>
[Collection(Text.LanguageTests.Name)]
public class CredentialTooLongTests
{
    private const int Limit = 2560;
    private static readonly string TooLong = new('x', Limit + 1);

    [AvaloniaFact]
    public async Task An_mcp_secret_over_the_limit_is_refused_with_the_limit_and_nothing_is_added()
    {
        await using var app = DesktopHarness.Create();
        await StartAsync(app);
        var settings = await OpenSettingsAsync(app);
        var mcp = settings.Tools!.Mcp!;
        await mcp.Loaded;
        app.Credentials.MaxBytes = Limit;

        mcp.StartAddCommand.Execute(null);
        mcp.IsCommand = false;
        mcp.NewName = "Big header";
        mcp.NewUrl = "https://api.example.com/mcp";
        mcp.NewHeaderName = "Authorization";
        mcp.NewHeaderValue = TooLong;
        mcp.ReviewCommand.Execute(null);
        Assert.True(mcp.IsConfirming);
        await mcp.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal((UiText.CredentialTooLong(Limit), true), (mcp.Status, mcp.StatusIsError));
        Assert.Empty(mcp.Servers);
        Assert.DoesNotContain(app.Credentials.Items.Keys, k => k.StartsWith("mcp/", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_web_search_key_over_the_limit_is_refused_with_the_limit()
    {
        await using var app = DesktopHarness.Create();
        await StartAsync(app);
        var settings = await OpenSettingsAsync(app);
        var web = settings.Tools!.Web!;
        await web.Loaded;
        app.Credentials.MaxBytes = Limit;

        web.NewKey = TooLong;
        await web.SaveKeyCommand.ExecuteAsync(null);

        Assert.Equal((UiText.CredentialTooLong(Limit), true), (web.Status, web.StatusIsError));
        Assert.False(web.HasKey);
    }

    [AvaloniaFact]
    public async Task A_model_key_over_the_limit_is_refused_with_the_limit_and_the_saved_key_stays()
    {
        await using var app = DesktopHarness.Create();
        await StartAsync(app);
        var model = new ModelSettingsViewModel(app.Services.GetRequiredService<IModelSettings>());
        await model.Loaded;
        var before = app.Credentials.Items.ToDictionary();
        app.Credentials.MaxBytes = Limit;

        model.ApiKey = TooLong;
        await model.SaveCommand.ExecuteAsync(null);

        Assert.Equal((UiText.CredentialTooLong(Limit), true), (model.Status, model.StatusIsError));
        Assert.Equal(before, app.Credentials.Items.ToDictionary());
    }

    private static async Task StartAsync(DesktopHarness app)
    {
        await app.StartWithWorkspaceAsync("火车历史");
        var capabilities = ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true };
        await app.Services.GetRequiredService<ModelSettingsService>().SaveAsync(
            new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", null, capabilities), CancellationToken.None);
    }

    private static async Task<SettingsHomeViewModel> OpenSettingsAsync(DesktopHarness app)
    {
        app.ShellPage.ShowSectionCommand.Execute(Navigation.MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        await settings.Tools!.Loaded;
        return settings;
    }
}
