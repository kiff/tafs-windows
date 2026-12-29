using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class PhoneAskTests
{
    DateTimeOffset now = new(2026, 12, 22, 20, 0, 0, TimeSpan.Zero);
    readonly Queue<Checked> reads = new();
    readonly List<string> cancelled = [];
    bool here = true;
    int sends;

    static Asked An(AskStatus status, string phone = "") => new("ask_1", status, "2026-12-22T20:05:00Z", phone);
    static Checked Now(AskStatus status) => new(CheckedKind.Now, An(status));

    PhoneAsk Of(Sent sent, Checked? cancel = null, Action? duringSend = null, string act = "", Action? changed = null, bool last = false) => new(
        new(() => { sends++; duringSend?.Invoke(); return Task.FromResult(sent); },
            _ => Task.FromResult(reads.Count > 0 ? reads.Dequeue() : new(CheckedKind.Failed)),
            a => { cancelled.Add(a.Id); return Task.FromResult(cancel ?? Now(AskStatus.Cancelled)); }),
        () => here, changed ?? (() => { }), () => now, t => { now += t; return Task.CompletedTask; }) { Act = act, Last = last };

    static Sent Asked => new(SentKind.Asked, An(AskStatus.Open, "Pixel"));

    [Fact]
    public async Task An_ask_is_read_until_the_phone_signs_it_and_keeps_the_phones_name()
    {
        reads.Enqueue(Now(AskStatus.Open));
        reads.Enqueue(new(CheckedKind.Failed));
        reads.Enqueue(Now(AskStatus.Done));
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal((AskStatus.Done, "Pixel"), (ask.State!.Asked!.Status, ask.State.Asked.PhoneName));
        Assert.False(ask.Waits);
    }

    static readonly OtherPhone Pixel = new("dev_2", "Pixel 9", new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), New: true), Oppo = new("dev_1", "OPPO A78", new(2026, 11, 2, 8, 0, 0, TimeSpan.Zero), New: false);
    readonly List<string> sentOn = [];

    PhoneAsk RanOut(AskStatus came, params OtherPhone[] others)
    {
        reads.Enqueue(new(CheckedKind.Now, An(came) with { Others = others }));
        return new(new PhoneAskCalls(() => { sends++; return Task.FromResult(Asked); }, _ => Task.FromResult(reads.Count > 0 ? reads.Dequeue() : new(CheckedKind.Failed)),
            _ => Task.FromResult(Now(AskStatus.Cancelled)))
        {
            SendOn = (ranOut, phone) => { sentOn.Add($"{ranOut.Id} to {phone.Id}"); return Task.FromResult(new Sent(SentKind.Asked, new("ask_2", AskStatus.Open, "2026-12-22T20:12:00Z", phone.Name))); },
        }, () => here, () => { }, () => now, t => { now += t; return Task.CompletedTask; });
    }

    /// <summary>
    /// A request that ran out goes on to the phone that its person picked, once, and its answer counts as any ask's does. Attack: this PC
    /// picks one by itself, or sends it twice.
    /// </summary>
    [Fact]
    public async Task A_request_that_ran_out_goes_on_to_the_phone_its_person_picks()
    {
        var ask = RanOut(AskStatus.Expired, Pixel, Oppo);
        Assert.Empty(ask.Others);
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Equal([Pixel, Oppo], ask.Others);
        Assert.Empty(sentOn);
        reads.Enqueue(new(CheckedKind.Now, new("ask_2", AskStatus.Done, "2026-12-22T20:12:00Z")));
        var end = PhoneAskEnd.Dropped;
        await ask.SendOnAsync(Oppo, async () => end = await ask.AskAsync());
        Assert.Equal(PhoneAskEnd.Approved, end);
        Assert.Equal(["ask_1 to dev_1"], sentOn);
        Assert.Equal((1, "OPPO A78"), (sends, ask.State!.Asked!.PhoneName));
        Assert.Empty(ask.Others);
    }

    /// <summary>Attack: a No on the first phone is passed over by asking another; or a phone that KIFF never listed is asked.</summary>
    [Theory]
    [InlineData(AskStatus.Declined)]
    [InlineData(AskStatus.Stale)]
    [InlineData(AskStatus.NotDone)]
    [InlineData(AskStatus.Expired)]
    public async Task Nothing_else_goes_on_to_another_phone(AskStatus came)
    {
        var ask = RanOut(came, Pixel);
        await ask.AskAsync();
        Assert.Equal(came == AskStatus.Expired, ask.Others.Count > 0);
        var acted = false;
        await ask.SendOnAsync(came == AskStatus.Expired ? Oppo : Pixel, () => { acted = true; return Task.CompletedTask; });
        Assert.False(acted);
        await ask.AskAsync();
        Assert.Empty(sentOn);
    }

    /// <summary>Attack: a card drawn anew meanwhile sends its new act to the phone picked for the old one, or the old act to the first phone again.</summary>
    [Fact]
    public async Task A_pick_is_for_the_very_act_that_ran_out()
    {
        var ask = RanOut(AskStatus.Expired, Pixel);
        await ask.AskAsync();
        Assert.False(ask.GoesOn(""));
        await ask.SendOnAsync(Pixel, () =>
        {
            Assert.True(ask.GoesOn(""));
            Assert.False(ask.GoesOn("another"));
            Assert.False(ask.Outrun(""));
            Assert.True(ask.Outrun("another"));
            Assert.False(ask.GoesOn(""));
            return Task.CompletedTask;
        });
    }

    /// <summary>Attack: the press stopped before anything was sent, as with no internet, and a later Ask again goes to the other phone, which nobody picked for it.</summary>
    [Fact]
    public async Task A_pick_ends_with_its_own_press()
    {
        var ask = RanOut(AskStatus.Expired, Pixel);
        await ask.AskAsync();
        await ask.SendOnAsync(Pixel, () => Task.CompletedTask);
        await Assert.ThrowsAsync<IOException>(() => ask.SendOnAsync(Pixel, () => throw new IOException()));
        Assert.False(ask.GoesOn(""));
        await ask.AskAsync();
        Assert.Equal((0, 2), (sentOn.Count, sends));
    }

    /// <summary>
    /// The yes to the taf's own Card stays said while the chat doesn't have it yet, 75 seconds at most; one that only connects the app
    /// makes room at once for the Card that's asked for next, and a no is no yes.
    /// </summary>
    [Theory]
    [InlineData(true, AskStatus.Done, true)]
    [InlineData(false, AskStatus.Done, false)]
    [InlineData(true, AskStatus.Declined, false)]
    public async Task The_last_yes_stays_said_until_the_chat_has_it(bool last, AskStatus came, bool stands)
    {
        reads.Enqueue(Now(AskStatus.Open));
        reads.Enqueue(Now(came));
        var ask = Of(Asked, last: last);
        Assert.Null(ask.StandsFor);
        await ask.AskAsync();
        Assert.Equal(stands ? PhoneAsk.StaysSaid : null, ask.StandsFor);
        now += TimeSpan.FromSeconds(74);
        Assert.Equal(stands ? TimeSpan.FromSeconds(1) : null, ask.StandsFor);
        now += TimeSpan.FromSeconds(1);
        Assert.Null(ask.StandsFor);
    }

    /// <summary>The page keeps the line for as long as it stands, reads the chat at the quick pace meanwhile, and lets it go after.</summary>
    [Fact]
    public void The_page_keeps_the_last_yes_as_long_as_it_stands()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.GrantAsk.cs")).ReplaceLineEndings("\n");
        Assert.Contains("{ Act = act, Last = service == AskService.Kiff };", page);
        // One whose taf then couldn't be set up lets go of it as the card is drawn, before anything is said of the ask.
        var area = page[page.IndexOf("FrameworkElement? GrantAskArea(", StringComparison.Ordinal)..];
        Assert.InRange(area.IndexOf("is { Failed: true } && grantAsks.Of(thread, c.Id)?.State?.Asked is { Status: AskStatus.Done }) grantAsks.Forget(thread, c.Id);", StringComparison.Ordinal),
            0, area.IndexOf("var phoneAsk = grantAsks.Of(thread, c.Id);", StringComparison.Ordinal));
        var settle = page[page.IndexOf("    void SettleAsk(string card)", StringComparison.Ordinal)..];
        var (stands, goes) = (settle.IndexOf("StandsFor is { } left)", StringComparison.Ordinal), settle.IndexOf("grantAsks.Forget(now, card);", StringComparison.Ordinal));
        Assert.InRange(stands, 0, goes);
        Assert.Contains("coachFollow.Reset();\n            Follow();\n            _ = SettleLaterAsync(card, left);\n            return;", settle[stands..goes]);
    }

    /// <summary>Not now on the page about the yes: nothing was sent, nothing is said of it, and the next tap asks.</summary>
    [Fact]
    public async Task Not_now_before_it_was_sent_leaves_the_card_as_it_was()
    {
        var ask = Of(new Sent(SentKind.NotNow));
        Assert.Equal(PhoneAskEnd.Dropped, await ask.AskAsync());
        Assert.Null(ask.State);
        Assert.False(ask.Waits);
        Assert.Empty(cancelled);
        await ask.AskAsync();
        Assert.Equal(2, sends);
    }

    /// <summary>
    /// A read that says the same draws nothing, answered or not: once as it's sent, once as it waits, and once as it ends. The
    /// card isn't built anew under somebody who reads its Details, and nothing is read out again.
    /// </summary>
    [Fact]
    public async Task While_it_waits_the_card_is_drawn_only_when_something_changed()
    {
        for (var i = 0; i < 9; i++) reads.Enqueue(i % 3 == 1 ? new(CheckedKind.Failed) : Now(AskStatus.Open));
        reads.Enqueue(Now(AskStatus.Done));
        var drawn = new List<string>();
        PhoneAsk? ask = null;
        ask = Of(Asked, changed: () => drawn.Add(ask!.State is { Sending: true } ? "sending" : ask.State!.Asked!.Status.ToString()));
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal(["sending", "Open", "Done"], drawn);
    }

    /// <summary>Its end passed with no read answered: that's drawn, though the reads that failed weren't.</summary>
    [Fact]
    public async Task An_ask_whose_end_isnt_known_is_drawn_once_it_is_over()
    {
        var unread = new List<bool>();
        PhoneAsk? ask = null;
        ask = Of(Asked, changed: () => unread.Add(ask!.Unread));
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Equal([false, false, true], unread);
    }

    /// <summary>"Signed" isn't the end: it's read on until KIFF says what the act came to, and only what was taken is approved.</summary>
    [Theory]
    [InlineData(AskStatus.Done, PhoneAskEnd.Approved)]
    [InlineData(AskStatus.NotDone, PhoneAskEnd.NotApproved)]
    [InlineData(AskStatus.Unclear, PhoneAskEnd.Unclear)]
    public async Task A_signed_ask_is_read_on_until_its_act_has_ended(AskStatus came, PhoneAskEnd end)
    {
        foreach (var status in new[] { AskStatus.Open, AskStatus.Acting, AskStatus.Acting, came }) reads.Enqueue(Now(status));
        var drawn = new List<AskStatus>();
        PhoneAsk? ask = null;
        ask = Of(Asked, changed: () => { if (ask!.State!.Asked is { } a) drawn.Add(a.Status); });
        Assert.Equal(end, await ask.AskAsync());
        Assert.Equal([AskStatus.Open, AskStatus.Acting, came], drawn);
        Assert.False(ask.Waits);
    }

    /// <summary>KIFF never says how it ended: the wait has an end, and it's neither a yes nor a no.</summary>
    [Fact]
    public async Task A_signed_ask_nobody_speaks_of_ends_as_not_known()
    {
        for (var i = 0; i < 400; i++) reads.Enqueue(Now(AskStatus.Acting));
        var began = now;
        Assert.Equal(PhoneAskEnd.Unclear, await Of(Asked).AskAsync());
        Assert.InRange(now - began, TimeSpan.FromMinutes(6), TimeSpan.FromMinutes(7));
    }

    /// <summary>Signed, and its window closed while the act is being done: nothing is cancelled, and it isn't said to be done.</summary>
    [Fact]
    public async Task Leaving_a_signed_ask_cancels_nothing_and_never_says_it_was_done()
    {
        PhoneAsk? ask = null;
        PhoneAskEnd? left = null;
        ask = new PhoneAsk(new(() => Task.FromResult(Asked), _ => Task.FromResult(Now(AskStatus.Acting)),
            a => { cancelled.Add(a.Id); return Task.FromResult(Now(AskStatus.Cancelled)); }),
            () => true, () => { }, () => now, async _ => { if (ask!.State!.Asked!.Status == AskStatus.Acting) left ??= await ask.LeaveAsync(); });
        await ask.AskAsync();
        Assert.Equal(PhoneAskEnd.Unclear, left);
        Assert.Empty(cancelled);
    }

    [Theory]
    [InlineData(AskStatus.Declined)]
    [InlineData(AskStatus.Expired)]
    [InlineData(AskStatus.Stale)]
    public async Task An_ask_the_phone_didnt_sign_is_never_approved(AskStatus status)
    {
        reads.Enqueue(Now(status));
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Equal(status, ask.State!.Asked!.Status);
    }

    /// <summary>Reads that never answer, or a word this app doesn't know, end the wait at the ask's end, never as approved.</summary>
    [Fact]
    public async Task With_no_word_from_KIFF_the_wait_ends_after_the_asks_end()
    {
        reads.Enqueue(Now(AskStatus.NotKnown));
        var began = now;
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.InRange(now - began, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(6));
        Assert.False(ask.Waits);
    }

    /// <summary>
    /// The phone may have signed it while no read got through: that's said as not read, never as no answer, and the next tap reads
    /// the same ask, however often it fails.
    /// </summary>
    [Fact]
    public async Task An_ask_whose_end_couldnt_be_read_is_read_again_and_never_sent_twice()
    {
        var w = WordBook.Load(SharedFiles.Strings, "en");
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.True(ask.Unread);
        Assert.Equal(new AskShown("That request couldn't be read.", null, Asks: false, Busy: false, Cancel: false, AskAgain: false, CheckAgain: true),
            HeldAskScreen.Shown(w, ask.State, now, HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc));
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.True(ask.Unread);
        reads.Enqueue(Now(AskStatus.Done));
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal((1, "Pixel"), (sends, ask.State!.Asked!.PhoneName));
    }

    /// <summary>A Card at another version is another question: the unread ask for the old one isn't read for it.</summary>
    [Fact]
    public async Task An_unread_ask_is_read_again_only_for_the_act_it_sent()
    {
        var (path, sent, later) = ("/v1/me/agent-drafts/d_1/confirm", "{\"version\":\"v3\"}"u8.ToArray(), "{\"version\":\"v4\"}"u8.ToArray());
        var ask = Of(Asked, act: PhoneAsk.ActOf(path, sent));
        Assert.False(ask.ReadsAgain(PhoneAsk.ActOf(path, sent)));
        await ask.AskAsync();
        Assert.True(ask.ReadsAgain(PhoneAsk.ActOf(path, sent)));
        Assert.False(ask.ReadsAgain(PhoneAsk.ActOf(path, later)));
    }

    /// <summary>Read, and still open past its end: the phone didn't answer, and it can be asked again.</summary>
    [Fact]
    public async Task An_ask_read_as_still_open_past_its_end_says_no_answer_came()
    {
        var ask = Of(Asked);
        await ask.AskAsync();
        reads.Enqueue(Now(AskStatus.Open));
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.False(ask.Unread);
        Assert.True(HeldAskScreen.Shown(WordBook.Load(SharedFiles.Strings, "en"), ask.State, now, HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc).AskAgain);
    }

    [Fact]
    public async Task A_second_tap_sends_nothing_while_one_waits()
    {
        PhoneAsk? ask = null;
        Task<PhoneAskEnd>? second = null;
        ask = Of(Asked, duringSend: () => second ??= sends == 1 ? ask!.AskAsync() : null);
        reads.Enqueue(Now(AskStatus.Done));
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal(PhoneAskEnd.Dropped, await second!);
        Assert.Equal(1, sends);
    }

    [Fact]
    public async Task An_ask_whose_screen_went_while_it_was_sent_is_cancelled_at_once()
    {
        var ask = Of(Asked, duringSend: () => here = false);
        Assert.Equal(PhoneAskEnd.Dropped, await ask.AskAsync());
        Assert.Equal(["ask_1"], cancelled);
    }

    [Fact]
    public async Task Cancel_ends_it_only_on_KIFFs_word()
    {
        PhoneAsk? ask = null;
        // Signed on the phone first: the cancel is refused, and the read says so.
        ask = new(new(() => Task.FromResult(Asked), _ => Task.FromResult(Now(AskStatus.Done)), _ => Task.FromResult(new Checked(CheckedKind.Failed))),
            () => true, () => { }, () => now, _ => ask!.CancelAsync());
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal(AskStatus.Done, ask.State!.Asked!.Status);
    }

    [Fact]
    public async Task What_KIFF_refused_is_kept_for_the_screen_and_a_sign_out_leaves_nothing()
    {
        var refused = Of(new(SentKind.Refused, Refused: AskRefused.NoPhone, GoOn: GoOn.AddPhone));
        Assert.Equal(PhoneAskEnd.NotApproved, await refused.AskAsync());
        Assert.Equal(DoorAnswer.AddPhone, SignDoor.After(refused.State!.Refused!.Value, refused.State.GoOn));
        var ended = Of(new(SentKind.SignedOut));
        Assert.Equal(PhoneAskEnd.SignedOut, await ended.AskAsync());
        Assert.Null(ended.State);
    }

    [Fact]
    public async Task Cancelled_here_the_screen_is_as_before_the_ask()
    {
        PhoneAsk? ask = null;
        ask = new(new(() => Task.FromResult(Asked), _ => Task.FromResult(Now(AskStatus.Open)), _ => Task.FromResult(Now(AskStatus.Cancelled))),
            () => true, () => { }, () => now, _ => ask!.CancelAsync());
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Null(ask.State);
    }

    /// <summary>
    /// The window that asked is closed just as the phone signs: KIFF doesn't take the cancel, and the yes is read and kept, so the
    /// screen under it is read again and nobody asks for the same thing twice.
    /// </summary>
    [Fact]
    public async Task Left_just_as_the_phone_signs_its_yes_is_kept()
    {
        PhoneAsk? ask = null;
        PhoneAskEnd? left = null;
        var reads = 0;
        ask = new(new(() => Task.FromResult(Asked), _ => { reads++; return Task.FromResult(Now(AskStatus.Done)); }, _ => Task.FromResult(new Checked(CheckedKind.Failed))),
            () => true, () => { }, () => now, async _ => left ??= await ask!.LeaveAsync());
        await ask.AskAsync();
        Assert.Equal((PhoneAskEnd.Approved, 1), (left, reads));
    }

    /// <summary>Left while the phone is asked, it's cancelled there; left while it's being sent, as it comes back; and left unread, no more is read.</summary>
    [Fact]
    public async Task Left_before_the_phone_answers_it_is_cancelled_and_nothing_waits()
    {
        PhoneAsk? ask = null;
        PhoneAskEnd? left = null;
        ask = new(new(() => Task.FromResult(Asked), _ => throw new InvalidOperationException("read"), a => { cancelled.Add(a.Id); return Task.FromResult(Now(AskStatus.Cancelled)); }),
            () => true, () => { }, () => now, async _ => left ??= await ask!.LeaveAsync());
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Equal(PhoneAskEnd.NotApproved, left);
        Assert.Equal(["ask_1"], cancelled);

        PhoneAsk? sending = null;
        sending = Of(Asked, duringSend: () => sending!.LeaveAsync());
        Assert.Equal(PhoneAskEnd.Dropped, await sending.AskAsync());
        Assert.Equal(["ask_1", "ask_1"], cancelled);

        PhoneAsk? unread = null;
        var waits = 0;
        unread = new(new(() => Task.FromResult(Asked), _ => Task.FromResult(new Checked(CheckedKind.Failed)), _ => Task.FromResult(new Checked(CheckedKind.Failed))),
            () => true, () => { }, () => now, async _ => { waits++; Assert.Equal(PhoneAskEnd.Dropped, await unread!.LeaveAsync()); });
        await unread.AskAsync();
        Assert.Equal(1, waits);
    }

    /// <summary>
    /// A request no ask can carry (a reply over KIFF's most, an id a phone can't read) ends with nothing to say of it: the window
    /// closes on it with why, where a ring would turn for good. And a door's setting that's off says who can turn it on.
    /// </summary>
    [Fact]
    public async Task What_cant_be_asked_leaves_nothing_and_the_window_says_so()
    {
        var never = Of(new(SentKind.NotAsked));
        Assert.Equal(PhoneAskEnd.NotApproved, await never.AskAsync());
        Assert.Null(never.State);
        string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        var window = App("MainWindow.Asks.cs");
        Assert.Contains("unasked = end == PhoneAskEnd.NotApproved && ask.State is null;\n            if (unasked || ", window);
        Assert.Contains("if (unasked) return new CloudRead(null, w.Get(\"error.ours\"));\n        return await ask.LeaveAsync() == PhoneAskEnd.Approved", window);
        Assert.Contains("settings.Any(s => !s.On) && opening?.DoorSigning is null or { OnPhone: true })", App("TafPage.Doors.cs"));
        Assert.Contains("if (AsksPhone(session))\n            return new((method, path, body, act) => AskedOfPhoneAsync(AskCalls(session, AskService.Tafs, method.Method, path, body), act, HeldAskScreen.InHome), HomeList.Api) { OnPhone = true };", App("MainWindow.xaml.cs"));
    }

    /// <summary>One way to ask the phone: no screen sends, reads or waits on an ask of its own.</summary>
    [Fact]
    public void Every_screen_asks_the_phone_through_the_one_ask()
    {
        var app = Directory.GetFiles(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App"), "*.cs")
            .ToDictionary(f => Path.GetFileName(f), File.ReadAllText);
        foreach (var call in new[] { "AskFlow.AskAsync(", "AskFlow.CheckAsync(", "AskFlow.CancelAsync(" })
        {
            var at = Assert.Single(app, f => f.Value.Contains(call, StringComparison.Ordinal));
            Assert.Equal("MainWindow.Asks.cs", at.Key);
            Assert.Equal(2, at.Value.Split(call).Length);
        }
        Assert.DoesNotContain(app, f => f.Value.Contains("PastGrace(", StringComparison.Ordinal));
    }
}
