using System.Text;
using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>Coach's approval card, as the iPad's SetupApproval and setupCardState: what it says and where it stands.</summary>
[Part("coach")]
public class ApprovalCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CoachThread Thread(params string[] shown) => CoachThread.Read(JsonDocument.Parse($$"""
        {"messages": [{"at": "2026-11-15T09:00:00Z", "from": "owner", "text": "Set up refunds", "session": "s1"}],
         "components": [{{string.Join(", ", shown)}}]}
        """).RootElement)!;

    static string Approval(string id = "a1", string at = "2026-11-15T09:00:05Z", string more = "", string answer = "") =>
        $$$"""{"at": "{{{at}}}", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "{{{id}}}", "grant": "g_01", "draft": "d_01", "service": "mcp.stripe.com"{{{more}}}}{{{answer}}}}""";

    static string Answered(string words) => $$""", "answer": {"state": "answered", "words": "{{words}}"}""";

    /// <summary>A grant with planque's words for where it stands; its <c>reason</c> is always there too, in English, and never drawn.</summary>
    static PlanqueGrant Grant(string status = "pending", string? said = null) =>
        PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{"id": "g_01", "status": "{{status}}", "text": "t", "digest": "d", "reason": "for planque's log", "status_words": {{(said is null ? "null" : $"\"{said}\"")}}, "request": {"server": "https://mcp.stripe.com", "agent": "refunds", "tools": []}, "vendor": "Stripe", "events": []}]}"""))![0];

    static AgentDraft Draft(string status = "draft", string more = "") =>
        KiffDrafts.Read(JsonDocument.Parse($$"""{"id": "d_01", "agent_id": "agt", "status": "{{status}}", "version": "v1", "label": "Refunds"{{more}}}""").RootElement)!;

    /// <summary>An approval keeps its grant, draft, service, tafs cloud's done line and its mark, read leniently.</summary>
    [Fact]
    public void An_approval_card_keeps_what_it_names()
    {
        var c = Thread(Approval(more: """, "connection": {"done": true, "words": "Stripe is connected"}, "signs": {"card": false, "words": " Its Card: next ", "takes": 3}""")).Shown[0].Card;

        Assert.Equal(("g_01", "d_01", "mcp.stripe.com", "Stripe is connected"), (c.Grant, c.Draft, c.Service, c.ConnectionDone));
        Assert.Equal(new CardSigns(false, " Its Card: next ", null), c.Signs);
        Assert.True(c.Signs!.CardNext);
        var blank = Thread(Approval(more: """, "connection": {"done": true, "words": " "}, "signs": {"words": "  "}""")).Shown[0].Card;
        Assert.Equal((null, null), (blank.ConnectionDone, blank.Signs!.Words));
        // Words that draw nothing are none (table B, B2g/B2h): never drawn or signed under as if present.
        var unseen = Thread(Approval(more: """, "connection": {"done": true, "words": "\u200B"}, "signs": {"words": "\u2060\uFEFF \u200E"}, "wider": {"words": "\u200B"}""")).Shown[0].Card;
        Assert.Equal((null, null, null), (unseen.ConnectionDone, unseen.Signs!.Words, unseen.Wider));
    }

    /// <summary>
    /// A sign-in wider than the job: tafs cloud's words, kept as sent less their spaces; blank, or of another
    /// shape, is no line and never fails the card.
    /// </summary>
    [Fact]
    public void A_sign_in_wider_than_the_job_keeps_tafs_cloud_s_words()
    {
        const string words = "The sign-in for Google Sheets can't be narrowed to this job: it asks for more access than the taf uses.";
        Assert.Equal(words, Thread(Approval(more: $$""", "wider": {"words": " {{words}} "}""")).Shown[0].Card.Wider);
        Assert.Null(Thread(Approval(more: """, "wider": {"words": "  "}""")).Shown[0].Card.Wider);
        Assert.Null(Thread(Approval(more: """, "wider": true""")).Shown[0].Card.Wider);
        Assert.Null(Thread(Approval()).Shown[0].Card.Wider);
    }

    /// <summary>As the iPad's setupCardState: done only by its answer, failed with why, planque's failure with its words for that, in the person's language.</summary>
    [Theory]
    [InlineData("", "pending", null, ApprovalState.NeedsYou, null)]
    [InlineData("Approved", "connected", null, ApprovalState.Done, null)]
    [InlineData("Declined", "pending", null, ApprovalState.Declined, null)]
    [InlineData("Approve · it didn't go through: the vendor refused", "pending", null, ApprovalState.Failed, "the vendor refused")]
    [InlineData("", "failed", "Nicht verbunden", ApprovalState.Failed, "Nicht verbunden")]
    [InlineData("Approved", "disconnected", "Getrennt", ApprovalState.Failed, "Getrennt")]
    [InlineData("", "connected", null, ApprovalState.NeedsYou, null)]
    public void Where_an_approval_stands(string words, string status, string? said, ApprovalState state, string? why)
    {
        var thread = Thread(Approval(answer: words.Length == 0 ? "" : Answered(words)));
        Assert.Equal((state, why), ApprovalCard.State(thread, thread.Shown[0].Card, Grant(status, said)));
    }

    /// <summary>
    /// As planque sends a no: <c>failed</c>, and <c>declined</c> beside it. Said in the chat, on a phone or anywhere, it reads as the
    /// person's own, whatever this PC heard before; a cause it doesn't know, or one beside another status, reads as it did.
    /// </summary>
    [Theory]
    [InlineData("", "failed", "declined", ApprovalState.Declined)]
    [InlineData("Approved", "failed", "declined", ApprovalState.Declined)]
    [InlineData("Approve · it didn't go through: the vendor refused", "failed", "declined", ApprovalState.Declined)]
    [InlineData("", "failed", "another", ApprovalState.Failed)]
    [InlineData("", "failed", "Declined", ApprovalState.Failed)]
    [InlineData("", "pending", "declined", ApprovalState.NeedsYou)]
    [InlineData("Approved", "connected", "declined", ApprovalState.Done)]
    public void A_no_to_its_connection_reads_as_a_no(string words, string status, string cause, ApprovalState state)
    {
        var thread = Thread(Approval(answer: words.Length == 0 ? "" : Answered(words)));
        var grant = PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{"id": "g_01", "status": "{{status}}", "failed_cause": "{{cause}}", "text": "t", "digest": "d", "reason": "declined: the owner said no to this request", "status_words": "Declined", "request": {"server": "https://mcp.stripe.com", "agent": "refunds", "tools": []}, "vendor": "Stripe", "events": []}]}"""))![0];
        Assert.Equal((state, state == ApprovalState.Failed ? "Declined" : null), ApprovalCard.State(thread, thread.Shown[0].Card, grant));
    }

    /// <summary>
    /// A person's no to a connection, as planque sends it: <c>failed</c>, with its cause beside it. The card is over, so nothing says that
    /// it needs them, and its app reads as declined. The same connection that broke, or ended for a cause this PC doesn't know, stays a fault.
    /// </summary>
    [Theory]
    [InlineData(""", "failed_cause": "declined" """, true)]
    [InlineData(""", "failed_cause": "a_cause_of_next_year" """, false)]
    [InlineData("", false)]
    public void A_no_to_its_connection_ends_the_card(string cause, bool no)
    {
        var thread = Thread(Approval(more: """, "waits": "owner" """));
        var card = thread.Shown[0].Card;
        var grant = PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{"id": "{{card.Grant}}", "status": "failed"{{cause}}, "text": "t", "digest": "d", "status_words": "Declined", "request": {"server": "https://mcp.stripe.com", "agent": "refunds", "tools": []}, "vendor": "Stripe", "events": []}]}"""))![0];
        Assert.Equal(no, grant.Declined);
        Assert.Equal(card.Id, CoachShape.Waiting(thread, [])?.Card.Id);
        Assert.Equal(no ? null : card.Id, CoachShape.Waiting(thread, [grant])?.Card.Id);
        var shape = CoachShape.Of(En, thread, [grant], new Dictionary<string, AgentDraft>());
        Assert.Equal(no ? ShapeToolState.Declined : ShapeToolState.Failed, Assert.Single(shape.Tools).State);
        Assert.Equal(no ? ShapeStepState.Skipped : ShapeStepState.NeedsYou, Assert.Single(shape.Steps).State);
    }

    /// <summary>
    /// A refused or failed approval never reads as approved (the owner's test: "Approved · signed in to Stripe" after Reject, in
    /// French): from tafs cloud's language-free answer when it sends one; without it, from its words, approved only for exactly
    /// tafs cloud's English "Approved", never by default.
    /// </summary>
    [Theory]
    [InlineData("Declined", null)]
    [InlineData("Refusé", null)]
    [InlineData("Abgelehnt", null)]
    [InlineData("Rechazado", null)]
    [InlineData("Rifiutato", null)]
    [InlineData("Geweigerd", null)]
    [InlineData("Odrzucone", null)]
    [InlineData("Recusado", null)]
    [InlineData("Approuver · cela n'a pas abouti : le fournisseur a refusé", null)]
    [InlineData("Aprobado", "declined")]
    [InlineData("Approved", "declined")]
    [InlineData("Approuvé", "failed: the vendor refused")]
    public void A_refused_or_failed_approval_never_reads_approved(string words, string? answer)
    {
        var recorded = answer is null ? Answered(words) : $$""", "answer": {"state": "answered", "words": "{{words}}", "answer": "{{answer}}"}""";
        var thread = Thread(Approval(answer: recorded));
        var c = thread.Shown[0].Card;
        var grant = Grant("listed");
        var (state, _) = ApprovalCard.State(thread, c, grant);
        Assert.NotEqual(ApprovalState.Done, state);
        foreach (var language in new[] { "en", "fr", "de", "es", "it", "nl", "pl", "pt" })
        {
            var w = WordBook.Load(SharedFiles.Strings, language);
            var line = ApprovalCard.Outcome(w, thread, c, state, grant, null);
            Assert.NotEqual(w.Get("coach.approved_signed", ("vendor", "Stripe")), line);
            Assert.NotEqual(w.Get("coach.answer.approved_connected", ("vendor", "Stripe")), line);
        }
    }

    /// <summary>tafs cloud's settled answers, as decided: failed reads failed with its reason; connected reads done.</summary>
    [Theory]
    [InlineData("failed: the vendor refused", "Approuver · cela n'a pas abouti : le fournisseur a refusé", ApprovalState.Failed, "the vendor refused")]
    [InlineData("connected", "Stripe est connecté ; sa Card vient ensuite", ApprovalState.Done, null)]
    [InlineData("already approved", "Déjà approuvé", ApprovalState.Done, null)]
    [InlineData("declined", "Refusé", ApprovalState.Declined, null)]
    public void Tafs_cloud_s_settled_answers(string answer, string words, ApprovalState state, string? why)
    {
        var thread = Thread(Approval(answer: $$""", "answer": {"state": "answered", "words": "{{words}}", "answer": "{{answer}}"}"""));
        Assert.Equal((state, why), ApprovalCard.State(thread, thread.Shown[0].Card, Grant("pending")));
    }

    /// <summary>
    /// A card tafs cloud answered itself says its note, in any language: nobody approved it, and nobody declined it. Seen on
    /// v1.2.33: Approve pressed on a card without its rules, and the card then read "Declined".
    /// </summary>
    [Theory]
    [InlineData("rules first", "Zuerst die Regeln: Coach zeigt sie, dann die Genehmigung.")]
    [InlineData("asked again", "Coach fragt noch einmal nach der App.")]
    [InlineData("rules first", "")]
    public void A_card_tafs_cloud_answered_itself_says_its_note(string answer, string words)
    {
        var thread = Thread(Approval(answer: $$""", "answer": {"state": "answered", "words": "{{words}}", "answer": "{{answer}}"}"""));
        var c = thread.Shown[0].Card;
        var (state, why) = ApprovalCard.State(thread, c, Grant("pending"));
        Assert.Equal((ApprovalState.Noted, (string?)null), (state, why));
        Assert.Equal(words.Length > 0 ? words : En.Get("coach.setup_changed_request_see_below"), ApprovalCard.Outcome(En, thread, c, state, Grant("pending"), Draft()));
    }

    /// <summary>An answer this app doesn't know is settled with tafs cloud's words: nobody's no, and with nothing left to approve.</summary>
    [Fact]
    public void An_answer_this_app_does_not_know_is_nobody_s_no()
    {
        var thread = Thread(Approval(answer: """, "answer": {"state": "answered", "words": "Coach attend", "answer": "something new"}"""));
        var c = thread.Shown[0].Card;
        var (state, why) = ApprovalCard.State(thread, c, Grant("pending"));
        Assert.Equal((ApprovalState.Noted, (string?)null), (state, why));
        Assert.Equal("Coach attend", ApprovalCard.Outcome(En, thread, c, state, Grant("pending"), Draft()));
    }

    /// <summary>tafs cloud's stored answer decides, whatever the words' language.</summary>
    [Fact]
    public void The_stored_answer_decides_whatever_the_language()
    {
        var thread = Thread(Approval(answer: """, "answer": {"state": "answered", "words": "Approuvé", "answer": "approved"}"""));
        Assert.Equal(ApprovalState.Done, ApprovalCard.State(thread, thread.Shown[0].Card, Grant("connected")).State);
        var unknown = Thread(Approval(answer: """, "answer": {"state": "answered", "words": "Approuvé", "answer": "maybe"}"""));
        Assert.NotEqual(ApprovalState.Done, ApprovalCard.State(unknown, unknown.Shown[0].Card, Grant("connected")).State);
    }

    /// <summary>
    /// A job with two apps names two connections: the first app's card, refused while the other app waited, is history once a later card
    /// signed the same draft, and only then. "connected" leaves it: that app is in, and the draft isn't signed.
    /// </summary>
    [Theory]
    [InlineData("approved", "d_01", true)]
    [InlineData("already approved", "d_01", true)]
    [InlineData("already approved: the draft is signed", "d_01", true)]
    [InlineData("connected", "d_01", false)]
    [InlineData("declined", "d_01", false)]
    [InlineData("failed: again", "d_01", false)]
    [InlineData("approved", "d_02", false)]
    public void A_refused_card_is_history_only_once_a_later_one_signed_its_draft(string later, string draft, bool history)
    {
        static string Settled(string answer) => $$""", "answer": {"state": "answered", "words": "Genehmigen", "answer": "{{answer}}"}""";
        var second = Approval("a2", at: "2026-11-15T09:01:00Z", answer: Settled(later)).Replace("g_01", "g_02").Replace("d_01", draft);

        Assert.Equal(history, ApprovalCard.Replaced(Thread(Approval("a1", answer: Settled("failed: the other app waits")), second), "a1"));
        // One that went through is folded by its own connection alone, and so is one that waits.
        Assert.False(ApprovalCard.Replaced(Thread(Approval("a1", answer: Settled("approved")), second), "a1"));
        Assert.False(ApprovalCard.Replaced(Thread(Approval("a1"), second), "a1"));
    }

    /// <summary>A newer approval for the same connection makes the earlier one history, saying what was done with it.</summary>
    [Fact]
    public void A_newer_request_replaces_an_earlier_one()
    {
        var thread = Thread(Approval("a1", answer: Answered("Approved")), Approval("a2", at: "2026-11-15T09:01:00Z"));

        Assert.Equal((true, false), (ApprovalCard.Replaced(thread, "a1"), ApprovalCard.Replaced(thread, "a2")));
        Assert.Equal("Approved · Coach asked for more below", ApprovalCard.ReplacedLine(En, thread, "a1"));
        Assert.Equal("Coach changed this request: see below", ApprovalCard.ReplacedLine(En, Thread(Approval("a1"), Approval("a2", at: "2026-11-15T09:01:00Z")), "a1"));
    }

    /// <summary>As the iPad's outcome: a signed Card first, Coach's title, the draft's Card, else the vendor.</summary>
    [Fact]
    public void An_answered_approval_reads_as_one_line()
    {
        var done = Thread(Approval(answer: Answered("Approved")));
        var c = done.Shown[0].Card;

        Assert.Equal("Approved · Refunds' Card", ApprovalCard.Outcome(En, done, c, ApprovalState.Done, Grant("connected"), Draft("confirmed")));
        Assert.Equal("Approved · Refunds' Card", ApprovalCard.Outcome(En, done, c, ApprovalState.Done, Grant("connected"), Draft()));
        Assert.Equal("Approved · Stripe is connected", ApprovalCard.Outcome(En, done, c, ApprovalState.Done, Grant("connected"), Draft(more: """, "no_tools": true""")));
        Assert.Equal("Approved · signed in to Stripe", ApprovalCard.Outcome(En, done, c, ApprovalState.Done, null, null));
        Assert.Equal("Declined · Stripe", ApprovalCard.Outcome(En, done, c, ApprovalState.Declined, Grant(), null));
        var titled = Thread(Approval(more: """, "title": " Connect Stripe " """, answer: Answered("Approved")));
        Assert.Equal("Approved · Connect Stripe", ApprovalCard.Outcome(En, titled, titled.Shown[0].Card, ApprovalState.Done, Grant("connected"), null));
    }

    /// <summary>
    /// tafs cloud's words for the Card signed now (the taf's hand-off, say): drawn above the Card and outside its box, before
    /// Approve; none served, none that draws anything, marked next or no draft, and nothing is drawn; cut at the cap.
    /// </summary>
    [Fact]
    public void Words_served_for_the_Card_signed_now_are_drawn_above_it_and_apart()
    {
        CoachCard Card(string more) => Thread($$$"""{"at": "2026-11-15T09:00:05Z", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "a1"{{{more}}}}}""").Shown[0].Card;
        Assert.Equal("Hands its result to Billing", ApprovalCard.CardNowWords(Card(""", "draft": "d", "signs": {"card": true, "words": "Hands its result to Billing"}""")));
        Assert.Equal("Hands its result to Billing", ApprovalCard.CardNowWords(Card(""", "draft": "d", "signs": {"words": "Hands its result to Billing"}""")));
        Assert.Null(ApprovalCard.CardNowWords(Card(""", "draft": "d", "signs": {"card": true}""")));
        Assert.Null(ApprovalCard.CardNowWords(Card(""", "draft": "d" """)));
        Assert.Null(ApprovalCard.CardNowWords(Card(""", "draft": "d", "signs": {"card": true, "words": "\u200B "}""")));
        Assert.Null(ApprovalCard.CardNowWords(Card(""", "draft": "d", "signs": {"card": false, "words": "Its Card: next"}""")));
        Assert.Null(ApprovalCard.CardNowWords(Card(""", "signs": {"card": true, "words": "Hands its result to Billing"}""")));
        var long_ = new string('x', ApprovalCard.CardNowWordsCap + 40);
        Assert.Equal(ApprovalCard.CardNowWordsCap, ApprovalCard.CardNowWords(Card($$""", "draft": "d", "signs": {"card": true, "words": "{{long_}}"}"""))!.Length);
        // Above the Card and outside its box, before the Card's panel is made; nothing signed reads it.
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs")).ReplaceLineEndings("\n");
        var words = panel.IndexOf("ApprovalCard.CardNowWords(c) is { } cardNow", StringComparison.Ordinal);
        var card = panel.IndexOf("var card = new StackPanel { Spacing = 6 };", StringComparison.Ordinal);
        Assert.True(words > 0 && words < card, "drawn before the Card's panel");
        Assert.Contains("box.Children.Add(nowWords);", panel[words..card]);
        Assert.Contains("\"approval.card-words\"", panel[words..card]);
        // On every approval card it's served on: a taf with no app's too, and before its draft is read.
        Assert.Contains("if (ApprovalCard.CardNowWords(c) is { } cardNow)", panel);
        foreach (var signer in new[] { "CoachApproval.cs", "SignCheck.cs", "CoachStart.cs" })
            Assert.DoesNotContain("Signs?.Words", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.Core", "Coach", signer)));
    }

    /// <summary>tafs cloud's "Card comes next" words: only on a card with no draft, not marked as signing the Card, not done.</summary>
    [Fact]
    public void A_Card_next_is_said_only_where_it_comes_next()
    {
        CoachCard Card(string more) => Thread($$$"""{"at": "2026-11-15T09:00:05Z", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "a1"{{{more}}}}}""").Shown[0].Card;
        Assert.Equal("Its Card: next", ApprovalCard.CardNextWords(Card(""", "signs": {"card": false, "words": "Its Card: next"}""")));
        Assert.Null(ApprovalCard.CardNextWords(Card(""", "draft": "d", "signs": {"words": "Its Card: next"}""")));
        Assert.Null(ApprovalCard.CardNextWords(Card(""", "signs": {"card": true, "words": "Its Card: next"}""")));
        Assert.Null(ApprovalCard.CardNextWords(Card(""", "connection": {"done": true, "words": "Done"}, "signs": {"words": "Its Card: next"}""")));
    }

    /// <summary>As the iPad's vendorWords: a host reads as its name.</summary>
    [Theory]
    [InlineData("mcp.stripe.com", "Stripe")]
    [InlineData("notion-mcp.example.com", "Notion mcp")]
    [InlineData("google-sheets.com", "Google sheets")]
    [InlineData("Stripe", "Stripe")]
    public void A_vendor_s_host_reads_as_its_name(string host, string words) => Assert.Equal(words, ApprovalCard.VendorWords(host));

    /// <summary>
    /// A no-app taf's card names no grant (KIFF's Cards alone): without tafs cloud's words for it, this PC draws the gate line
    /// where Approve would be, never "Reading the request…" for a grant that will never come. With them, Approve is offered and
    /// on only as the phones' check says (NoAppApprovalTests). One with a grant is approved here as before.
    /// </summary>
    [Fact]
    public void A_card_with_no_grant_is_approved_only_under_its_words()
    {
        var noApp = Thread("""{"at": "2026-11-15T09:00:05Z", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "a1", "draft": "d_01"}}""").Shown[0].Card;
        var withApp = Thread(Approval()).Shown[0].Card;
        Assert.Null(noApp.Grant);
        Assert.False(ApprovalCard.OffersApprove(noApp));
        Assert.True(ApprovalCard.OffersApprove(withApp));

        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        var card = panel[panel.IndexOf("UIElement Approval(CoachThread thread, CoachCard c)", StringComparison.Ordinal)..];
        card = card[..card.IndexOf("\n    }\n", StringComparison.Ordinal)];
        // A card with no grant never reads one: the grant's lines are drawn only once there is one.
        Assert.Contains("if (grant is null)\n        {\n            if (c.NoAppWords is { } noAppWords)", card);
        Assert.Contains("        }\n        else if ((c.ConnectionDone ?? (grant.Connected", card);
        // A no-app card draws the Card it holds once this PC may approve it, its text only when it holds none, and its Approve is on only
        // as NoAppTapped says of the draft as drawn, the person's kinds included.
        Assert.Contains("if (draft?.Cards is { } held && (noApp ? approvable is not null && held.Count > 0 : ", card);
        Assert.Contains("if (noAppWords.Text is { } noAppText && draft?.Cards is { Count: 0 })", card);
        Assert.Contains("var noAppDraft = noApp && draft is not null ? (kindPicks.PreviewOf(draft) ?? draft) with { Coach = draft.Coach } : null;", card);
        Assert.Contains("var approvable = noApp ? c.NoAppTapped(noAppDraft) : null;", card);
        Assert.Contains("var ready = read == CardRead.Read && (noApp ? approvable is not null : grant is not null", card);
        Assert.Contains("ApproveAsync(c, grant?.Digest, approvable?.DraftVersion ?? draft?.Version, shownWords, noAppDraft)", card);
        Assert.Contains("if (Approves && !job && ApprovalCard.OffersApprove(c) && ApprovalCard.ApprovedHere(c, grant))", card);
        Assert.DoesNotContain("if (Approves)\n", card);
        Assert.Contains("ApprovalCard.GateLine(w, c, grant)", card);
        Assert.DoesNotContain("approval.device_can_not_approve_approve", card);
    }

    /// <summary>As Coach opens, nothing is said of what this PC can't do before it's known whether Coach has a conversation.</summary>
    [Fact]
    public void This_PC_cant_approve_is_said_only_once_the_conversation_was_looked_for()
    {
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs")).ReplaceLineEndings("\n");
        Assert.Contains("var looking = (startGate || startCoach is not null || unread) && !lookedFor;", panel);
        Assert.Contains("StartGateLine.Visibility = !looking && (startGate || mismatch)", panel);
        Assert.Contains("Start.Visibility = looking || startGate", panel);
        Assert.Contains("LineText.Visibility = looking ? Visibility.Collapsed", panel);
        Assert.Contains("Footnote.Visibility = looking ||", panel);
        // Known once tafs cloud answered, and never by a read that failed; forgotten with the session, so the next one is looked for too.
        Assert.Contains("if (gen != generation || mine != conversationGen) return;\n        unread = setup?.Answer is null;\n        if (setup?.Answer is not { } answer)\n", panel);
        Assert.Contains("(starting, lookedFor, unread) = (false, false, false);", panel);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(panel, "lookedFor = true;"));
        Assert.Contains("            return;\n        }\n        lookedFor = true;\n        var served", panel);
    }

    /// <summary>Coach opened with no internet is read again once it's back, before anything that waits is sent.</summary>
    [Fact]
    public void Coach_that_couldn_t_be_read_is_read_again_when_the_internet_is_back()
    {
        string Source(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        Assert.Contains("void ReadWhatWasnt()\n    {\n        CoachMode.OnInternet();\n", Source("MainWindow.Waiting.cs"));
        Assert.Contains("if (!Internet.Here) return;\n        ReadWhatWasnt();\n", Source("MainWindow.Waiting.cs"));
        Assert.Contains("if (IsOpen && unread) ReadAgain();", Source("CoachPanel.xaml.cs"));
    }

    /// <summary>
    /// A connection's browser is read from <c>request.browser</c> alone: none sent, or null, is none; an object with no driver (or
    /// a null one) is KIFF's hosted browser; <c>driver: extension</c> is the owner's own Chrome with or without a paired Chrome's
    /// id; any other driver, or a browser that isn't an object, can't be read.
    /// </summary>
    [Theory]
    [InlineData("", GrantBrowser.None)]
    [InlineData(", \"browser\": null", GrantBrowser.None)]
    [InlineData(", \"browser\": {}", GrantBrowser.Hosted)]
    [InlineData(", \"browser\": {\"sites\": [\"a.example\"]}", GrantBrowser.Hosted)]
    [InlineData(", \"browser\": {\"driver\": null}", GrantBrowser.Hosted)]
    [InlineData(", \"browser\": {\"driver\": \"extension\"}", GrantBrowser.OwnChrome)]
    [InlineData(", \"browser\": {\"driver\": \"extension\", \"chrome\": \"chr_1\", \"sites\": []}", GrantBrowser.OwnChrome)]
    [InlineData(", \"browser\": {\"driver\": \"chrome\"}", GrantBrowser.Unread)]
    [InlineData(", \"browser\": {\"driver\": 7}", GrantBrowser.Unread)]
    [InlineData(", \"browser\": \"extension\"", GrantBrowser.Unread)]
    [InlineData(", \"browser\": []", GrantBrowser.Unread)]
    public void A_grants_browser_is_read_from_its_driver_alone(string browser, GrantBrowser expected)
    {
        var g = PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{"id": "g_01", "status": "pending", "text": "t", "digest": "d", "request": {"server": "https://mcp.stripe.com", "agent": "refunds", "tools": []{{browser}}}, "events": []}]}"""));
        Assert.Equal(expected, Assert.Single(g!).Browser);
    }

    const string AskGrant = "grt_AbCd-_0123456789";
    const string AskDigest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    /// <summary>The same request with no words covered, as a draft names it: never the listed digest, which covers them.</summary>
    const string AskedDigest = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    static string WaitingConnect(string id = "a1", string at = "2026-11-15T09:00:05Z", string more = "", string answer = "") =>
        $$$"""{"at": "{{{at}}}", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "{{{id}}}", "waits": "owner", "grant": "{{{AskGrant}}}", "service": "mcp.stripe.com"{{{more}}}}{{{answer}}}}""";

    static PlanqueGrant AskableGrant() => Grant() with { Id = AskGrant, Digest = AskDigest, RequestDigest = AskedDigest, DigestMatches = true };

    /// <summary>
    /// The card's yes is the app's own sign-in, on any PC, only for a connection alone that planque says gives nothing yet, still
    /// waiting on the person, at the request shown. Any other is approved as before.
    /// </summary>
    [Fact]
    public void A_connection_that_gives_nothing_yet_is_signed_in_to_from_its_approval_card()
    {
        var taps = AskableGrant() with { SignInTap = true };
        bool Here(CoachThread t, PlanqueGrant? g) => ApprovalCard.SignsInHere(t, t.Shown[0].Card, g);
        Assert.True(Here(Thread(WaitingConnect()), taps));
        Assert.True(Here(Thread(WaitingConnect(answer: """, "answer": {"state": "answered", "answer": "failed: closed", "words": "Didn't go through"}""")), taps));
        Assert.False(Here(Thread(WaitingConnect()), AskableGrant()));
        Assert.False(Here(Thread(WaitingConnect()), null));
        Assert.False(Here(Thread(WaitingConnect()), taps with { DigestMatches = false }));
        Assert.False(Here(Thread(WaitingConnect()), taps with { Id = "grt_another_123456789" }));
        Assert.False(Here(Thread(WaitingConnect()), taps with { Status = "connected" }));
        Assert.False(Here(Thread(WaitingConnect(more: ", \"draft\": \"d_01\"")), taps));
        Assert.False(Here(Thread(WaitingConnect(answer: Answered("approved"))), taps));
        Assert.False(Here(Thread(WaitingConnect(), WaitingConnect("a2", at: "2026-11-15T09:10:05Z")), taps));
    }

    /// <summary>
    /// Where this PC doesn't approve, a connection's card asks the phone for planque's approve of its grant (3.1): the digest shown,
    /// in its JCS bytes, at planque's approve path on this account. Only for a card still waiting and not replaced, a grant whose
    /// digest this PC rebuilt, not connected, not re-asked, and no taf's Card on the card; a profile by its own hash.
    /// </summary>
    [Fact]
    public void A_connections_card_asks_the_phone_only_for_the_grant_this_PC_shows()
    {
        var thread = Thread(WaitingConnect());
        var c = thread.Shown[0].Card;
        var ask = ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant(), "t1")!.Value;
        Assert.Equal("/v1/accounts/t1/grants/" + AskGrant + "/approve", ask.Path);
        Assert.Equal("{\"digest\":\"" + AskDigest + "\"}", Encoding.UTF8.GetString(ask.Body));
        Assert.NotNull(Ask.Of(AskService.Planque, "POST", ask.Path, ask.Body));

        // Nothing is asked for a grant that isn't the one shown, or isn't this PC's to show as it is.
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { DigestMatches = false }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Status = "connected" }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Reasked = true }, "t1"));
        // Only while the grant waits on its approve: any other status isn't asked, nor one signed in with no tool chosen.
        foreach (var status in new[] { "approved", "listed", "needs_reconnect", "signed_in", "revoked", "cancelled", "failed" })
            Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Status = status }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { SignedIn = true }, "t1"));
        Assert.NotNull(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { SignedIn = false }, "t1"));
        // A second taf on an app that's connected: its request is signed in from the start and its tools are chosen, and it still
        // waits on the owner, so the phone is asked for the same approve.
        var chosen = new GrantRequest("https://mcp.stripe.com", "refunds", [new GrantTool("list_refunds")]);
        var second = ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { SignedIn = true, Request = chosen }, "t1")!.Value;
        Assert.Equal(ask.Path, second.Path);
        Assert.Equal(ask.Body, second.Body);
        foreach (var status in new[] { "connected", "approved", "listed", "revoked" })
            Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Status = status, SignedIn = true, Request = chosen }, "t1"));
        // KIFF's hosted browser is asked; the owner's own Chrome (its pairing is this PC's) and a browser this PC can't read aren't.
        Assert.NotNull(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Browser = GrantBrowser.Hosted }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Browser = GrantBrowser.OwnChrome }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Browser = GrantBrowser.Unread }, "t1"));
        // A grant with a profile is asked by the profile's own hash alone: its words are the phone's to read, show and sign.
        var profile = Jcs.Parse(Encoding.UTF8.GetBytes("{\"v\":1}"));
        var profiled = ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Profile = profile }, "t1")!.Value;
        Assert.Equal("{\"digest\":\"" + AskDigest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + ProfileWords.Digest(profile) + "\"}}",
            Encoding.UTF8.GetString(profiled.Body));
        Assert.NotNull(Ask.Of(AskService.Planque, "POST", profiled.Path, profiled.Body));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Id = "grt_ZZZZ-_0123456789" }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant() with { Digest = AskDigest.ToUpperInvariant() }, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, null, "t1"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, AskableGrant(), ""));
        // A grant id that isn't planque's shape is never asked.
        var odd = Thread(WaitingConnect().Replace(AskGrant, "g_01"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(odd, odd.Shown[0].Card, AskableGrant() with { Id = "g_01" }, "t1"));
        // A card with the taf's Card: the phone's approve connects the app only, so it isn't asked.
        var withCard = Thread(WaitingConnect(more: ", \"draft\": \"d_01\""));
        Assert.Null(ApprovalCard.PhoneGrantAsk(withCard, withCard.Shown[0].Card, AskableGrant(), "t1"));
        // Marked as the connection's alone, its Card next: asked, as a second taf's first approval on a connected app is.
        (string Path, byte[] Body)? Marked(string signs)
        {
            var marked = Thread(WaitingConnect(more: ", \"draft\": \"d_01\", \"signs\": " + signs));
            return ApprovalCard.PhoneGrantAsk(marked, marked.Shown[0].Card, AskableGrant() with { SignedIn = true, Request = chosen }, "t1");
        }
        foreach (var next in new[] { "{\"card\": false}", "{\"card\": false, \"takes\": \"tap\"}", "{\"card\": false, \"takes\": \"fingerprint\"}" })
            Assert.Equal(ask.Body, Marked(next)!.Value.Body);
        // Its Card in it, an approve that signs nothing, or no mark yet: the phone isn't asked to connect the app alone.
        foreach (var not in new[] { "{\"card\": true}", "{\"card\": false, \"takes\": \"none\"}", "{}", "null" })
            Assert.Null(Marked(not));
        // Answered, replaced by a newer card for the same grant, or not waiting on the person: nothing is asked.
        var answered = Thread(WaitingConnect(answer: Answered("Approved")));
        Assert.Null(ApprovalCard.PhoneGrantAsk(answered, answered.Shown[0].Card, AskableGrant(), "t1"));
        var replaced = Thread(WaitingConnect("a1"), WaitingConnect("a2", at: "2026-11-15T09:01:00Z"));
        Assert.Null(ApprovalCard.PhoneGrantAsk(replaced, replaced.Shown[0].Card, AskableGrant(), "t1"));
        Assert.NotNull(ApprovalCard.PhoneGrantAsk(replaced, replaced.Shown[1].Card, AskableGrant(), "t1"));
        var service = Thread(WaitingConnect().Replace("\"waits\": \"owner\"", "\"waits\": \"service\""));
        Assert.Null(ApprovalCard.PhoneGrantAsk(service, service.Shown[0].Card, AskableGrant(), "t1"));
    }

    /// <summary>A taf's own Card is asked of the phone only once its app is connected, unsigned, and as KIFF sent it here.</summary>
    [Fact]
    public void A_tafs_Card_is_asked_only_once_its_app_is_connected_and_it_is_read_here()
    {
        const string named = ", \"draft\": \"d_01\"";
        var thread = Thread(WaitingConnect(more: named));
        var c = thread.Shown[0].Card;
        var connected = AskableGrant() with { Status = "connected" };
        var draft = new Tafs.Core.Approvals.AgentDraft("d_01", "agt_1", "draft", "v3", [new Tafs.Core.Approvals.DraftCard(null, null)]);
        Assert.True(ApprovalCard.PhoneCardAsk(thread, c, connected, draft));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, AskableGrant(), draft));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, connected with { Reasked = true }, draft));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, connected with { Id = "grt_other" }, draft));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, null, draft));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, connected, null));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, connected, draft with { Status = "expired" }));
        // Signed on the phone, and tafs cloud not told of it (no network, tafs closed): Approve stays, to tell it.
        Assert.True(ApprovalCard.PhoneCardAsk(thread, c, connected, draft with { Status = "confirmed" }));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, connected, draft with { Id = "d_02" }));
        Assert.False(ApprovalCard.PhoneCardAsk(thread, c, connected, draft with { Cards = [] }));
        var answered = Thread(WaitingConnect(more: named, answer: Answered("approved")));
        Assert.False(ApprovalCard.PhoneCardAsk(answered, answered.Shown[0].Card, connected, draft));
        var replaced = Thread(WaitingConnect("a1", more: named), WaitingConnect("a2", at: "2026-11-15T09:01:00Z", more: named));
        Assert.False(ApprovalCard.PhoneCardAsk(replaced, replaced.Shown[0].Card, connected, draft));
    }

    /// <summary>
    /// One card for a whole job goes to the phone before its apps are connected: only while KIFF's draft names this card's app as
    /// planque asks for it now. Its marks don't tell it, since a PC with its own key gets the ones an old card has.
    /// </summary>
    [Fact]
    public void A_whole_jobs_card_goes_to_the_phone_while_its_draft_names_this_app()
    {
        static Tafs.Core.Approvals.AgentDraft? Draft(string more) => Tafs.Core.Approvals.KiffDrafts.Read(JsonDocument.Parse(
            """{"id": "d_01", "agent_id": "agt_1", "status": "draft", "version": "v3", "cards": [{"id": "c1", "lines": ["Read mail"]}]""" + more + "}").RootElement);
        static string Names(string grant, string digest) => $$""", "connections": [{"grant": "{{grant}}", "digest": "{{digest}}", "app": "Mail"}], "category_lines": [{"group": "goes_ahead", "category": "connection", "words": "Connects Mail"}]""";
        var grant = AskableGrant();
        var draft = Draft(Names(AskGrant, AskedDigest))!;
        foreach (var signs in new[] { "", ", \"signs\": {\"card\": true, \"takes\": \"fingerprint\"}", ", \"signs\": {\"card\": false, \"takes\": \"none\"}" })
        {
            var thread = Thread(WaitingConnect(more: ", \"draft\": \"d_01\"" + signs));
            var c = thread.Shown[0].Card;
            Assert.True(ApprovalCard.WholeJob(c, draft));
            Assert.True(ApprovalCard.PhoneCardAsk(thread, c, grant, draft));
            Assert.True(ApprovalCard.PhoneCardAsk(thread, c, grant with { Status = "connected" }, draft));
            // Never beside an ask for the connection alone.
            Assert.Null(ApprovalCard.PhoneGrantAsk(thread, c, grant, "t1"));
            // Other apps only, or this one as it was asked for before: what's drawn isn't what would connect.
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant, Draft(Names("grt_other", AskedDigest))));
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant, Draft(Names(AskGrant, new string('0', 64)))));
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant, Draft(Names(AskGrant, AskDigest))));
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant with { DigestMatches = false }, draft));
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant with { Reasked = true }, draft));
            // An app the lines drawn here don't name, or no lines that read: the phone isn't asked for what this card doesn't say.
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant, draft with { Connections = [.. draft.Connections, .. Draft(Names("grt_other", AskedDigest))!.Connections] }));
            Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant, draft with { MayDoLines = [] }));
            // Signed already, tafs cloud goes on by itself: nothing to ask, nor to tell.
            foreach (var status in new[] { "confirming", "confirmed", "claimed" })
                Assert.False(ApprovalCard.PhoneCardAsk(thread, c, grant, draft with { Status = status }));
            // Another card's draft makes it no whole job, and neither does one that names no app.
            Assert.False(ApprovalCard.WholeJob(c, draft with { Id = "d_02" }));
            Assert.False(ApprovalCard.WholeJob(c, Draft("")));
            Assert.False(ApprovalCard.WholeJob(c, Draft(", \"connections\": []")));
            Assert.False(ApprovalCard.WholeJob(c, null));
        }
        // A connection it can't read fails the draft, as any other part of it does.
        foreach (var bad in new[] { "[{\"grant\": \"g\"}]", "[{\"digest\": \"d\"}]", "[1]", "{}" })
            Assert.Null(Draft(", \"connections\": " + bad));
    }

    /// <summary>The panel never signs a whole job's card with this PC's key, and the window gives it the phone on every PC that may ask.</summary>
    [Fact]
    public void A_whole_jobs_card_is_never_signed_by_this_PC()
    {
        static string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        var panel = App("CoachPanel.xaml.cs");
        Assert.Contains("if (Approves && !job && ApprovalCard.OffersApprove(c)", panel);
        Assert.Contains("ApprovalCard.WholeJob(c, drafts.GetValueOrDefault(its)) ? null : Approve;", panel);
        Assert.Contains("        if (CoachMode.AskPhone is not null)\n            CoachMode.ApproveOnPhone =", App("MainWindow.xaml.cs").ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// An approval or a sign-in that waits is followed, since the phone may answer it and nothing tells this PC; answered, replaced
    /// or not the person's, it isn't. The phone's answer moves the thread's signature, so it's drawn again.
    /// </summary>
    [Fact]
    public void A_card_the_phone_may_answer_is_followed_until_its_answered()
    {
        var waits = Thread(WaitingConnect());
        Assert.True(Tafs.Core.Taf.ChatFollow.CardWaits(waits));
        Assert.False(Tafs.Core.Taf.ChatFollow.CardWaits(null));
        var answered = Thread(WaitingConnect(answer: Answered("approved")));
        Assert.False(Tafs.Core.Taf.ChatFollow.CardWaits(answered));
        Assert.False(Tafs.Core.Taf.ChatFollow.CardWaits(Thread(WaitingConnect().Replace("\"waits\": \"owner\"", "\"waits\": \"service\""))));
        Assert.False(Tafs.Core.Taf.ChatFollow.CardWaits(Thread(WaitingConnect().Replace("\"type\": \"approval\"", "\"type\": \"questions\""))));
        Assert.Equal(Tafs.Core.Taf.ChatFollow.Signature(waits, 0), Tafs.Core.Taf.ChatFollow.Signature(Thread(WaitingConnect()), 0));
        // A mark tafs cloud didn't have yet comes with a later read: the card is drawn again with it.
        string Later(Func<CoachCard, CoachCard> with) =>
            Tafs.Core.Taf.ChatFollow.Signature(waits with { Cards = waits.Shown.Select(s => s with { Card = with(s.Card) }).ToList() }, 0);
        Assert.NotEqual(Later(c => c with { Signs = null }), Later(c => c with { Signs = new(false, "Its Card: you approve it next", null) }));
        Assert.NotEqual(Later(c => c with { ConnectionDone = null }), Later(c => c with { ConnectionDone = "Stripe is connected" }));
        Assert.NotEqual(Later(c => c with { Wider = null }), Later(c => c with { Wider = "This sign-in asks for more than the job." }));
        Assert.NotEqual(Tafs.Core.Taf.ChatFollow.Signature(waits, 0), Tafs.Core.Taf.ChatFollow.Signature(answered with { Messages = waits.Messages }, 0));
        // What a card came to, though its answer stays: the taf is made, and "Setting up" goes.
        string Came(CardOutcome? to) => Tafs.Core.Taf.ChatFollow.Signature(
            answered with { Cards = answered.Shown.Select(s => s with { Answer = s.Answer! with { Outcome = to } }).ToList() }, 0);
        Assert.NotEqual(Came(null), Came(new("taf_1", null, null, null)));
        Assert.NotEqual(Came(new("taf_1", null, null, null)), Came(new("taf_1", 2, null, null)));
    }

    /// <summary>
    /// The phone's yes connects the app at planque, and nothing tells this PC: while tafs cloud says it's connected and the grant held here
    /// still waits, or was never read, planque is read again, so the taf's own Card gets its button with nothing to reopen.
    /// </summary>
    [Fact]
    public void Grants_held_as_older_than_their_card_are_read_again()
    {
        const string done = """, "connection": {"done": true, "words": "Stripe is connected"}""";
        var waiting = AskableGrant();
        var connected = Grant("connected") with { Id = AskGrant };
        Assert.True(ApprovalCard.GrantsBehind(Thread(WaitingConnect(more: done)), [waiting]));
        Assert.False(ApprovalCard.GrantsBehind(Thread(WaitingConnect(more: done)), [connected]));
        // Waiting on both sides, nothing is behind; not read at all, it is.
        Assert.False(ApprovalCard.GrantsBehind(Thread(WaitingConnect()), [waiting]));
        Assert.True(ApprovalCard.GrantsBehind(Thread(WaitingConnect()), null));
        Assert.True(ApprovalCard.GrantsBehind(Thread(WaitingConnect()), [waiting with { Id = "g_other" }]));
        // A grant planque ended, a card answered, one that waits on nobody here, and no thread: nothing more to read.
        Assert.False(ApprovalCard.GrantsBehind(Thread(WaitingConnect(more: done)), [waiting with { Status = "disconnected" }]));
        Assert.False(ApprovalCard.GrantsBehind(Thread(WaitingConnect(more: done, answer: Answered("approved"))), [waiting]));
        Assert.False(ApprovalCard.GrantsBehind(Thread(WaitingConnect(more: done).Replace("\"waits\": \"owner\"", "\"waits\": \"service\"")), [waiting]));
        Assert.False(ApprovalCard.GrantsBehind(null, [waiting]));
        // The panel reads them again in the look it takes while only a card waits.
        Assert.Contains("(grantReads.Behind(same) || ApprovalCard.DraftsBehind(same, drafts))) await ReadApprovalsAsync(same, gen);",
            File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.Chats.cs")));
    }

    /// <summary>
    /// Signed in, then Coach chooses the tools and a new card comes: the list read before it doesn't speak for it, whether the next read
    /// failed or an older one ended last. The card says that it's being read, never that this device can't approve, and the list is read again.
    /// </summary>
    [Fact]
    public void A_list_read_before_a_card_came_does_not_speak_for_it()
    {
        var thread = Thread(WaitingConnect());
        var card = thread.Shown.Single(s => s.Card.Grant == AskGrant).Card;
        var grant = AskableGrant();
        var older = grant with { Status = "signed_in" };
        var reads = new GrantReads();
        // Read with another card in the thread, before this one came.
        Assert.True(reads.Took(reads.Ask(), [older], [card with { Id = "before" }]));
        Assert.Null(reads.For(thread, card));
        Assert.True(reads.Behind(thread));
        Assert.Equal(CardRead.Reading, ApprovalCard.Reading(card, reads.For(thread, card), null, reads.Failed, false, TimeSpan.Zero));
        // The read that its coming asked for fails: it says so, and is asked for again.
        Assert.False(reads.Took(reads.Ask(), null, [card]));
        Assert.True(reads.Failed);
        Assert.Null(reads.For(thread, card));
        Assert.True(reads.Behind(thread));
        // Two on their way: the newer one is taken, and neither the older one's list nor its failure undoes it.
        var (first, second) = (reads.Ask(), reads.Ask());
        Assert.True(reads.Took(second, [grant], [card]));
        Assert.False(reads.Took(first, [older], [card]));
        Assert.False(reads.Took(first, null, [card]));
        Assert.Same(grant, reads.For(thread, card));
        Assert.False(reads.Failed);
        Assert.False(reads.Behind(thread));
        // The same card over another version of its draft is another request.
        Assert.Null(reads.For(thread, card with { DraftVersion = "v2" }));
        // Another account: nothing stays, and what was on its way for the last one is dropped.
        var late = reads.Ask();
        reads.Forget();
        Assert.False(reads.Took(late, [grant], [card]));
        Assert.Null(reads.All);
        // The panel's cards take their grant from it alone.
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Equal(3, panel.Split("grantReads.For(").Length - 1);
        Assert.Contains("grantReads.Took(order, read, loaded.Shown.Select(s => s.Card))", panel);
    }

    /// <summary>
    /// Coach goes on from an answered card by itself, a moment later: the thread is read on until something is written after the
    /// answer, and five minutes at most. An answer with no time, and a card nobody answers on a phone, isn't followed.
    /// </summary>
    [Fact]
    public void An_answered_card_is_followed_until_Coach_goes_on_from_it()
    {
        static bool Follows(CoachThread? t, string now) => Tafs.Core.Taf.ChatFollow.Follows(t, DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));
        static string At(string at) => $$""", "answer": {"state": "answered", "words": "Approved", "at": "{{at}}"}""";
        var answered = Thread(WaitingConnect(answer: At("2026-11-15T09:03:00Z")));
        Assert.True(Follows(answered, "2026-11-15T09:03:02Z"));
        Assert.True(Follows(answered, "2026-11-15T09:07:59Z"));
        Assert.False(Follows(answered, "2026-11-15T09:08:00Z"));
        // Coach wrote after it: the thread has gone on.
        Assert.False(Follows(answered with { Messages = [answered.Messages[0] with { From = ChatFrom.Taf, At = answered.Shown[0].Answer!.At!.Value.AddSeconds(4) }] }, "2026-11-15T09:03:10Z"));
        Assert.False(Follows(Thread(WaitingConnect(answer: Answered("Approved"))), "2026-11-15T09:03:02Z"));
        Assert.False(Follows(Thread(WaitingConnect(answer: At("2026-11-15T09:03:00Z")).Replace("\"type\": \"approval\"", "\"type\": \"questions\"")), "2026-11-15T09:03:02Z"));
        // One that waits is followed as before, and nothing read isn't.
        Assert.True(Follows(Thread(WaitingConnect()), "2026-11-15T12:00:00Z"));
        Assert.False(Follows(null, "2026-11-15T09:03:02Z"));
    }

    /// <summary>
    /// Attack, two devices: a yes given on the phone at 9:03, which tafs cloud tells Coach of only as the chat is read on the computer, an
    /// hour and a half later. Coach went on, and the open chat drew nothing of it. It's followed from when the computer first saw the answer.
    /// </summary>
    [Fact]
    public void A_yes_given_long_ago_on_the_phone_is_followed_from_when_this_computer_first_sees_it()
    {
        var answered = Thread(WaitingConnect(answer: """, "answer": {"state": "answered", "words": "Approved", "at": "2026-11-15T09:03:00Z"}"""));
        var opened = new DateTimeOffset(2026, 11, 15, 10, 41, 10, TimeSpan.Zero);
        var goesOn = Tafs.Core.Taf.ChatFollow.GoesOnFor;
        Assert.False(Tafs.Core.Taf.ChatFollow.Follows(answered, opened));
        var follow = new Tafs.Core.Taf.ChatFollow();
        Assert.True(follow.FollowsSeen(answered, opened));
        Assert.True(follow.FollowsSeen(answered, opened + goesOn - TimeSpan.FromSeconds(1)));
        // Five minutes at most, however often it's asked, and not from the start again once nothing was awaited.
        Assert.False(follow.FollowsSeen(answered, opened + goesOn));
        follow.Reset();
        Assert.False(follow.FollowsSeen(answered, opened + goesOn));
        // Another chat's cards are its own.
        follow.Forget();
        Assert.True(follow.FollowsSeen(answered, opened + goesOn));
        // Coach wrote since: over, whoever sees it when. And nothing read isn't followed.
        var wentOn = answered with { Messages = [answered.Messages[0] with { From = ChatFrom.Taf, At = opened.AddSeconds(23) }] };
        Assert.False(new Tafs.Core.Taf.ChatFollow().FollowsSeen(wentOn, opened.AddMinutes(1)));
        Assert.False(new Tafs.Core.Taf.ChatFollow().FollowsSeen(null, opened));
    }

    /// <summary>KIFF's words for a connection are read on every PC that shows its card, one that can't sign too.</summary>
    [Fact]
    public void Kiffs_words_are_read_where_this_pc_cant_sign_too()
    {
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        var words = window.IndexOf("CoachMode.ReadProfileWords = grant => ProfileWordsAsync(session, grant);", StringComparison.Ordinal);
        Assert.True(words > window.IndexOf("if (!mayUseCoach) return;", StringComparison.Ordinal));
        Assert.True(words < window.IndexOf("CoachMode.Approve = (card", StringComparison.Ordinal));
    }

    [Fact]
    public void The_card_asks_the_phone_only_where_this_pc_cant_approve_and_reads_the_thread_on_done()
    {
        string Read(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        var page = Read("CoachPanel.xaml.cs");
        var ask = Read("CoachPanel.GrantAsk.cs");
        var window = Read("MainWindow.xaml.cs");
        // The ask's area takes the gate line's place only on the branch where this PC doesn't approve; Approve itself is unchanged.
        var gate = page.IndexOf("if (GrantAskArea(thread, c, grant, decline, signCard, signs) is { } onPhone) buttons = onPhone;", StringComparison.Ordinal);
        Assert.True(gate > page.IndexOf("if (Approves && !job && ApprovalCard.OffersApprove(c) && ApprovalCard.ApprovedHere(c, grant))", StringComparison.Ordinal));
        // Askable only as Core decides, for the session's own account; nothing for a session that can't ask.
        Assert.Contains("var ask = AskPhone is not null ? ApprovalCard.PhoneGrantAsk(thread, c, grant, AskTenant) : null;", ask);
        Assert.Contains("CoachMode.AskPhone = mayAsk ? (service, path, body) => AskCalls(session, service, \"POST\", path, body) : null;", window);
        Assert.Contains("CoachMode.AskTenant = mayAsk ? session.Tenant : \"\";", window);
        // Sign-out drops the ask and what sends it; one that reaches the phone after a sign-out is PhoneAsk's to cancel, by Here.
        Assert.Contains("CoachMode.AskPhone = null;", window);
        var forget = page[page.IndexOf("public void Forget()", StringComparison.Ordinal)..];
        Assert.Contains("grantAsks.Clear();", forget[..forget.IndexOf("\n    }", StringComparison.Ordinal)]);
        Assert.Contains("bool Here() => gen == generation && grantAsks.Of(from, card) == ask;", ask);
        // Done, or a yes whose act nobody can speak for yet, reads the thread again: the card's answer is the thread's, never the ask's word alone.
        var sent = ask.IndexOf("if (await AskOnCardAsync(from, card, AskService.Planque, path, body) is not (PhoneAskEnd.Approved or PhoneAskEnd.Unclear)) return;", StringComparison.Ordinal);
        Assert.True(sent > 0 && ask.IndexOf("await LoadThreadAsync();", sent, StringComparison.Ordinal) > sent);
        // No phone to ask: the same place offers to add this PC with one, and a session that approves here never sees it.
        Assert.Contains("PhonePanel.Draw(AskShown.NoPhoneYet, Acts(null))", ask);
        // Coach lies over the pages, so it closes before the page that adds this PC opens.
        Assert.Contains("CoachMode.AddPhone = HeldAnswers.Approves(session.Mode, session.PasskeyId) ? null : (card, conversation) => _ = AddPhoneAsync(session, card, conversation);", window);
        var adds = window[window.IndexOf("async Task AddPhoneAsync(", StringComparison.Ordinal)..];
        Assert.InRange(adds.IndexOf("CoachMode.Close();", StringComparison.Ordinal), 1, adds.IndexOf("OpenPairing();", StringComparison.Ordinal));
        Assert.Contains("CoachMode.AddPhone = null;", window);
        // A request not read yet is said to be read, before anything is said of who can approve it.
        // Nothing is asked over a card that isn't read whole, nor signed by a PC that signs by itself.
        Assert.InRange(ask.IndexOf("if (asked is null && ReadOf(c, grant) != CardRead.Read) return PhonePanel.Draw(AskShown.NotYet, Acts(null));", StringComparison.Ordinal),
            1, ask.IndexOf("AskPhone is not null ? ApprovalCard.PhoneGrantAsk", StringComparison.Ordinal));
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("var ready = read == CardRead.Read && (", panel);
        // After a yes whose act isn't known to be done, the thread is read, and Ask again stands only while the card can still be asked
        // for: one that turns out done has no act to ask, so its panel has no button.
        var area = ask[ask.IndexOf("FrameworkElement? GrantAskArea(", StringComparison.Ordinal)..];
        Assert.Contains("new(Now, send is null || approving.Holds(thread.CardRef(c.Id)) ? null : () => _ = send(),", area);
        Assert.Contains("if (now.CheckAgain) send ??= () => ReadAskAgainAsync(thread, c.Id);\n        return PhonePanel.Draw(now, Acts(send));", area.ReplaceLineEndings("\n"));
        Assert.Contains("var link = act is null ? null : Link(", Read("PhonePanel.cs"));
        // Said once, where Approve will be.
        Assert.Contains("if (read != CardRead.Read) box.Children.Add(ReadLine(read, DraftWhy(c)));", panel);
    }

    /// <summary>
    /// What the shared table's rows don't say (<see cref="CardsForThePhoneTests"/>): another draft, or one that came with no Cards in it,
    /// isn't the card's; a list that failed isn't why a draft that's on its way isn't here; and a card marked as nothing to sign waits
    /// for nothing.
    /// </summary>
    [Fact]
    public void A_card_is_read_only_with_its_own_draft_and_that_drafts_Cards()
    {
        var card = Thread(Approval(more: """, "waits": "owner", "signs": {"card": true}""")).Shown[0].Card;
        var whole = Draft(more: """, "cards": []""");
        CardRead Of(CoachCard c, AgentDraft? draft, bool grantsFailed = false, bool draftFailed = false, PlanqueGrant? grant = null) =>
            ApprovalCard.Reading(c, grant ?? Grant(), draft, grantsFailed, draftFailed, TimeSpan.Zero);

        Assert.Equal(CardRead.Read, Of(card, whole));
        Assert.Equal(CardRead.Read, Of(card, whole, grantsFailed: true, draftFailed: true));
        Assert.Equal(CardRead.Reading, Of(card, whole with { Id = "d_02" }));
        Assert.Equal(CardRead.Reading, Of(card, Draft()));
        Assert.Equal(CardRead.Reading, Of(card, null, grantsFailed: true));
        Assert.Equal(CardRead.NotRead, Of(card, null, draftFailed: true));
        Assert.Equal(CardRead.Read, Of(card with { Grant = null, Signs = new CardSigns(false, null, null) }, null));
    }

    /// <summary>
    /// Attack: a draft is completed seconds after its card came, with a new version that holds the person's figures. The lines of the
    /// first one stood above Approve, with neither figure among them.
    /// </summary>
    [Fact]
    public void No_approve_while_the_lines_read_are_of_another_version_than_the_card_names()
    {
        var thread = Thread(Approval(more: """, "waits": "owner", "draft_version": "v2", "signs": {"card": true}"""));
        var card = thread.Shown[0].Card;
        var first = Draft(more: """, "cards": []""") with { Version = "v1" };
        CardRead Of(CoachCard c, AgentDraft draft) => ApprovalCard.Reading(c, Grant(), draft, false, false, TimeSpan.Zero);

        Assert.Equal("v2", card.DraftVersion);
        Assert.Equal(CardRead.Reading, Of(card, first));
        Assert.Equal(CardRead.Read, Of(card, first with { Version = "v2" }));
        Assert.Equal(CardRead.Read, Of(card with { DraftVersion = null }, first));
        // It's read again by itself, and once it's there it isn't asked for any more. None read at all is the first reading's.
        Assert.True(ApprovalCard.DraftsBehind(thread, new Dictionary<string, AgentDraft> { [card.Draft!] = first }));
        Assert.False(ApprovalCard.DraftsBehind(thread, new Dictionary<string, AgentDraft> { [card.Draft!] = first with { Version = "v2" } }));
        Assert.False(ApprovalCard.DraftsBehind(thread, new Dictionary<string, AgentDraft>()));
        // Answered, it's read no more, whatever its draft came to.
        var answered = Thread(Approval(more: """, "waits": "owner", "draft_version": "v2", "signs": {"card": true}""", answer: Answered("approved")));
        Assert.False(ApprovalCard.DraftsBehind(answered, new Dictionary<string, AgentDraft> { [card.Draft!] = first }));
        // The card's own new version is news: the chat that's open is drawn with it.
        Assert.NotEqual(Tafs.Core.Taf.ChatFollow.Signature(thread, 0), Tafs.Core.Taf.ChatFollow.Signature(
            thread with { Cards = [.. thread.Shown.Select(s => s with { Card = s.Card with { DraftVersion = "v3" } })] }, 0));
    }

    /// <summary>
    /// Attack: a draft was completed as the person pressed, and the press landed on lines that nobody had read. Approve rests while new
    /// lines are new, and only then: the same lines under a new version, or a first reading, hold nothing.
    /// </summary>
    [Fact]
    public void Approve_rests_a_moment_when_the_lines_on_the_card_changed()
    {
        var at = DateTimeOffset.UnixEpoch;
        var changes = new DraftChanges(() => at);
        AgentDraft With(string version, params string[] lines) => Draft() with { Version = version, Cards = [new DraftCard(null, null, KiffLines: lines)] };
        var first = With("v1", "It takes payments");
        var whole = With("v2", "It takes payments", "Past 135 euros in a day it asks you");

        Assert.False(changes.Took(null, first));
        Assert.False(changes.Took(first, With("v2", "It takes payments")));
        Assert.False(changes.Took(whole, whole with { Status = "confirmed" }));
        Assert.False(changes.Holds(first.Id));

        // Coach's own tools changed beside the same job: a yes gives those too.
        CoachWithJob Tools(char digest, string limit) => new(new string(digest, 64), "Coach can see your tafs.", "Each tool and its limits", [new("See your tafs", "Reads your tafs.", limit)], []);
        Assert.True(changes.Took(first with { Coach = Tools('a', "20 calls a day") }, first with { Coach = Tools('b', "500 calls a day") }));
        changes.Forget();

        Assert.True(changes.Took(first, whole));
        Assert.True(changes.Holds(first.Id));
        Assert.False(changes.Holds("d_other") || changes.Holds(null));
        at += DraftChanges.HeldFor;
        Assert.False(changes.Holds(first.Id));
        changes.Took(whole, first);
        changes.Forget();
        Assert.False(changes.Holds(first.Id));

        // Both ways to a yes rest with it: this PC's own button and the phone's.
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("ready && rulesShown && !busy && !moved;", panel);
        Assert.Contains("signCard = signs && rulesShown && !moved && answer is not null", panel);
    }

    /// <summary>A card's id repeats from one chat to the next: another chat's cards are counted from when they're drawn, never from the last one's.</summary>
    [Fact]
    public void Another_chat_starts_with_nothing_counted_as_unread()
    {
        string Read(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Replace("\r\n", "\n");
        string Body(string code, string of) => code[code.IndexOf(of, StringComparison.Ordinal)..].Split("\n    }")[0];
        Assert.Contains("ReadAnew();", Body(Read("CoachPanel.Chats.cs"), "void ShowOther(CoachConversation to)"));
        var ask = Read("CoachPanel.GrantAsk.cs");
        Assert.Contains("ReadAnew();", Body(ask, "void ForgetReads()"));
        foreach (var line in new[] { "grantReads.ForgetFailure();", "unreadSince.Clear();", "unreadClock?.Stop();" }) Assert.Contains(line, Body(ask, "void ReadAnew()"));
    }

    /// <summary>One place draws the buttons and the panel, for Coach's cards, its tools and Needs you alike: no screen makes its own.</summary>
    [Fact]
    public void Every_screen_that_asks_the_phone_draws_the_one_panel()
    {
        var app = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        foreach (var file in new[] { "CoachPanel.GrantAsk.cs", "CoachPanel.Tools.cs", "NeedsYouPage.xaml.cs" })
            Assert.Contains("PhonePanel.", File.ReadAllText(Path.Combine(app, file)));
        foreach (var file in Directory.GetFiles(app, "*.cs").Where(f => Path.GetFileName(f) != "PhonePanel.cs"))
        {
            var code = File.ReadAllText(file);
            Assert.False(code.Contains("approval.phone-ask", StringComparison.Ordinal), file);
            Assert.False(code.Contains("approval.on_my_phone", StringComparison.Ordinal), file);
        }
    }

    /// <summary>
    /// A waiting connect card is headed by tafs cloud's own title, as Linux and Android draw it, so it names the taf the way tafs cloud
    /// names it even where planque's line names only the app; never by the card's text, which is Coach's own words.
    /// </summary>
    [Fact]
    public void A_waiting_connect_card_is_headed_by_tafs_clouds_title_alone()
    {
        var named = Thread(Approval(more: """, "title": " Connect Outlook to Friday call-back list ", "text": "Approve to connect Outlook for Refunds." """)).Shown[0].Card;
        Assert.Equal("Connect Outlook to Friday call-back list", ApprovalCard.WaitingHead(named));
        Assert.Null(ApprovalCard.WaitingHead(Thread(Approval(more: """, "title": "  ", "text": "Approve to connect Outlook for Refunds." """)).Shown[0].Card));
        Assert.Null(ApprovalCard.WaitingHead(Thread(Approval()).Shown[0].Card));

        // Drawn before planque's line on the waiting card, where planque's line was all it showed.
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        var head = panel.IndexOf("ApprovalCard.WaitingHead(c)", StringComparison.Ordinal);
        var line = panel.IndexOf("box.Children.Add(Words(grant.Text, 15, \"TafsInkText\"));", StringComparison.Ordinal);
        Assert.True(head > 0 && line > head, "the waiting card draws tafs cloud's title before planque's line");
        // The card's text, Coach's own words, is never drawn on the waiting card.
        Assert.DoesNotContain("approval.text", panel);

        // The draft's heading names the taf on a Card approved next too, before tafs cloud's "next" words, never in their place.
        var heading = panel.IndexOf("card.Children.Add(CardHeading(draft));\n", StringComparison.Ordinal) is var at and >= 0 ? at
            : panel.IndexOf("card.Children.Add(CardHeading(draft));\r\n", StringComparison.Ordinal);
        var nextWords = panel.IndexOf("if (next) card.Children.Add(Words(c.Signs!.Words!", StringComparison.Ordinal);
        Assert.True(heading > 0 && nextWords > heading, "the draft's heading is drawn first, a Card approved next included");
        Assert.DoesNotContain("else card.Children.Add(CardHeading(draft));", panel);
    }
}
