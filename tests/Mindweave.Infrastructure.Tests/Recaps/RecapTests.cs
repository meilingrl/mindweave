using Mindweave.Application;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Recaps;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Recaps;

/// <summary>
/// Recaps (requirements v0.33 §10.10; return-and-review.md R1, R2, R5) over the real stores and coordinator: what a request
/// carries, how the answer is read, when one is written and when not, and how its questions left open end.
/// </summary>
public class RecapTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ── The prompt and the reading of the answer (pure) ─────────────────────────

    [Fact]
    public void Labelled_lines_are_read_in_either_language_and_unusable_ones_dropped()
    {
        var output = """
            好的，下面是回顾：
            1. **要点**：蒸汽机车靠蒸汽推动活塞
            - Key point: Railways made transport faster
            要点：第三条要点不收
            未解决：“为什么铁轨是钢的？”
            Open question: 为什么铁轨 是钢的
            未解决：问
            Open question: Why were steam locomotives replaced?
            未解决：第三个问题不收？
            """;

        var draft = RecapPrompt.Parse(output, new HashSet<string>())!;

        Assert.Equal(["蒸汽机车靠蒸汽推动活塞", "Railways made transport faster"], draft.KeyPoints);
        Assert.Equal(["为什么铁轨是钢的？", "Why were steam locomotives replaced?"], draft.Questions);
    }

    [Fact]
    public void Without_a_key_point_nothing_is_usable_and_dismissed_questions_are_not_offered_again()
    {
        Assert.Null(RecapPrompt.Parse("未解决：为什么铁轨是钢的？", new HashSet<string>()));

        var draft = RecapPrompt.Parse("要点：铁路让运输变快\n未解决：为什么铁轨是钢的？", new HashSet<string> { RecommendationText.Normalize("为什么铁轨是钢的") })!;

        Assert.Empty(draft.Questions);
    }

    [Fact]
    public void The_input_holds_questions_and_complete_answers_after_the_earlier_recap_the_newest_kept()
    {
        var conversation = ConversationId.New();
        var at = DateTimeOffset.UnixEpoch;
        Message M(int seq, MessageRole role, string text, MessageState state = MessageState.Complete) =>
            new(MessageId.New(), conversation, seq, role, ContentBlocks.FromText(text), state, 0, null, null, null, at, at);
        var big = new string('长', RecapPrompt.MessageChars + 50);
        Message[] messages =
        [
            M(0, MessageRole.User, "旧问"), M(1, MessageRole.Assistant, "旧答"),
            M(2, MessageRole.User, "问一"), M(3, MessageRole.Assistant, big),
            M(4, MessageRole.User, "问二"), M(5, MessageRole.Assistant, big),
            M(6, MessageRole.User, "问三"), M(7, MessageRole.Assistant, big),
            M(8, MessageRole.User, "问四"), M(9, MessageRole.Assistant, big),
            M(10, MessageRole.User, "问五"), M(11, MessageRole.Assistant, "失败了", MessageState.Failed),
        ];
        var earlier = new ConversationRecap(conversation, ["旧要点"], [], 1, Guid.Empty, at);

        var input = RecapPrompt.SelectInput("蒸汽机车", messages, earlier, ["火车"])!;

        Assert.Equal(9, input.CoversSeq);
        // Seq 2 to 9 are eight turns; four long answers do not fit with all their questions, so the oldest two are counted.
        Assert.Equal(2, input.Left);
        Assert.Equal(["问二", "问三", "问四"], input.Turns.Where(t => t.Role == MessageRole.User).Select(t => t.Text));
        Assert.Equal("问四", input.Turns[^2].Text);
        Assert.DoesNotContain(input.Turns, t => t.Text is "旧问" or "失败了" or "问五");
        Assert.All(input.Turns, t => Assert.True(t.Text.Length <= RecapPrompt.MessageChars));
        Assert.Null(RecapPrompt.SelectInput("蒸汽机车", messages[..2], earlier, []));

        // A question taken back and its attempts are left out (D-061).
        Message[] withTakenBack =
        [
            M(0, MessageRole.User, "问一"), M(1, MessageRole.Assistant, "答一"),
            M(2, MessageRole.User, "撤回的问") with { TakenBackAt = at }, M(3, MessageRole.Assistant, "半句", MessageState.Stopped),
            M(4, MessageRole.User, "问二"), M(5, MessageRole.Assistant, "答二"),
        ];
        Assert.Equal(["问一", "答一", "问二", "答二"], RecapPrompt.SelectInput("蒸汽机车", withTakenBack, null, [])!.Turns.Select(t => t.Text));
    }

    [Fact]
    public void A_long_answer_keeps_its_opening_the_headings_of_what_is_left_out_and_its_end_and_says_it_is_complete()
    {
        // The owner's trial (2026-12-04): a 9,000-character answer cut at its opening read as one that stopped mid-way, and
        // the recap asked for the rest.
        var section = string.Concat(Enumerable.Repeat("这一层讲的是角色词和口径。\n", 120));
        var answer = "开头：先建立词汇。\n" + section + "## 第 3 层：半导体角色词\n" + section + "**易混的词**\n" + section
            + "## 建议的阅读顺序\n" + section + "结尾：按这个顺序就不会晕。";
        Assert.True(answer.Length > RecapPrompt.MessageChars);

        var cut = RecapPrompt.Cut(answer);

        Assert.True(cut.Length <= RecapPrompt.MessageChars, $"{cut.Length}");
        Assert.StartsWith("开头：先建立词汇。", cut, StringComparison.Ordinal);
        Assert.EndsWith("结尾：按这个顺序就不会晕。", cut, StringComparison.Ordinal);
        Assert.Contains("原消息是完整的", cut, StringComparison.Ordinal);
        Assert.Contains("\n## 第 3 层：半导体角色词\n", cut, StringComparison.Ordinal);
        Assert.Contains("\n**易混的词**\n", cut, StringComparison.Ordinal);
        Assert.Contains("\n## 建议的阅读顺序\n", cut, StringComparison.Ordinal);

        var plain = RecapPrompt.Cut(string.Concat(Enumerable.Repeat("没有小标题的一行。\n", 800)));
        Assert.True(plain.Length <= RecapPrompt.MessageChars);
        Assert.Contains("原消息是完整的。】", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("小标题：", plain, StringComparison.Ordinal);
        Assert.Equal("短", RecapPrompt.Cut("短"));
    }

    // ── The store ─────────────────────────

    [Fact]
    public async Task A_recap_is_not_saved_over_an_answer_newer_than_what_the_request_covered()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, first) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(conversation, "谁发明的");
        var store = h.Get<IRecapStore>();

        Assert.False(await store.SaveAsync(conversation, Draft("旧的要点"), first.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));
        Assert.Null(await store.GetAsync(conversation, Ct));
    }

    [Fact]
    public async Task A_newer_recap_replaces_the_questions_and_a_dismissed_one_does_not_come_back()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        var store = h.Get<IRecapStore>();
        var recaps = h.Get<IRecaps>();
        Assert.True(await store.SaveAsync(conversation, Draft("要点一", "为什么铁轨是钢的？", "蒸汽机车为什么被淘汰？"), answer.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));
        var questions = (await store.GetAsync(conversation, Ct))!.Questions;
        var changed = new List<RecapChange>();
        recaps.Changed += (_, change) => changed.Add(change);

        Assert.True(await recaps.EndQuestionAsync(h.Workspace, questions[0].Id, OpenQuestionState.Dismissed, Ct));
        Assert.False(await recaps.EndQuestionAsync(h.Workspace, questions[0].Id, OpenQuestionState.Asked, Ct));
        Assert.Equal([new RecapChange(h.Workspace, conversation)], changed);
        Assert.Equal(new RecapMark(1), (await store.MarksAsync(h.Workspace, Ct))[conversation]);

        Assert.True(await store.SaveAsync(conversation, Draft("要点二", "为什么铁轨 是钢的", "铁路何时出现？"), answer.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

        var recap = (await store.GetAsync(conversation, Ct))!;
        Assert.Equal(["要点二"], recap.KeyPoints);
        Assert.Equal(["铁路何时出现？"], recap.Questions.Select(q => q.Text));
        Assert.Equal(["为什么铁轨是钢的？"], await store.DismissedAsync(conversation, Ct));
    }

    [Fact]
    public async Task Archiving_keeps_a_recap_and_deleting_the_conversation_removes_it()
    {
        await using var h = await ChatHarness.StartAsync();
        var (kept, keptAnswer) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        var (deleted, deletedAnswer) = await h.RootWithAnswerAsync("火车多快");
        var store = h.Get<IRecapStore>();
        Assert.True(await store.SaveAsync(kept, Draft("要点", "为什么铁轨是钢的？"), keptAnswer.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));
        Assert.True(await store.SaveAsync(deleted, Draft("要点", "为什么铁轨是钢的？"), deletedAnswer.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

        Assert.True((await h.Conversations.ArchiveAsync(kept, Ct)).Archived);
        await h.DeleteAsync(deleted);

        Assert.NotNull(await store.GetAsync(kept, Ct));
        Assert.Null(await store.GetAsync(deleted, Ct));
        Assert.Equal([kept], (await store.MarksAsync(h.Workspace, Ct)).Keys);
    }

    [Fact]
    public async Task Open_questions_list_the_newest_recap_first_leave_out_archived_and_ended_ones_and_keep_the_limit()
    {
        await using var h = await ChatHarness.StartAsync();
        var (older, olderAnswer) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        var (newer, newerAnswer) = await h.RootWithAnswerAsync("火车多快");
        var (archived, archivedAnswer) = await h.RootWithAnswerAsync("铁路何时出现");
        var store = h.Get<IRecapStore>();
        var recaps = h.Get<IRecaps>();
        var at = DateTimeOffset.UtcNow;
        Assert.True(await store.SaveAsync(older, Draft("要点", "为什么铁轨是钢的？", "蒸汽机车为什么被淘汰？"), olderAnswer.Seq, Guid.NewGuid(), at, Ct));
        Assert.True(await store.SaveAsync(newer, Draft("要点", "高铁为什么快？", "磁悬浮能多快？"), newerAnswer.Seq, Guid.NewGuid(), at.AddMinutes(1), Ct));
        Assert.True(await store.SaveAsync(archived, Draft("要点", "第一条铁路在哪？"), archivedAnswer.Seq, Guid.NewGuid(), at.AddMinutes(2), Ct));
        Assert.True((await h.Conversations.ArchiveAsync(archived, Ct)).Archived);
        var first = (await store.GetAsync(newer, Ct))!.Questions[0];
        Assert.True(await recaps.EndQuestionAsync(h.Workspace, first.Id, OpenQuestionState.Asked, Ct));

        var listed = await recaps.OpenQuestionsAsync(h.Workspace, 3, Ct);

        Assert.Equal(["磁悬浮能多快？", "为什么铁轨是钢的？", "蒸汽机车为什么被淘汰？"], listed.Select(q => q.Question.Text));
        Assert.Equal([newer, older, older], listed.Select(q => q.Question.Conversation));
        Assert.Equal(2, (await recaps.OpenQuestionsAsync(h.Workspace, 2, Ct)).Count);
        var shown = (await h.Conversations.ListAsync(h.Workspace, Ct)).Single(c => c.Conversation.Id == newer).Conversation.Title;
        Assert.Equal(shown, listed[0].ConversationTitle);

        var many = await recaps.GetManyAsync([older, newer, older], Ct);
        Assert.Equal(2, many.Count);
        Assert.Equal(newer, many[newer].Conversation);
        Assert.Empty(await recaps.GetManyAsync([], Ct));
    }

    // ── The check ─────────────────────────

    [Fact]
    public async Task A_rested_conversation_the_user_acted_on_gets_a_recap_from_its_own_messages_and_one_with_a_single_question_none()
    {
        await using var h = await ChatHarness.StartAsync();
        var (heavy, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(heavy, "谁发明的");
        var last = await h.AskAsync(heavy, "为什么用蒸汽");
        await BranchTwiceAsync(h, heavy);
        var (single, _) = await h.RootWithAnswerAsync("火车多快");
        await BranchTwiceAsync(h, single);
        var (untouched, _) = await h.RootWithAnswerAsync("铁轨多宽");
        await h.AskAsync(untouched, "为什么这么宽");
        var clock = new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1));
        var service = Service(h, clock);

        Assert.Equal(1, await service.CheckAsync(Ct));

        var recap = (await service.GetAsync(heavy, Ct))!;
        Assert.Equal(["蒸汽机车靠蒸汽推动活塞", "铁路让运输变快"], recap.KeyPoints);
        Assert.Equal(["为什么铁轨是钢的？", "蒸汽机车为什么被淘汰？"], recap.Questions.Select(q => q.Text));
        Assert.Equal(last.Seq, recap.CoversSeq);
        Assert.Null(await service.GetAsync(single, Ct));
        Assert.Null(await service.GetAsync(untouched, Ct)); // Two questions, but nothing done with it.
        var request = Assert.Single(h.Client.Requests, FakeChatClient.IsRecap);
        Assert.Contains("[用户] 谁发明的", request.Turns[^1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("之前的回顾", request.Turns[^1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("火车多快", request.Turns[^1].Content, StringComparison.Ordinal);
        Assert.Equal(Application.Statistics.UsagePurpose.Recap, Application.Statistics.UsageStatisticsService.PurposeOf(RequestAttribution.Recap)); // Counted apart.

        // No new messages, no new recap: days later nothing is asked again.
        clock.Now += TimeSpan.FromDays(5);
        Assert.Equal(0, await service.CheckAsync(Ct));
        Assert.Single(h.Client.Requests, FakeChatClient.IsRecap);
    }

    [Fact]
    public async Task After_later_answers_and_a_new_rest_one_request_with_the_earlier_recap_and_the_later_messages_replaces_it()
    {
        await using var h = await ChatHarness.StartAsync();
        var (heavy, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(heavy, "谁发明的");
        var last = await h.AskAsync(heavy, "为什么用蒸汽");
        await BranchTwiceAsync(h, heavy);
        var clock = new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1));
        var service = Service(h, clock);
        Assert.Equal(1, await service.CheckAsync(Ct));

        var later = await h.AskAsync(heavy, "后来呢");
        clock.Now = later.CompletedAt!.Value + TimeSpan.FromHours(1);
        Assert.Equal(0, await service.CheckAsync(Ct)); // Not rested yet.

        h.Client.Recaps.Replies.Enqueue("要点：后来出现了内燃机车\n未解决：内燃机车何时出现？");
        clock.Now = later.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1);
        Assert.Equal(1, await service.CheckAsync(Ct));

        var request = h.Client.Requests.Where(FakeChatClient.IsRecap).Last();
        Assert.Contains("之前的回顾", request.Turns[^1].Content, StringComparison.Ordinal);
        Assert.Contains("要点：蒸汽机车靠蒸汽推动活塞", request.Turns[^1].Content, StringComparison.Ordinal);
        Assert.Contains("[用户] 后来呢", request.Turns[^1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("谁发明的", request.Turns[^1].Content, StringComparison.Ordinal);
        var recap = (await service.GetAsync(heavy, Ct))!;
        Assert.Equal(["后来出现了内燃机车"], recap.KeyPoints);
        Assert.Equal(["内燃机车何时出现？"], recap.Questions.Select(q => q.Text));
    }

    [Fact]
    public async Task Turned_off_or_without_a_model_nothing_is_asked_and_a_failed_request_saves_nothing()
    {
        await using var h = await ChatHarness.StartAsync();
        var (heavy, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(heavy, "谁发明的");
        var last = await h.AskAsync(heavy, "为什么用蒸汽");
        await BranchTwiceAsync(h, heavy);
        var service = Service(h, new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1)));

        await h.Get<IRecapSettings>().SetAutoAsync(false, Ct);
        Assert.Equal(0, await service.CheckAsync(Ct));
        await h.Get<IRecapSettings>().SetAutoAsync(true, Ct);

        h.Client.Recaps.FailNext(GenerationErrorKind.Network);
        Assert.Equal(0, await service.CheckAsync(Ct));
        Assert.Null(await service.GetAsync(heavy, Ct));

        await using var unconfigured = await ChatHarness.StartAsync(configure: false);
        Assert.Equal(0, await Service(unconfigured, new MovingClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(3))).CheckAsync(Ct));
        Assert.Single(h.Client.Requests, FakeChatClient.IsRecap);
        Assert.DoesNotContain(unconfigured.Client.Requests, FakeChatClient.IsRecap);
    }

    [Fact]
    public async Task A_recap_waiting_for_its_slot_when_automatic_recaps_are_turned_off_sends_nothing()
    {
        await using var h = await ChatHarness.StartAsync(slots: 1);
        var (heavy, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(heavy, "谁发明的");
        var last = await h.AskAsync(heavy, "为什么用蒸汽");
        await BranchTwiceAsync(h, heavy);
        var (other, _) = await h.RootWithAnswerAsync("火车多快");
        await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 0);
        var service = Service(h, new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1)));

        // An answer holds the only slot; the due recap waits behind it at idle priority.
        var held = h.Client.Hold("…");
        var sent = await h.Conversations.AskAsync(other, "为什么", Ct);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5), Ct);
        var check = service.CheckAsync(Ct);
        await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 2);

        await h.Get<IRecapSettings>().SetAutoAsync(false, Ct);
        held.Finish();
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        Assert.Equal(0, await check);
        Assert.DoesNotContain(h.Client.Requests, FakeChatClient.IsRecap);
    }

    [Fact]
    public async Task A_recap_cut_off_while_reasoning_is_not_asked_again_once_automatic_recaps_are_turned_off()
    {
        // A server on this computer: only there is such a recap asked again with more room (V05).
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("local", "http://127.0.0.1:8080/v1", "fake-model", "sk-test"));
        var (heavy, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(heavy, "谁发明的");
        var last = await h.AskAsync(heavy, "为什么用蒸汽");
        await BranchTwiceAsync(h, heavy);
        await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 0);
        var service = Service(h, new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1)));

        // A reasoning model spends the recap's whole limit on reasoning; 自动写回顾 goes off while that first request runs.
        h.Client.Recaps.ReasoningTokens = RecapPrompt.OutputTokens + 1;
        var gate = h.Client.Recaps.Hold();
        var check = service.CheckAsync(Ct);
        await ChatHarness.UntilAsync(() => h.Client.Requests.Any(FakeChatClient.IsRecap));

        await h.Get<IRecapSettings>().SetAutoAsync(false, Ct);
        gate.SetResult();

        Assert.Equal(0, await check);
        Assert.Single(h.Client.Requests, FakeChatClient.IsRecap);
    }

    [Fact]
    public async Task Once_started_the_check_runs_at_start_and_again_each_interval()
    {
        await using var h = await ChatHarness.StartAsync();
        var (due, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(due, "谁发明的");
        await h.AskAsync(due, "为什么用蒸汽");
        await BranchTwiceAsync(h, due);
        var (resting, _) = await h.RootWithAnswerAsync("火车多快");
        await h.AskAsync(resting, "谁造的");
        var last = await h.AskAsync(resting, "为什么这么快");
        await BranchTwiceAsync(h, resting);
        // Just short of the second conversation's rest; the first finished earlier and has rested.
        var clock = new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest - TimeSpan.FromMilliseconds(1));
        var time = new ManualTime();
        var options = new RecapOptions { Time = time };
        var service = h.Create<RecapService>(clock, options);

        service.Start();

        await ChatHarness.UntilAsync(async () => await service.GetAsync(due, Ct) is not null);
        await ChatHarness.UntilAsync(() => time.ActiveTimers > 0); // The start check is done; the loop waits an interval.
        Assert.Null(await service.GetAsync(resting, Ct));

        clock.Now += TimeSpan.FromHours(1);
        time.Advance(options.Interval);

        await ChatHarness.UntilAsync(async () => await service.GetAsync(resting, Ct) is not null);
        await service.StopAsync();
    }

    // ── On request ─────────────────────────

    [Fact]
    public async Task A_recap_asked_for_is_written_at_once_with_one_question_and_automatic_recaps_off_then_it_is_up_to_date()
    {
        await using var h = await ChatHarness.StartAsync();
        var (single, answer) = await h.RootWithAnswerAsync("火车多快");
        var service = Service(h, new MovingClock(answer.CompletedAt!.Value + TimeSpan.FromMinutes(1)));
        await h.Get<IRecapSettings>().SetAutoAsync(false, Ct);
        var changed = new List<ConversationId>();
        service.Changed += (_, change) => changed.Add(change.Conversation);

        // Not rested, one question, nothing done with it, and the switch off: written all the same, and said.
        Assert.True((await service.WriteNowAsync(h.Workspace, single, Ct)).IsWritten);
        var recap = (await service.GetAsync(single, Ct))!;
        Assert.Equal(answer.Seq, recap.CoversSeq);
        Assert.False(recap.IsOlder);
        Assert.Equal([single], changed);
        Assert.Single(h.Client.Requests, FakeChatClient.IsRecap);

        // No new messages, no new recap: nothing is asked again.
        Assert.Equal(RecapRequestOutcome.Refused(RecapRequestProblem.UpToDate), await service.WriteNowAsync(h.Workspace, single, Ct));
        Assert.Single(h.Client.Requests, FakeChatClient.IsRecap);

        // After a later answer it is offered again; a failure saves nothing and says how it failed.
        await h.AskAsync(single, "为什么");
        var older = (await service.GetAsync(single, Ct))!; // Kept, and marked older (§10.10.1).
        Assert.Equal(recap.KeyPoints, older.KeyPoints);
        Assert.True(older.IsOlder);
        h.Client.Recaps.FailNext(GenerationErrorKind.Network);
        Assert.Equal(RecapRequestOutcome.Refused(RecapRequestProblem.Failed, GenerationErrorKind.Network), await service.WriteNowAsync(h.Workspace, single, Ct));
        Assert.Equal(answer.Seq, (await service.GetAsync(single, Ct))!.CoversSeq);
    }

    /// <summary>
    /// Health check P9-5: a complete answer whose question was taken back (regenerated, the new attempt failed) is not newer
    /// than a recap. The recap of what stands is saved and is not older, and the automatic check does not count that answer.
    /// </summary>
    [Fact]
    public async Task A_complete_answer_in_a_turn_taken_back_does_not_make_the_recap_older()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, answer) = await h.RootWithAnswerAsync("火车多快");
        await h.AskAsync(conversation, "为什么");
        var messages = await h.Store.GetMessagesAsync(conversation, Ct);
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var again = await h.Conversations.RetryAsync(conversation, messages[^1].Id, Ct);
        await h.WaitForAnswerAsync(again.Answer!.Value);
        await h.Store.TakeBackAsync(conversation, messages[^2].Id, DateTimeOffset.UtcNow, null, Ct);
        var service = Service(h, new MovingClock(answer.CompletedAt!.Value + TimeSpan.FromMinutes(1)));

        Assert.True((await service.WriteNowAsync(h.Workspace, conversation, Ct)).IsWritten);
        var recap = (await service.GetAsync(conversation, Ct))!;
        Assert.Equal(answer.Seq, recap.CoversSeq);
        Assert.False(recap.IsOlder);
        Assert.Equal(answer.Seq, (await h.Get<IRecapStore>().TimesAsync(h.Workspace, Ct)).Single(t => t.Conversation == conversation).LastCompleteSeq);
    }

    [Fact]
    public async Task A_recap_asked_for_does_not_count_against_the_limit_per_day()
    {
        await using var h = await ChatHarness.StartAsync();
        var (heavy, _) = await h.RootWithAnswerAsync("蒸汽机车何时发明");
        await h.AskAsync(heavy, "谁发明的");
        var last = await h.AskAsync(heavy, "为什么用蒸汽");
        await BranchTwiceAsync(h, heavy);
        var clock = new MovingClock(last.CompletedAt!.Value + RecapSchedule.Rest + TimeSpan.FromMinutes(1));
        var service = Service(h, clock);
        var asked = new List<ConversationId>();
        for (var i = 0; i < RecapSchedule.PerDay; i++)
        {
            var (other, _) = await h.RootWithAnswerAsync($"问题 {i}");
            asked.Add(other);
            Assert.True((await service.WriteNowAsync(h.Workspace, other, Ct)).IsWritten);
        }

        // Ten written on request today; the check still writes the due one.
        Assert.Equal(1, await service.CheckAsync(Ct));
        Assert.NotNull(await service.GetAsync(heavy, Ct));
    }

    [Fact]
    public async Task Without_a_model_or_a_finished_answer_or_once_archived_nothing_is_asked()
    {
        await using var unconfigured = await ChatHarness.StartAsync(configure: false);
        var service = Service(unconfigured, new MovingClock(DateTimeOffset.UtcNow));
        Assert.Equal(RecapRequestOutcome.Refused(RecapRequestProblem.NotConfigured), await service.WriteNowAsync(unconfigured.Workspace, ConversationId.New(), Ct));

        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await h.RootWithAnswerAsync("火车多快");
        service = Service(h, new MovingClock(DateTimeOffset.UtcNow));
        Assert.Equal(RecapRequestOutcome.Refused(RecapRequestProblem.NothingToRecap), await service.WriteNowAsync(h.Workspace, ConversationId.New(), Ct));
        Assert.True((await h.Conversations.ArchiveAsync(conversation, Ct)).Archived);
        Assert.Equal(RecapRequestOutcome.Refused(RecapRequestProblem.NothingToRecap), await service.WriteNowAsync(h.Workspace, conversation, Ct));
        Assert.DoesNotContain(h.Client.Requests, FakeChatClient.IsRecap);
        Assert.DoesNotContain(unconfigured.Client.Requests, FakeChatClient.IsRecap);
    }

    private static RecapService Service(ChatHarness h, IClock clock) =>
        h.Create<RecapService>(clock, new RecapOptions { CheckAtStart = false, Time = h.PreparationTime });

    private static RecapDraft Draft(string point, params string[] questions) => new([point], questions);

    /// <summary>Two branches continue the conversation: enough, under the rule of actions (D-060), for it to be due once it rests.</summary>
    private static async Task BranchTwiceAsync(ChatHarness h, ConversationId conversation)
    {
        Assert.True((await h.Conversations.ContinueInBranchAsync(conversation, Ct)).Accepted);
        Assert.True((await h.Conversations.ContinueInBranchAsync(conversation, Ct)).Accepted);
    }

    private sealed class MovingClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;

        public DateTimeOffset UtcNow => Now;
    }
}
