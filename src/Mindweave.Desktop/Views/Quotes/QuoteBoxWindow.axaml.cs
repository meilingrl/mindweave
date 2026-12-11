using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Mindweave.Desktop.ViewModels.Quotes;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// The box near the pointer (requirements §10.11.1). Return keeps the quote (or presses the focused button), Esc discards it,
/// and the box closes itself when its view model says it is done. It opens beside <see cref="ShowNear"/>'s point and stays on
/// the screen.
/// </summary>
public sealed partial class QuoteBoxWindow : Window
{
    public QuoteBoxWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is QuoteBoxViewModel box)
        {
            box.Closed += (_, _) => Close();
        }
    }

    /// <summary>
    /// Shows the box just below and to the right of <paramref name="at"/> (in screen pixels), moved in where it would leave
    /// the screen, and puts the keyboard in the note.
    /// </summary>
    public void ShowNear(PixelPoint at)
    {
        Show();
        var scale = DesktopScaling;
        var size = new PixelSize((int)Math.Ceiling(Bounds.Width * scale), (int)Math.Ceiling(Bounds.Height * scale));
        var area = Screens.ScreenFromPoint(at)?.WorkingArea ?? Screens.Primary?.WorkingArea ?? new PixelRect(at, size);
        var x = Math.Clamp(at.X + (int)(8 * scale), area.X, Math.Max(area.X, area.Right - size.Width));
        var y = at.Y + (int)(12 * scale);
        if (y + size.Height > area.Bottom)
        {
            // Not below: above the pointer instead.
            y = at.Y - size.Height - (int)(4 * scale);
        }

        Position = new PixelPoint(x, Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - size.Height)));
        Activate();
        FocusFirst();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FocusFirst();
    }

    private void FocusFirst()
    {
        if (DataContext is QuoteBoxViewModel { Keeps: true })
        {
            QuoteBoxNote.Focus();
        }
        else
        {
            (DataContext is QuoteBoxViewModel { ExplainsPermission: true } ? QuoteBoxAllow : QuoteBoxClose).Focus();
        }
    }

    /// <summary>After the application and window are cleared, the keyboard goes back to the note.</summary>
    private void OnClearSource(object? sender, RoutedEventArgs e) => QuoteBoxNote.Focus();

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not QuoteBoxViewModel box)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            box.DiscardCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Return && e.KeyModifiers == KeyModifiers.None && box.Keeps && e.Source is not Button)
        {
            // Return on a focused button (the link that clears the application and window) presses that button instead.
            if (box.KeepCommand.CanExecute(null))
            {
                box.KeepCommand.Execute(null);
            }

            e.Handled = true;
        }
    }
}
