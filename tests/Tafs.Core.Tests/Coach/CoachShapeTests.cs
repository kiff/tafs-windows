using System.Text;
using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Contracts;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>"Taking shape", as the iPad's SetupShape: what Coach's conversation has made, from what this PC holds.</summary>
[Part("coach")]
public class CoachShapeTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CoachThread Contract() => CoachThread.Read(ContractFile.Answer(SharedFiles.Contract("coach-conversation.json")))!;

    static PlanqueGrant Grant(string id, string status, string tools = "") =>
        PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{"id": "{{id}}", "status": "{{status}}", "text": "t", "digest": "d", "status_words": "Nicht verbunden", "reason": "declined: the owner said no to this request", "request": {"server": "https://mcp.stripe.com", "agent": "refunds", "tools": [{{tools}}]}, "vendor": "Stripe", "events": []}]}"""))![0];

    /// <summary>No plan shown: what Coach asked, and where each stands; the taf's name from its result; the grant the approval names.</summary>
    [Fact]
    public void Without_a_plan_the_asks_make_the_steps()
    {
        var shape = CoachShape.Of(En, Contract(), [Grant("grt_1", "connected", """{"tool": "refund_payment", "title": "Refund a payment"}""")], new Dictionary<string, AgentDraft>());
        Assert.Equal("Refunds", shape.Name);
        Assert.Null(shape.Title);
        Assert.Equal([new ShapeStep("Refunds' limits", ShapeStepState.Done), new ShapeStep("Approve Stripe", ShapeStepState.Done)], shape.Steps);
        var tool = Assert.Single(shape.Tools);
        Assert.Equal(("grt_1", "Stripe", ShapeToolState.Connected), (tool.Id, tool.Vendor, tool.State));
        Assert.Equal(["Refund a payment"], tool.Actions);
        Assert.Null(shape.Card);
        Assert.False(shape.IsEmpty);
    }

    /// <summary>
    /// A second taf begun in the chat that made one: from its card on, the panel says KIFF's name for that one, and never the first one's over
    /// it. None until its draft is read; and the first one's again once its person said no.
    /// </summary>
    [Fact]
    public void A_taf_begun_after_another_isnt_named_as_the_one_before_it()
    {
        var answer = System.Text.Json.Nodes.JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("coach-conversation.json")).GetRawText())!;
        var next = System.Text.Json.Nodes.JsonNode.Parse("""
            {"at": "2026-10-16T12:05:00.000Z", "session": "sess1", "run": "run3", "seq": 1, "key": "sess1#invoices",
             "component": {"type": "approval", "id": "invoices", "draft": "drf_2", "title": "Invoices", "waits": "owner"}}
            """)!.AsObject();
        answer["components"]!.AsArray().Add(next);
        CoachShape Shape(params AgentDraft[] drafts) => CoachShape.Of(En, CoachThread.Read(JsonDocument.Parse(answer.ToJsonString()).RootElement)!, [], drafts.ToDictionary(d => d.Id));
        var draft = new AgentDraft("drf_2", "invoices-x", "draft", "v1", Label: "Invoices");
        Assert.Equal("Invoices", Shape(draft).Name);
        Assert.Null(Shape().Name);
        next["answer"] = System.Text.Json.Nodes.JsonNode.Parse("""{"state": "answered", "words": "Declined", "at": "2026-10-16T12:06:00.000Z"}""");
        Assert.Equal("Refunds", Shape(draft).Name);
    }

    [Theory]
    [InlineData("failed", ShapeToolState.Failed)]
    [InlineData("listed", ShapeToolState.SignedIn)]
    [InlineData("approved", ShapeToolState.Waiting)]
    public void A_tool_reads_where_its_grant_stands(string status, ShapeToolState state)
    {
        var tool = Assert.Single(CoachShape.Of(En, Contract(), [Grant("grt_1", status)], new Dictionary<string, AgentDraft>()).Tools);
        Assert.Equal(state, tool.State);
        // As planque sends a connection its person said no to: its words in their language, beside a reason in English for its log.
        Assert.Equal(state == ShapeToolState.Failed ? "Nicht verbunden" : null, tool.Said);
        Assert.Empty(tool.Actions);
    }

    /// <summary>With a plan: its steps, its title; the active step needs you while a card waits for you.</summary>
    [Fact]
    public void With_a_plan_its_active_step_needs_you_while_a_card_waits()
    {
        var answer = System.Text.Json.Nodes.JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("coach-conversation.json")).GetRawText())!;
        var plan = new System.Text.Json.Nodes.JsonObject
        {
            ["at"] = "2026-10-16T12:00:05.000Z", ["session"] = "sess1", ["run"] = "run2", ["seq"] = 1, ["key"] = "sess1#plan",
            ["component"] = System.Text.Json.Nodes.JsonNode.Parse("""{"type": "steps", "id": "plan", "title": "Connect Stripe", "steps": [{"label": "Ask the limits", "status": "done"}, {"label": "Connect Stripe", "status": "active"}, {"label": "Hand it over", "status": "pending"}, {"label": "Old step", "status": "skipped"}]}"""),
        };
        answer["components"]!.AsArray().Add(plan);
        // The approval waits for the person: no answer yet.
        foreach (var c in answer["components"]!.AsArray().Concat(answer["items"]!.AsArray().Select(i => i?["card"])))
            if (c?["component"]?["type"]?.GetValue<string>() == "approval") c.AsObject().Remove("answer");
        var thread = CoachThread.Read(JsonDocument.Parse(answer.ToJsonString()).RootElement)!;

        var shape = CoachShape.Of(En, thread, [], new Dictionary<string, AgentDraft>());
        Assert.Equal("Connect Stripe", shape.Title);
        Assert.Equal([ShapeStepState.Done, ShapeStepState.NeedsYou, ShapeStepState.ToDo, ShapeStepState.Skipped], shape.Steps.Select(s => s.State));
    }

    /// <summary>The Card is the latest an approval names that KIFF has shown: a draft until it's signed, and signed still once its key is claimed; one with no tools isn't shown.</summary>
    [Theory]
    [InlineData("pending", false)]
    [InlineData("confirmed", true)]
    [InlineData("claimed", true)]
    public void The_card_is_the_draft_an_approval_names(string status, bool signed)
    {
        var answer = System.Text.Json.Nodes.JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("coach-conversation.json")).GetRawText())!;
        foreach (var c in answer["components"]!.AsArray().Concat(answer["items"]!.AsArray().Select(i => i?["card"])))
            if (c?["component"]?["type"]?.GetValue<string>() == "approval") c["component"]!["draft"] = "drf_1";
        var thread = CoachThread.Read(JsonDocument.Parse(answer.ToJsonString()).RootElement)!;
        AgentDraft Draft(string more = "") => KiffDrafts.Read(JsonDocument.Parse($$"""{"id": "drf_1", "agent_id": "refunds", "status": "{{status}}", "version": "v1", "label": "Refunds", "cards": [{"lines": ["Refund a payment: up to €100 each"], "grants": [{"action": "stripe.refund_payment", "title": "Refund a payment"}]}]{{more}}}""").RootElement)!;

        var card = CoachShape.Of(En, thread, [], new Dictionary<string, AgentDraft> { ["drf_1"] = Draft() }).Card!;
        Assert.Equal(("Refunds' Card", signed), (card.Title, card.Signed));
        Assert.NotEmpty(card.Lines);
        Assert.Null(CoachShape.Of(En, thread, [], new Dictionary<string, AgentDraft> { ["drf_1"] = Draft(""", "no_tools": true""") }).Card);
        // The result's draft isn't an approval's: none shown from it alone.
        Assert.Null(CoachShape.Of(En, Contract(), [], new Dictionary<string, AgentDraft> { ["drf_s1"] = Draft() }).Card);
    }

    /// <summary>
    /// A draft its person declined waits for nobody, so it's no longer shown as one to approve; what they signed before it in the same
    /// conversation is. Seen on v1.2.33: "A draft until you approve it in the conversation" beside "Declined".
    /// </summary>
    [Theory]
    [InlineData("declined", false, null)]
    [InlineData("declined", true, "First's Card")]
    [InlineData("approved", false, "Second's Card")]
    public void A_declined_draft_is_not_shown_as_one_to_approve(string answer, bool signedBefore, string? title)
    {
        static string Card(string id, string draft, string? answer, string at) => $$"""{"at": "2026-11-15T09:00:{{at}}Z", "component": {"type": "approval", "id": "{{id}}", "draft": "{{draft}}"}, "session": "s1", "run": "r1", "waits": "owner"{{(answer is null ? "" : $$""", "answer": {"state": "answered", "words": "x", "answer": "{{answer}}"}""")}}}""";
        var thread = CoachThread.Read(JsonDocument.Parse($$"""{"messages": [], "components": [{{Card("a1", "d1", signedBefore ? "approved" : null, "05")}}, {{Card("a2", "d2", answer, "09")}}]}""").RootElement)!;
        Assert.Equal(2, thread.Shown.Count);
        AgentDraft Draft(string id, string label, string status) => KiffDrafts.Read(JsonDocument.Parse($$"""{"id": "{{id}}", "agent_id": "a", "status": "{{status}}", "version": "v1", "label": "{{label}}", "cards": [{"lines": ["Read"], "grants": [{"action": "read"}]}]}""").RootElement)!;
        var drafts = new Dictionary<string, AgentDraft> { ["d1"] = Draft("d1", "First", signedBefore ? "confirmed" : "pending"), ["d2"] = Draft("d2", "Second", "pending") };
        Assert.Equal(title, CoachShape.Of(En, thread, [], drafts).Card?.Title);
    }

    /// <summary>
    /// A card Coach drew again is the step, and the one before it is history: seen on v1.2.43, "1 of 2" for good on a taf that was
    /// ready, with "Approve Outlook" waiting beside the same one done. One that had its yes was a step of its own, and stays.
    /// </summary>
    [Theory]
    [InlineData(null, null, new[] { ShapeStepState.NeedsYou })]
    [InlineData(null, "approved", new[] { ShapeStepState.Done })]
    [InlineData("declined", "approved", new[] { ShapeStepState.Done })]
    [InlineData("approved", null, new[] { ShapeStepState.Done, ShapeStepState.NeedsYou })]
    public void A_card_drawn_again_is_one_step(string? first, string? second, ShapeStepState[] states)
    {
        static string Card(string id, string? answer, string at) => $$"""{"at": "2026-12-26T04:5{{at}}:00Z", "component": {"type": "approval", "id": "{{id}}", "grant": "grt_1", "waits": "owner"}, "session": "s1", "run": "r{{at}}"{{(answer is null ? "" : $$""", "answer": {"state": "answered", "words": "x", "answer": "{{answer}}"}""")}}}""";
        var thread = CoachThread.Read(JsonDocument.Parse($$"""{"messages": [], "components": [{{Card("a1", first, "6")}}, {{Card("a2", second, "8")}}]}""").RootElement)!;
        Assert.Equal(2, thread.Shown.Count);
        var steps = CoachShape.Of(En, thread, [Grant("grt_1", second is null ? "approved" : "connected")], new Dictionary<string, AgentDraft>()).Steps;
        Assert.Equal(states, steps.Select(s => s.State));
        Assert.All(steps, s => Assert.Equal("Approve Stripe", s.Label));
    }

    /// <summary>A card whose yes signs a taf's Card is named as the job's, though it connects an app too; one that only connects is the app's.</summary>
    [Theory]
    [InlineData(""", "draft": "d1", "title": "Weekly invoices" """, "Weekly invoices")]
    [InlineData(""", "draft": "d1" """, "First's Card")]
    [InlineData(""", "draft": "d2" """, "Approve")]
    [InlineData("", "Approve Stripe")]
    public void A_step_that_signs_a_tafs_Card_is_named_as_the_jobs(string more, string label)
    {
        var thread = CoachThread.Read(JsonDocument.Parse($$"""{"messages": [], "components": [{"at": "2026-12-28T14:00:00Z", "component": {"type": "approval", "id": "a1", "grant": "grt_1", "waits": "owner"{{more}}}, "session": "s1", "run": "r1"}]}""").RootElement)!;
        var draft = KiffDrafts.Read(JsonDocument.Parse("""{"id": "d1", "agent_id": "a", "status": "pending", "version": "v1", "label": "First", "cards": [{"lines": ["Read"], "grants": [{"action": "read"}]}]}""").RootElement)!;
        Assert.Equal([label], CoachShape.Of(En, thread, [Grant("grt_1", "pending")], new Dictionary<string, AgentDraft> { ["d1"] = draft }).Steps.Select(s => s.Label));
    }

    /// <summary>
    /// Attack: "Not connected" beside a connection that works. A request tafs cloud ended with nothing to ask again has no row and no
    /// step, answered or not; one it didn't mark stands as planque has it, since nothing here works out which are over; one it ended
    /// that can be asked again stays.
    /// </summary>
    [Theory]
    [InlineData(""", "ended": {"words": "A newer card replaced this one."}""", "failed", new[] { "grt_2" })]
    [InlineData("", "failed", new[] { "grt_1", "grt_2" })]
    [InlineData(""", "ended": {"words": "Over.", "again": {"ask": "Ask again", "words": {"button": "Ask again"}}}""", "failed", new[] { "grt_1", "grt_2" })]
    public void A_request_tafs_cloud_ended_with_nothing_to_ask_again_has_no_row(string ended, string first, string[] rows)
    {
        static string Card(string grant, string at, string more) => $$"""{"at": "2026-12-28T14:0{{at}}:00Z", "component": {"type": "approval", "id": "c{{at}}", "grant": "{{grant}}", "waits": "owner"{{more}}}, "session": "s1", "run": "r{{at}}"}""";
        var thread = CoachThread.Read(JsonDocument.Parse($$"""{"messages": [], "components": [{{Card("grt_1", "1", ended)}}, {{Card("grt_2", "2", "")}}]}""").RootElement)!;
        var shape = CoachShape.Of(En, thread, [Grant("grt_1", first), Grant("grt_2", "connected")], new Dictionary<string, AgentDraft>());
        Assert.Equal(rows, shape.Tools.Select(t => t.Id));
        Assert.Equal(rows.Length, shape.Steps.Count);
    }

    /// <summary>
    /// A whole job's card names its first app alone, and its draft each app it connects: with every app connected already, no sign-in
    /// card came, and the panel listed the first alone (29 Dec, a job of Outlook and Google Calendar). The draft's connections follow the
    /// cards' own, each once, in the draft's order.
    /// </summary>
    [Fact]
    public void A_whole_jobs_tools_are_every_app_its_draft_connects()
    {
        var thread = CoachThread.Read(JsonDocument.Parse("""{"messages": [], "components": [{"at": "2026-12-29T18:20:00Z", "component": {"type": "approval", "id": "c1", "grant": "grt_mail", "draft": "drf_1", "waits": "owner"}, "session": "s1", "run": "r1"}]}""").RootElement)!;
        AgentDraft Draft(string connections) => KiffDrafts.Read(JsonDocument.Parse($$"""{"id": "drf_1", "agent_id": "tuner", "status": "drafted", "version": "v1", "label": "Piano tuning requests", "cards": [{"lines": ["Read one email"], "grants": [{"action": "outlook.read", "title": "Read one email"}]}], "connections": [{{connections}}]}""").RootElement)!;
        var grants = new[] { Grant("grt_mail", "connected"), Grant("grt_cal", "connected") };
        var both = """{"grant": "grt_mail", "digest": "d1"}, {"grant": "grt_cal", "digest": "d2"}""";

        Assert.Equal(["grt_mail", "grt_cal"], CoachShape.Of(En, thread, grants, new Dictionary<string, AgentDraft> { ["drf_1"] = Draft(both) }).Tools.Select(t => t.Id));
        // The draft's order behind the cards' own, and a grant this PC hasn't read stays out, as a card's does.
        var calFirst = """{"grant": "grt_cal", "digest": "d2"}, {"grant": "grt_unread", "digest": "d3"}, {"grant": "grt_mail", "digest": "d1"}""";
        Assert.Equal(["grt_mail", "grt_cal"], CoachShape.Of(En, thread, grants, new Dictionary<string, AgentDraft> { ["drf_1"] = Draft(calFirst) }).Tools.Select(t => t.Id));
        // With no draft read, the cards' own as before.
        Assert.Equal(["grt_mail"], CoachShape.Of(En, thread, grants, new Dictionary<string, AgentDraft>()).Tools.Select(t => t.Id));
    }

    /// <summary>
    /// A no is sent only for a card that still asks, by the thread read as it's pressed: not over a yes given on the phone meanwhile, nor
    /// for one Coach drew again. One that didn't go through can be declined.
    /// </summary>
    [Theory]
    [InlineData(null, false, true)]
    [InlineData("failed: not reached", false, true)]
    [InlineData("approved", false, false)]
    [InlineData("already approved", false, false)]
    [InlineData("declined", false, false)]
    [InlineData(null, true, false)]
    public void A_no_is_for_a_card_that_still_asks(string? answer, bool drawnAgain, bool can)
    {
        static string Card(string id, string? answer, string at) => $$"""{"at": "2026-12-26T04:5{{at}}:00Z", "component": {"type": "approval", "id": "{{id}}", "grant": "grt_1", "waits": "owner"}, "session": "s1", "run": "r{{at}}"{{(answer is null ? "" : $$""", "answer": {"state": "answered", "words": "x", "answer": "{{answer}}"}""")}}}""";
        var thread = CoachThread.Read(JsonDocument.Parse($$"""{"messages": [], "components": [{{Card("a1", answer, "6")}}{{(drawnAgain ? ", " + Card("a2", null, "8") : "")}}]}""").RootElement)!;
        AgentDraft Draft(string status) => KiffDrafts.Read(JsonDocument.Parse($$"""{"id": "d1", "agent_id": "a", "status": "{{status}}", "version": "v1", "label": "First", "cards": [{"lines": ["Read"], "grants": [{"action": "read"}]}]}""").RootElement)!;
        foreach (var draft in new[] { null, Draft("draft") }) Assert.Equal(can, ApprovalCard.CanDecline(thread, thread.Shown[0].Ref, draft));
        Assert.False(ApprovalCard.CanDecline(thread, "another card", null));
        // KIFF says that it's signed, or being confirmed, before the thread does, and also where the thread couldn't be read.
        foreach (var signed in new[] { "confirming", "confirmed", "claimed" })
        {
            Assert.False(ApprovalCard.CanDecline(null, thread.Shown[0].Ref, Draft(signed)));
            // Signed, and its taf couldn't be set up: the thread's answer counts, and a no still means something.
            Assert.Equal(answer?.StartsWith("failed", StringComparison.Ordinal) == true, ApprovalCard.CanDecline(thread, thread.Shown[0].Ref, Draft(signed)));
        }
        // One whose confirming failed has nothing issued, so it can be declined again.
        foreach (var open in new[] { "draft", "failed" }) Assert.True(ApprovalCard.CanDecline(null, thread.Shown[0].Ref, Draft(open)));
        Assert.False(Draft("confirming").Signed);
        // A card that only connects its app: connected since the press is the yes, unless the thread has an answer of its own.
        Assert.False(ApprovalCard.CanDecline(null, thread.Shown[0].Ref, null, connectedSince: true));
        Assert.Equal(answer?.StartsWith("failed", StringComparison.Ordinal) == true, ApprovalCard.CanDecline(thread, thread.Shown[0].Ref, null, connectedSince: true));
    }

    /// <summary>
    /// Attack: a job's card said yes to in the phone's own chat stands here with Decline alone, until the thread says so. It says that
    /// it's approved, and Decline is there only where its taf then couldn't be set up.
    /// </summary>
    [Fact]
    public void A_job_said_yes_to_elsewhere_has_no_Decline_unless_it_failed()
    {
        var panel = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("else if (!(job && draft!.Signed) || grantAsks.Has(thread, c.Id))", panel);
        Assert.Contains("else if (failed) buttons = PhonePanel.Buttons(null, decline); else buttons = Words(w.Get(\"coach.already_approved\"), 13, \"TafsSoftText\");", panel);
    }

    /// <summary>Only a connection read as not made, and then as made, was made in between: one that wasn't read before says nothing.</summary>
    [Theory]
    [InlineData("pending", "connected", true)]
    [InlineData("pending", "pending", false)]
    [InlineData("connected", "connected", false)]
    [InlineData(null, "connected", false)]
    [InlineData("pending", null, false)]
    public void A_connection_made_since_is_told_from_one_that_wasnt_read(string? before, string? now, bool since)
    {
        Assert.Equal(since, ApprovalCard.ConnectedSince(before is null ? null : Grant("grt_1", before), now is null ? null : [Grant("grt_0", "connected"), Grant("grt_1", now)]));
    }

    /// <summary>Beside the conversation from 780 across, as the iPad's; narrower, the conversation alone.</summary>
    [Theory]
    [InlineData(779, false)]
    [InlineData(780, true)]
    [InlineData(1400, true)]
    public void It_shows_from_780_across(double width, bool shown) => Assert.Equal(shown, CoachScreen.Shaping(width));

    [Fact]
    public void An_empty_conversation_has_taken_no_shape()
    {
        var empty = CoachThread.Read(JsonDocument.Parse("""{"messages": [], "components": [], "items": []}""").RootElement)!;
        Assert.True(CoachShape.Of(En, empty, [], new Dictionary<string, AgentDraft>()).IsEmpty);
    }

    /// <summary>The pinned bar for the card that needs the person, as the iPad's NeedsYouBar: approve or sign in at its vendor, drive, or a question.</summary>
    [Fact]
    public void The_needs_you_bar_names_what_the_waiting_card_asks()
    {
        var grants = new[] { Grant("grt_1", "pending") };
        Assert.Equal("Needs you · approve Stripe", CoachShape.NeedsYouBar(En, new CoachCard("approval", "c1") { Grant = "grt_1" }, grants));
        Assert.Equal("Needs you · approve Shopify", CoachShape.NeedsYouBar(En, new CoachCard("approval", "c1") { Service = "Shopify" }, []));
        Assert.Equal("Needs you · approve", CoachShape.NeedsYouBar(En, new CoachCard("approval", "c1"), []));
        Assert.Equal("Needs you · sign in · Stripe", CoachShape.NeedsYouBar(En, new CoachCard("sign_in", "c2") { Grant = "grt_1" }, grants));
        Assert.Equal("Needs you · let Coach drive", CoachShape.NeedsYouBar(En, new CoachCard("drive", "c3"), []));
        Assert.Equal("Needs you · a question", CoachShape.NeedsYouBar(En, new CoachCard("questions", "c4"), []));
    }
}
