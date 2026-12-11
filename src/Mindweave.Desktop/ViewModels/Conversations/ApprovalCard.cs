using System.Globalization;
using Mindweave.Desktop.Text;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// How the approval card of a third-party call shows its arguments (requirements §10.4.6, decision M16): whole when they
/// fit; else their start, never half a character, and a note in the language on screen. One long unbroken run laid out
/// whole freezes the window (100,000 characters took 3.3 s); "Copy arguments" gives them whole.
/// </summary>
public static class ApprovalCard
{
    /// <summary>Characters of the arguments the card shows.</summary>
    public const int MaxArguments = 4_000;

    /// <summary>The arguments as the card shows them.</summary>
    public static string Arguments(string arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var cut = Cut(arguments);
        return cut == arguments.Length ? arguments : arguments[..cut] + "\n" + UiText.McpArgumentsCut(arguments.Length);
    }

    /// <summary>
    /// How many UTF-16 units of the formatted JSON the card shows: all of it when it fits, else the most whole characters
    /// within <see cref="MaxArguments"/>.
    /// </summary>
    public static int Cut(string arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Length <= MaxArguments)
        {
            return arguments.Length;
        }

        var cut = 0;
        for (var next = CharacterLength(arguments, 0); next <= MaxArguments; next = cut + CharacterLength(arguments, cut))
        {
            cut = next;
        }

        return cut;
    }

    /// <summary>
    /// How many UTF-16 units, from <paramref name="at"/>, make one character as the card shows it: a surrogate pair, a line
    /// break written "\r\n" (on Windows the writer's line break), an escape ("\n", "é"), or the two escapes the
    /// writer gives a character past U+FFFF, such as an emoji ("🚂"). Backslashes occur only in escapes.
    /// </summary>
    private static int CharacterLength(string json, int at)
    {
        if (json[at] == '\r' && at + 1 < json.Length && json[at + 1] == '\n')
        {
            return 2;
        }

        if (json[at] != '\\' || at + 1 >= json.Length)
        {
            return char.IsSurrogatePair(json, at) ? 2 : 1;
        }

        if (json[at + 1] != 'u' || at + 6 > json.Length)
        {
            return 2;
        }

        var high = ushort.TryParse(json.AsSpan(at + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var unit)
            && char.IsHighSurrogate((char)unit);
        return high && at + 12 <= json.Length && json[at + 6] == '\\' && json[at + 7] == 'u' ? 12 : 6;
    }
}
