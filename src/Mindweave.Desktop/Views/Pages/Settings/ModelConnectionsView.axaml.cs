using Avalonia.Controls;

namespace Mindweave.Desktop.Views.Pages.Settings;

/// <summary>The saved connections and their models, and the model for background work (requirements §10.11.2).</summary>
public sealed partial class ModelConnectionsView : UserControl
{
    public ModelConnectionsView()
    {
        InitializeComponent();
    }

    /// <summary>How to install a local model server: Ollama's own page, in the system browser. Mindweave installs nothing.</summary>
    private async void OnLocalServerHowTo(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
        {
            await launcher.LaunchUriAsync(new Uri("https://ollama.com/download"));
        }
    }
}
