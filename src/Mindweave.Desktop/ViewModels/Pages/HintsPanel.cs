using System.ComponentModel;
using Mindweave.Application.Preferences;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// 设置 › 通知与建议 (2026-11-10): hints in the open workspace and their sound, names prepared in the background, and the
/// recommendations, recaps. Each is a <see cref="SettingChoice{T}"/>; unreadable means its default.
/// </summary>
public sealed class HintsPanel : ViewModelBase
{
    public HintsPanel(INewsAlerts alerts, IRecommendationSettings recommendations, IRecapSettings recaps, SettingSaves saves)
    {
        ArgumentNullException.ThrowIfNull(alerts);
        ArgumentNullException.ThrowIfNull(recommendations);
        ArgumentNullException.ThrowIfNull(recaps);
        InWorkspace = new(nameof(InWorkspace), true, alerts.GetInWorkspaceAsync, alerts.SetInWorkspaceAsync, UiText.NewsInWorkspaceSaveFailed, saves);
        Sound = new(nameof(Sound), false, alerts.GetSoundAsync, alerts.SetSoundAsync, UiText.NewsSoundSaveFailed, saves);
        PrepareNames = new(nameof(PrepareNames), true, alerts.GetPrepareNamesAsync, alerts.SetPrepareNamesAsync, UiText.PrepareNamesSaveFailed, saves);
        Questions = new(nameof(Questions), true, recommendations.GetQuestionsAsync, recommendations.SetQuestionsAsync, UiText.RecommendationsSaveFailed, saves);
        Nodes = new(nameof(Nodes), true, recommendations.GetNodesAsync, recommendations.SetNodesAsync, UiText.RecommendationsSaveFailed, saves);
        AutoPrepare = new(nameof(AutoPrepare), true, recommendations.GetAutoPrepareAsync, recommendations.SetAutoPrepareAsync, UiText.RecommendationsSaveFailed, saves);
        Recaps = new(nameof(Recaps), true, recaps.GetAutoAsync, recaps.SetAutoAsync, UiText.RecapsSaveFailed, saves);
        foreach (var recommendation in Recommendations)
        {
            recommendation.PropertyChanged += OnRecommendationChanged;
        }
    }

    /// <summary>Conversations of the open workspace pop up a hint too, not only other workspaces; on unless turned off.</summary>
    public SettingChoice<bool> InWorkspace { get; }

    /// <summary>The system's alert sound when a new-answer hint pops up; off unless chosen.</summary>
    public SettingChoice<bool> Sound { get; }

    /// <summary>A workspace's names are prepared in the background once new conversations have titles (2026-11-11); on unless turned off.</summary>
    public SettingChoice<bool> PrepareNames { get; }

    /// <summary>新探索推荐问题 (on unless turned off).</summary>
    public SettingChoice<bool> Questions { get; }

    /// <summary>Mindweave 推荐节点 (on unless turned off).</summary>
    public SettingChoice<bool> Nodes { get; }

    /// <summary>自动准备推荐 (on unless turned off): off, recommendations are made only when asked for.</summary>
    public SettingChoice<bool> AutoPrepare { get; }

    /// <summary>自动写回顾 (on unless turned off; requirements v0.33 §10.10): off, no new recap is written.</summary>
    public SettingChoice<bool> Recaps { get; }

    /// <summary>The three recommendation switches share one status line, under the last of them.</summary>
    public string? RecommendationsStatus => Recommendations.Select(r => r.Status).FirstOrDefault(s => s is not null);

    private IEnumerable<SettingChoice<bool>> Recommendations => [Questions, Nodes, AutoPrepare];

    /// <summary>Reads every switch; a switch flipped meanwhile keeps what the reader chose.</summary>
    public Task LoadAsync() => Task.WhenAll(InWorkspace.LoadAsync(), Sound.LoadAsync(), PrepareNames.LoadAsync(), Questions.LoadAsync(), Nodes.LoadAsync(), AutoPrepare.LoadAsync(), Recaps.LoadAsync());

    private void OnRecommendationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingChoice<bool>.Status))
        {
            OnPropertyChanged(nameof(RecommendationsStatus));
        }
    }
}
