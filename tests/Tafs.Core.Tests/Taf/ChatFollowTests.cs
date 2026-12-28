using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Taf;

/// <summary>A thread read again while it moves, backing off and stopping when it doesn't (docs/scale.md, finding 4).</summary>
[Part("record")]
public class ChatFollowTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 23, 2, 0, 0, TimeSpan.Zero);

    static CoachThread Thread(params string[] texts) =>
        new(texts.Select((t, i) => new ChatMessage(Now.AddSeconds(i), ChatFrom.Taf, false, t, "s1")).ToList(), [], "s1");

    [Fact]
    public void FastForAMinuteThenSlowThenSlowestThenStops()
    {
        var follow = new ChatFollow();
        Assert.Equal(ChatFollow.Fast, follow.Next("a", Now, 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("a", Now.AddSeconds(59), 0.5));
        Assert.Equal(ChatFollow.Slow, follow.Next("a", Now.AddMinutes(1), 0.5));
        Assert.Equal(ChatFollow.Slow, follow.Next("a", Now.AddMinutes(9), 0.5));
        Assert.Equal(ChatFollow.Slowest, follow.Next("a", Now.AddMinutes(10), 0.5));
        Assert.Equal(ChatFollow.Slowest, follow.Next("a", Now.AddMinutes(29), 0.5));
        Assert.Null(follow.Next("a", Now.AddMinutes(30), 0.5));
    }

    /// <summary>
    /// A message that landed before its run said it's at work: read once at that moment, the chat stood still, and Coach's answer
    /// showed only when the chat was opened again.
    /// </summary>
    [Fact]
    public void A_message_with_no_answer_yet_is_followed_though_no_run_says_it_works()
    {
        var asked = Thread("Hello", "Three a day") with { Working = null };
        asked = asked with { Messages = [asked.Messages[0], asked.Messages[1] with { From = ChatFrom.Owner }] };
        var at = asked.Messages[1].At;
        Assert.True(ChatFollow.Unanswered(asked, at.AddSeconds(1)));
        Assert.True(ChatFollow.Follows(asked, at.AddSeconds(1)));
        // A turn said in a call lands after it, the voice's or theirs, and it's still waited for.
        foreach (var said in new[] { ChatFrom.Voice, ChatFrom.OwnerSpoken })
            Assert.True(ChatFollow.Unanswered(asked with { Messages = [.. asked.Messages, asked.Messages[1] with { From = said, At = at.AddSeconds(1) }] }, at.AddSeconds(2)));
        // Five minutes at most, and not once it's answered or its run failed.
        Assert.False(ChatFollow.Unanswered(asked, at + ChatFollow.GoesOnFor));
        Assert.False(ChatFollow.Unanswered(Thread("Hello") with { Working = null }, at));
        Assert.False(ChatFollow.Unanswered(asked with { Failed = new RunFailed("r1", "", null, false, null) }, at.AddSeconds(1)));
        Assert.False(ChatFollow.Unanswered(null, at));
        Assert.Contains("ChatFollow.Unanswered(chat, ", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")));
    }

    /// <summary>A card that waits is read less and less, and never not at all: its yes can come from the phone hours later.</summary>
    [Fact]
    public void A_card_that_waits_is_read_as_long_as_it_waits()
    {
        var (follow, plain, t0) = (new ChatFollow(), new ChatFollow(), new DateTimeOffset(2026, 12, 26, 6, 0, 0, TimeSpan.Zero));
        TimeSpan? At(double minutes, bool waits) => (waits ? follow : plain).Next("same", t0.AddMinutes(minutes), 0.5, waits);
        foreach (var minutes in new[] { 0, 5, 20 }) Assert.Equal(At(minutes, false), At(minutes, true));
        Assert.Null(At(31, false));
        Assert.Equal(ChatFollow.Waiting, At(31, true));
        Assert.Equal(ChatFollow.Waiting, At(20 * 60, true));
    }

    [Fact]
    public void AChangeStartsOverFast()
    {
        var follow = new ChatFollow();
        follow.Next("a", Now, 0.5);
        Assert.Equal(ChatFollow.Slow, follow.Next("a", Now.AddMinutes(5), 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("b", Now.AddMinutes(5), 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("b", Now.AddMinutes(5.5), 0.5));
    }

    [Fact]
    public void ResetStartsOverFastEvenWithTheSameThread()
    {
        var follow = new ChatFollow();
        follow.Next("a", Now, 0.5);
        Assert.Null(follow.Next("a", Now.AddMinutes(31), 0.5));
        follow.Reset();
        Assert.Equal(ChatFollow.Fast, follow.Next("a", Now.AddMinutes(31), 0.5));
    }

    [Fact]
    public void EveryWaitIsJitteredWithinTwentyPercent()
    {
        var follow = new ChatFollow();
        Assert.Equal(TimeSpan.FromSeconds(1.6), follow.Next("a", Now, 0));
        Assert.Equal(TimeSpan.FromSeconds(2.4), follow.Next("a", Now, 1));
        Assert.Equal(TimeSpan.FromSeconds(12), follow.Next("a", Now.AddMinutes(2), 0));
        Assert.Equal(TimeSpan.FromSeconds(18), follow.Next("a", Now.AddMinutes(2), 1));
        Assert.Equal(TimeSpan.FromSeconds(48), follow.Next("a", Now.AddMinutes(15), 0));
        Assert.Equal(TimeSpan.FromSeconds(72), follow.Next("a", Now.AddMinutes(15), 5));
    }

    /// <summary>
    /// tafs cloud's own answer (contracts/conversation-waiting-unread.json): the run waits for its person's approval, nothing is at work,
    /// and a message of theirs isn't read. Hours later its chat is still read, or the answer would come unseen.
    /// </summary>
    [Fact]
    public void A_message_that_waits_with_its_run_keeps_its_chat_read_as_tafs_cloud_says_it()
    {
        using var served = System.Text.Json.JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("conversation-waiting-unread.json")));
        var thread = CoachThread.Read(served.RootElement.GetProperty("answer"))!;
        Assert.Null(thread.WorkingRun ?? thread.Working);
        Assert.Equal("And tell them it's on its way", Assert.Single(thread.Steering!.Untaken).Text);
        Assert.True(thread.Steering.Paused);
        var late = DateTimeOffset.Parse("2026-10-16T18:00:00Z");
        Assert.True(ChatFollow.Follows(thread, late));
        Assert.False(ChatFollow.Follows(thread with { Steering = null }, late));
    }

    /// <summary>
    /// Attack: a message goes to a run that waits, the thread says so, and nothing is read again: "reads this when it carries on" stays
    /// there after it carried on.
    /// </summary>
    [Fact]
    public void A_message_that_waits_with_its_run_is_followed_until_it_was_read()
    {
        var still = Thread("Hello") with { Working = null, WorkingRun = null };
        var late = still.Messages[^1].At.AddHours(1);
        Steering Of(string status, params SteerMessage[] unread) => new("r1", status, unread, null, []);
        var one = new SteerMessage("Make it 9:30", late);
        Assert.False(ChatFollow.Follows(still, late));
        Assert.True(ChatFollow.Follows(still with { Steering = Of("PAUSED", one) }, late));
        Assert.True(ChatFollow.Follows(still with { Steering = Of("RUNNING") with { Held = one } }, late));
        // Its run is over: nobody reads it any more.
        Assert.False(ChatFollow.Follows(still with { Steering = Of("CANCELLED", one) }, late));
        Assert.Equal(4, new[] { still, still with { Steering = Of("PAUSED", one) }, still with { Steering = Of("PAUSED", one, one) }, still with { Steering = Of("CANCELLED", one) } }
            .Select(t => ChatFollow.Signature(t, 0)).Distinct().Count());
    }

    [Fact]
    public void TheSignatureMovesWithNewWordsARunOrAWaitingMessage()
    {
        var one = ChatFollow.Signature(Thread("Hel"), 0);
        Assert.Equal(one, ChatFollow.Signature(Thread("Hel"), 0));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hello"), 0));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hel", "Next"), 0));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hel"), 1));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hel") with { WorkingRun = "r2" }, 0));
        Assert.Equal("none|1", ChatFollow.Signature(null, 1));
        // A run's result card that comes in, or fills in, moves it.
        var working = new Tafs.Core.Taf.RunResult("result.r1", DateTimeOffset.UnixEpoch, "s", "r1", "", Tafs.Core.Taf.ResultState.Working, false, null, null, false);
        var withCard = ChatFollow.Signature(Thread("Hel") with { ResultList = [working] }, 0);
        Assert.NotEqual(one, withCard);
        Assert.NotEqual(withCard, ChatFollow.Signature(Thread("Hel") with { ResultList = [working with { State = Tafs.Core.Taf.ResultState.Done, Answer = "Done." }] }, 0));
    }

    /// <summary>
    /// Attack: one read doesn't come, and the chat says "couldn't be loaded" until somebody opens it again, with the internet back or the
    /// taf still at work.
    /// </summary>
    [Fact]
    public void AReadThatDidntComeIsTriedAgainFiveTimesAtMostAndOnceTheInternetIsBack()
    {
        Assert.Equal([2, 4, 8, 16], Enumerable.Range(1, 4).Select(n => ChatFollow.AfterMissed(n, internet: true)!.Value.TotalSeconds));
        Assert.Null(ChatFollow.AfterMissed(0, internet: true));
        Assert.Null(ChatFollow.AfterMissed(5, internet: true));
        Assert.Null(ChatFollow.AfterMissed(1, internet: false));
        var page = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("chatMissed = thread is null ? chatMissed + 1 : 0;", page);
        Assert.Contains("if (ChatFollow.AfterMissed(chatMissed, Internet.Here) is { } soon) { chatClock.Interval = soon; chatClock.Start(); } else if (", page);
        Assert.Contains("if (!missed.Again(Internet.Here)) return; chatMissed = 0;", page);
    }

    /// <summary>
    /// Attack: a taf says something by itself, a run's result or a purchase that went through, while its chat is open and nothing is
    /// awaited there: it stood unseen until the chat was opened again. An open chat is read seldom, and once when its window comes back.
    /// </summary>
    [Fact]
    public void AnOpenChatWithNothingAwaitedIsStillReadSeldomAndOnceItsWindowIsBack()
    {
        Assert.Equal((4.0, 5.0, 6.0), (ChatFollow.Quiet(0).TotalMinutes, ChatFollow.Quiet(0.5).TotalMinutes, ChatFollow.Quiet(1).TotalMinutes));
        var now = DateTimeOffset.Parse("2026-12-26T12:00:00Z");
        Assert.True(ChatFollow.ReadsOnReturn(null, now));
        Assert.True(ChatFollow.ReadsOnReturn(now.AddMinutes(-1), now));
        Assert.False(ChatFollow.ReadsOnReturn(now.AddSeconds(-59), now));
        // Half an hour quiet: not followed, and not fast again at the next slow read, until it moves.
        var follow = new ChatFollow();
        Assert.NotNull(follow.Next("a", now, 0.5));
        Assert.Null(follow.Next("a", now + ChatFollow.StopAfter, 0.5));
        Assert.Null(follow.Next("a", now + ChatFollow.StopAfter + ChatFollow.Quiet(0.5), 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("b", now + ChatFollow.StopAfter + ChatFollow.Quiet(0.5), 0.5));
        var page = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("else if (awaited || thread is not null) { chatClock.Interval = chatFollow.Wait(awaited, ", page);
        Assert.Contains("if (!ChatFollow.ReadsFor(tab) || !changed && !ChatFollow.ReadsOnReturn(chatReadAt, DateTimeOffset.UtcNow)) return;", page);
        Assert.Contains("if (MainWindow.Hidden) return;", page);
    }

    /// <summary>One place says when an open chat is read again, for a taf's and for Coach's: soon what's awaited, seldom what isn't, and never not at all.</summary>
    [Fact]
    public void An_open_chat_always_has_a_next_read()
    {
        var (follow, now) = (new ChatFollow(), DateTimeOffset.Parse("2026-12-28T12:00:00Z"));
        Assert.Equal(ChatFollow.Quiet(0.5), follow.Wait(awaited: false, "a", now, 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Wait(awaited: true, "a", now, 0.5));
        // Awaited and quiet for half an hour: seldom, and not fast again until it moves.
        Assert.Equal(ChatFollow.Quiet(0.5), follow.Wait(awaited: true, "a", now + ChatFollow.StopAfter, 0.5));
        Assert.Equal(ChatFollow.Quiet(0.5), follow.Wait(awaited: true, "a", now + ChatFollow.StopAfter + ChatFollow.Waiting, 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Wait(awaited: true, "b", now + ChatFollow.StopAfter + ChatFollow.Waiting, 0.5));
        // Nothing awaited any more, and then something, long after its last change: from the start.
        var over = now + ChatFollow.StopAfter * 3;
        Assert.Equal(ChatFollow.Quiet(0.5), follow.Wait(awaited: false, "b", over, 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Wait(awaited: true, "b", over, 0.5));
        // Another chat that reads the same is another chat: from the start too, however long this one was quiet.
        var later = over + ChatFollow.StopAfter;
        Assert.Equal(ChatFollow.Quiet(0.5), follow.Wait(awaited: true, "b", later, 0.5));
        follow.Forget();
        Assert.Equal(ChatFollow.Fast, follow.Wait(awaited: true, "b", later, 0.5));
    }

    /// <summary>The chat with Coach that stands open is read again by its own name, and never as "the newest", which is another once somebody writes elsewhere.</summary>
    [Fact]
    public void An_open_chat_with_Coach_is_read_again_by_its_own_name()
    {
        Assert.Equal(CoachConversation.Of("s1"), CoachConversation.Newest.Standing("s1", shown: true));
        Assert.Equal(CoachConversation.Of("s2"), CoachConversation.Of("s2").Standing("s2", shown: true));
        // Nothing shown yet, or a new one that has no name: as it was asked for.
        Assert.Equal(CoachConversation.Newest, CoachConversation.Newest.Standing("s1", shown: false));
        Assert.Equal(CoachConversation.New, CoachConversation.New.Standing(null, shown: true));
    }

    /// <summary>In the panel: Coach's open chat is read seldom with nothing awaited, once as its window comes back, and at once where the mark says that something changed.</summary>
    [Fact]
    public void Coachs_open_chat_is_read_as_a_tafs_is()
    {
        static string App(string file) => string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var (chats, panel) = (App("CoachPanel.Chats.cs"), App("CoachPanel.xaml.cs"));
        Assert.Contains("var awaited = Moving || coachFollow.FollowsSeen(thread, now); if (awaited || thread is not null) { coachClock.Interval = coachFollow.Wait(awaited, ", chats);
        Assert.Contains("if (!changed && !ChatFollow.CardWaits(thread) && !ChatFollow.ReadsOnReturn(threadReadAt, DateTimeOffset.UtcNow)) return; coachFollow.Reset(); _ = LookAgainAsync();", chats);
        Assert.Contains("threadReadAt = DateTimeOffset.UtcNow; if (loaded.Thread is { } now && ", chats);
        Assert.Contains("var served = FirstStart.Read(answer); threadReadAt = DateTimeOffset.UtcNow;", panel);
        Assert.Equal(3, chats.Split("coachFollow.Forget();").Length);
        // By its own name, so what's written elsewhere never takes its place; and a read that failed has a next one.
        Assert.Contains("CoachChat.LoadAsync(App.Words, reader, conversation.Standing(session, thread is not null));", chats);
        Assert.Contains("}, opens ? conversation : conversation.Standing(session, thread is not null));", panel);
        Assert.Equal(2, (chats + panel).Split("LoadThreadAsync(opens: true)").Length);
        Assert.Contains("if (thread is not null && IsOpen) Follow(); return;", panel);
        // The mark moved: read now, though the chat was read a moment ago.
        Assert.Contains("taf.CameBack(changed: true); CoachMode.CameBack(changed: true);", App("MainWindow.Changed.cs"));
    }

    /// <summary>
    /// An open chat that nothing happened in stays as it stands: the clock's read draws it only for something new, and each thing it
    /// can bring is enough by itself. A read behind a press always draws, since the press may have changed the page before it.
    /// </summary>
    [Fact]
    public void The_clocks_read_draws_the_chat_only_when_it_says_something_else()
    {
        var was = new ChatRead("""{"messages":[]}""", null, 1, new(2026, 12, 28));
        Assert.False(ChatFollow.Draws(byClock: true, was, was with { }));
        // Whatever tafs cloud changed in its answer, one word that no list here names among it.
        Assert.True(ChatFollow.Draws(byClock: true, was, was with { Answer = """{"messages":[],"later":1}""" }));
        Assert.True(ChatFollow.Draws(byClock: true, was, was with { Error = "It didn't reach the server." }));
        Assert.True(ChatFollow.Draws(byClock: true, was with { Error = "It didn't reach the server." }, was));
        Assert.True(ChatFollow.Draws(byClock: true, was, was with { Sent = 0 }));
        // "Today" is yesterday after midnight.
        Assert.True(ChatFollow.Draws(byClock: true, was, was with { Day = new(2026, 12, 29) }));
        Assert.True(ChatFollow.Draws(byClock: false, was, was));
        // Nothing read yet, then a chat with nothing in it.
        Assert.True(ChatFollow.Draws(byClock: true, default, was));
    }

    /// <summary>In the page: the clock alone says that it's the clock, and what stood before is taken before the read changes it.</summary>
    [Fact]
    public void Only_the_chats_clock_may_leave_the_page_as_it_stands()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")).ReplaceLineEndings("\n");
        var all = string.Concat(Directory.GetFiles(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App"), "TafPage*.cs").Select(File.ReadAllText));
        // And what a window that comes back reads, or another device's change: nobody pressed anything there either.
        Assert.Equal(3, all.Split("LoadChatAsync(byClock: true)").Length);
        Assert.Contains("if (MainWindow.Hidden) return;\n            _ = LoadChatAsync(byClock: true);", page);
        var back = page[page.IndexOf("internal void CameBack(", StringComparison.Ordinal)..];
        Assert.Contains("        _ = LoadChatAsync(byClock: true);", back[..back.IndexOf("\n    }", StringComparison.Ordinal)]);
        Assert.Contains("if (tab == TafTab.Chat && ChatFollow.Draws(byClock, was, chatRead)) ShowChat();", page);
        var was = page.IndexOf("var was = chatRead with { Error = chatError, Sent = sent.Count };", StringComparison.Ordinal);
        Assert.InRange(was, 0, page.IndexOf("            chat = thread;", StringComparison.Ordinal));
        Assert.Contains("answered?.GetRawText()", page);
    }

    /// <summary>Two reads of a taf's chat: a run that no chat started begins, writes, and ends, and one that a message started does.</summary>
    [Fact]
    public void A_run_that_began_or_ended_is_told_from_the_words_it_writes()
    {
        static CoachThread Read(string working, string results, string messages = "") => CoachThread.Read(System.Text.Json.JsonDocument.Parse(
            $$"""{"messages": [{{messages}}], "working": {{working}}, "results": [{{results}}]}""").RootElement)!;
        const string old = """{"id": "result.run_0", "at": "2026-12-28T07:00:00Z", "state": "done", "answer": "None."}""";
        var still = Read("null", old);
        var began = Read("null", old + """, {"id": "result.run_1", "at": "2026-12-28T08:00:00Z", "state": "working"}""");
        var waits = Read("null", old + """, {"id": "result.run_1", "at": "2026-12-28T08:00:00Z", "state": "waiting"}""");
        var ended = Read("null", old + """, {"id": "result.run_1", "at": "2026-12-28T08:00:00Z", "state": "done", "answer": "Two."}""");
        Assert.True(ChatFollow.RunMoved(still, began));
        Assert.True(ChatFollow.RunMoved(began, waits));
        Assert.True(ChatFollow.RunMoved(waits, ended));
        Assert.False(ChatFollow.RunMoved(ended, ended));
        // One that somebody's message started: at work, then not; what it writes meanwhile is no change of it.
        const string at = """{"session": "s1", "run": "run_2"}""";
        const string said = """{"id": "m1", "from": "taf", "text": "Two so far", "at": "2026-12-28T08:01:00Z", "session": "s1"}""";
        Assert.True(ChatFollow.RunMoved(ended, Read(at, old)));
        Assert.False(ChatFollow.RunMoved(Read(at, old), Read(at, old, said)));
        Assert.True(ChatFollow.RunMoved(Read(at, old), Read("null", old, said)));
        // The page's own first read, and one that didn't come, say nothing of a change.
        Assert.False(ChatFollow.RunMoved(null, began));
        Assert.False(ChatFollow.RunMoved(began, null));
    }

    /// <summary>
    /// In the page: a run that ended while the Activity shows is read there too, from the one read that goes on whatever tab shows, and
    /// Run now begins that read. The lists somebody opened further stay.
    /// </summary>
    [Fact]
    public void The_activity_hears_from_the_chats_read_that_a_run_ended()
    {
        static string Page(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        var (page, work) = (Page("TafPage.xaml.cs"), Page("TafPage.Work.cs"));
        var compared = page.IndexOf("ChatFollow.RunMoved(chat, thread)", StringComparison.Ordinal);
        Assert.InRange(compared, 0, page.IndexOf("            chat = thread;", StringComparison.Ordinal));
        Assert.Contains("\n        if (runMoved) _ = LoadWorkAsync(byItself: true);\n", page);
        // The clock goes on while Activity shows, and begins as the page or the tab opens on it: it stopped there, and nothing was heard.
        Assert.Equal([TafTab.Chat, TafTab.Activity], Enum.GetValues<TafTab>().Where(ChatFollow.ReadsFor).Order());
        Assert.Contains("if (!ChatFollow.ReadsFor(tab)) { chatClock.Stop(); return; }", page);
        Assert.Contains("\n        if (ChatFollow.ReadsFor(tab)) _ = LoadChatAsync();\n", page);
        Assert.Contains("if (ChatFollow.ReadsFor(each)) _ = LoadChatAsync();", page);
        Assert.Contains("if (!ChatFollow.ReadsFor(tab) || !changed && ", page);
        // Seeing them all pressed while the three are on their way: all are read once those come, and the panel stays.
        Assert.Contains("if (opening?.CloudId != id || all != runsAll)\n        {\n            _ = LoadRunsAsync(runsAll, more: false);\n            return;", Page("TafPage.Runs.cs"));
        Assert.Contains("if (!byItself || runPages.Count < 2) _ = LoadRunsAsync(", work);
        Assert.Contains("if (!byItself || !itemsFurther) _ = LoadItemsAsync();", work);
        Assert.Contains("chatFollow.Reset();\n                _ = LoadChatAsync();", work[work.IndexOf("\"/run\"", StringComparison.Ordinal)..]);
        // Drawn again, the button that the keyboard stands on is the same one.
        Assert.Contains("void ShowWork() => KeptFocus.Around(PageScroll, WorkHost, DrawWork);", work);
    }
}
