using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Mindweave.Core.Branches;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.Views.Conversations;

/// <summary>
/// One answer rendered as Markdown. A finished answer is parsed once in full (deterministic layout, so source
/// anchors resolve the same way after a restart); a streaming answer feeds LiveMarkdown's live builder, which
/// only appends. The view turns a native selection into a <see cref="BranchSelection"/> and back.
/// </summary>
public sealed partial class AnswerView : UserControl
{
    /// <summary>Space between the selection and its floating action.</summary>
    internal const double ActionGap = 6;

    private const string HighlightResource = "SourceHighlight";
    private const string HighlightTextResource = "SourceHighlightText";
    private const string HighlightMarkResource = "SourceHighlightMark";

    private readonly MarkdownRenderer _renderer = new();

    /// <summary>Shows the answer as plain text when its formulas or formatting cannot be drawn (D2 §2.5).</summary>
    private readonly RenderGuard _guard;
    private MessageItemViewModel? _item;
    private ObservableStringBuilder? _live;
    private string _shown = string.Empty;

    /// <summary>The words on 创建分支: they say 正在创建分支… while the branch is written.</summary>
    private readonly TextBlock _branchLabel;

    /// <summary>A branch from this answer's selection is being written: the card stays, its button disabled.</summary>
    private bool _creating;

    /// <summary>A finished answer waiting to be rendered (see <see cref="ConversationView"/>'s progressive opening); null once shown.</summary>
    private string? _pending;
    private readonly Border _placeholder = new() { Name = "AnswerPlaceholder" };
    private ScrollViewer? _scroller;
    private TopLevel? _topLevel;
    private ConversationView? _conversation;

    /// <summary>
    /// What the reader selected in this streaming answer, as text per block. Re-rendering can shift the displayed text under
    /// unchanged offsets (a closing emphasis drops its markers), so after each layout the selection is put back on this
    /// text (<see cref="KeepSelectionOnItsText"/>), and it is what is handed over when the answer ends.
    /// </summary>
    private IReadOnlyList<CarriedSegment>? _chosen;

    public AnswerView()
    {
        InitializeComponent();
        _guard = new RenderGuard(_renderer);
        BodyHost.Content = _guard;
        // Links in answers are never followed; a 出处 opens the viewer at its passage (requirements §10.4.5).
        _renderer.LinkClick += (_, e) =>
        {
            e.Handled = true;
            if (CitationLinks.NumberOf(e.HRef) is { } number)
            {
                _item?.OpenCitation(number);
            }
        };
        // A new press or key starts a new selection gesture: the chosen text is set again when it ends.
        _renderer.AddHandler(PointerPressedEvent, (_, _) => _chosen = null, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        _renderer.AddHandler(KeyDownEvent, (_, _) => _chosen = null, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        _renderer.AddHandler(PointerReleasedEvent, (_, _) => OnSelectionGestureEnded(), RoutingStrategies.Bubble, handledEventsToo: true);
        _renderer.AddHandler(KeyUpEvent, (_, _) => OnSelectionGestureEnded(), RoutingStrategies.Bubble, handledEventsToo: true);

        // The floating action (S7 round 3): a small raised card with the branch icon and 创建分支. It lives in the
        // nearest overlay layer while a selection is shown (see ShowSelectionActions), never inside the answer. In the
        // main window that is the page's own layer, under the window's dialog scrims, so a dialog covers it too.
        var icon = new PathIcon();
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable("IconBranch"));
        _branchLabel = new TextBlock { Text = UiText.CreateBranch, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        BranchButton = new Button
        {
            Name = nameof(BranchButton),
            Classes = { "quiet" },
            Content = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                Spacing = 6,
                Children = { icon, _branchLabel },
            },
        };
        ToolTip.SetShowOnDisabled(BranchButton, true);
        AutomationProperties.SetName(BranchButton, UiText.CreateBranch);
        BranchButton.Click += (_, _) => _ = CreateBranchAsync();
        AutomationProperties.SetHelpText(BranchButton, UiText.CreateBranchTip);
        // 引用 beside it (requirements §10.11.1): the passage joins the composer's quotes; nothing else changes.
        var quoteIcon = new PathIcon();
        quoteIcon.Bind(PathIcon.DataProperty, quoteIcon.GetResourceObservable("IconQuote"));
        QuoteButton = new Button
        {
            Name = nameof(QuoteButton),
            Classes = { "quiet" },
            Content = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                Spacing = 6,
                Children = { quoteIcon, new TextBlock { Text = UiText.Quote, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center } },
            },
        };
        ToolTip.SetTip(QuoteButton, UiText.QuoteTip);
        AutomationProperties.SetName(QuoteButton, UiText.Quote);
        AutomationProperties.SetHelpText(QuoteButton, UiText.QuoteTip);
        QuoteButton.Click += (_, _) => Quote();
        SelectionActions = new Border
        {
            Name = nameof(SelectionActions),
            Classes = { "selection-actions" },
            Child = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 2, Children = { BranchButton, QuoteButton } },
            IsVisible = false,
        };

        // The action follows the selection when the page scrolls or resizes (raised inside the layout pass, after the
        // answer has been arranged at its new place) and when the answer is laid out again (a narrower window rewraps it).
        EffectiveViewportChanged += (_, _) => PlaceSelectionActions();
        ActualThemeVariantChanged += OnThemeChanged;
        _renderer.SizeChanged += (_, _) => PlaceSelectionActions();
        _renderer.LayoutUpdated += (_, _) => KeepSelectionOnItsText();
    }

    /// <summary>The floating card next to the selection; in the nearest overlay layer only while it is shown.</summary>
    internal Border SelectionActions { get; }

    /// <summary>创建分支 on the floating card.</summary>
    internal Button BranchButton { get; }

    /// <summary>引用 on the floating card.</summary>
    internal Button QuoteButton { get; }

    /// <summary>The Markdown the renderer shows now; anchors are relative to exactly this text.</summary>
    internal string Markdown => _shown;

    internal MarkdownRenderer Renderer => _renderer;

    /// <summary>The guard around the renderer (tests).</summary>
    internal RenderGuard Guard => _guard;

    /// <summary>False while a streamed update is still being laid out, or the answer is not rendered yet; positions measured then are not trustworthy.</summary>
    internal bool IsLayoutCurrent => _pending is null && (_live is null || _renderer.DocumentUpdate?.Version == _live.Version);

    /// <summary>The answer's text is rendered (not a placeholder waiting for its turn).</summary>
    internal bool IsRendered => _pending is null;

    /// <summary>
    /// Renders a finished answer that was waiting (health check 2026-11-12, performance-2): the page renders the answers
    /// around the reading position first and the rest afterwards, a few at a time. Does nothing when already rendered.
    /// </summary>
    internal void RenderNow()
    {
        if (_pending is not { } markdown)
        {
            return;
        }

        _pending = null;
        _guard.Show(markdown, r => r.DocumentUpdate = new MarkdownDocumentUpdate.Full(Parse(markdown)));
        _shown = markdown;
        BodyHost.Content = _guard;
        TakeOverSelection();
        UpdateBranchButton();
    }

    /// <summary>
    /// A rough height for an answer not rendered yet, so the scroll bar is about right meanwhile: lines of about 40
    /// characters (CJK at the page's width and size) plus a gap per paragraph.
    /// </summary>
    internal static double EstimatedHeight(string markdown)
    {
        var paragraphs = markdown.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        return Math.Max(24, paragraphs.Sum(p => (Math.Ceiling(p.Length / 40.0) * 26) + 8));
    }

    /// <summary>The selection as a branch request, or null when nothing is selected or the answer cannot be branched from.</summary>
    internal BranchSelection? CaptureSelection()
    {
        if (_item is not { CanBranch: true } item || !IsLayoutCurrent || !SourceAnchors.HasSelection(_renderer))
        {
            return null;
        }

        try
        {
            var anchor = SourceAnchors.Capture(_shown, _renderer);
            return new BranchSelection(item.Id, 0, SourceAnchors.QuoteOf(anchor), SourceAnchors.Serialize(anchor), SourceAnchors.FormatVersion, SourceAnchors.RenderProfile);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Highlights a branch's source (it does not select it); returns its top relative to <paramref name="relativeTo"/>, or null if it cannot be located exactly.</summary>
    internal double? RevealSource(BranchSource source, Visual relativeTo) =>
        LocateSource(source, highlight: true) is { } segment ? SourceAnchors.TopOf(segment, relativeTo) : null;

    internal ResolvedSegment? LocateSource(BranchSource source, bool highlight = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source is not { AnchorFormatVersion: SourceAnchors.FormatVersion, RenderProfile: { } profile, SourceBlock: 0 or null, AnchorJson: { } anchor } || !SourceAnchors.CompatibleProfiles.Contains(profile))
        {
            return null;
        }

        try
        {
            var stored = SourceAnchors.Deserialize(anchor);
            var resolved = highlight
                ? SourceAnchors.Restore(stored, _shown, _renderer, HighlightPaint())
                : SourceAnchors.Resolve(stored, _shown, _renderer);
            return resolved[0];
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Highlights the paragraphs holding characters <paramref name="start"/> to <paramref name="end"/> of this answer's text (a
    /// passage a search found); returns the top of the first relative to <paramref name="relativeTo"/>, or null when none is shown.
    /// </summary>
    internal double? RevealPassage(int start, int end, Visual relativeTo) =>
        SourceAnchors.HighlightRange(_renderer, start, end, HighlightPaint()) is { } first ? SourceAnchors.TopOf(first, relativeTo) : null;

    /// <summary>
    /// The highlight colours of the theme this answer is shown in: the tint, the text on it and the line under it. A
    /// lookup without the theme finds nothing in the theme dictionaries (the fallback used to be a bright khaki,
    /// unreadable under dark text colours, S7 round 4); a missing tint is transparent, a missing text colour or line none.
    /// </summary>
    private SourceHighlightPaint HighlightPaint() =>
        new(ThemeBrush(HighlightResource) ?? Brushes.Transparent, ThemeBrush(HighlightTextResource), ThemeBrush(HighlightMarkResource));

    private IBrush? ThemeBrush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    /// <summary>A theme switch while a source passage is highlighted recolours the highlight in place.</summary>
    private void OnThemeChanged(object? sender, EventArgs e) => SourceAnchors.RecolorHighlight(_renderer, HighlightPaint());

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_item is not null)
        {
            _item.PropertyChanged -= OnItemChanged;
            HandOverSelection();
        }

        // The message template hosts this view for questions too (hidden); only answers are rendered.
        _item = DataContext is MessageItemViewModel { IsAnswer: true } answer ? answer : null;
        _live = null;
        _shown = string.Empty;
        _pending = null;
        BodyHost.Content = _guard;

        // Shown once attached, when the page it is on is known (it may render it later; see RenderNow).
        if (_item is not null && this.IsAttachedToVisualTree())
        {
            _item.PropertyChanged += OnItemChanged;
            Show(_item.Body);
            TakeOverSelection();
        }

        UpdateBranchButton();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_item is not null)
        {
            _item.PropertyChanged -= OnItemChanged;
        }

        // Leaving the page (or the answer being removed) takes the floating card with it.
        HandOverSelection();
        HideSelectionActions();
        _scroller = null;
        _conversation = null;
        _topLevel?.RemoveHandler(GotFocusEvent, OnFocusMoved);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroller = this.FindAncestorOfType<ScrollViewer>();
        _conversation = this.FindAncestorOfType<ConversationView>();
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(GotFocusEvent, OnFocusMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        if (_item is not null)
        {
            _item.PropertyChanged -= OnItemChanged;
            _item.PropertyChanged += OnItemChanged;
            Show(_item.Body);
            TakeOverSelection();
        }
    }

    /// <summary>
    /// A streaming answer's row is replaced by a new row for its stored text when it ends (its view switches from the
    /// live builder to a full parse). Text can be selected and copied while it streams, so the selection is handed
    /// over to the page here, as this view leaves, and taken over by the stored answer's view (<see cref="TakeOverSelection"/>).
    /// </summary>
    private void HandOverSelection()
    {
        // The chosen text, not the current offsets: the last update may have shifted the text before the layout pass.
        if (_item is { IsLive: true } live && _conversation is { } page && (_chosen ?? SelectionCarry.Capture(_renderer)) is { } selection)
        {
            var focused = _topLevel?.FocusManager?.GetFocusedElement() is Visual focus && (focus == _renderer || _renderer.IsVisualAncestorOf(focus));
            page.HandOverSelection(live.Id, new CarriedSelection(selection, focused));
        }
    }

    private void TakeOverSelection()
    {
        if (_pending is not null)
        {
            return;
        }

        if (_item is { IsLive: false } stored && _conversation?.TakeOverSelection(stored.Id) is { } selection && SelectionCarry.Apply(_renderer, selection.Segments))
        {
            // Focus went with the old view; take it back (once this view's controls are attached and can hold it) unless
            // something else has it since, so the copy gesture still copies the selection.
            if (selection.Focused)
            {
                Dispatcher.UIThread.Post(RestoreFocus, DispatcherPriority.Loaded);
            }

            UpdateBranchButton();
        }
    }

    private void RestoreFocus()
    {
        if (_topLevel is { FocusManager: { } focus } top && focus.GetFocusedElement() is var focused && (focused is null || ReferenceEquals(focused, top))
            && SourceAnchors.HasSelection(_renderer))
        {
            _renderer.Focus();
        }
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MessageItemViewModel.Body))
        {
            Show(_item!.Body);
        }
        else if (e.PropertyName is nameof(MessageItemViewModel.CanBranch) or nameof(MessageItemViewModel.IsBranchPaused))
        {
            UpdateBranchButton();
        }
    }

    private void Show(string markdown)
    {
        if (markdown == _shown && (_live is not null || _renderer.DocumentUpdate is not null))
        {
            return;
        }

        // A finished answer on a page that is still placing itself waits for its turn (a placeholder of about its height).
        // The page is looked up here too: the data context can arrive during attachment, before OnAttachedToVisualTree.
        _conversation ??= this.IsAttachedToVisualTree() ? this.FindAncestorOfType<ConversationView>() : null;
        var finished = _item is not { CanBranch: false, IsInProgress: true };
        if (finished && (_pending is not null || (_renderer.DocumentUpdate is null && _live is null && _conversation is { DefersRendering: true })))
        {
            var first = _pending is null;
            _pending = markdown;
            _placeholder.Height = EstimatedHeight(markdown);
            BodyHost.Content = _placeholder;
            if (first)
            {
                _conversation!.Defer(this);
            }

            return;
        }

        if (_item is { CanBranch: false, IsInProgress: true } && (_live is null || markdown.StartsWith(_shown, StringComparison.Ordinal)))
        {
            // Streaming only ever appends; the builder re-parses in the background and updates controls incrementally.
            if (_live is null)
            {
                _live = new ObservableStringBuilder();
                _renderer.MarkdownBuilder = _live;
                _shown = string.Empty;
            }

            _guard.Source = markdown;
            _live.Append(markdown[_shown.Length..]);
        }
        else
        {
            _live = null;
            _guard.Show(markdown, r => r.DocumentUpdate = new MarkdownDocumentUpdate.Full(Parse(markdown)));
        }

        _shown = markdown;
    }

    /// <summary>A finished answer's document: its [n] made clickable when they name a 出处 or a quote of its question (D-054).</summary>
    private Markdig.Syntax.MarkdownDocument Parse(string markdown)
    {
        var document = AnswerMarkdown.Parse(markdown);
        if (_item is { IsAnswer: true } item && item.CitationNumbers is { Count: > 0 } numbers)
        {
            CitationLinks.Apply(document, numbers);
        }

        return document;
    }

    /// <summary>
    /// While the answer streams, keeps the selection on the text the reader chose: if a re-render shifted the displayed text,
    /// the selection moves to where that text now is, or is cleared when it is no longer shown.
    /// </summary>
    private void KeepSelectionOnItsText()
    {
        if (_chosen is not { } chosen || _item is not { IsLive: true })
        {
            return;
        }

        if (SelectionCarry.Same(SelectionCarry.Capture(_renderer), chosen))
        {
            return;
        }

        if (!SelectionCarry.Apply(_renderer, chosen))
        {
            _chosen = null;
            ClearSelection();
            return;
        }

        _chosen = SelectionCarry.Capture(_renderer);
        UpdateBranchButton();
    }

    /// <summary>Clears this answer's selection, and with it the floating action.</summary>
    internal void ClearSelection()
    {
        _chosen = null;
        foreach (var block in SourceAnchors.Blocks(_renderer))
        {
            block.SelectionStart = 0;
            block.SelectionEnd = 0;
        }

        UpdateBranchButton();
    }

    /// <summary>A selection made here replaces any selection in another answer: one floating action on the page at a time.</summary>
    private void OnSelectionGestureEnded()
    {
        _chosen = _item is { IsLive: true } ? SelectionCarry.Capture(_renderer) : null;
        if (SourceAnchors.HasSelection(_renderer) && this.FindAncestorOfType<ConversationView>() is { } page)
        {
            foreach (var other in page.GetVisualDescendants().OfType<AnswerView>().Where(a => a != this))
            {
                other.ClearSelection();
            }
        }

        UpdateBranchButton();
    }

    /// <summary>Typing somewhere else (the composer, a rename box) ends the selection, so no stale action floats over earlier answers.</summary>
    private void OnFocusMoved(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is TextBox && SourceAnchors.HasSelection(_renderer))
        {
            ClearSelection();
        }
    }

    private void UpdateBranchButton()
    {
        // While storage is paused the entry stays in sight, disabled, and says why (§9.3); the selection is kept for copying.
        var paused = _item is { IsBranchPaused: true };
        BranchButton.IsEnabled = !paused && !_creating;
        _branchLabel.Text = _creating ? UiText.CreatingBranch : UiText.CreateBranch;
        // Paused: why it is disabled; otherwise what it does and its shortcut (a11y-2, 2026-11-13).
        ToolTip.SetTip(BranchButton, paused ? UiText.StoragePausedReason : UiText.CreateBranchTip);

        if (_item is { CanBranch: true } && SourceAnchors.HasSelection(_renderer))
        {
            ShowSelectionActions();
        }
        else
        {
            HideSelectionActions();
        }
    }

    private void ShowSelectionActions()
    {
        if (SelectionActions.Parent is null && OverlayLayer.GetOverlayLayer(this) is { } layer)
        {
            layer.Children.Add(SelectionActions);
        }

        PlaceSelectionActions();
    }

    private void HideSelectionActions()
    {
        SelectionActions.IsVisible = false;
        if (SelectionActions.Parent is OverlayLayer layer)
        {
            layer.Children.Remove(SelectionActions);
        }
    }

    /// <summary>
    /// Puts the floating action just above the selection's first visible line, starting at its left edge (kept inside
    /// the answer); below its last visible line when above would leave the page's visible area; at the top of that area
    /// when the selection fills it. Hidden, but kept, while the selection is scrolled out of sight.
    /// </summary>
    private void PlaceSelectionActions()
    {
        if (SelectionActions.Parent is not OverlayLayer layer || this.TranslatePoint(default, layer) is not { } origin)
        {
            return;
        }

        var viewport = _scroller?.TranslatePoint(default, layer) is { } corner ? new Rect(corner, _scroller.Viewport) : new Rect(layer.Bounds.Size);
        var lines = SourceAnchors.SelectionRects(_renderer, layer).Where(l => l.Bottom > viewport.Top && l.Top < viewport.Bottom).ToArray();
        SelectionActions.IsVisible = lines.Length > 0;
        if (lines.Length == 0)
        {
            return;
        }

        SelectionActions.Measure(Size.Infinity);
        var size = SelectionActions.DesiredSize;
        var left = Math.Max(origin.X, viewport.Left);
        var right = Math.Min(origin.X + Bounds.Width, viewport.Right);
        var x = Math.Clamp(lines[0].X, left, Math.Max(left, right - size.Width));
        var y = lines[0].Y - size.Height - ActionGap;
        if (y < viewport.Top)
        {
            y = lines[^1].Bottom + ActionGap;
            if (y + size.Height > viewport.Bottom)
            {
                y = viewport.Top + ActionGap;
            }
        }

        Canvas.SetLeft(SelectionActions, x);
        Canvas.SetTop(SelectionActions, y);
    }

    /// <summary>
    /// The keyboard route to a branch (health check 2026-11-12, a11y-2): ⌘/Ctrl+Shift+B on the page creates one from this
    /// answer's selection. False when this answer has no selection that can be branched from.
    /// </summary>
    internal bool TryCreateBranchFromSelection()
    {
        if (CaptureSelection() is null)
        {
            return false;
        }

        _ = CreateBranchAsync();
        return true;
    }

    /// <summary>Adds the selection to the composer's quotes; false when nothing here can be quoted.</summary>
    internal bool Quote()
    {
        if (CaptureSelection() is { } selection && this.FindAncestorOfType<ConversationView>()?.DataContext is ConversationViewModel page)
        {
            HideSelectionActions();
            return page.Quote(selection);
        }

        return false;
    }

    /// <summary>
    /// The card stays while the branch is written, saying so (gap-branch-anchor-6); once made the branch opens and the card
    /// goes, and after a refusal the card is back for the selection still there. A selection that cannot be read says why.
    /// </summary>
    private async Task CreateBranchAsync()
    {
        if (_creating || this.FindAncestorOfType<ConversationView>()?.DataContext is not ConversationViewModel page)
        {
            return;
        }

        if (CaptureSelection() is not { } selection)
        {
            if (_item is { CanBranch: true } && SourceAnchors.HasSelection(_renderer))
            {
                page.ReportSelectionNotCaptured();
            }

            return;
        }

        _creating = true;
        UpdateBranchButton();
        bool created;
        try
        {
            created = await page.CreateBranchAsync(selection);
        }
        finally
        {
            _creating = false;
        }

        if (created)
        {
            HideSelectionActions();
        }
        else
        {
            UpdateBranchButton();
        }
    }
}
