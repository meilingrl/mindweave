using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

// The new-answer hints and the page under them (the owner, 2026-11-23). On a conversation they float above the input, over the
// text. The settings' controls stand at the right edge, where a hint would lie on them and take a press meant for a switch:
// there the hints stand at the bottom edge, and the page ends above them while any shows.
public sealed partial class ShellView
{
    /// <summary>Space between the page and a hint below it.</summary>
    private const double HintGap = 12;

    /// <summary>However many hints show, the page keeps this much.</summary>
    private const double MinPageHeight = 120;

    private Thickness _pageMargin;
    private Thickness _hintMargin;
    private ShellViewModel? _watched;

    /// <summary>What had the focus when a hint's × was pressed (the input box, typically); it gets it back once the hint is gone.</summary>
    private IInputElement? _focusBeforeHint;

    private void AttachHints()
    {
        _pageMargin = PageHost.Margin;
        _hintMargin = NewsToasts.Margin;

        // A hint never takes the focus (2026-11-10): pressing its × must not leave the reader's input box without it.
        NewsToasts.AddHandler(PointerPressedEvent, OnHintPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        NewsToasts.AddHandler(Button.ClickEvent, OnHintClicked, RoutingStrategies.Bubble, handledEventsToo: true);
        NewsToasts.SizeChanged += (_, _) => ArrangeHints();
        ContentArea.SizeChanged += (_, _) => ArrangeHints();
        DataContextChanged += (_, _) => WatchSection(ViewModel);
        AttachedToVisualTree += (_, _) => WatchSection(ViewModel);
        DetachedFromVisualTree += (_, _) => WatchSection(null);
    }

    private void OnHintPressed(object? sender, PointerPressedEventArgs e)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        _focusBeforeHint = focused is Visual visual && !NewsToasts.IsVisualAncestorOf(visual) ? focused : null;
    }

    private void OnHintClicked(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Button { Name: "CloseNewsToast" } || _focusBeforeHint is not { } before)
        {
            return;
        }

        _focusBeforeHint = null;

        // After the hint has gone (the command runs after the click is raised).
        Dispatcher.UIThread.Post(() =>
        {
            if (before is Visual { IsEffectivelyVisible: true } visual && visual.IsAttachedToVisualTree())
            {
                before.Focus();
            }
        });
    }

    private void WatchSection(ShellViewModel? shell)
    {
        if (_watched is not null)
        {
            _watched.PropertyChanged -= OnShellChanged;
        }

        _watched = shell;
        if (shell is not null)
        {
            shell.PropertyChanged += OnShellChanged;
        }

        ArrangeHints();
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.IsSettings))
        {
            ArrangeHints();
        }
    }

    private void ArrangeHints()
    {
        var inSettings = _watched?.IsSettings == true;
        NewsToasts.Margin = inSettings ? new Thickness(_hintMargin.Left, _hintMargin.Top, _hintMargin.Right, _pageMargin.Bottom) : _hintMargin;
        var height = NewsToasts.Bounds.Height;
        var room = inSettings && height > 0 ? height + HintGap : 0;

        // What the page could have without any hint is what is left of it now and what it already gave up.
        var available = PageHost.Bounds.Height + PageHost.Margin.Bottom - _pageMargin.Bottom;
        if (available > 0)
        {
            room = Math.Min(room, Math.Max(0, available - MinPageHeight));
        }

        PageHost.Margin = new Thickness(_pageMargin.Left, _pageMargin.Top, _pageMargin.Right, _pageMargin.Bottom + room);
        FitHints();
    }

    /// <summary>
    /// The hints together take at most a third of the content area's height, so a small window keeps the page's own buttons
    /// clear: as many as fit stay (at least one), the oldest go first. Measured from the cards shown, else a one-line card.
    /// </summary>
    private void FitHints()
    {
        if (_news is not { } news || ContentArea.Bounds.Height <= 0)
        {
            return;
        }

        var spacing = (NewsToasts.ItemsPanelRoot as StackPanel)?.Spacing ?? 0;
        var cards = NewsToasts.GetRealizedContainers().Where(c => c.IsVisible && c.Bounds.Height > 0).ToList();
        if (cards.Count > 0)
        {
            _hintPitch = cards.Average(c => c.Bounds.Height) + spacing;
        }

        news.Room = Math.Max(1, (int)Math.Floor(((ContentArea.Bounds.Height * HintShare) + spacing) / _hintPitch));
    }

    /// <summary>The share of the content area's height the hints may take together.</summary>
    internal const double HintShare = 1.0 / 3;

    /// <summary>One card and the gap after it, as last measured; a one-line card until one shows.</summary>
    private double _hintPitch = 70;
}
