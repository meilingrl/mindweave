using CommunityToolkit.Mvvm.ComponentModel;
using Mindweave.Application.Summaries;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

public sealed partial class ConversationItemViewModel(ConversationId id, ConversationListViewModel? owner = null) : ViewModelBase
{
    public ConversationId Id { get; } = id;

    /// <summary>The list that holds the row; its context menu's commands take the row as their parameter.</summary>
    public ConversationListViewModel? Owner { get; } = owner;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutomationName))]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>
    /// The one light marker the row shows (requirements §6.1: no permanent status label), most urgent first: running,
    /// needs attention, unread.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarker), nameof(IsGenerating), nameof(NeedsAttention), nameof(IsUnread), nameof(MarkerHint), nameof(HelpText))]
    [NotifyPropertyChangedFor(nameof(ShownMark), nameof(ShowsSpinner), nameof(ShowsAttention), nameof(ShowsUnreadDot), nameof(ShownMarkerHint))]
    [NotifyPropertyChangedFor(nameof(SummarizeBlockedReason), nameof(CanSummarize), nameof(WriteRecapBlockedReason), nameof(CanWriteRecap), nameof(ArchiveBlockedReason), nameof(CanArchive), nameof(DeleteBlockedReason), nameof(CanDelete))]
    [NotifyPropertyChangedFor(nameof(ContinueBlockedReason), nameof(CanContinue))]
    public partial ConversationMark Mark { get; set; }

    /// <summary>Tooltip and accessible name of the conversation's own marker; null without one.</summary>
    public string? MarkerHint => HintOf(Mark);

    public bool HasMarker => Mark != ConversationMark.None;

    /// <summary>Drawn as a small accent spinner: an answer is queued or being written, or a summary is.</summary>
    public bool IsGenerating => Mark is ConversationMark.Answering or ConversationMark.Summarizing;

    /// <summary>Drawn as a small round error badge with "!".</summary>
    public bool NeedsAttention => Mark == ConversationMark.NeedsAttention;

    /// <summary>Drawn as a small accent dot: an answer finished while the conversation was not on screen.</summary>
    public bool IsUnread => Mark == ConversationMark.Unread;

    /// <summary>The stored state of the last answer, kept so the marker can be worked out again without a reload.</summary>
    internal MessageState? LastAnswerState { get; set; }

    /// <summary>The conversation shown in the content area (the row's "current" look), not the multi-selection.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Part of the sidebar's multi-selection (Ctrl/Cmd or Shift click, or the 选择 mode's checkbox).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutomationName))]
    public partial bool IsChecked { get; set; }

    /// <summary>The row's accessible name: its title, and whether it is part of the multi-selection (drawn only as a tick).</summary>
    public string AutomationName => IsChecked ? UiText.CheckedRowName(Title) : Title;

    /// <summary>It came from a shared file and nothing was said in it (requirements §10.7): its title is muted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnexploredHint), nameof(HelpText))]
    public partial bool IsUnexplored { get; set; }

    /// <summary>The row's tooltip while it is not explored yet; null otherwise.</summary>
    public string? UnexploredHint => IsUnexplored ? UiText.NotExplored : null;

    /// <summary>Read after the name by a screen reader: the marker drawn, or that it is not explored yet.</summary>
    public string? HelpText => ShownMarkerHint ?? UnexploredHint;

    /// <summary>Branch level: 0 for a root conversation. The view shows it as indentation (<c>Views.TreeIndent</c>), not as a separate tree control.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBranch))]
    public partial int Depth { get; set; }

    /// <summary>A branch, drawn with a small corner glyph so the tree reads as a hierarchy, not only as indentation.</summary>
    public bool IsBranch => Depth > 0;

    // ── Folding branches (requirements §6.1 folding, D-059) ───────────────────────────────────────────────────────
    // The conversation's own Mark drives its menu; a folded row draws the most urgent mark of itself and what it hides.

    /// <summary>Branches are listed below this row: it can fold, and shows the chevron after its title.</summary>
    [ObservableProperty]
    public partial bool HasBranches { get; set; }

    /// <summary>The user folded it: everything below it is hidden and the chevron always shows ›.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownMark), nameof(ShowsSpinner), nameof(ShowsAttention), nameof(ShowsUnreadDot), nameof(ShownMarkerHint), nameof(HelpText))]
    public partial bool IsFolded { get; set; }

    /// <summary>A row above it is folded: the row is not drawn and takes no part in a Shift click's range.</summary>
    [ObservableProperty]
    public partial bool IsHiddenByFold { get; set; }

    /// <summary>The most urgent mark among the rows below it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownMark), nameof(ShowsSpinner), nameof(ShowsAttention), nameof(ShowsUnreadDot), nameof(ShownMarkerHint), nameof(HelpText))]
    public partial ConversationMark MarkBelow { get; set; }

    /// <summary>The chevron's tooltip and accessible name: what a click does, and on a folded row what it hides.</summary>
    [ObservableProperty]
    public partial string? FoldHint { get; set; }

    /// <summary>The mark the row draws: its own, or on a folded row the most urgent of its own and those it hides.</summary>
    public ConversationMark ShownMark => IsFolded ? MostUrgent(Mark, MarkBelow) : Mark;

    public bool ShowsSpinner => ShownMark is ConversationMark.Answering or ConversationMark.Summarizing;

    public bool ShowsAttention => ShownMark == ConversationMark.NeedsAttention;

    public bool ShowsUnreadDot => ShownMark == ConversationMark.Unread;

    /// <summary>Tooltip and accessible name of the marker drawn; null without one.</summary>
    public string? ShownMarkerHint => HintOf(ShownMark);

    /// <summary>The more urgent of two marks, in the order every row uses: answering, summarizing, needs attention, new answer.</summary>
    public static ConversationMark MostUrgent(ConversationMark a, ConversationMark b) =>
        a == ConversationMark.None ? b : b == ConversationMark.None ? a : (ConversationMark)Math.Min((int)a, (int)b);

    private static string? HintOf(ConversationMark mark) => mark switch
    {
        ConversationMark.Answering => UiText.MarkerGenerating,
        ConversationMark.Summarizing => UiText.MarkerSummarizing,
        ConversationMark.NeedsAttention => UiText.MarkerNeedsAttention,
        ConversationMark.Unread => UiText.MarkerNewAnswer,
        _ => null,
    };

    // ── The row's context menu (2026-11-10) ───────────────────────────────────────────────────────────────────────
    // An entry is disabled, with the refusal as its tooltip, when the same action on the page would be refused now.

    /// <summary>Storage takes no writes (requirements §9.3): every entry that writes is disabled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenameBlockedReason), nameof(CanRename), nameof(SummarizeBlockedReason), nameof(CanSummarize), nameof(WriteRecapBlockedReason), nameof(CanWriteRecap))]
    [NotifyPropertyChangedFor(nameof(ArchiveBlockedReason), nameof(CanArchive), nameof(DeleteBlockedReason), nameof(CanDelete))]
    [NotifyPropertyChangedFor(nameof(ContinueBlockedReason), nameof(CanContinue))]
    public partial bool IsStoragePaused { get; set; }

    /// <summary>An answer or summary runs in a listed branch below this row; archiving or deleting the row would take it along.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArchiveBlockedReason), nameof(CanArchive), nameof(DeleteBlockedReason), nameof(CanDelete))]
    public partial bool IsBusyBelow { get; set; }

    public string? RenameBlockedReason => IsStoragePaused ? UiText.RowStoragePaused : null;

    public bool CanRename => RenameBlockedReason is null;

    /// <summary>As the summary service refuses: no summary while an answer of it or another summary of it runs (§6.4).</summary>
    public string? SummarizeBlockedReason =>
        IsStoragePaused ? UiText.RowStoragePaused
        : Mark == ConversationMark.Answering ? UiText.SummarizeRejected(SummarizeRejection.AnswerInProgress)
        : Mark == ConversationMark.Summarizing ? UiText.SummarizeRejected(SummarizeRejection.SummaryInProgress)
        : null;

    public bool CanSummarize => SummarizeBlockedReason is null;

    /// <summary>写回顾 waits while an answer of it is still growing: the recap covers finished answers only (§10.10.8).</summary>
    public string? WriteRecapBlockedReason =>
        IsStoragePaused ? UiText.RowStoragePaused
        : Mark == ConversationMark.Answering ? UiText.RecapAnswerRunning
        : null;

    public bool CanWriteRecap => WriteRecapBlockedReason is null;

    /// <summary>As a branch that continues the conversation refuses: it takes all of it, so no answer of it may still be growing.</summary>
    public string? ContinueBlockedReason =>
        IsStoragePaused ? UiText.RowStoragePaused
        : Mark == ConversationMark.Answering ? UiText.BranchRejected(BranchRejection.AnswerNotFinished)
        : null;

    public bool CanContinue => ContinueBlockedReason is null;

    /// <summary>As archiving refuses: nothing running in the conversation or the branches it takes along.</summary>
    public string? ArchiveBlockedReason => IsStoragePaused ? UiText.RowStoragePaused : IsGenerating || IsBusyBelow ? UiText.RowArchiveBusy : null;

    public bool CanArchive => ArchiveBlockedReason is null;

    /// <summary>As a delete refuses before asking: nothing running in its scope.</summary>
    public string? DeleteBlockedReason => IsStoragePaused ? UiText.RowStoragePaused : IsGenerating || IsBusyBelow ? UiText.RowDeleteBusy : null;

    public bool CanDelete => DeleteBlockedReason is null;

    /// <summary>The row shows a box to type its new name in, in place of its title.</summary>
    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;
}
