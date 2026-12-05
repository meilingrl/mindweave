namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>A row's light marker. After None, most urgent first: <see cref="ConversationItemViewModel.MostUrgent"/> relies on this order.</summary>
public enum ConversationMark
{
    None,
    Answering,
    Summarizing,
    NeedsAttention,
    Unread,
}
