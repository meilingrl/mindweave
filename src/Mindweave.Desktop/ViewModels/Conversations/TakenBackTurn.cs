using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// A question taken back and its attempts (requirements v0.50 §6.2, D-061), folded into one quiet line 「已撤回的提问」 that
/// opens to show them. The question and its answers share one, so the line opens them together; it is kept across
/// reloads of the page, so an opened turn stays open; a new page of the conversation starts with it closed. Besides its own
/// toggle, the page opens it when it is brought to a message inside (a branch's source, a search hit, a quote, a reading
/// place restored inside it), so that message is shown; a reading place on the closed line leaves it closed.
/// </summary>
public sealed partial class TakenBackTurn(MessageId question) : ObservableObject
{
    public MessageId Question { get; } = question;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleTip))]
    public partial bool IsOpen { get; set; }

    public static string Label => UiText.TakenBackQuestion;

    public string ToggleTip => IsOpen ? UiText.TakenBackHide : UiText.TakenBackShow;

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;
}
