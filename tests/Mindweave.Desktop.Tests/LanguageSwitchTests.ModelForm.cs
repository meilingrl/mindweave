using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Core.Models;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

public partial class LanguageSwitchTests
{
    /// <summary>
    /// Health check 0.7, C3-7: a protocol chosen alone, with the advanced part closed, is unsaved input like any typed
    /// field, and a language switch carries it.
    /// </summary>
    [AvaloniaFact]
    public async Task Switch_carries_a_protocol_chosen_alone()
    {
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1000, 760);
            await StartWithToolsAsync(app);
            app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
            var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
            await settings.Loaded;
            await settings.Model.Loaded;
            Assert.False(settings.Model.IsAdvancedOpen);
            settings.Model.Protocol = ChatProtocol.Messages;

            await app.SwitchLanguageAsync(UiLanguage.English);

            var again = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
            Assert.NotSame(settings, again);
            await again.Model.Loaded;
            Assert.Equal(ChatProtocol.Messages, again.Model.Protocol);

            // Nothing was saved on the way.
            var saved = await app.Services.GetRequiredService<IModelSettings>().GetAsync(CancellationToken.None);
            Assert.Equal(ChatProtocol.ChatCompletions, saved!.Protocol);
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }
}
