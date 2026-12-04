using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Tests.Recaps;

/// <summary>
/// When a conversation is due for a recap (requirements v0.33 §10.10.1, return-and-review.md R2): rest, weight against the
/// workspace average, more than one question, not archived, new content, and the limits per check and per day.
/// </summary>
public class RecapScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly WorkspaceId Space = WorkspaceId.New();

    [Fact]
    public void A_rested_conversation_heavier_than_the_average_is_due_and_one_with_one_question_never()
    {
        var heavy = Candidate(questions: 6);
        var single = Candidate(questions: 1, weight: 9);
        var light = Candidates(8, questions: 2);

        var due = RecapSchedule.Due([heavy, single, .. light], Now, writtenToday: 0);

        Assert.Equal([heavy.Conversation], due);
    }

    [Fact]
    public void Rest_counts_from_the_later_of_the_last_answer_and_the_last_read()
    {
        var answered = Candidate(questions: 6, answeredAgo: TimeSpan.FromHours(35));
        var read = Candidate(questions: 6, readAgo: TimeSpan.FromHours(20));
        var rested = Candidate(questions: 6, answeredAgo: TimeSpan.FromHours(37), readAgo: TimeSpan.FromHours(36));
        var never = Candidate(questions: 6) with { LastAnswerAt = null };

        var due = RecapSchedule.Due([answered, read, rested, never, .. Candidates(6, questions: 2)], Now, writtenToday: 0);

        Assert.Equal([rested.Conversation], due);
    }

    [Fact]
    public void Weight_must_be_above_the_average_not_equal_to_it()
    {
        var all = Candidates(6, questions: 4);

        Assert.Empty(RecapSchedule.Due(all, Now, writtenToday: 0));
    }

    [Fact]
    public void In_a_workspace_of_fewer_than_five_three_own_questions_or_a_weight_of_three_is_enough()
    {
        var ownThree = Candidate(questions: 3);
        var weighsThree = Candidate(questions: 2, weight: 3);
        var tooLight = Candidate(questions: 2, weight: 2);

        var due = RecapSchedule.Due([ownThree, weighsThree, tooLight], Now, writtenToday: 0);

        Assert.Equal(new HashSet<ConversationId> { ownThree.Conversation, weighsThree.Conversation }, due.ToHashSet());
    }

    [Fact]
    public void An_archived_conversation_gets_no_recap()
    {
        var archived = Candidate(questions: 6) with { Archived = true };

        Assert.Empty(RecapSchedule.Due([archived, .. Candidates(6, questions: 2)], Now, writtenToday: 0));
    }

    [Fact]
    public void A_recap_is_written_again_only_after_later_answers_and_a_new_rest()
    {
        var unchanged = Candidate(questions: 6) with { LastCompleteSeq = 11, RecapCoversSeq = 11 };
        var grown = Candidate(questions: 6) with { LastCompleteSeq = 15, RecapCoversSeq = 11 };
        var grownNotRested = Candidate(questions: 6, answeredAgo: TimeSpan.FromHours(2)) with { LastCompleteSeq = 15, RecapCoversSeq = 11 };

        var due = RecapSchedule.Due([unchanged, grown, grownNotRested, .. Candidates(6, questions: 2)], Now, writtenToday: 0);

        Assert.Equal([grown.Conversation], due);
    }

    [Fact]
    public void At_most_three_per_check_and_ten_per_day_the_most_recently_active_first()
    {
        var due = Enumerable.Range(0, 8)
            .Select(i => Candidate(questions: 6, answeredAgo: TimeSpan.FromHours(40 + i)))
            .ToList();
        var light = Candidates(20, questions: 2);

        Assert.Equal(due.Take(3).Select(c => c.Conversation), RecapSchedule.Due([.. due, .. light], Now, writtenToday: 0));
        Assert.Equal(due.Take(2).Select(c => c.Conversation), RecapSchedule.Due([.. due, .. light], Now, writtenToday: 8));
        Assert.Empty(RecapSchedule.Due([.. due, .. light], Now, writtenToday: 10));
    }

    [Fact]
    public void Each_workspace_is_measured_against_its_own_average()
    {
        var other = WorkspaceId.New();
        var heavyHere = Candidate(questions: 6);
        var sameElsewhere = Candidate(questions: 6) with { Workspace = other };
        var heavierElsewhere = Enumerable.Range(0, 6).Select(_ => Candidate(questions: 20, answeredAgo: TimeSpan.FromHours(60)) with { Workspace = other });

        var due = RecapSchedule.Due([heavyHere, sameElsewhere, .. heavierElsewhere, .. Candidates(6, questions: 2)], Now, writtenToday: 0);

        Assert.Contains(heavyHere.Conversation, due);
        Assert.DoesNotContain(sameElsewhere.Conversation, due);
    }

    private static List<RecapCandidate> Candidates(int count, int questions) =>
        [.. Enumerable.Range(0, count).Select(_ => Candidate(questions))];

    private static RecapCandidate Candidate(int questions, int? weight = null, TimeSpan? answeredAgo = null, TimeSpan? readAgo = null) =>
        new(
            ConversationId.New(),
            Space,
            OwnQuestions: questions,
            Weight: weight ?? questions,
            Archived: false,
            LastAnswerAt: Now - (answeredAgo ?? TimeSpan.FromHours(48)),
            LastReadAt: readAgo is { } read ? Now - read : null,
            LastCompleteSeq: (questions * 2) - 1,
            RecapCoversSeq: null);
}
