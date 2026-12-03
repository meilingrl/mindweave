using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
