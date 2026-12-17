using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application;
using Mindweave.Application.Languages;
using Mindweave.Application.Preferences;
using Mindweave.Application.Startup;
using Mindweave.Application.Summaries;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>Settings: the model connection, the appearance (D-022) and where data lives.</summary>
public sealed partial class SettingsHomeViewModel : PageViewModel, IDisposable, ICarriesViewState
{
    private readonly IContentNavigator _content;
    private readonly IWorkspaceDirectory _workspaces;
    private readonly LanguageSwitch _language;
    private readonly TextWidth _textWidth;
    private readonly SettingSaves _saves = new();

    public SettingsHomeViewModel(
        AppEnvironment environment,
        ModelSettingsViewModel model,
        PageContext context,
        IAppearance appearance,
        IThemeApplier theme,
        AccentPanel accent,
        INewsAlerts newsAlerts,
        IRecommendationSettings recommendationSettings,
        IRecapSettings recapSettings,
        ToolSettingsPanel tools,
        LanguageSwitch language,
        TextWidth textWidth,
        PersonalNotePanel note,
        ModelConnectionsViewModel connections,
        QuotingSettingsPanel quoting,
        ViewSizesPanel sizes)
        : base(SettingsHomeRoute.Instance)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        Sizes = sizes;
        ArgumentNullException.ThrowIfNull(quoting);
        Quoting = quoting;
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(connections);
        Note = note;
        Connections = connections;
        _textWidth = textWidth;
        _language = language;
        language.Changed += OnLanguageSwitchChanged;
        Tools = tools;

        // Declaring or undeclaring tool calls for the model changes whether 设置 › 工具 can be used.
        model.Saved += (_, _) => _ = tools.RefreshAvailabilityAsync();

        // So does choosing another current model (requirements §10.11.2).
        connections.Refreshed += (_, _) => _ = tools.RefreshAvailabilityAsync();
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(theme);
        Hints = new HintsPanel(newsAlerts, recommendationSettings, recapSettings, _saves);
        Theme = new(nameof(Theme), Appearance.FollowSystem, appearance.GetAsync, appearance.SetAsync, UiText.AppearanceSaveFailed, _saves);
        Theme.Chosen += (_, value) => theme.Apply(value);
        Theme.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsFollowSystem));
            OnPropertyChanged(nameof(IsLight));
            OnPropertyChanged(nameof(IsDark));
        };
        Accent = accent;
        Bold = new(nameof(Bold), BoldColour.Brown, appearance.GetBoldColourAsync, appearance.SetBoldColourAsync, UiText.BoldColourSaveFailed, _saves);
        Bold.Chosen += (_, value) => theme.ApplyBoldColour(value);
        Bold.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsBoldBrown));
            OnPropertyChanged(nameof(IsBoldSlate));
            OnPropertyChanged(nameof(IsBoldSage));
            OnPropertyChanged(nameof(IsBoldPlum));
            OnPropertyChanged(nameof(IsBoldSameAsText));
        };
        _workspaces = context.Workspaces;
        _workspaces.Workspaces.CollectionChanged += OnWorkspacesChanged;

        Environment = environment;
        Model = model;
        _content = context.Navigator;
        Loaded = LoadAllAsync();
    }

    public AppEnvironment Environment { get; }

    /// <summary>
    /// The version line under the settings: product and version; except in a release, also the build's commit and its
    /// date (when the build knows them) and the data channel, so a daily or dev build says which build it is.
    /// </summary>
    public string VersionText => VersionTextFor(Environment);

    public static string VersionTextFor(AppEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var version = $"{UiText.AppName} {environment.Version}";
        if (!environment.ShowsChannel)
            return version;
        var parts = new List<string> { version };
        if (!string.IsNullOrEmpty(environment.Commit))
            parts.Add(environment.Commit);
        if (!string.IsNullOrEmpty(environment.CommitDate))
            parts.Add(environment.CommitDate);
        parts.Add($"{UiText.ChannelLabel} {environment.Channel}");
        return string.Join(" · ", parts);
    }

    public ModelSettingsViewModel Model { get; }

    /// <summary>The saved connections and their models above the form (requirements §10.11.2).</summary>
    public ModelConnectionsViewModel Connections { get; }

    /// <summary>设置 › 工具 (requirements §10.4.4).</summary>
    public ToolSettingsPanel Tools { get; }

    /// <summary>设置 › 个人说明 (requirements §10.9).</summary>
    public PersonalNotePanel Note { get; }

    /// <summary>How many workspaces there are, beside the entry to 设置 › 工作区 (2026-11-10).</summary>
    public int WorkspaceCount => _workspaces.Workspaces.Count;

    public string WorkspaceCountText => UiText.WorkspacesCount(WorkspaceCount);

    public string ManageWorkspacesName => UiText.ManageWorkspacesName(WorkspaceCount);

    public override string Title => UiText.SettingsTitle;

    internal Task Loaded { get; private set; }

    private bool _shown;

    /// <summary>
    /// Shown again (health check 2026-11-12, ui-vm-3): each workspace has its own settings page, but the settings are the
    /// application's, so another workspace's page may have changed them. They are read again; the model form keeps what
    /// the reader is editing. The first showing is skipped (the constructor's read is under way).
    /// </summary>
    public void Refresh()
    {
        Quoting.Refresh();
        if (!_shown)
        {
            _shown = true;
            return;
        }

        Model.ReloadIfUnchanged();
        Tools.Web.Reload();
        Note.Refresh();
        Loaded = LoadAllAsync();
    }

    /// <summary>设置 › 通知与建议: its switches.</summary>
    public HintsPanel Hints { get; }

    /// <summary>设置 › 引用: the shortcut, starting at login and the permissions (macOS only).</summary>
    public QuotingSettingsPanel Quoting { get; }

    /// <summary>Zoom and text size in 外观 (requirements §10.12).</summary>
    public ViewSizesPanel Sizes { get; }

    /// <summary>The theme (D-022); a choice applies at once.</summary>
    public SettingChoice<Appearance> Theme { get; }

    public AccentPanel Accent { get; }

    /// <summary>The colour of bold text in answers (D-027); a choice applies at once.</summary>
    public SettingChoice<BoldColour> Bold { get; }

    public bool IsFollowSystem
    {
        get => Theme.Value == Appearance.FollowSystem;
        set => Choose(Theme, value, Appearance.FollowSystem);
    }

    public bool IsLight
    {
        get => Theme.Value == Appearance.Light;
        set => Choose(Theme, value, Appearance.Light);
    }

    public bool IsDark
    {
        get => Theme.Value == Appearance.Dark;
        set => Choose(Theme, value, Appearance.Dark);
    }

    /// <summary>The text widths offered (the owner, 2026-11-23); any other is dragged on the page itself.</summary>
    public const double NarrowText = 640;

    public const double MediumText = TextWidthService.Default;

    public const double WideText = 960;

    public bool IsTextWhole
    {
        get => _textWidth.Pixels is null;
        set => ChooseTextWidth(value, null);
    }

    public bool IsTextWide
    {
        get => _textWidth.Pixels == WideText;
        set => ChooseTextWidth(value, WideText);
    }

    public bool IsTextMedium
    {
        get => _textWidth.Pixels == MediumText;
        set => ChooseTextWidth(value, MediumText);
    }

    public bool IsTextNarrow
    {
        get => _textWidth.Pixels == NarrowText;
        set => ChooseTextWidth(value, NarrowText);
    }

    /// <summary>The way to any other width; a dragged one is named here, as no choice above is it.</summary>
    /// <summary>Only a dragged width says something here; where to drag is behind the row's icon (copy review, 2026-12-06).</summary>
    public string? TextWidthHint => _textWidth.Pixels is { } width and not (WideText or MediumText or NarrowText)
        ? UiText.TextWidthCustom((int)Math.Round(width))
        : null;

    private void ChooseTextWidth(bool chosen, double? width)
    {
        if (!chosen || _textWidth.Pixels == width)
        {
            return;
        }

        _textWidth.Pixels = width;
        _textWidth.Save();
        OnPropertyChanged(nameof(IsTextWhole));
        OnPropertyChanged(nameof(IsTextWide));
        OnPropertyChanged(nameof(IsTextMedium));
        OnPropertyChanged(nameof(IsTextNarrow));
        OnPropertyChanged(nameof(TextWidthHint));
    }

    public bool IsBoldBrown
    {
        get => Bold.Value == BoldColour.Brown;
        set => Choose(Bold, value, BoldColour.Brown);
    }

    public bool IsBoldSlate
    {
        get => Bold.Value == BoldColour.Slate;
        set => Choose(Bold, value, BoldColour.Slate);
    }

    public bool IsBoldSage
    {
        get => Bold.Value == BoldColour.Sage;
        set => Choose(Bold, value, BoldColour.Sage);
    }

    public bool IsBoldPlum
    {
        get => Bold.Value == BoldColour.Plum;
        set => Choose(Bold, value, BoldColour.Plum);
    }

    public bool IsBoldSameAsText
    {
        get => Bold.Value == BoldColour.SameAsText;
        set => Choose(Bold, value, BoldColour.SameAsText);
    }

    /// <summary>Completes when the last choice made on this page has been written (or failed).</summary>
    internal Task Saving => Task.WhenAll(_saves.Last, Accent.Choice.Saving);

    /// <summary>
    /// The interface language (bilingual-ui.md §7). Choosing saves the choice and switches in place: this page is
    /// rebuilt in the new language, on the same section, with the language row in view.
    /// </summary>
    public bool IsEnglish
    {
        get => CurrentLanguage.Value == UiLanguage.English;
        set => ChooseLanguage(value, UiLanguage.English);
    }

    public bool IsChinese
    {
        get => CurrentLanguage.Value == UiLanguage.Chinese;
        set => ChooseLanguage(value, UiLanguage.Chinese);
    }

    /// <summary>
    /// Beside the choice: the switch waits for something to finish, it could not be made, or saving the choice failed
    /// (the language still applies until the application closes); otherwise nothing.
    /// </summary>
    public string? LanguageStatus => _language.Notice;

    /// <summary>The status says the switch waits: shown as progress, not as a problem.</summary>
    public bool IsLanguageWaiting => _language.IsWaiting;

    /// <summary>The language was chosen on this page: the page built in its place shows the language row and focuses it.</summary>
    public bool FocusesLanguage { get; set; }

    private bool _languageChosen;

    private void ChooseLanguage(bool chosen, UiLanguage language)
    {
        if (chosen)
        {
            _languageChosen = true;

            // The switch never faults: what went wrong is in its notice. Leaving this page while it waits drops it.
            _ = _language.SwitchAsync(language, this);
        }
    }

    /// <summary>The switch began or stopped waiting, or ended: the status and, if it did not happen, the choice shown follow.</summary>
    private void OnLanguageSwitchChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(LanguageStatus));
        OnPropertyChanged(nameof(IsLanguageWaiting));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(IsChinese));
    }

    /// <summary>How far the page is scrolled; the view keeps it current, so a language switch can carry it over.</summary>
    public double ScrollOffset { get; set; }

    /// <summary>A carried scroll position the view applies once it can, then clears.</summary>
    public double? PendingScroll { get; set; }

    /// <summary>A section a link asked for (a failure's fix, D2 §2.1); the view scrolls to it once laid out, then clears.</summary>
    public Navigation.SettingsSection? PendingSection { get; set; }

    /// <summary>What lives only in this page, carried over a language switch (bilingual-ui.md §6.6).</summary>
    private sealed record CarriedState(object? Model, object? WebSearch, object? Mcp, double Scroll, bool LanguageChosen);

    public object? CaptureViewState() =>
        new CarriedState(Model.CaptureViewState(), Tools.Web.CaptureViewState(), Tools.Mcp.CaptureViewState(), ScrollOffset, _languageChosen);

    public void RestoreViewState(object state)
    {
        if (state is not CarriedState carried)
        {
            return;
        }

        if (carried.Model is { } model)
        {
            Model.RestoreViewState(model);
        }

        if (carried.WebSearch is { } key)
        {
            Tools.Web.RestoreViewState(key);
        }

        if (carried.Mcp is { } form)
        {
            Tools.Mcp.RestoreViewState(form);
        }

        ScrollOffset = carried.Scroll;
        PendingScroll = carried.Scroll > 0 ? carried.Scroll : null;
        FocusesLanguage = carried.LanguageChosen;
    }

    [RelayCommand]
    private void ShowStorageDetails() => _content.Push(StorageDetailsRoute.Instance);

    /// <summary>Recent requests, the log and the diagnostic package (D2 §2.2).</summary>
    [RelayCommand]
    private void ShowDiagnostics() => _content.Push(DiagnosticsRoute.Instance);

    /// <summary>Token use and activity facts (2026-11-12), a drill-in beside 数据与存储.</summary>
    [RelayCommand]
    private void ShowStatistics() => _content.Push(UsageStatisticsRoute.Instance);

    /// <summary>Every workspace in one place (2026-11-10): listed, switched to, renamed and deleted there.</summary>
    [RelayCommand]
    private void ShowWorkspaces() => _content.Push(WorkspacesRoute.Instance);

    public void Dispose()
    {
        _workspaces.Workspaces.CollectionChanged -= OnWorkspacesChanged;

        // 设置 › 工具 › MCP 服务器 listens to the servers' state and settings (phase 4).
        Tools.Mcp.Dispose();
        Connections.Dispose();
        Quoting.Dispose();
        Sizes.Dispose();
        _language.Changed -= OnLanguageSwitchChanged;
    }

    private void OnWorkspacesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(WorkspaceCount));
        OnPropertyChanged(nameof(WorkspaceCountText));
        OnPropertyChanged(nameof(ManageWorkspacesName));
    }

    /// <summary>A radio button of a choice was ticked: the choice becomes its value.</summary>
    private static void Choose<T>(SettingChoice<T> choice, bool ticked, T value)
    {
        if (ticked)
        {
            choice.Value = value;
        }
    }

    /// <summary>
    /// Reads every stored choice of the page itself (one the reader makes meanwhile wins over what the read brings), then
    /// waits for the sections that read their own: <see cref="Loaded"/> completes once the whole page shows what is stored.
    /// </summary>
    private async Task LoadAllAsync()
    {
        await Task.WhenAll(Theme.LoadAsync(), Bold.LoadAsync(), Hints.LoadAsync());
        await Task.WhenAll(Model.Loaded, Connections.Loaded, Tools.Loaded, Tools.Web.Loaded, Note.Loaded);
    }
}
