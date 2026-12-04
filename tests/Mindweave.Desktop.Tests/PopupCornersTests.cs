using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Every drop-down list and menu flyout is a rounded card whose rows sit inside it, inset from its edge and rounded, so a
/// row's band never crosses the card's corners (owner, 2026-12-04: the quote panel's target list and a sent question's
/// Copy menu).
/// </summary>
public sealed class PopupCornersTests
{
    private const double Inset = 5;

    [AvaloniaFact]
    public void A_drop_down_list_keeps_its_rows_inside_its_rounded_card()
    {
        var combo = new ComboBox { ItemsSource = new[] { "“火车历史”中的新探索", "“读书”中的新探索", "当前打开的会话：轨距" }, SelectedIndex = 0, Width = 320 };
        var window = Show(combo);
        combo.IsDropDownOpen = true;
        Settle(window);

        var popup = combo.GetVisualDescendants().OfType<Popup>().Single(p => p.Name == "PART_Popup");
        var card = Assert.IsType<Border>(popup.Child);
        Assert.Equal("PopupBorder", card.Name);
        Assert.Equal(new CornerRadius(12), card.CornerRadius);
        var rows = card.GetVisualDescendants().OfType<ComboBoxItem>().ToList();
        Assert.Equal(3, rows.Count);
        foreach (var row in rows)
        {
            Assert.Equal(new CornerRadius(8), row.CornerRadius);
            AssertInside(row, card);
        }

        Capture(TopLevel.GetTopLevel(card), "popup-drop-down");
        combo.IsDropDownOpen = false;
        window.Close();
    }

    [AvaloniaFact]
    public void A_menu_flyout_keeps_its_entries_inside_its_rounded_card()
    {
        var text = new SelectableTextBlock { Text = "说说火车的历史", Width = 320 };
        var window = Show(text);
        text.SelectAll();
        var flyout = Assert.IsType<MenuFlyout>(text.ContextFlyout);
        flyout.ShowAt(text);
        Settle(window);
        Assert.True(flyout.IsOpen);

        var entry = Assert.IsType<MenuItem>(Assert.Single(flyout.Items));
        var presenter = entry.FindAncestorOfType<MenuFlyoutPresenter>()!;
        var card = presenter.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "LayoutRoot");
        Assert.Equal(new CornerRadius(12), card.CornerRadius);
        var band = entry.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_LayoutRoot");
        Assert.Equal(new CornerRadius(8), band.CornerRadius);
        AssertInside(band, card);

        // The band shows as it does under the pointer.
        ((IPseudoClasses)entry.Classes).Add(":selected");
        Settle(window);
        Capture(TopLevel.GetTopLevel(card), "popup-menu-flyout");
        flyout.Hide();
        window.Close();
    }

    private static void AssertInside(Visual row, Visual card)
    {
        var topLeft = row.TranslatePoint(default, card)!.Value;
        var bottomRight = row.TranslatePoint(new Point(row.Bounds.Width, row.Bounds.Height), card)!.Value;
        Assert.True(topLeft.X >= Inset && topLeft.Y >= Inset, $"row starts at {topLeft}, closer than {Inset} px to the card's edge");
        Assert.True(card.Bounds.Width - bottomRight.X >= Inset && card.Bounds.Height - bottomRight.Y >= Inset,
            $"row ends at {bottomRight} in a card of {card.Bounds.Size}, closer than {Inset} px to its edge");
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 420, Height = 300, Content = new StackPanel { Margin = new Thickness(20), Children = { content } } };
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static void Capture(TopLevel? top, string name)
    {
        var target = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(target) || top is null)
        {
            return;
        }

        Directory.CreateDirectory(target);
        using var frame = top.CaptureRenderedFrame();
        frame?.Save(Path.Combine(target, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
