using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mindweave.Application.Ai;
using Mindweave.Application.Prompts;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Text;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Recaps;

/// <summary>A message as sent for a recap: who said it and its text, cut to <see cref="RecapPrompt.MessageChars"/>.</summary>
public sealed record RecapTurn(MessageRole Role, string Text);

/// <summary>
/// What is sent for a recap (requirements v0.33 §10.10, common rules): the conversation's name, its earlier recap, and its
/// complete messages after what that recap covers, the newest kept when they do not all fit.
/// </summary>
/// <param name="Left">How many earlier messages after the earlier recap were left out for length.</param>
/// <param name="Avoid">Questions the user dismissed: not to be offered again.</param>
public sealed record RecapInput(
    string Name,
    ConversationRecap? Earlier,
    IReadOnlyList<RecapTurn> Turns,
    int Left,
    int CoversSeq,
    IReadOnlyList<string> Avoid);

/// <summary>The recap prompt, its bounded input and the reading of what comes back (pure; tested directly).</summary>
public static partial class RecapPrompt
{
    /// <summary>All the messages sent together, at most this many characters; the newest are kept.</summary>
    public const int InputChars = 12_000;

    /// <summary>Each message is cut to this many characters.</summary>
    public const int MessageChars = 3_000;

    /// <summary>Key points kept at most.</summary>
    public const int MaxKeyPoints = 2;

    /// <summary>Questions left open kept at most.</summary>
    public const int MaxQuestions = 2;

    /// <summary>Output cap: reasoning models count their hidden reasoning against it (see ConversationTitler).</summary>
    public const int OutputTokens = 1536;

    /// <summary>A key point's limit: 80 characters for CJK text, 40 words for other text (the prompt asks for at most 25).</summary>
    public static readonly TextLimit KeyPointLimit = new(80, 40);

    /// <summary>
    /// The input for a recap of <paramref name="messages"/> (the whole conversation, in order), after
    /// <paramref name="earlier"/>; null when there is no complete answer after it.
    /// </summary>
    public static RecapInput? SelectInput(string name, IReadOnlyList<Message> messages, ConversationRecap? earlier, IEnumerable<string> avoid)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(avoid);
        var after = earlier?.CoversSeq ?? -1;
        var covers = messages.Where(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete } && m.Seq > after).Select(m => (int?)m.Seq).Max();
        if (covers is not { } last)
        {
            return null;
        }

        // Questions and complete answers only: a failed or stopped answer says nothing the recap should keep.
        var sent = messages
            .Where(m => m.Seq > after && m.Seq <= last && (m.Role == MessageRole.User || m.State == MessageState.Complete))
            .Select(m => new RecapTurn(m.Role, Cut(m.Text.Trim())))
            .Where(t => t.Text.Length > 0)
            .ToList();
        var kept = new List<RecapTurn>();
        var used = 0;
        for (var i = sent.Count - 1; i >= 0; i--)
        {
            if (kept.Count > 0 && used + sent[i].Text.Length > InputChars)
            {
                break;
            }

            kept.Insert(0, sent[i]);
            used += sent[i].Text.Length;
        }

        var avoided = avoid.Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.Ordinal).ToList();
        return new RecapInput(ConversationRules.Shorten(name, RecommendationPrompt.TitleLength), earlier, kept, sent.Count - kept.Count, last, avoided);
    }

    /// <summary>At most <see cref="MessageChars"/> characters, line breaks kept, with "…" when cut.</summary>
    private static string Cut(string text) =>
        ConversationRules.FirstTextElements(text, MessageChars).Length == text.Length ? text : ConversationRules.FirstTextElements(text, MessageChars - 1) + "…";

    public static ChatRequest Request(Core.Models.ModelSnapshot model, RecapInput input)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(input);
        return new ChatRequest(model with { MaxOutputTokens = OutputTokens },
        [
            new ChatTurn(ChatRole.System, PromptLibrary.Get("recap")),
            new ChatTurn(ChatRole.User, UserText(input)),
        ]);
    }

    public static string UserText(RecapInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = new StringBuilder();
        text.Append(T("Conversation: ", "会话：")).Append(input.Name).Append('\n');
        if (input.Earlier is { } earlier)
        {
            text.Append(T("\nEarlier recap (replace it with one for the whole conversation):\n", "\n之前的回顾（请写一份覆盖整个会话的新回顾来代替它）：\n"));
            foreach (var point in earlier.KeyPoints)
            {
                text.Append(T("Key point: ", "要点：")).Append(point).Append('\n');
            }

            foreach (var question in earlier.Questions)
            {
                text.Append(T("Open question: ", "未解决：")).Append(question.Text).Append('\n');
            }
        }

        text.Append(input.Earlier is null ? T("\nMessages:\n", "\n消息：\n") : T("\nMessages since then:\n", "\n此后的消息：\n"));
        if (input.Left > 0)
        {
            text.Append(T(
                string.Create(CultureInfo.InvariantCulture, $"({input.Left} earlier messages left out for length)\n"),
                string.Create(CultureInfo.InvariantCulture, $"（较早的 {input.Left} 条消息因篇幅略去）\n")));
        }

        foreach (var turn in input.Turns)
        {
            text.Append(turn.Role == MessageRole.User ? T("[User] ", "[用户] ") : T("[Answer] ", "[回答] ")).Append(turn.Text).Append('\n');
        }

        if (input.Avoid.Count > 0)
        {
            text.Append(T("\nNot again:\n", "\n不再提出：\n"));
            foreach (var question in input.Avoid)
            {
                text.Append("- ").Append(question).Append('\n');
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// The recap in the output: lines labelled as key points and open questions, in either language. Null when there is
    /// no usable key point (nothing is saved). Questions repeating <paramref name="avoid"/> (normalized) or each other are
    /// dropped; a recap may have none.
    /// </summary>
    public static RecapDraft? Parse(string output, IReadOnlySet<string> avoid)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(avoid);
        var points = new List<string>();
        var questions = new List<string>();
        var seen = new HashSet<string>(avoid, StringComparer.Ordinal);
        foreach (var raw in output.Split('\n'))
        {
            var match = Labelled().Match(ListMarker().Replace(raw.Trim(), string.Empty));
            if (!match.Success)
            {
                continue;
            }

            var value = EnclosingMarks.Strip(match.Groups["text"].Value.Trim()).Trim();
            if (value.Length == 0)
            {
                continue;
            }

            if (match.Groups["point"].Success)
            {
                if (points.Count < MaxKeyPoints && KeyPointLimit.Fits(value))
                {
                    points.Add(value);
                }
            }
            else if (questions.Count < MaxQuestions && new StringInfo(value).LengthInTextElements >= RecommendationPrompt.MinQuestionLength
                && RecommendationPrompt.QuestionLimit.Fits(value) && seen.Add(RecommendationText.Normalize(value)))
            {
                questions.Add(value);
            }
        }

        return points.Count == 0 ? null : new RecapDraft(points, questions);
    }

    /// <summary>"Key point: …" or "Open question: …", in either language, with an ASCII or full-width colon.</summary>
    [GeneratedRegex(@"^(?:\*\*)?(?:(?<point>key\s*point|要点)|(?<question>open\s*question|未解决(?:的问题)?))(?:\*\*)?\s*[:：]\s*(?:\*\*)?(?<text>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Labelled();

    /// <summary>"1. ", "- ", "• " before a line.</summary>
    [GeneratedRegex(@"^(?:[-*+]\s+|[•·]\s*|\d{1,2}\s*[.、)）]\s*)")]
    private static partial Regex ListMarker();
}
