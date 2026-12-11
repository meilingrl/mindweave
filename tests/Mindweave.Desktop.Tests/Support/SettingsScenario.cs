using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;

namespace Mindweave.Desktop.Tests;

/// <summary>Settings opened the way the reader opens it, shared by the desktop UI tests.</summary>
internal static class SettingsScenario
{
    /// <summary>
    /// Opens Settings from the main sections and waits until the page has loaded; with <paramref name="window"/>, also
    /// lays the window out, so the page's controls are in the visual tree.
    /// </summary>
    public static async Task<SettingsHomeViewModel> OpenSettingsAsync(this DesktopHarness app, Window? window = null)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        window?.UpdateLayout();
        return settings;
    }

    /// <summary>Opens Settings and waits until the model form and the list of connections have loaded too.</summary>
    public static async Task<SettingsHomeViewModel> OpenModelSettingsAsync(this DesktopHarness app)
    {
        var settings = await app.OpenSettingsAsync();
        await settings.Model.Loaded;
        await settings.Connections!.Loaded;
        return settings;
    }

    /// <summary>Opens Settings, then its storage details page.</summary>
    public static async Task<StorageDetailsViewModel> OpenStorageAsync(this DesktopHarness app, MainWindow window)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        window.UpdateLayout();
        Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage).ShowStorageDetailsCommand.Execute(null);
        var page = Assert.IsType<StorageDetailsViewModel>(app.Workbench.CurrentPage);
        window.UpdateLayout();
        await Task.Yield();
        return page;
    }

    /// <summary>Switches the interface language the way the settings page does.</summary>
    public static Task SwitchLanguageAsync(this DesktopHarness app, UiLanguage language) =>
        app.Services.GetRequiredService<LanguageSwitch>().SwitchAsync(language);
}
