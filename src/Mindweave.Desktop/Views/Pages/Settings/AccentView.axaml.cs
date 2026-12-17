using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Mindweave.Application.Preferences;
using Mindweave.Desktop.Themes;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Views.Pages.Settings;

/// <summary>The picker edits a raw RGB value. The rest of the window shows the adjusted accent.</summary>
public sealed partial class AccentView : UserControl
{
    private AccentPanel? _editing;
    private bool _syncing;
    private int? _valid;

    public AccentView()
    {
        InitializeComponent();
        SegmentKeys.Attach(AccentPicker);
        AccentReset.Click += (_, _) =>
        {
            if (DataContext is AccentPanel page)
            {
                page.IsBlue = true;
                AccentBlue.Focus();
            }
        };
        var flyout = AccentCustom.Flyout!;
        flyout.Opened += (_, _) => Begin();
        flyout.Closed += (_, _) => End();
        DataContextChanged += (_, _) => CloseEditor();
        AccentCancel.Click += (_, _) => flyout.Hide();
        AccentConfirm.Click += (_, _) => Confirm();
        AccentField.Changed += Pick;
        AccentHue.Changed += Pick;
        AccentHex.TextChanged += (_, _) => ReadHex();
        AccentEditor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                flyout.Hide();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && e.Source is TextBox or ColourSurface)
            {
                Confirm();
                e.Handled = true;
            }
        };
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CloseEditor();
        base.OnDetachedFromVisualTree(e);
    }

    private void CloseEditor()
    {
        if (AccentCustom.Flyout!.IsOpen)
        {
            AccentCustom.Flyout.Hide();
        }

        End();
    }

    private void Begin()
    {
        if (DataContext is not AccentPanel panel)
        {
            return;
        }

        _editing = panel;
        var value = panel.Choice.Value;
        var initial = value.CustomRgb is { } rgb ? AccentPalette.Rgb(rgb) :
            this.TryFindResource("AccentBrush", ActualThemeVariant, out var ink) && ink is ISolidColorBrush brush
                ? brush.Color
                : Colors.Black;
        SetColour(initial.ToHsv(), initial, writeHex: true);
        // The flyout focuses its first child after Opened. Select the text once focus has settled.
        Dispatcher.UIThread.Post(() =>
        {
            if (_editing == panel && AccentCustom.Flyout!.IsOpen && AccentHex.Focus())
            {
                AccentHex.SelectAll();
            }
        }, DispatcherPriority.Loaded);
    }

    private void End()
    {
        _editing?.Cancel();
        _editing = null;
    }

    private void Pick(object? sender, HsvColor colour)
    {
        SetColour(colour, colour.ToRgb(), writeHex: true);
    }

    private void ReadHex()
    {
        if (_syncing || _editing is null)
        {
            return;
        }

        if (!AccentChoice.TryHex(AccentHex.Text, out var rgb))
        {
            _valid = null;
            AccentConfirm.IsEnabled = false;
            AccentError.IsVisible = true;
            return;
        }

        if (_valid != rgb)
        {
            var colour = AccentPalette.Rgb(rgb);
            SetColour(colour.ToHsv(), colour, writeHex: false);
        }
    }

    private void SetColour(HsvColor hsv, Color colour, bool writeHex)
    {
        _valid = (colour.R << 16) | (colour.G << 8) | colour.B;
        AccentField.Colour = hsv;
        AccentHue.Colour = hsv;
        AccentSeed.Background = new SolidColorBrush(colour);
        AccentConfirm.IsEnabled = true;
        AccentError.IsVisible = false;
        if (writeHex)
        {
            _syncing = true;
            AccentHex.Text = $"#{_valid:X6}";
            _syncing = false;
        }

        _editing?.Preview(_valid.Value);
    }

    private void Confirm()
    {
        ReadHex();
        if (_valid is { } rgb)
        {
            _editing?.Commit(rgb);
            AccentCustom.Flyout!.Hide();
        }
    }
}
