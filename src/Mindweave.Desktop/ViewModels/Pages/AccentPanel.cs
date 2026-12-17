using Mindweave.Application.Preferences;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// One choice and one queue of writes for all workspaces in the session. The editor previews
/// without writing. Closing it without applying restores the most recent committed choice.
/// </summary>
public sealed class AccentPanel : ViewModelBase
{
    private readonly IThemeApplier _theme;
    private AccentChoice? _preview;

    public AccentPanel(IAppearance appearance, IThemeApplier theme)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(theme);
        _theme = theme;
        Choice = new(nameof(AccentPanel), AccentChoice.Default, appearance.GetAccentAsync, appearance.SetAccentAsync, UiText.AccentSaveFailed);
        Choice.Chosen += (_, value) => _theme.ApplyAccent(value, animate: value.Colour != AccentColour.Custom);
        Choice.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Choice.Value))
            {
                NotifySelection();
            }
            else if (e.PropertyName == nameof(Choice.Status))
            {
                OnPropertyChanged(nameof(Status));
            }
        };
    }

    public SettingChoice<AccentChoice> Choice { get; }

    // Views may be recreated in another language while a previous write is still in flight.
    public string? Status => Choice.Status is null ? null : UiText.AccentSaveFailed;

    internal async Task RestoreAsync()
    {
        await Choice.LoadAsync();
        _theme.ApplyAccent(Choice.Value);
    }

    private AccentChoice Displayed => _preview ?? Choice.Value;

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(IsBlue));
        OnPropertyChanged(nameof(IsGraphite));
        OnPropertyChanged(nameof(IsPine));
        OnPropertyChanged(nameof(IsWine));
        OnPropertyChanged(nameof(IsSystem));
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(Label));
    }

    public bool IsBlue
    {
        get => Displayed.Colour == AccentColour.Blue;
        set => Select(value, AccentColour.Blue);
    }

    public bool IsGraphite
    {
        get => Displayed.Colour == AccentColour.Graphite;
        set => Select(value, AccentColour.Graphite);
    }

    public bool IsPine
    {
        get => Displayed.Colour == AccentColour.Pine;
        set => Select(value, AccentColour.Pine);
    }

    public bool IsWine
    {
        get => Displayed.Colour == AccentColour.Wine;
        set => Select(value, AccentColour.Wine);
    }

    public bool IsSystem
    {
        get => Displayed.Colour == AccentColour.System;
        set => Select(value, AccentColour.System);
    }

    public bool IsCustom => Displayed.Colour == AccentColour.Custom;

    public string Label => Displayed.Colour switch
    {
        AccentColour.Graphite => UiText.AccentGraphite,
        AccentColour.Pine => UiText.AccentPine,
        AccentColour.Wine => UiText.AccentWine,
        AccentColour.System => UiText.AppearanceFollowSystem,
        AccentColour.Custom => Displayed.Format(),
        _ => UiText.AccentBlue,
    };

    private void Select(bool selected, AccentColour colour)
    {
        if (selected)
        {
            Choice.Value = Choice.Value with { Colour = colour };
        }
    }

    internal void Preview(int rgb)
    {
        var next = new AccentChoice(AccentColour.Custom, rgb);
        if (next != _preview)
        {
            var entering = _preview is null;
            _preview = next;
            if (entering)
            {
                NotifySelection();
            }
            else
            {
                OnPropertyChanged(nameof(Label));
            }

            _theme.ApplyAccent(next);
        }
    }

    internal void Commit(int rgb)
    {
        _preview = null;
        Choice.Value = new AccentChoice(AccentColour.Custom, rgb);
    }

    internal void Cancel()
    {
        if (_preview.HasValue)
        {
            _preview = null;
            NotifySelection();
            _theme.ApplyAccent(Choice.Value);
        }
    }
}
