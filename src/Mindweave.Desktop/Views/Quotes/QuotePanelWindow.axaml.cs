using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Quotes;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// The panel of the menu-bar item (requirements §10.11.1). In the question, Return sends and Shift+Return starts a new line, as
/// in the main window's input; Esc closes the panel, which keeps the notes written here.
/// </summary>
public sealed partial class QuotePanelWindow : Window
{
    public QuotePanelWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        QuotePanelQuestion.AddHandler(KeyDownEvent, OnQuestionKey, RoutingStrategies.Tunnel);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        QuotePanelQuestion.Focus();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is QuotePanelViewModel panel)
        {
            _ = panel.SaveNotesAsync();
            panel.Dispose();
        }

        base.OnClosed(e);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (Avalonia.Application.Current?.PlatformSettings?.HotkeyConfiguration.Paste.Any(g => g.Matches(e)) == true)
        {
            OnPaste();
        }
    }

    /// <summary>
    /// A paste with a picture and no text on the clipboard keeps the picture as a quote; any other paste goes on as usual. Decided
    /// before the clipboard is read only for a picture, so a text paste into the question is never held up.
    /// </summary>
    private async void OnPaste()
    {
        if (DataContext is not QuotePanelViewModel panel || Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            // Text pastes as usual into the question; only a clipboard with a picture and no text becomes a quote.
            if (!string.IsNullOrEmpty(await clipboard.TryGetTextAsync()))
            {
                return;
            }

            using var bitmap = await clipboard.TryGetBitmapAsync();
            if (bitmap is not null)
            {
                using var stream = new MemoryStream();
                bitmap.Save(stream, PngBitmapEncoderOptions.Default);
                await panel.PastePictureAsync(stream.ToArray());
            }
        }
#pragma warning disable CA1031 // A clipboard that cannot be read pastes nothing here.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
        }
    }

    private void OnQuestionKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift) || DataContext is not QuotePanelViewModel panel)
        {
            return;
        }

        e.Handled = true;
        if (panel.SendCommand.CanExecute(null))
        {
            panel.SendCommand.Execute(null);
        }
    }
}
