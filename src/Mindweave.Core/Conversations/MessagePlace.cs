using System.Globalization;

namespace Mindweave.Core.Conversations;

/// <summary>
/// A passage of a question or answer in a conversation: what a 出处 of material found in another conversation names as its
/// <see cref="CitationBlock.Target"/>, written <c>{conversation}/{message}/{start}-{end}</c> (a range of the message's
/// searchable text). The citation's kind stays <see cref="CitationKind.Material"/>, so a version that does not know this
/// opens the material that was found instead.
/// </summary>
public readonly record struct MessagePlace(ConversationId Conversation, MessageId Message, int Start, int End)
{
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Conversation}/{Message}/{Start}-{End}");

    /// <summary>The place a target names, or null when it names none (a summary's node, nothing, or something malformed).</summary>
    public static MessagePlace? Parse(string? target)
    {
        var parts = target?.Split('/');
        if (parts is not { Length: 3 } || parts[2].Split('-') is not { Length: 2 } range
            || !Guid.TryParseExact(parts[0], "D", out var conversation) || !Guid.TryParseExact(parts[1], "D", out var message)
            || !int.TryParse(range[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start)
            || !int.TryParse(range[1], NumberStyles.None, CultureInfo.InvariantCulture, out var end) || end < start)
        {
            return null;
        }

        return new MessagePlace(new ConversationId(conversation), new MessageId(message), start, end);
    }
}
