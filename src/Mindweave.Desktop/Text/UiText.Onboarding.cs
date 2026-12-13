using System.Globalization;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// First-run onboarding (首次引导, requirements §6.1 item 1, 2026-11-17): what Mindweave is for, connecting a model, the
// first 主题工作区; and the note on 新探索 while no model is connected.
public static partial class UiText
{
    public const int OnboardingStepCount = 3;

    /// <summary>"Step 1 of 3" / "第 1 步，共 3 步".</summary>
    public static string OnboardingStepOf(int step) => T(
        string.Format(EnglishCulture, "Step {0} of {1}", step, OnboardingStepCount),
        string.Format(CultureInfo.CurrentCulture, "第 {0} 步，共 {1} 步", step, OnboardingStepCount));

    public static string SkipOnboarding => T("Skip introduction", "跳过引导");

    public static string SkipOnboardingTip => T(
        "Go straight to creating a workspace; you can connect a model later in Settings",
        "直接去创建工作区；模型可以之后在设置里连接");

    public static string OnboardingNext => T("Next", "下一步");

    public static string OnboardingBack => T("Back", "上一步");

    // 1 · What Mindweave is for
    public static string OnboardingHeading => T("Welcome to Mindweave", "欢迎使用 Mindweave");

    public static string OnboardingWelcomeBody => T(
        "Ask and read with AI around one topic. Branch off where you want to dig in, then come back. Turn what you learn into summaries at any time.",
        "围绕一个主题和 AI 边问边读：想深究的地方开个分支，问清楚再回来；随时把收获整理成总结。");

    public static string OnboardingIllustrationName => T(
        "Illustration: create a branch from an answer, go back, and see how it all connects",
        "示意：从回答中创建分支，返回来源，看到它们怎样相连");

    public static string OnboardingIllustrationBranch => T("Select text, create a branch", "选中文字，创建分支");

    public static string OnboardingIllustrationReturn => T("Once it’s clear, go back", "问清楚，返回来源");

    public static string OnboardingIllustrationNetwork => T("See how it all connects", "看到它们怎样相连");

    // 2 · A model
    public static string OnboardingModelHeading => T("Connect a model", "连接一个模型");

    public static string OnboardingModelBody => T("Answers come from your own model service.", "回答由你自己的模型服务生成。");

    public static string SaveAndContinue => T("Save and continue", "保存并继续");

    public static string ConnectModelLater => T("Set up later", "稍后设置");

    public static string ConnectModelLaterTip => T(
        "You can set it up later in Settings › Model connection; until then you can’t ask questions",
        "之后可以在 设置 › 模型连接 里设置；在此之前不能提问");

    // 3 · The first workspace
    public static string OnboardingWorkspaceHeading => T("Create a workspace", "建一个主题工作区");

    public static string OnboardingWorkspaceBody => T("A workspace holds one topic; different topics never mix.", "一个工作区收拢一个主题，不同主题互不混杂。");

    public static string WorkspaceExamplesLabel => T("You could start with one of these:", "可以从这些开始：");

    /// <summary>Example names offered as chips; a click puts one in the box.</summary>
    public static IReadOnlyList<string> WorkspaceExamples =>
    [
        T("History of trains", "火车历史"),
        T("Machine learning basics", "机器学习入门"),
        T("Coffee roasting", "咖啡烘焙"),
    ];

    public static string UseWorkspaceExampleName(string name) => T($"Use “{name}” as the name", $"用“{name}”作名称");

    // 新探索 while no model is connected
    public static string ModelNotConnectedNote => T(
        "No model is connected yet. Connect one to ask questions.",
        "还没有连接模型，连接后才能提问。");
}
