using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>Coach's sign-in card, as the iPad's SetupChatView.signIn and setupCardState for a sign-in.</summary>
[Part("coach")]
public class SignInCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CoachThread Thread(string more = "", string answer = "") => CoachThread.Read(JsonDocument.Parse($$$"""
        {"messages": [{"at": "2026-11-15T09:00:00Z", "from": "owner", "text": "Connect Gmail", "session": "s1"}],
         "components": [{"at": "2026-11-15T09:00:05Z", "session": "s1", "run": "r1", "component": {"type": "sign_in", "id": "s1", "grant": "g_01"{{{more}}}}{{{answer}}}}]}
        """).RootElement)!;

    static PlanqueGrant Grant(string status, string more = "") =>
        PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{"id": "g_01", "status": "{{status}}", "text": "t", "digest": "d"{{more}}, "request": {"server": "https://gmail.mcp", "agent": "rae", "tools": []}, "vendor": "Gmail", "events": []}]}"""))![0];

    static CoachCard Card(CoachThread t) => t.Shown[0].Card;

    [Fact]
    public void It_stands_as_the_iPad_s_sign_in_does()
    {
        var waiting = Thread();
        Assert.Equal(ApprovalState.NeedsYou, SignInCard.State(waiting, Card(waiting), Grant("approved")).State);
        // planque's grant connected, or holding the sign-in (listed): done, with no answer.
        Assert.Equal(ApprovalState.Done, SignInCard.State(waiting, Card(waiting), Grant("connected")).State);
        Assert.Equal(ApprovalState.Done, SignInCard.State(waiting, Card(waiting), Grant("listed")).State);
        Assert.Equal((ApprovalState.Failed, "Nicht verbunden"), SignInCard.State(waiting, Card(waiting), Grant("failed", """, "status_words": "Nicht verbunden", "reason": "expired" """)));
        // Its person's no to the request, wherever they said it; a cause this PC doesn't know stays a failure.
        Assert.Equal((ApprovalState.Declined, null), SignInCard.State(waiting, Card(waiting), Grant("failed", """, "status_words": "Abgelehnt", "failed_cause": "declined" """)));
        Assert.Equal((ApprovalState.Failed, "Nicht verbunden"), SignInCard.State(waiting, Card(waiting), Grant("failed", """, "status_words": "Nicht verbunden", "failed_cause": "another" """)));

        var signedIn = Thread(answer: """, "answer": {"state": "answered", "words": "Signed in"}""");
        Assert.Equal(ApprovalState.Done, SignInCard.State(signedIn, Card(signedIn), null).State);
        var notNow = Thread(answer: """, "answer": {"state": "answered", "words": "Not now"}""");
        Assert.Equal(ApprovalState.Declined, SignInCard.State(notNow, Card(notNow), null).State);
    }

    /// <summary>
    /// Attack: a card's request ran out, or it ended in a way this app doesn't know, and it reads as the person's own yes or no: "Not now"
    /// on a sign-in, "Declined" on an app, a green check on a question. It says tafs cloud's words, on every kind of card.
    /// </summary>
    [Theory]
    [InlineData("approval", "ran out", true)]
    [InlineData("sign_in", "ran out", true)]
    [InlineData("drive", "ran out", true)]
    [InlineData("app_event", "ran out", true)]
    [InlineData("confirm", "ran out", true)]
    [InlineData("questions", "ran out", true)]
    [InlineData("sign_in", "something new", true)]
    [InlineData("drive", "something new", true)]
    [InlineData("app_event", "something new", true)]
    [InlineData("confirm", "test", false)]
    [InlineData("sign_in", "not now", false)]
    [InlineData("drive", "approved", false)]
    [InlineData("drive", "approved: the drive is on", false)]
    public void A_card_nobody_answered_is_nobody_s_yes_or_no(string kind, string answer, bool noted)
    {
        var card = Card(Thread()) with { Kind = kind };
        var reply = CardReply.Of(new CardAnswer("answered", "Délai dépassé à 21:04", null, Answer: answer), card)!;
        Assert.Equal(noted, reply.Text == CardReply.Noted);
        if (noted) Assert.Equal("Délai dépassé à 21:04", reply.NotedLine(En));
        Assert.Equal(En.Get("coach.setup_changed_request_see_below"), (reply with { Words = " " }).NotedLine(En));
    }

    [Fact]
    public void A_sign_in_that_ran_out_is_neither_signed_in_nor_refused()
    {
        var gone = Thread(answer: """, "answer": {"state": "answered", "words": "Ran out 21:04", "answer": "ran out"}""");
        Assert.Equal((ApprovalState.Noted, (string?)null), SignInCard.State(gone, Card(gone), Grant("approved")));
        string Source(string file) => string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var panel = Source("CoachPanel.xaml.cs");
        Assert.Contains("if (state == ApprovalState.Noted) return QuestionsCardView.Outcome(thread.AnswerTo(c.Id)!.NotedLine(w), Brush, \"\\uE74B\", \"TafsDim\");", panel);
        Assert.Contains("reply.Text == CardReply.Noted ? QuestionsCardView.Outcome(asked + reply.NotedLine(w), Brush, \"\\uE74B\", \"TafsDim\")", panel);
        Assert.Contains("a.Text == CardReply.Noted ? Outcome(a.NotedLine(w), brush, \"\\uE74B\", \"TafsDim\")", Source("QuestionsCardView.cs"));
    }

    /// <summary>An answer an app sent as a message, in a word this one doesn't know, is shown as it came: never "Approve" or "Signed in".</summary>
    [Theory]
    [InlineData("[approval a1] something new", "something new")]
    [InlineData("[sign_in s1] something new", "something new")]
    [InlineData("[drive d1] something new", "something new")]
    public void A_sent_answer_in_an_unknown_word_is_no_yes(string sent, string shown) => Assert.Equal(shown, CoachChat.OwnerWords(En, sent));

    /// <summary>The app by name: the card's service, else planque's; "the vendor" only with neither. Where it goes is never Coach's words.</summary>
    [Fact]
    public void It_names_the_app_and_where_it_goes()
    {
        var withService = Thread(""", "service": "Gmail", "yes": "Sign in with Google" """);
        Assert.Equal("Sign in at Gmail", SignInCard.Title(En, Card(withService), null));
        Assert.Equal("Sign in with Google", SignInCard.Button(En, Card(withService), null, failed: false));
        Assert.Equal("Opens Gmail", SignInCard.Opens(En, Card(withService)));

        var bare = Thread();
        Assert.Equal("Sign in at Gmail", SignInCard.Title(En, Card(bare), Grant("approved")));
        Assert.Equal("Sign in at the vendor", SignInCard.Title(En, Card(bare), null));
        Assert.Equal("Open the sign-in", SignInCard.Button(En, Card(bare), null, failed: false));
        Assert.Equal("Opens the vendor's page", SignInCard.Opens(En, Card(bare)));
        Assert.Equal("Try again", SignInCard.Button(En, Card(bare), null, failed: true));
        Assert.Equal("Signed in at Gmail", SignInCard.Outcome(En, Card(bare), Grant("connected"), ApprovalState.Done));
        Assert.Equal("Not now: no sign-in at the vendor", SignInCard.Outcome(En, Card(bare), null, ApprovalState.Declined));
    }

    const string AskGrant = "grt_AbCd-_0123456789";
    static CoachThread Askable(string answer = "") => CoachThread.Read(JsonDocument.Parse($$$"""
        {"messages": [], "components": [{"at": "2026-11-15T09:00:05Z", "session": "s1", "run": "r1",
          "component": {"type": "sign_in", "id": "s1", "grant": "{{{AskGrant}}}"}{{{answer}}}}]}
        """).RootElement)!;
    static PlanqueGrant Shown(string status) => Grant(status) with { Id = AskGrant, Digest = new string('a', 64), DigestMatches = true };

    /// <summary>a sign-in card asks the phone to approve and sign in: a PC that can't sign never leaves a waiting one with nothing to press.</summary>
    [Fact]
    public void A_sign_in_card_asks_the_phone_to_approve_and_sign_in()
    {
        var t = Askable();
        Assert.Equal(SignInPress.Phone, SignInCard.Press(t, Card(t), Shown("pending"), approves: false, "t1"));
        Assert.Equal("/v1/accounts/t1/grants/" + AskGrant + "/approve", ApprovalCard.PhoneGrantAsk(t, Card(t), Shown("pending"), "t1")!.Value.Path);
        // One that failed is asked again; one answered isn't.
        var failed = Askable(""", "answer": {"state": "answered", "answer": "failed: expired", "words": "Sign in · it didn't go through: expired"}""");
        Assert.Equal(ApprovalState.Failed, SignInCard.State(failed, Card(failed), Shown("pending")).State);
        Assert.Equal(SignInPress.Phone, SignInCard.Press(failed, Card(failed), Shown("pending"), approves: false, "t1"));
        var notNow = Askable(""", "answer": {"state": "answered", "words": "Not now"}""");
        Assert.Null(ApprovalCard.PhoneGrantAsk(notNow, Card(notNow), Shown("pending"), "t1"));
        // Half-way through, or a session that can't ask: it's approved elsewhere.
        foreach (var status in new[] { "approved", "signed_in", "needs_reconnect" })
            Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), Shown(status), approves: false, "t1"));
        Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), Shown("pending"), approves: false, null));
    }

    /// <summary>A sign-in that gives nothing yet opens here on a PC that can't sign, and the phone isn't asked; only where planque says so.</summary>
    [Fact]
    public void A_sign_in_by_a_tap_opens_here_on_any_PC()
    {
        var t = Askable();
        foreach (var status in new[] { "pending", "approved", "signed_in" })
            foreach (var approves in new[] { true, false })
                Assert.Equal(SignInPress.Here, SignInCard.Press(t, Card(t), Shown(status) with { SignInTap = true }, approves, "t1", taps: true));
        Assert.Equal(SignInPress.Phone, SignInCard.Press(t, Card(t), Shown("pending"), approves: false, "t1", taps: true));
        // Someone who may not use Coach here opens none, and a grant this PC can't show as it is isn't opened.
        Assert.Equal(SignInPress.Phone, SignInCard.Press(t, Card(t), Shown("pending") with { SignInTap = true }, approves: false, "t1", taps: false));
        Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), Shown("pending") with { SignInTap = true, DigestMatches = false }, approves: false, "t1", taps: true));
        Assert.Equal(SignInPress.Over, SignInCard.Press(t, Card(t), Shown("failed") with { SignInTap = true }, approves: false, "t1", taps: true));
    }

    /// <summary>A PC with its own passkey signs in here at every step a sign-in waits on, and never over a grant it can't show.</summary>
    [Fact]
    public void A_PC_that_approves_signs_in_here()
    {
        var t = Askable();
        foreach (var status in new[] { "pending", "approved", "signed_in", "needs_reconnect" })
            Assert.Equal(SignInPress.Here, SignInCard.Press(t, Card(t), Shown(status), approves: true, "t1"));
        // Ended at planque: nothing to press, on any PC.
        foreach (var status in new[] { "failed", "disconnected" })
            foreach (var approves in new[] { true, false })
                Assert.Equal(SignInPress.Over, SignInCard.Press(t, Card(t), Shown(status), approves, "t1"));
        Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), null, approves: true, "t1"));
        Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), Shown("pending") with { DigestMatches = false }, approves: true, "t1"));
        Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), Shown("pending") with { Browser = GrantBrowser.OwnChrome }, approves: true, "t1"));
        Assert.Equal(SignInPress.Elsewhere, SignInCard.Press(t, Card(t), Shown("pending") with { Browser = GrantBrowser.Unread }, approves: true, "t1"));
    }

    /// <summary>Coach is told only what happened at the vendor's; a sign-in left, or a request that changed, is a note.</summary>
    [Fact]
    public void What_it_came_to_is_told_to_Coach_or_noted()
    {
        Assert.Equal(("signed in", null), SignInCard.Came(En, new(true)));
        Assert.Equal(("failed: expired", null), SignInCard.Came(En, new(false, Why: "expired")));
        Assert.Equal((null, "Not approvable"), SignInCard.Came(En, new(false, Why: "Not approvable", NotApprovable: true)));
        Assert.Equal((null, "Too late"), SignInCard.Came(En, new(false, Why: "Too late", Untried: true)));
        Assert.Equal((null, En.Get("connect.nothing_signed_in")), SignInCard.Came(En, new(false)));
        Assert.Equal((null, En.Get("version.out_of_date_card")), SignInCard.Came(En, new(false, Changed: Shown("pending"))));
    }

    /// <summary>The three answers tafs cloud takes for a sign-in are sent, Not now among them; anything else isn't an answer.</summary>
    [Fact]
    public void Its_answers_are_sent()
    {
        var shown = Askable().Shown[0];
        foreach (var text in new[] { "signed in", "not now", "failed: expired" })
        {
            var sent = CoachChat.AnswerRequest("tf_coach", shown, text);
            Assert.NotNull(sent);
            Assert.Equal("/v1/tafs/tf_coach/components/s1/answer", sent.Value.Path);
            Assert.Equal(text, JsonDocument.Parse(sent.Value.Body).RootElement.GetProperty("answer").GetString());
        }
        Assert.Null(CoachChat.AnswerRequest("tf_coach", shown, "approved"));
    }

    /// <summary>A taf with no app: its plan and its outcome never name a connection or a vendor it doesn't have.</summary>
    [Fact]
    public void A_taf_with_no_app_names_no_vendor()
    {
        static CoachThread NoApp(string more) => CoachThread.Read(JsonDocument.Parse($$$"""
            {"messages": [], "components": [{"at": "2026-11-15T09:00:05Z", "session": "s1", "run": "r1",
              "component": {"type": "approval", "id": "a1", "waits": "owner", "draft": "drf_1"{{{more}}}}}]}
            """).RootElement)!;
        var bare = NoApp("");
        Assert.True(Card(bare).IsNoApp);
        Assert.Equal("Approve", Assert.Single(CoachShape.Of(En, bare, [], new Dictionary<string, Tafs.Core.Approvals.AgentDraft>()).Steps).Label);
        Assert.Equal("Approved", ApprovalCard.Outcome(En, bare, Card(bare), ApprovalState.Done, null, null));
        Assert.Equal("Declined", ApprovalCard.Outcome(En, bare, Card(bare), ApprovalState.Declined, null, null));
        var titled = NoApp(""", "title": "Set up Action items" """);
        Assert.Equal("Set up Action items", Assert.Single(CoachShape.Of(En, titled, [], new Dictionary<string, Tafs.Core.Approvals.AgentDraft>()).Steps).Label);
        Assert.Equal("Approved · Set up Action items", ApprovalCard.Outcome(En, titled, Card(titled), ApprovalState.Done, null, null));
    }

    static string Source(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");

    /// <summary>The page draws the button from the one decision, with its press wired to the sign-in.</summary>
    [Fact]
    public void The_page_presses_what_Core_decides()
    {
        var page = Source("CoachPanel.xaml.cs");
        Assert.Contains("SignInCard.Press(thread, c, grant, Approves, AskPhone is null ? null : AskTenant, taps: SignInHere is not null)", page);
        Assert.Contains("open.Click += (_, _) => _ = SignInAsync(c, signs, kiffWords);", page);
        // For whoever may use Coach, before and outside what only a PC that signs is given: a sign-in by a tap opens on any PC.
        Assert.Contains("\n        CoachMode.SignInHere = (card, grant, words) => SignInCardAsync(session, card, grant, words);\n"
            + "        CoachMode.SignInByTap = (card, conversation, grant) => SignInByTapAsync(session, card, conversation, grant);\n"
            + "        // Approve, only a session that signs with its passkey.\n        if (Tafs.Core.Coach.CoachStart.MayStart(session))\n            CoachMode.Approve = ",
            Source("MainWindow.xaml.cs"));
        Assert.Contains("CoachMode.SignInHere = null;", Source("MainWindow.xaml.cs"));
        // Coach's approval card has it before Approve and before the phone, on any PC, and goes back to them once it takes a signature.
        Assert.Contains("if (SignInByTap is not null && ApprovalCard.SignsInHere(thread, c, grant) && !signed.Contains((c.Id, grant!.Digest)))\n", page);
        Assert.Contains("signIn.Click += (_, _) => _ = SignInOnCardAsync(c, grant);", page);
        Assert.Contains("CoachMode.SignInByTap = null;", Source("MainWindow.xaml.cs"));
    }

    /// <summary>A no reads the thread before anything is sent, and a waiting card is read as the window comes back and for as long as it waits.</summary>
    [Fact]
    public void A_no_reads_the_thread_first()
    {
        var page = Source("CoachPanel.xaml.cs");
        var from = page[page.IndexOf("    async Task AnswerAsync(", StringComparison.Ordinal)..];
        var (reads, sends) = (from.IndexOf("!ApprovalCard.CanDecline(now, shown.Ref, draft, connected))", StringComparison.Ordinal), from.IndexOf("await withRows(request.Path, request.Body)", StringComparison.Ordinal));
        Assert.InRange(reads, 0, sends);
        Assert.Contains("await LoadThreadAsync();\n                return;", from[reads..sends]);
        Assert.Contains("await ReadDraftAsync(own, gen);", from[..reads]);
        // A card that only connects its app has no draft: the connection as it was at the press, beside the list read again.
        Assert.InRange(from.IndexOf("var before = grants?.FirstOrDefault(g => g.Id == shown.Card.Grant);", StringComparison.Ordinal), 0, from.IndexOf("await CoachChat.LoadAsync(", StringComparison.Ordinal));
        Assert.Contains("ApprovalCard.ConnectedSince(before, await readGrants());", from[..reads]);
        var chats = Source("CoachPanel.Chats.cs");
        // The window came back: a thread where a card waits is read however short ago its last read was, and read soon after.
        Assert.Contains("if (!changed && !ChatFollow.CardWaits(thread) && !ChatFollow.ReadsOnReturn(threadReadAt, DateTimeOffset.UtcNow)) return;\n        coachFollow.Reset();\n        _ = LookAgainAsync();", chats);
        Assert.Contains("Random.Shared.NextDouble(), ChatFollow.CardWaits(thread));", chats);
    }

    /// <summary>An empty conversation draws nothing of the one before: not what it made beside it, nor the pill for its waiting card.</summary>
    [Fact]
    public void An_empty_conversation_keeps_nothing_of_the_last()
    {
        var chats = Source("CoachPanel.Chats.cs");
        var show = chats[chats.IndexOf("void ShowConversation(", StringComparison.Ordinal)..];
        var empty = show[show.IndexOf("else\n", StringComparison.Ordinal)..show.IndexOf("if (coachSent.Count == 0", StringComparison.Ordinal)];
        Assert.Contains("(waitingCard, waitingElement) = (null, null);", empty);
        Assert.Contains("ShowShape(thread);", empty);
        Assert.Contains("ShowNeedsYouPill();", empty);
    }
}
