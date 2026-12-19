using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>A door's mail threads (docs/doors.md, "Cases"), as tafs cloud pins them in contracts/door-case.json and door-case-reason.json.</summary>
[Part("record")]
public class DoorCasesTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static CaseView Pinned() => DoorCases.ReadCase(ContractFile.Answer(SharedFiles.Contract("door-case.json")))!;

    static CaseAction A(string id, bool signed = false, string? prompt = null) => new(id, id.ToUpperInvariant(), signed, prompt);

    static string[] Ids(CaseButtons b) => b.Buttons.Select(a => a.Id).ToArray();

    [Fact]
    public void The_pinned_case_reads_its_thread_reason_and_draft()
    {
        var c = Pinned();
        Assert.Equal(("Ben", "Order 4471", "waiting_on_you"), (c.Who, c.Subject, c.Status));
        Assert.Single(c.Messages);
        Assert.True(c.Messages[0].Incoming);
        Assert.Equal("Please refund order 4471, charged twice.", c.Messages[0].Text);
        Assert.Equal(new CaseReason("taf", "Note from Refunds", "Ben was charged twice for order 4471."), DoorCases.ReasonShown(c.Proposal));
        Assert.True(DoorCases.DrawnAsServed(c.Proposal!.Draft!));
        Assert.Equal(["send", "edit", "reply_myself", "close"], c.Actions.Select(a => a.Id));
        Assert.True(c.Actions.Where(a => a.Id is "send" or "reply_myself").All(a => a.Signed && a.Prompt == "Send this reply to Ben (ben@partner.example)"));
    }

    [Fact]
    public void Every_pinned_text_hashes_as_tafs_cloud_names_it()
    {
        var rows = Lenient.Array(ContractFile.Answer(SharedFiles.Contract("door-case.json")), "text_sha256").ToList();
        Assert.True(rows.Count >= 5);
        foreach (var row in rows)
            Assert.Equal(row.GetProperty("text_sha256").GetString(), DoorCases.TextSha256(row.GetProperty("text").GetString()!));
    }

    [Fact]
    public void The_pinned_reasons_arrive_plain_on_one_line()
    {
        foreach (var row in ContractFile.Answer(SharedFiles.Contract("door-case-reason.json")).EnumerateArray())
        {
            var text = row.GetProperty("text").GetString()!;
            Assert.DoesNotContain('\n', text);
            Assert.True(text.Length <= 200, text);
        }
    }

    [Fact]
    public void A_pc_that_signs_draws_send_and_one_that_doesnt_says_where()
    {
        var offered = Pinned().Actions;
        var signs = DoorCases.Drawn(offered, canSign: true);
        Assert.Equal(["send", "edit", "reply_myself", "close"], Ids(signs));
        Assert.False(signs.SignsElsewhere);
        var cant = DoorCases.Drawn(offered, canSign: false);
        Assert.Equal(["close"], Ids(cant));
        Assert.True(cant.SignsElsewhere);
    }

    [Fact]
    public void A_signed_action_is_never_a_plain_button_without_its_flag_or_prompt()
    {
        // No flag: Send is still one this build signs.
        Assert.Equal(["send", "edit"], Ids(DoorCases.Drawn([A("send", prompt: "Send this reply to Ben"), A("edit")], canSign: true)));
        var noPrompt = DoorCases.Drawn([A("send"), A("edit"), A("reply_myself", signed: true, prompt: " ")], canSign: true);
        Assert.Empty(noPrompt.Buttons);
        // Another device wouldn't sign it either: nothing said to go there.
        Assert.False(noPrompt.SignsElsewhere);
    }

    [Fact]
    public void Only_known_labelled_actions_are_drawn_in_tafs_cloud_s_order()
    {
        var d = DoorCases.Drawn([A("pair"), A("teleport"), new CaseAction("close", " "), A("do_it"), A("archive"), A("keep"), A("undo")], canSign: false);
        Assert.Equal(["pair", "do_it", "archive", "keep", "undo"], Ids(d));
        Assert.False(d.SignsElsewhere);
    }

    [Fact]
    public void Connect_an_app_is_drawn_first_only_where_the_page_opens_connect_apps_and_never_posted()
    {
        // A writer the taf couldn't answer with no app: tafs cloud's order, Connect an app first.
        CaseAction[] cantDo = [A("connect_app"), A("send", signed: true, prompt: "Send this reply to Cara"), A("edit"), A("reply_myself", signed: true, prompt: "Send this reply to Cara"), A("close")];
        Assert.Equal(["connect_app", "send", "edit", "reply_myself", "close"], Ids(DoorCases.Drawn(cantDo, canSign: true, opensConnectApps: true)));
        Assert.Equal(["send", "edit", "reply_myself", "close"], Ids(DoorCases.Drawn(cantDo, canSign: true)));
        Assert.Equal(["connect_app", "close"], Ids(DoorCases.Drawn(cantDo, canSign: false, opensConnectApps: true)));
        Assert.True(DoorCases.AppOnly.SetEquals(["edit", "connect_app"]));
        Assert.DoesNotContain("connect_app", DoorCases.SignedActions);
    }

    [Fact]
    public void A_doors_cases_list_and_cases_read_as_served_with_connect_an_app()
    {
        var served = ContractFile.Answer(SharedFiles.Contract("door-cases.json"));
        // The list's rows aren't cases (proposal a kind, messages a count): each still reads as a row.
        var rows = DoorCases.ReadList(served.GetProperty("list"))!;
        Assert.Equal([("Cara", "waiting_on_you", true), ("Ben", "closed", false)], rows.Select(r => (r.Who, r.Status, r.WaitsOnYou)));
        var cases = served.GetProperty("cases").EnumerateArray().Select(c => DoorCases.ReadCase(c)!).ToList();
        // Ben's, archived: the owner's reply has no message id and still reads, outgoing, after Ben's.
        var ben = cases.Single(c => c.Who == "Ben");
        Assert.Equal([true, false], ben.Messages.Select(m => m.Incoming));
        Assert.Equal("Refunded the duplicate $180 on order 4471.", ben.Messages[1].Text);
        Assert.Equal(["undo"], Ids(DoorCases.Drawn(ben.Actions, canSign: true, opensConnectApps: true)));
        // Cara's, the taf couldn't answer with no app: Connect an app first, beside the draft it signs.
        var cara = cases.Single(c => c.Who == "Cara");
        Assert.True(DoorCases.DrawnAsServed(cara.Proposal!.Draft!));
        Assert.Equal(["connect_app", "send", "edit", "reply_myself", "close"], Ids(DoorCases.Drawn(cara.Actions, canSign: true, opensConnectApps: true)));
        var cant = DoorCases.Drawn(cara.Actions, canSign: false, opensConnectApps: true);
        Assert.Equal(["connect_app", "close"], Ids(cant));
        Assert.True(cant.SignsElsewhere);
        Assert.Equal(["send", "edit", "reply_myself", "close"], Ids(DoorCases.Drawn(cara.Actions, canSign: true)));
    }

    /// <summary>
    /// Why tafs cloud held a draft, as kiff/tafs contracts/door-case-concerns.json serves it in French and English: each line drawn as
    /// served, above the draft and Send, whenever Send is drawn.
    /// </summary>
    [Fact]
    public void A_held_draft_s_concerns_are_drawn_above_send_in_each_language()
    {
        var served = ContractFile.Answer(SharedFiles.Contract("door-case-concerns.json"));
        foreach (var lang in new[] { "fr", "en" })
        {
            var c = JsonNode.Parse(served.GetProperty(lang).GetRawText())!.AsObject();
            (c["id"], c["door"], c["from"], c["status"]) = ("c1", "door_1", "ben@partner.example", "waiting_on_you");
            var view = DoorCases.ReadCase(JsonDocument.Parse(c.ToJsonString()).RootElement)!;
            var concerns = served.GetProperty(lang).GetProperty("proposal").GetProperty("concerns").EnumerateArray().Select(x => x.GetString()!).ToList();
            Assert.NotEmpty(concerns);
            Assert.Equal(concerns, view.Proposal!.Concerns);
            Assert.False(view.Proposal.ConcernsUnread);
            Assert.Equal(concerns, DoorCases.ConcernsShown(WordBook.Load(SharedFiles.Strings, lang), view.Proposal));
            Assert.Contains("send", Ids(DoorCases.Drawn(view.Actions, canSign: true)));
        }
    }

    [Theory]
    [InlineData("""{"kind": "draft"}""", new string[0], false)]
    [InlineData("""{"kind": "draft", "concerns": null}""", new string[0], false)]
    [InlineData("""{"kind": "draft", "concerns": []}""", new string[0], false)]
    [InlineData("""{"kind": "draft", "concerns": "it names google drive"}""", new string[0], true)]
    [InlineData("""{"kind": "draft", "concerns": ["it names \u202Egoogle drive", 5, "  "]}""", new[] { "it names google drive" }, true)]
    [InlineData("""{"kind": "draft", "concerns": ["it links\na site"]}""", new[] { "it links a site" }, false)]
    public void Concerns_read_leniently_and_one_that_can_t_be_read_is_said(string proposal, string[] lines, bool unread)
    {
        var c = DoorCases.ReadCase(JsonDocument.Parse($$"""{"id": "c1", "door": "d", "from": "f", "status": "waiting_on_you", "proposal": {{proposal}}}""").RootElement)!;
        Assert.Equal(lines, c.Proposal!.Concerns);
        Assert.Equal(unread, c.Proposal.ConcernsUnread);
        var shown = DoorCases.ConcernsShown(En, c.Proposal);
        Assert.Equal(unread ? [.. lines, En.Get("door.held_reason_unread")] : lines, shown);
    }

    [Fact]
    public void The_reason_shows_only_as_the_taf_s_with_its_label()
    {
        CaseProposal P(string by, string label, string text) => new("draft", new CaseReason(by, label, text), null);
        Assert.NotNull(DoorCases.ReasonShown(P("taf", "Note from Refunds", "Charged twice.")));
        Assert.Null(DoorCases.ReasonShown(P("tafs", "Note from Refunds", "Charged twice.")));
        Assert.Null(DoorCases.ReasonShown(P("taf", "", "Charged twice.")));
        Assert.Null(DoorCases.ReasonShown(P("taf", "Note from Refunds", " ")));
        Assert.Null(DoorCases.ReasonShown(null));
    }

    [Fact]
    public void Send_binds_the_text_drawn_or_the_edit_and_reply_myself_the_owner_s_words()
    {
        var draft = Pinned().Proposal!.Draft!;
        Assert.Equal($$"""{"action":"send","text_sha256":"{{draft.TextSha256}}"}""", Encoding.UTF8.GetString(DoorCases.SendBody(draft, null)!));
        Assert.Equal(DoorCases.SendBody(draft, null), DoorCases.SendBody(draft, draft.Text));
        var edit = "Refunded.\r\nThanks";
        var sent = JsonDocument.Parse(DoorCases.SendBody(draft, edit)!).RootElement;
        Assert.Equal((edit, "5c5f46ddab235079f48749fae15d44e781522f444bf2827201a7b7b0834274c0"),
            (sent.GetProperty("text").GetString(), sent.GetProperty("text_sha256").GetString()));
        // A draft whose hash isn't tafs cloud's: nothing to sign.
        Assert.Null(DoorCases.SendBody(draft with { Text = draft.Text + " " }, null));
        var own = JsonDocument.Parse(DoorCases.ReplyMyselfBody("Remboursé — merci")!).RootElement;
        Assert.Equal("7716be7940721504c68a1afacf8150f72c31fb89ebb26c92bd80d9cfcdb9341e", own.GetProperty("text_sha256").GetString());
        Assert.Null(DoorCases.ReplyMyselfBody("  "));
    }

    [Fact]
    public void Bodies_lists_and_paths()
    {
        Assert.Equal("""{"action":"close"}""", Encoding.UTF8.GetString(DoorCases.Body("close")));
        Assert.Equal("""{"action":"do_it"}""", Encoding.UTF8.GetString(DoorCases.Body("do_it", say: "  ")));
        Assert.Equal("""{"action":"do_it","say":"Refund it"}""", Encoding.UTF8.GetString(DoorCases.Body("do_it", say: " Refund it ")));
        Assert.Equal("/v1/tafs/taf%20a/cases", DoorCases.ListPath("taf a"));
        Assert.Equal("/v1/tafs/t1/cases/c1/actions", DoorCases.ActionPath("t1", "c1"));
        var list = DoorCases.ReadList(JsonDocument.Parse("""
            {"cases": [{"id": "c1", "door": "email", "from": "ana@x.example", "name": " Ana ", "status": "handled"}]}
            """).RootElement)!;
        Assert.Equal(("c1", "Ana", false), (list.Single().Id, list.Single().Who, list.Single().WaitsOnYou));
        // One case that doesn't read fails the whole list: the last stays, said not read, never a case waiting on the owner dropped.
        Assert.Null(DoorCases.ReadList(JsonDocument.Parse("""
            {"cases": [{"id": "c1", "door": "email", "from": "ana@x.example", "status": "handled"}, {"id": "broken", "status": "waiting_on_you"}]}
            """).RootElement));
        Assert.Empty(DoorCases.ReadList(JsonDocument.Parse("{}").RootElement)!);
        Assert.Null(DoorCases.ReadList(JsonDocument.Parse("[]").RootElement));
        Assert.Null(DoorCases.ReadCase(JsonDocument.Parse("{}").RootElement));
    }

    [Fact]
    public void A_message_says_its_attachments_count_and_names_as_served()
    {
        Assert.Equal(0, Pinned().Messages[0].Attachments);
        var c = DoorCases.ReadCase(JsonDocument.Parse("""
            {"case": {"id": "c1", "door": "email", "from": "ana@x.example", "status": "waiting_on_you", "messages": [
              {"dir": "in", "from": "ana@x.example", "text": "See attached", "attachments": 2, "attachment_names": ["a.pdf", 7]},
              {"dir": "in", "from": "ana@x.example", "attachments": -1}]}}
            """).RootElement)!;
        Assert.Equal(2, c.Messages[0].Attachments);
        Assert.Equal(["a.pdf"], c.Messages[0].AttachmentNames);
        Assert.Equal(0, c.Messages[1].Attachments);
    }

    [Fact]
    public void A_draft_left_alone_in_a_windows_box_is_the_draft()
    {
        var draft = new CaseDraft("ben@partner.example", "Ben", "Order 4471", "Hi Ben,\nRefunded.", DoorCases.TextSha256("Hi Ben,\nRefunded."));
        // A WinUI TextBox gives the text back with bare CR breaks.
        Assert.Equal(draft.Text, DoorCases.Typed("Hi Ben,\rRefunded."));
        Assert.Equal("a\nb\nc", DoorCases.Typed("a\r\nb\rc"));
        Assert.Equal(DoorCases.SendBody(draft, null), DoorCases.SendBody(draft, DoorCases.Typed("Hi Ben,\rRefunded.")));
        // tafs cloud's hash in capitals, or with a space, is still its hash.
        Assert.True(DoorCases.DrawnAsServed(draft with { TextSha256 = " " + draft.TextSha256.ToUpperInvariant() }));
    }

    static CaseView Page(string handle, IEnumerable<string> ids, string? older) => DoorCases.ReadCase(JsonDocument.Parse(
        "{\"case\": {\"id\": \"c1\", \"handle\": \"" + handle + "\", \"door\": \"email\", \"from\": \"ben@partner.example\", \"status\": \"working\", \"messages\": ["
        + string.Join(", ", ids.Select(id => "{\"id\": \"" + id + "\", \"dir\": \"in\", \"from\": \"ben@partner.example\", \"text\": \"" + id + "\"}"))
        + "]" + (older is null ? "" : ", \"older\": \"" + older + "\"") + "}}").RootElement)!;

    [Fact]
    public void A_case_reads_its_handle_and_where_its_earlier_messages_are()
    {
        var c = Page("Case 12", ["m21", "m22"], "20");
        Assert.Equal(("Case 12", "20"), (c.Handle, c.Older));
        Assert.Equal("m21", c.Messages[0].Id);
        // A case from before handles, and its whole thread: neither.
        var whole = DoorCases.ReadCase(JsonDocument.Parse("""{"id": "c1", "door": "email", "from": "x@y.example", "status": "working"}""").RootElement)!;
        Assert.Equal((null, null), (whole.Handle, whole.Older));
        var rows = DoorCases.ReadList(JsonDocument.Parse("""{"cases": [{"id": "c1", "handle": "Case 3", "door": "email", "from": "x@y.example", "status": "working"}]}""").RootElement)!;
        Assert.Equal("Case 3", rows[0].Handle);
    }

    /// <summary>
    /// A long thread: its newest 20, then the 20 before them, read with the <c>older</c> tafs cloud gave, go above, oldest first,
    /// each message once; the thread is whole when a read names no <c>older</c>.
    /// </summary>
    [Fact]
    public void The_20_before_go_above_once_each_and_the_thread_ends_with_no_older()
    {
        var shown = Page("Case 12", Enumerable.Range(20, 20).Select(n => $"m{n:00}"), "20");
        var both = shown.WithEarlier(Page("Case 12", Enumerable.Range(0, 21).Select(n => $"m{n:00}"), null));
        Assert.Equal(Enumerable.Range(0, 40).Select(n => $"m{n:00}"), both.Messages.Select(m => m.Text));
        Assert.Null(both.Older);
        Assert.Equal("Case 12", both.Handle);
        Assert.Equal("/v1/tafs/t%201/cases/c%2F1?older=20", DoorCases.CasePagePath("t 1", "c/1", "20"));
        Assert.Equal(DoorCases.CasePath("t1", "c1"), DoorCases.CasePagePath("t1", "c1", null));
    }

    /// <summary>A label or a signed action's prompt that draws nothing is none (table B, B2g/B2h): the button isn't drawn.</summary>
    [Fact]
    public void A_case_action_whose_words_draw_nothing_is_not_drawn()
    {
        static int Shown(string label, string prompt) => DoorCases.Drawn([new CaseAction("send", label, true, prompt)], canSign: true).Buttons.Count;
        Assert.Equal(1, Shown("Send", "Send it?"));
        Assert.Equal(0, Shown("\u200B", "Send it?"));
        Assert.Equal(0, Shown("Send", "\u2060\uFEFF \u200E"));
    }
}
