using Mindweave.Application.Preferences;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// 设置 › 个人说明 (requirements §10.9): one text about the user and how they want answers, sent with every question and every
/// summary. It is saved as it is typed and applies to the next request; the box takes no more than
/// <see cref="PersonalNoteService.MaxLength"/> characters, and the count beside it says how many are used.
/// </summary>
public sealed class PersonalNotePanel : ViewModelBase
{
    public PersonalNotePanel(IPersonalNote note)
    {
        ArgumentNullException.ThrowIfNull(note);
        Choice = new(nameof(PersonalNotePanel), string.Empty, note.GetAsync, note.SetAsync, UiText.PersonalNoteSaveFailed);
        Choice.PropertyChanged += (_, e) =>
        {
            OnPropertyChanged(e.PropertyName == nameof(SettingChoice<string>.Value) ? nameof(Text) : nameof(Status));
            OnPropertyChanged(nameof(CountText));
            OnPropertyChanged(nameof(IsFull));
        };
        Loaded = Choice.LoadAsync();
    }

    /// <summary>The note as a stored choice: saved as it is typed, and a read never overwrites what is typed meanwhile.</summary>
    public SettingChoice<string> Choice { get; }

    public static int MaxLength => PersonalNoteService.MaxLength;

    /// <summary>Completes when the stored note is shown.</summary>
    public Task Loaded { get; private set; }

    /// <summary>The box takes no more than <see cref="MaxLength"/> characters; a longer text reaching here would be a mistake in the page, and is not cut.</summary>
    public string Text
    {
        get => Choice.Value;
        set => Choice.Value = value ?? string.Empty;
    }

    /// <summary>How many characters are used, of how many.</summary>
    public string CountText => IsFull ? UiText.PersonalNoteFull(MaxLength) : UiText.PersonalNoteCount(Text.Length, MaxLength);

    /// <summary>Nothing more can be typed.</summary>
    public bool IsFull => Text.Length >= MaxLength;

    /// <summary>The latest save, for tests: completes once it is written or reported.</summary>
    internal Task Saving => Choice.Saving;

    /// <summary>Why the note could not be saved; null otherwise.</summary>
    public string? Status => Choice.Status;

    /// <summary>Reads the stored note again (another workspace's settings page may have changed it).</summary>
    public void Refresh() => Loaded = Choice.LoadAsync();
}
