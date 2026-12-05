using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Tests.Recaps;

/// <summary>
/// When a conversation is due for a recap (requirements §10.10.1, return-and-review.md R2, D-060): rest, a count of the user's
/// actions of 2 or more, more than one question, not archived, new content, and the limits per check and per day.
/// </summary>
public class RecapScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly WorkspaceId Space = WorkspaceId.New();

    private static readonly RecapReason SummaryAlone = new(Summarized: true, 0, 0, 0);

    [Fact]
    public void A_summary_alone_or_two_other_actions_make_a_conversation_due_one_action_does_not()
    {
        var summarized = Candidate(questions: 2, SummaryAlone);
        var branchedTwice = Candidate(questions: 2, new RecapReason(false, Branches: 2, 0, 0));
        var branchedAndBack = Candidate(questions: 2, new RecapReason(false, Branches: 1, CameBack: 1, 0));
        var quotedTwice = Candidate(questions: 2, new RecapReason(false, 0, 0, Quoted: 2));
        var once = Candidate(questions: 2, new RecapReason(false, 0, CameBack: 1, 0));
        var nothing = Candidate(questions: 40, RecapReason.None);

        var due = RecapSchedule.Due([summarized, branchedTwice, branchedAndBack, once, nothing], Now, writtenToday: 0);

        Assert.Equal(
            new HashSet<ConversationId> { summarized.Conversation, branchedTwice.Conversation, branchedAndBack.Conversation },
            due.Select(c => c.Conversation).ToHashSet());
        Assert.Equal([quotedTwice.Conversation], RecapSchedule.Due([quotedTwice, once, nothing], Now, writtenToday: 0).Select(c => c.Conversation));
    }

    [Fact]
    public void A_conversation_with_one_question_never_gets_a_recap_whatever_was_done_with_it()
    {
        var single = Candidate(questions: 1, new RecapReason(true, Branches: 4, 0, 0));

        Assert.Empty(RecapSchedule.Due([single], Now, writtenToday: 0));
    }

    [Fact]
    public void Rest_counts_from_the_later_of_the_last_answer_and_the_last_read()
    {
        var answered = Candidate(questions: 6, SummaryAlone, answeredAgo: TimeSpan.FromHours(35));
        var read = Candidate(questions: 6, SummaryAlone, readAgo: TimeSpan.FromHours(20));
        var rested = Candidate(questions: 6, SummaryAlone, answeredAgo: TimeSpan.FromHours(37), readAgo: TimeSpan.FromHours(36));
        var never = Candidate(questions: 6, SummaryAlone) with { LastAnswerAt = null };

        var due = RecapSchedule.Due([answered, read, rested, never], Now, writtenToday: 0);

        Assert.Equal([rested.Conversation], due.Select(c => c.Conversation));
    }

    [Fact]
    public void An_archived_conversation_gets_no_recap()
    {
        var archived = Candidate(questions: 6, SummaryAlone) with { Archived = true };

        Assert.Empty(RecapSchedule.Due([archived], Now, writtenToday: 0));
    }

    [Fact]
    public void A_recap_is_written_again_only_after_later_answers_and_a_new_rest()
    {
        var unchanged = Candidate(questions: 6, SummaryAlone) with { LastCompleteSeq = 11, RecapCoversSeq = 11 };
        var grown = Candidate(questions: 6, SummaryAlone) with { LastCompleteSeq = 15, RecapCoversSeq = 11 };
        var grownNotRested = Candidate(questions: 6, SummaryAlone, answeredAgo: TimeSpan.FromHours(2)) with { LastCompleteSeq = 15, RecapCoversSeq = 11 };

        var due = RecapSchedule.Due([unchanged, grown, grownNotRested], Now, writtenToday: 0);

        Assert.Equal([grown.Conversation], due.Select(c => c.Conversation));
    }

    [Fact]
    public void The_highest_count_goes_first_then_the_most_questions_then_the_most_recently_active()
    {
        var most = Candidate(questions: 2, new RecapReason(true, Branches: 3, 0, 0), answeredAgo: TimeSpan.FromHours(90));
        var heavier = Candidate(questions: 20, SummaryAlone, answeredAgo: TimeSpan.FromHours(80));
        var lighterRecent = Candidate(questions: 3, SummaryAlone, answeredAgo: TimeSpan.FromHours(40));
        var lighterOlder = Candidate(questions: 3, SummaryAlone, answeredAgo: TimeSpan.FromHours(50));

        var due = RecapSchedule.Due([lighterOlder, lighterRecent, heavier, most], Now, writtenToday: 7);

        Assert.Equal([most.Conversation, heavier.Conversation, lighterRecent.Conversation], due.Select(c => c.Conversation));
        Assert.Equal(most.Actions, due[0].Actions);
    }

    [Fact]
    public void At_most_three_per_check_and_ten_per_day()
    {
        var due = Enumerable.Range(0, 8)
            .Select(i => Candidate(questions: 6, SummaryAlone, answeredAgo: TimeSpan.FromHours(40 + i)))
            .ToList();

        Assert.Equal(due.Take(3).Select(c => c.Conversation), RecapSchedule.Due(due, Now, writtenToday: 0).Select(c => c.Conversation));
        Assert.Equal(due.Take(2).Select(c => c.Conversation), RecapSchedule.Due(due, Now, writtenToday: 8).Select(c => c.Conversation));
        Assert.Empty(RecapSchedule.Due(due, Now, writtenToday: 10));
    }

    [Fact]
    public void A_count_reads_a_summary_as_two_and_every_other_action_as_one()
    {
        Assert.Equal(0, RecapReason.None.Count);
        Assert.Equal(2, SummaryAlone.Count);
        Assert.Equal(2 + 3 + 4 + 5, new RecapReason(true, 3, 4, 5).Count);
        Assert.Equal(0, RecapReason.AskedFor.Count);
    }

    private static RecapCandidate Candidate(int questions, RecapReason actions, TimeSpan? answeredAgo = null, TimeSpan? readAgo = null) =>
        new(
            ConversationId.New(),
            Space,
            OwnQuestions: questions,
            Weight: questions,
            Archived: false,
            LastAnswerAt: Now - (answeredAgo ?? TimeSpan.FromHours(48)),
            LastReadAt: readAgo is { } read ? Now - read : null,
            LastCompleteSeq: (questions * 2) - 1,
            RecapCoversSeq: null,
            actions);
}
