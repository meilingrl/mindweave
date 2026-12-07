using Avalonia.Controls;
using Avalonia.Input;

namespace Mindweave.Desktop.Views;

/// <summary>
/// The sidebar's rows, built only while in view (2026-12-07). The arrow keys, Home and End on a row do nothing, as with the
/// panel that built every row: a virtualizing panel would move the focus with them (and out of the list). Tab goes from
/// row to row through <see cref="ConversationListView"/>; Page Up and Page Down scroll the list.
/// </summary>
public sealed class ConversationRowsPanel : VirtualizingStackPanel, INavigableContainer
{
    IInputElement? INavigableContainer.GetControl(NavigationDirection direction, IInputElement? from, bool wrap) => null;
}
