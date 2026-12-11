using System.Globalization;
using System.Text;
using Mindweave.Application.Ai;
using Mindweave.Application.Prompts;
using Mindweave.Core.Conversations;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Recommendations;

/// <summary>
/// The dot “延伸” (Extend) was asked for, as sent (requirements §10.10.5: titles, the summary excerpt and the recap only):
/// its name, and either its summary's title and excerpt or its recap's key points; the questions its recap left open are
/// listed so that an extension never repeats them (a question left open continues inside its conversation).
/// </summary>
public sealed record ExtendFocus(string Name, string? SummaryTitle, string? Excerpt, IReadOnlyList<string> KeyPoints, IReadOnlyList<string> OpenQuestions)
{
    public bool FromSummary => SummaryTitle is not null;
}

/// <summary>
/// The 延伸 request (pure; tested directly): the workspace's titles and the questions not to offer again, chosen as for
/// recommendations (<see cref="RecommendationPrompt.SelectInput"/>, without the other summaries), and the dot to extend.
/// What comes back is read as recommended questions are, and every item extends the dot.
/// </summary>
public static class ExtendPrompt
{
    /// <summary>One 延伸 asks for this many nodes (requirements §10.10.5: up to 3).</summary>
    public const int Count = 3;

    /// <summary>Each key point and open question is cut to this many characters.</summary>
    public const int LineLength = 120;

    public static string SystemPrompt() =>
        PromptLibrary.Get("extend", ("count", Count.ToString(CultureInfo.InvariantCulture)));

    public static ChatRequest Request(Core.Models.ModelSnapshot model, RecommendationInput input, ExtendFocus focus)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new ChatRequest(model with { MaxOutputTokens = RecommendationPrompt.OutputTokens },
        [
            new ChatTurn(ChatRole.System, SystemPrompt()),
            new ChatTurn(ChatRole.User, UserText(input, focus)),
        ])
        {
            ForBackgroundWork = true,
        };
    }

    public static string UserText(RecommendationInput input, ExtendFocus focus)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(focus);
        var text = new StringBuilder();
        if (input.Conversations.Count > 0)
        {
            text.Append(T(
                $"Conversation titles ({input.ConversationCount} in all, {input.Conversations.Count} listed):\n",
                $"会话标题（共 {input.ConversationCount} 个，列出 {input.Conversations.Count} 个）：\n"));
            foreach (var title in input.Conversations)
            {
                text.Append("- ").Append(title).Append('\n');
            }

            text.Append('\n');
        }

        text.Append(T("The conversation to extend: ", "要延伸的会话：")).Append(focus.Name).Append('\n');
        if (focus.FromSummary)
        {
            text.Append(T("Its summary: ", "它的总结：")).Append(focus.SummaryTitle).Append('\n');
            if (!string.IsNullOrEmpty(focus.Excerpt))
            {
                text.Append(T("Excerpt: ", "摘录：")).Append(focus.Excerpt).Append('\n');
            }
        }
        else
        {
            text.Append(T("Its recap:\n", "它的回顾：\n"));
            foreach (var point in focus.KeyPoints)
            {
                text.Append("- ").Append(point).Append('\n');
            }
        }

        if (focus.OpenQuestions.Count > 0)
        {
            text.Append(T("Questions it left open (they continue inside it):\n", "它留下的未解决的问题（在它里面继续）：\n"));
            foreach (var question in focus.OpenQuestions)
            {
                text.Append("- ").Append(question).Append('\n');
            }
        }

        if (input.Avoid.Count > 0)
        {
            text.Append(T("\nDo not recommend again:\n", "\n不再推荐：\n"));
            foreach (var question in input.Avoid)
            {
                text.Append("- ").Append(question).Append('\n');
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// The usable questions in the output, at most <see cref="Count"/>, cleaned as recommended questions are; repeats of
    /// <paramref name="avoid"/> (normalized) and of each other are dropped. Any basis the model names is ignored: every
    /// item extends the dot.
    /// </summary>
    public static IReadOnlyList<NewRecommendation> Parse(string output, RecommendationInput input, IReadOnlySet<string> avoid) =>
        [.. RecommendationPrompt.Parse(output, input with { Summaries = [] }, new RecommendationAsk(RecommendationKind.Question, Count), avoid)
            .Select(r => r with { Basis = null })];

    /// <summary>The dot's name as sent: its title, or its first question while untitled, shortened.</summary>
    public static string NameOf(string? title, string? firstQuestion) =>
        ConversationRules.Shorten(title ?? firstQuestion ?? string.Empty, RecommendationPrompt.TitleLength);

    /// <summary>A key point or open question as sent: one line, shortened.</summary>
    public static string Line(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ConversationRules.Shorten(text.ReplaceLineEndings(" ").Trim(), LineLength);
    }
}
