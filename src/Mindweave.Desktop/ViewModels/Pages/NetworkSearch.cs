using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.MeaningSearch;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>A title the search box matched, in the results: clicking it selects its dot.</summary>
public sealed partial class TitleHit(ConversationId id, string name, Action<ConversationId> select) : ViewModelBase
{
    public ConversationId Id { get; } = id;

    public string Name { get; } = name;

    [RelayCommand]
    private void Select() => select(Id);
}

/// <summary>A piece of an excerpt: the words searched for are marked.</summary>
public sealed record ExcerptPiece(string Text, bool IsMark);

/// <summary>
/// A passage in the results (requirements §10.11.3, item 6): where it is, its excerpt with the words searched for marked,
/// and the jump to it.
/// </summary>
public sealed partial class PassageHit(Passage passage, string place, Func<Passage, Task> open) : ViewModelBase
{
    public Passage Passage { get; } = passage;

    /// <summary>"火箭号速度 · 回答": the dot's name (or the attachment's), then what the passage is.</summary>
    public string Place { get; } = UiText.PassagePlace(place, passage.Kind);

    public IReadOnlyList<ExcerptPiece> Excerpt { get; } = Pieces(passage);

    /// <summary>For reading aloud: where it is, then the excerpt.</summary>
    public string Spoken => $"{Place}: {Passage.Excerpt}";

    public bool IsConversation => Passage.Kind is PassageKind.Question or PassageKind.Answer;

    public bool IsSummary => Passage.Kind == PassageKind.Summary;

    public bool IsAttachment => Passage.Kind == PassageKind.Attachment;

    [RelayCommand]
    private Task Open() => open(Passage);

    private static List<ExcerptPiece> Pieces(Passage passage)
    {
        var pieces = new List<ExcerptPiece>();
        var at = 0;
        foreach (var (start, length) in passage.Marks)
        {
            if (start > at)
            {
                pieces.Add(new ExcerptPiece(passage.Excerpt[at..start], false));
            }

            pieces.Add(new ExcerptPiece(passage.Excerpt.Substring(start, length), true));
            at = start + length;
        }

        if (at < passage.Excerpt.Length)
        {
            pieces.Add(new ExcerptPiece(passage.Excerpt[at..], false));
        }

        return pieces;
    }
}

/// <summary>
/// The results of the network's search box while a model for search by meaning is chosen (requirements §10.11.3, item 6;
/// prototypes/passage-search, direction A): the titles matched as the words are typed, then, after Enter, the passages
/// found by keyword and meaning, with a line saying how. With no such model the box finds titles only, as before (item 1).
/// </summary>
public sealed partial class NetworkSearch : ViewModelBase, IDisposable
{
    private readonly IPassageSearch _search;
    private readonly Core.Workspaces.WorkspaceId _workspace;
    private readonly Func<Passage, string> _placeOf;
    private readonly Func<Passage, Task> _open;
    private CancellationTokenSource? _running;
    private string? _searched;

    /// <param name="placeOf">The name a passage's place shows: its dot's, or its attachment's.</param>
    /// <param name="open">The jump to a passage.</param>
    public NetworkSearch(IPassageSearch search, Core.Workspaces.WorkspaceId workspace, Func<Passage, string> placeOf, Func<Passage, Task> open)
    {
        _search = search;
        _workspace = workspace;
        _placeOf = placeOf;
        _open = open;
    }

    /// <summary>A model for search by meaning is chosen: the box finds passages too.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Watermark), nameof(BoxWidth))]
    public partial bool IsOn { get; set; }

    public string Watermark => IsOn ? UiText.FindTitlesAndPassagesWatermark : UiText.FindWatermark;

    /// <summary>The search box is wider while it finds passages too.</summary>
    public double BoxWidth => IsOn ? 200 : 120;

    public ObservableCollection<TitleHit> Titles { get; } = [];

    public ObservableCollection<PassageHit> Passages { get; } = [];

    public string TitleCount => Titles.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public bool HasNoTitles => Titles.Count == 0;

    /// <summary>The passages' count once they came; nothing while they are searched or not asked for yet.</summary>
    public string? PassageCount => State == SearchState.Done ? Passages.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(IsWaitingForEnter), nameof(PassageCount), nameof(HasNoPassages), nameof(Note), nameof(HasNote))]
    public partial SearchState State { get; private set; }

    public bool IsSearching => State == SearchState.Searching;

    /// <summary>The words changed since the passages were searched (or none were yet): Enter searches them.</summary>
    public bool IsWaitingForEnter => State == SearchState.NotAsked;

    public bool HasNoPassages => State == SearchState.Done && Passages.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Note), nameof(HasNote), nameof(NoteIsWarning))]
    public partial MeaningOutcome Outcome { get; private set; }

    /// <summary>How the passages were found, under them: by keyword and meaning, or by keyword because meaning was not available.</summary>
    public string? Note => State != SearchState.Done ? null : Outcome switch
    {
        MeaningOutcome.Used => UiText.FoundByKeywordAndMeaning,
        MeaningOutcome.Unavailable => UiText.MeaningUnavailableKeywordOnly,
        _ => null,
    };

    public bool HasNote => Note is not null;

    public bool NoteIsWarning => Outcome == MeaningOutcome.Unavailable;

    /// <summary>The last search for passages (tests).</summary>
    internal Task Searched { get; private set; } = Task.CompletedTask;

    /// <summary>The titles matched by the words now in the box, in the order the page lists them.</summary>
    public void ShowTitles(IEnumerable<(ConversationId Id, string Name)> titles, Action<ConversationId> select)
    {
        ArgumentNullException.ThrowIfNull(titles);
        Titles.Clear();
        foreach (var (id, name) in titles)
        {
            Titles.Add(new TitleHit(id, name, select));
        }

        OnPropertyChanged(nameof(TitleCount));
        OnPropertyChanged(nameof(HasNoTitles));
    }

    /// <summary>The words in the box changed: passages found for other words go.</summary>
    public void WordsChanged(string words)
    {
        if (words.Trim() == _searched)
        {
            return;
        }

        Cancel();
        _searched = null;
        Passages.Clear();
        State = SearchState.NotAsked;
    }

    /// <summary>Enter: searches the passages for <paramref name="words"/>; one search at a time, the last one counts.</summary>
    public Task SearchAsync(string words)
    {
        words = words.Trim();
        if (!IsOn || words.Length == 0)
        {
            return Task.CompletedTask;
        }

        Cancel();
        var running = _running = new CancellationTokenSource();
        _searched = words;
        Passages.Clear();
        State = SearchState.Searching;
        return Searched = RunAsync(words, running);
    }

    /// <summary>
    /// The keyword passages first, shown while meaning is still searched (they are not held back by a slow embedding
    /// service); then the merged passages take their place.
    /// </summary>
    private async Task RunAsync(string words, CancellationTokenSource running)
    {
        var merged = _search.SearchAsync(_workspace, words, byMeaning: true, running.Token);
        try
        {
            var byKeyword = await _search.SearchAsync(_workspace, words, byMeaning: false, running.Token);
            if (running == _running && !merged.IsCompleted)
            {
                Show(byKeyword);
            }

            var result = await merged;
            if (running == _running)
            {
                Show(result);
                Outcome = result.Outcome;
                State = SearchState.Done;
            }
        }
        catch (OperationCanceledException) when (running.IsCancellationRequested)
        {
        }
    }

    private void Show(PassageResult result)
    {
        Passages.Clear();
        foreach (var passage in result.Passages)
        {
            Passages.Add(new PassageHit(passage, _placeOf(passage), _open));
        }
    }

    /// <summary>The search ends: the box was cleared.</summary>
    public void Clear()
    {
        Cancel();
        _searched = null;
        Passages.Clear();
        Titles.Clear();
        State = SearchState.NotAsked;
        OnPropertyChanged(nameof(TitleCount));
        OnPropertyChanged(nameof(HasNoTitles));
    }

    public void Dispose() => Clear();

    private void Cancel()
    {
        if (_running is { } running)
        {
            _running = null;
            running.Cancel();
            running.Dispose();
        }
    }
}

/// <summary>Where the passages of a search are.</summary>
public enum SearchState
{
    /// <summary>Not searched for these words yet: Enter searches them.</summary>
    NotAsked,

    Searching,

    Done,
}
