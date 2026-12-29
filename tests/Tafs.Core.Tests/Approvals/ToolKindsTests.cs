using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Approvals;

/// <summary>
/// What this taf may do, by kind (design coach-tool-kinds §2), from KIFF's drafted grants (<c>tool_class</c>,
/// <c>kind</c>, <c>kind_floor</c>, <c>kind_known</c>, <c>kind_unknown</c>, read leniently), as Android's and the
/// iPhone's <c>ToolKinds</c>: nothing worked out from a tool's name, choices from the floor up and never into money, a
/// pick only a row offers.
/// </summary>
[Part("approvals")]
public class ToolKindsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    static IReadOnlyList<DraftCard> Cards(string grants) =>
        KiffDrafts.Read(JsonDocument.Parse($$"""{"id":"d","agent_id":"a","status":"draft","version":"v1","cards":[{"grants":[{{grants}}]}]}""").RootElement.Clone())!
            .Cards!;

    static readonly Dictionary<string, ToolKind> None = [];

    static string Look(string more) => $$"""{"action":"onenote_list_pages","title":"List my OneNote pages","tool_class":"irreversible","kind_floor":"read","kind_unknown":true,"kind_choices":["read","irreversible","delete"]{{more}}}""";

    /// <summary>
    /// A look on an app nobody reviewed, that its Card says only looks. Attack: under KIFF's line "changes nothing", the list by kind says
    /// "Can't be undone · not known" of the same tool.
    /// </summary>
    [Theory]
    [InlineData("read")]
    [InlineData("search")]
    public void A_tool_that_its_card_says_only_looks_is_headed_as_a_look(string does)
    {
        var lines = ToolKinds.Lines(En, ToolKinds.Rows(Cards(Look($",\"gate\":\"limits\",\"does\":\"{does}\""))), "OneNote")!;
        var group = Assert.Single(lines.Groups);
        Assert.Equal((ToolKind.Read, "Reads · open, within the Card's limits"), (group.Kind, group.Heading));
        Assert.Equal((null, null), (Assert.Single(group.Rows).Mark, group.Rows[0].Why));
        Assert.Null(lines.UnknownCount);
    }

    /// <summary>
    /// Nothing else softens a heading. Attack: "change" is taken for a change, and a deletion reads as one that can be undone; or a look whose
    /// calls KIFF can't say yet reads as known.
    /// </summary>
    [Theory]
    [InlineData(",\"gate\":\"asks\"", ToolKind.Irreversible)]
    [InlineData(",\"gate\":\"asks\",\"does\":\"change\"", ToolKind.Irreversible)]
    [InlineData(",\"gate\":\"asks\",\"does\":\"data_out\"", ToolKind.Irreversible)]
    [InlineData(",\"gate\":\"asks\",\"does\":{\"read\":true}", ToolKind.Irreversible)]
    [InlineData(",\"does\":\"read\"", ToolKind.Read)]
    [InlineData(",\"gate\":\"unknown\",\"does\":\"read\"", ToolKind.Read)]
    public void Any_other_word_leaves_the_mark(string more, ToolKind under)
    {
        var lines = ToolKinds.Lines(En, ToolKinds.Rows(Cards(Look(more))), "OneNote")!;
        Assert.Equal(under, Assert.Single(lines.Groups).Kind);
        Assert.Equal("not known", lines.Groups[0].Rows[0].Mark);
        Assert.NotNull(lines.UnknownCount);
    }

    [Fact]
    public void Rows_come_from_kiffs_classes_in_the_cards_order()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"stripe_list_charges","title":"Look up payments","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_known":true},
            {"action":"gmail_add_label","title":"Add a label","tool_class":"delete","kind_choices":["irreversible","delete"],"kind_floor":"irreversible"},
            {"action":"stripe_api_details","tool_class":"irreversible","kind_floor":"read","kind_unknown":true,"kind_choices":["read","irreversible","delete"]},
            {"action":"stripe_get_balance","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read"},
            {"action":"stripe_create_refund","title":"Refund a payment","tool_class":"money","kind_choices":["money"]},
            {"action":"no_class_here","title":"Not drawn"}
            """));
        Assert.Equal(["stripe_list_charges", "gmail_add_label", "stripe_api_details", "stripe_get_balance", "stripe_create_refund"],
            rows.Select(r => r.Action));
        Assert.Equal(Sureness.Known, rows[0].Sureness);
        Assert.Equal(Sureness.Guessed, rows[1].Sureness);
        Assert.Equal(Sureness.Unknown, rows[2].Sureness);
        // On a read floor: it only reads, or its class and stricter, never a change.
        Assert.Equal([ToolKind.Read, ToolKind.Irreversible, ToolKind.Delete], rows[2].Choices);
        Assert.Equal(Tafs.Core.Record.KiffActivity.Name("stripe_api_details", null), rows[2].Title);
        // "Not known" is KIFF's own mark (kind_unknown), never worked out here from a read floor: that's a guess.
        Assert.Equal(Sureness.Guessed, rows[3].Sureness);
        Assert.Equal([ToolKind.Money], rows[4].Choices);
        Assert.Equal(Sureness.Unmarked, rows[4].Sureness);
    }

    [Fact]
    public void A_grants_own_kind_wins_and_the_groups_go_reads_first_money_last()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"refund","tool_class":"money","kind_choices":["money"]},{"action":"label","tool_class":"delete","kind_choices":["write","irreversible","delete"],"kind":"write","kind_floor":"write"},
            {"action":"read","tool_class":"read","kind_choices":["read","irreversible","delete"]}
            """));
        Assert.Equal(ToolKind.Write, rows.Single(r => r.Action == "label").Kind);
        Assert.Equal([ToolKind.Read, ToolKind.Write, ToolKind.Money], ToolKinds.Groups(rows).Select(g => g.Kind));
    }

    [Fact]
    public void Each_action_once_and_odd_shapes_are_none_and_never_stop_the_draft()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"a","tool_class":"write","kind_choices":["write","irreversible","delete"]},{"action":"a","tool_class":"delete","kind_choices":["delete"]},{"action":"b","tool_class":7},
            {"action":"c","tool_class":"write","kind_floor":{"x":1},"kind_known":"true","kind_unknown":"true"},{"action":"d","tool_class":"spend"}
            """));
        Assert.Equal(["a", "c"], rows.Select(r => r.Action));
        Assert.Equal(ToolKind.Write, rows[0].ToolClass);
        // A floor of another shape is the class, and known or not known only as a JSON true.
        Assert.Equal(Sureness.Unmarked, rows[1].Sureness);
    }

    [Fact]
    public void The_choices_are_kiffs_served_list_never_worked_out_here()
    {
        // KIFF's kind_choices, as kiff/cloud's kindChoices serves them (its table, held to what it issues): on a read floor "it
        // only reads", then the class and stricter, never a write, whatever the class. Worked out here, a read or write tool on a
        // read floor was offered Write, which KIFF refuses to issue (kindBelowFloor).
        var rows = ToolKinds.Rows(Cards("""
            {"action":"r","tool_class":"read","kind_floor":"read","kind_choices":["read","irreversible","delete"]},
            {"action":"w","tool_class":"write","kind_floor":"read","kind_choices":["read","irreversible","delete"]},
            {"action":"m","tool_class":"money","kind_choices":["money"]},
            {"action":"none","tool_class":"irreversible","kind_floor":"read"},
            {"action":"shape","tool_class":"write","kind_choices":"write"},
            {"action":"mixed","tool_class":"write","kind_choices":["write",7]},
            {"action":"odd","tool_class":"write","kind_choices":["write","launch","write"," delete "]}
            """));
        Assert.Equal([ToolKind.Read, ToolKind.Irreversible, ToolKind.Delete], rows[0].Choices);
        Assert.Equal([ToolKind.Read, ToolKind.Irreversible, ToolKind.Delete], rows[1].Choices);
        Assert.Equal([ToolKind.Money], rows[2].Choices);
        // None served, or a list of another shape: nothing is offered, and no pick is taken.
        Assert.Empty(rows[3].Choices);
        Assert.Empty(rows[4].Choices);
        Assert.Empty(rows[5].Choices);
        foreach (var k in Enum.GetValues<ToolKind>())
        {
            Assert.Null(ToolKinds.Pick(rows, None, "none", k));
            Assert.Null(ToolKinds.Pick(rows, None, "shape", k));
        }
        // A name this app doesn't know isn't offered, and each kind is offered once.
        Assert.Equal([ToolKind.Write, ToolKind.Delete], rows[6].Choices);
        // Write is never picked where KIFF didn't serve it.
        Assert.Null(ToolKinds.Pick(rows, None, "r", ToolKind.Write));
        Assert.Null(ToolKinds.Pick(rows, None, "w", ToolKind.Write));
        Assert.NotNull(ToolKinds.Pick(rows, None, "w", ToolKind.Read));
    }

    [Fact]
    public void A_pick_is_only_a_kind_the_row_offers_and_the_drafted_kind_takes_it_back()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"details","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read"},
            {"action":"label","tool_class":"delete","kind_choices":["irreversible","delete"],"kind_floor":"irreversible"},
            {"action":"refund","tool_class":"money","kind_choices":["money"]},{"action":"known","tool_class":"write","kind_choices":["write","irreversible","delete"],"kind_known":true}
            """));
        var picks = ToolKinds.Pick(rows, None, "details", ToolKind.Read)!;
        Assert.Equal(ToolKind.Read, picks["details"]);
        Assert.Null(ToolKinds.Pick(rows, picks, "details", ToolKind.Write));
        Assert.Null(ToolKinds.Pick(rows, picks, "label", ToolKind.Money));
        Assert.Null(ToolKinds.Pick(rows, picks, "label", ToolKind.Write));
        Assert.Null(ToolKinds.Pick(rows, picks, "refund", ToolKind.Read));
        Assert.Null(ToolKinds.Pick(rows, picks, "known", ToolKind.Read));
        Assert.Null(ToolKinds.Pick(rows, picks, "nothing", ToolKind.Read));
        picks = ToolKinds.Pick(rows, picks, "label", ToolKind.Irreversible)!;
        picks = ToolKinds.Pick(rows, picks, "known", ToolKind.Irreversible)!;
        Assert.Equal(["details", "known", "label"], picks.Keys.OrderBy(k => k, StringComparer.Ordinal));
        // Only the picks below the drafted kind are said and signed as the person's.
        Assert.Equal([("details", ToolKind.Read), ("label", ToolKind.Irreversible)],
            ToolKinds.Lowered(rows, picks).Select(l => (l.Row.Action, l.Kind)));
        Assert.Equal(ToolKind.Read, ToolKinds.WithPicks(rows, picks).Single(r => r.Action == "details").Kind);
        Assert.Equal(["known", "label"], ToolKinds.Pick(rows, picks, "details", ToolKind.Irreversible)!.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    [Fact]
    public void The_section_says_each_kind_and_how_sure_kiff_is_in_the_shared_words()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"list","title":"Look up payments","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_known":true,"gate":"none"},
            {"action":"label","title":"Add a label","tool_class":"delete","kind_choices":["irreversible","delete"],"kind_floor":"irreversible","gate":"closed"},
            {"action":"details","title":"API details","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"asks"},
            {"action":"export","title":"Export a report","tool_class":"irreversible","kind_choices":["irreversible","delete"],"kind_unknown":true,"gate":"asks"},
            {"action":"refund","title":"Refund a payment","tool_class":"money","kind_choices":["money"],"gate":"asks"}
            """));
        var l = ToolKinds.Lines(En, rows, "Stripe")!;
        Assert.Equal("What this taf may do", l.Heading);
        Assert.Equal("2 tools KIFF doesn't know", l.UnknownCount);
        Assert.Equal(["Reads · always allowed", "Can't be undone · asks you each time", "Deletes · closed", "Money · asks you every time"],
            l.Groups.Select(g => g.Heading));
        KindRowLine Row(string a) => l.Groups.SelectMany(g => g.Rows).Single(r => r.Action == a);
        Assert.Equal("✓ known", Row("list").Mark);
        Assert.Equal("Checked by KIFF for Stripe. You can make it stricter.", Row("list").Why);
        Assert.Equal("? guessed", Row("label").Mark);
        Assert.Equal("not known", Row("details").Mark);
        Assert.Contains("Stripe marks it as read-only", Row("details").Why);
        // Not known with no read floor: it asks each time, and never says the app marks it read-only.
        Assert.Equal("not known", Row("export").Mark);
        Assert.Equal("KIFF doesn't know what this tool does, so it asks you each time.", Row("export").Why);
        Assert.Null(Row("refund").Mark);
        Assert.Null(ToolKinds.Lines(En, [], "Stripe"));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_kind_has_its_words_in_every_app_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        foreach (var k in Enum.GetValues<ToolKind>())
        {
            Assert.False(string.IsNullOrWhiteSpace(ToolKinds.Name(w, k)));
            foreach (var gate in Enum.GetValues<Gate>())
                foreach (var guard in new[] { false, true })
                    Assert.False(string.IsNullOrWhiteSpace(w.Get(ToolKinds.RuleKey(gate, k, guard))));
        }
        // The keys an access gate, an opening for some values and a not-known why are drawn with.
        foreach (var key in new[] { "access_asks", "access_closed", "access_every", "unknown_why_closed_write", "unknown_why_gate_missing", "unknown_why_hands_out" })
            Assert.False(string.IsNullOrWhiteSpace(w.Get("may_do.kind." + key)));
        Assert.Contains("RULE", w.Get("may_do.kind.access_else", ("rule", "RULE")));
        Assert.Contains("RULE", w.Get("may_do.kind.rule_when", ("rule", "RULE"), ("when", "WHEN")));
        Assert.Contains("WHEN", w.Get("may_do.kind.rule_when", ("rule", "RULE"), ("when", "WHEN")));
        Assert.NotNull(ToolKinds.Lines(w, ToolKinds.Rows(Cards("""{"action":"x","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true}""")), "Stripe"));
    }

    // Coach's approval draws the section under the Card it signs, never under the one approved next.
    [Fact]
    public void Coachs_approval_draws_it_under_the_card_being_approved()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("var byKind = next ? null : ToolKinds.Lines(w, ToolKinds.Rows(draft.Cards), ApprovalCard.VendorOrThe(w, grant?.Vendor ?? c.Service), kindPicks.For(draft)) is { } kinds", page);
        // The Card's lines are KIFF's preview's, with the person's kinds written in, once one is read for exactly those picks.
        Assert.Contains("var shownDraft = next ? draft : kindPicks.PreviewOf(draft) ?? draft;", page);
        Assert.Contains("foreach (var line in shownDraft.CardLines", page);
        // Approve holds the picks to that preview before anything is asked, and the kinds go on the one confirm.
        var approve = page[page.IndexOf("async Task ApproveAsync(CoachCard c", StringComparison.Ordinal)..];
        var (held, refused, asked) = (approve.IndexOf("kindPicks.ToConfirm(held)", StringComparison.Ordinal),
            approve.IndexOf("version.out_of_date_card", StringComparison.Ordinal), approve.IndexOf("noAppDraft, kinds,", StringComparison.Ordinal));
        Assert.True(held > 0 && held < refused && refused < asked);
        // Picks and previews go with the account, and with the conversation.
        Assert.Contains("kindPicks.Clear();", page);
        var chats = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.Chats.cs"));
        Assert.Contains("kindPicks.Clear();", chats);
        var main = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("shownDigest, shownDraft, calls, shownWords, noAppDraft, kinds,\n            grantReasked: grant?.Reasked == true", main.ReplaceLineEndings("\n"));
    }

    // With no grant and no service, the "why" lines name "the vendor", as the approval's own line does.
    [Fact]
    public void With_no_vendor_to_name_the_lines_say_the_vendor()
    {
        var vendor = ApprovalCard.VendorOrThe(En, null);
        Assert.Equal(En.Get("coach.the_vendor"), vendor);
        Assert.Equal(ApprovalCard.VendorWords("stripe"), ApprovalCard.VendorOrThe(En, "stripe"));
        var l = ToolKinds.Lines(En, ToolKinds.Rows(Cards("""{"action":"list","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_known":true,"gate":"none"}""")), vendor)!;
        var why = l.Groups.Single().Rows.Single().Why!;
        Assert.Contains(vendor, why);
        Assert.DoesNotContain("for .", why);
    }

    // Class write, signed irreversible, on a write floor: picks are held to the signed kind.
    [Fact]
    public void A_pick_is_held_to_the_signed_kind_not_the_class()
    {
        var rows = ToolKinds.Rows(Cards("""{"action":"send","tool_class":"write","kind_choices":["write","irreversible","delete"],"kind_floor":"write","kind":"irreversible"}"""));
        Assert.Equal(ToolKind.Irreversible, rows[0].Kind);
        var lower = ToolKinds.Pick(rows, None, "send", ToolKind.Write)!;
        Assert.Equal(ToolKind.Write, lower["send"]);
        Assert.Equal([("send", ToolKind.Write)], ToolKinds.Lowered(rows, lower).Select(l => (l.Row.Action, l.Kind)));
        var back = ToolKinds.Pick(rows, lower, "send", ToolKind.Irreversible)!;
        Assert.Empty(back);
        Assert.Empty(ToolKinds.Lowered(rows, back));
    }

    [Fact]
    public void A_signed_kind_below_kiffs_floor_is_drawn_at_the_class()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"gmail_send","tool_class":"write","kind_choices":["write","irreversible","delete"],"kind_floor":"write","kind":"read"},
            {"action":"stripe_get_balance","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind":"read"}
            """));
        // Below the floor: KIFF refuses it, so it's never drawn as a read.
        Assert.Equal(ToolKind.Write, rows[0].Kind);
        // At the floor: the person's lowered kind stands.
        Assert.Equal(ToolKind.Read, rows[1].Kind);
    }

    const string UnknownReadFloor = """
        {"id":"drf_1","agent_id":"a","status":"draft","version":"v2","cards":[{"id":"crd_1","grants":[
          {"action":"details","title":"API details","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true},
          {"action":"label","title":"Add a label","tool_class":"delete","kind_choices":["irreversible","delete"],"kind_floor":"irreversible"},
          {"action":"export","title":"Export","tool_class":"irreversible","kind_choices":["irreversible","delete"],"kind_unknown":true},
          {"action":"guess","title":"Balance","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read"}]}]}
        """;

    static AgentDraft Draft(string json) => KiffDrafts.Read(JsonDocument.Parse(json).RootElement)!;

    static string Previewed(string version = "v2") =>
        UnknownReadFloor.Replace("\"version\":\"v2\"", $"\"version\":\"{version}\"").Replace("\"id\":\"crd_1\",", "\"id\":\"crd_1\",\"kinds_said\":\"ks_abc\",");

    [Fact]
    public void Only_a_tool_kiff_doesnt_know_on_a_read_floor_may_be_said_to_only_read()
    {
        var rows = ToolKinds.Rows(Draft(UnknownReadFloor).Cards);
        Assert.Equal(["details"], rows.Where(r => r.SaysReads).Select(r => r.Action));
        Assert.Equal(ToolKind.Read, ToolKinds.SayReads(rows, None, "details")!["details"]);
        foreach (var a in new[] { "label", "export", "guess", "nothing" }) Assert.Null(ToolKinds.SayReads(rows, None, a));
    }

    [Fact]
    public void A_picked_row_stays_under_its_class_and_says_the_person_said_it()
    {
        var rows = ToolKinds.Rows(Draft(UnknownReadFloor).Cards);
        (ToolKind Kind, KindRowLine Row) Row(KindLines l, string a)
        {
            var g = l.Groups.Single(g => g.Rows.Any(r => r.Action == a));
            return (g.Kind, g.Rows.Single(r => r.Action == a));
        }
        var l = ToolKinds.Lines(En, rows, "Stripe")!;
        var details = Row(l, "details").Row;
        Assert.False(details.Picked);
        Assert.Null(details.TakeBack);
        Assert.Equal("It only reads", details.SayReads!.Value.Say);
        Assert.StartsWith("KIFF doesn't know API details. You're saying it only reads", details.SayReads!.Value.Said);
        Assert.Null(Row(l, "export").Row.SayReads);
        Assert.Null(Row(l, "label").Row.SayReads);

        l = ToolKinds.Lines(En, rows, "Stripe", new Dictionary<string, ToolKind> { ["details"] = ToolKind.Read })!;
        var (kind, picked) = Row(l, "details");
        Assert.Equal(ToolKind.Irreversible, kind);
        Assert.True(picked.Picked);
        Assert.Equal("you said it only reads", picked.Mark);
        Assert.Null(picked.Why);
        Assert.Null(picked.SayReads);
        Assert.Equal("Can't be undone", picked.TakeBack);
        // A pick on a row that doesn't offer it is never drawn as said.
        l = ToolKinds.Lines(En, rows, "Stripe", new Dictionary<string, ToolKind> { ["guess"] = ToolKind.Read })!;
        Assert.False(Row(l, "guess").Row.Picked);
    }

    [Fact]
    public void A_confirm_carries_picks_only_with_a_preview_read_for_them()
    {
        var d = Draft(UnknownReadFloor);
        var picks = new Dictionary<string, ToolKind> { ["details"] = ToolKind.Read };
        var preview = Draft(Previewed());
        Assert.Equal((true, (KindsPicked?)null), ToolKinds.ToConfirm(d, null, null));
        Assert.Equal((true, (KindsPicked?)null), ToolKinds.ToConfirm(d, None, null));
        Assert.False(ToolKinds.ToConfirm(d, picks, null).Ok);
        Assert.False(ToolKinds.ToConfirm(d, picks, (new Dictionary<string, ToolKind> { ["details"] = ToolKind.Delete }, preview)).Ok);
        Assert.False(ToolKinds.ToConfirm(d, picks, (picks, Draft(Previewed("v3")))).Ok);
        Assert.False(ToolKinds.ToConfirm(d, picks, (picks, d)).Ok);
        var (ok, picked) = ToolKinds.ToConfirm(d, picks, (picks, preview));
        Assert.True(ok);
        Assert.Equal("read", picked!.Kinds["details"]);
        Assert.Equal("ks_abc", picked.Said["crd_1"]);
    }

    [Fact]
    public void The_picks_are_kept_by_draft_and_version_and_held_to_kiffs_preview()
    {
        var d = Draft(UnknownReadFloor);
        var kept = new KindPicks();
        Assert.False(kept.SayReads(d, "label"));
        Assert.True(kept.SayReads(d, "details"));
        Assert.False(kept.ToConfirm(d).Ok);
        var key = ToolKinds.PickKey(d);
        kept.TookPreview(key, None, kept.Seq, Draft(Previewed()), null, "changed");
        Assert.Null(kept.PreviewOf(d));
        kept.TookPreview(key, kept.For(d), kept.Seq, Draft(Previewed()), null, "changed");
        Assert.NotNull(kept.PreviewOf(d));
        Assert.Equal("ks_abc", kept.ToConfirm(d).Picked!.Said["crd_1"]);
        // Taken back: no picks, no preview, the confirm as before.
        Assert.True(kept.SayReads(d, "details"));
        Assert.True(kept.IsEmpty);
        Assert.Equal((true, (KindsPicked?)null), kept.ToConfirm(d));
        // A changed Card asks again.
        Assert.True(kept.SayReads(d, "details"));
        Assert.Equal((true, (KindsPicked?)null), kept.ToConfirm(Draft(Previewed("v3"))));
        kept.Clear();
        Assert.True(kept.IsEmpty);
    }

    /// <summary>
    /// The same draft, id and version, read again without <c>read</c> in the grant's <c>kind_choices</c>: the kept pick is never
    /// signed. Even handed the old pick and preview the confirm refuses, and the re-read drops them; a pick still served is kept.
    /// </summary>
    [Fact]
    public void A_pick_kiff_no_longer_serves_is_never_confirmed()
    {
        var d = Draft(UnknownReadFloor);
        var key = ToolKinds.PickKey(d);
        var kept = new KindPicks();
        Assert.True(kept.SayReads(d, "details"));
        kept.TookPreview(key, kept.For(d), kept.Seq, Draft(Previewed()), null, "changed");
        Assert.NotNull(kept.ToConfirm(d).Picked);
        var again = Draft(UnknownReadFloor.Replace("\"kind_choices\":[\"read\",\"irreversible\",\"delete\"],\"kind_floor\":\"read\",\"kind_unknown\":true", "\"kind_choices\":[\"irreversible\",\"delete\"],\"kind_floor\":\"read\",\"kind_unknown\":true"));
        Assert.Equal(key, ToolKinds.PickKey(again));
        Assert.Equal((false, (KindsPicked?)null), ToolKinds.ToConfirm(again, kept.For(d), (kept.For(d), Draft(Previewed()))));
        Assert.Equal((false, (KindsPicked?)null), kept.ToConfirm(again));
        kept.TookDraft(again);
        Assert.Empty(kept.For(again));
        Assert.Null(kept.PreviewOf(again));
        Assert.Equal((true, (KindsPicked?)null), kept.ToConfirm(again));
        // A pick still served is kept through a re-read.
        Assert.True(kept.SayReads(d, "details"));
        kept.TookDraft(d);
        Assert.Equal(ToolKind.Read, kept.For(d)["details"]);
    }

    [Fact]
    public void A_preview_is_an_unsigned_read_of_each_pick_and_a_cards_digest_is_read_leniently()
    {
        Assert.Null(KiffDrafts.PickedPath("drf_1", None));
        Assert.Equal("/v1/me/agent-drafts/drf%20s%2F1?kind=a+tool%2Fx%3Aread&kind=stripe_get_balance%3Aread",
            KiffDrafts.PickedPath("drf s/1", new Dictionary<string, ToolKind> { ["stripe_get_balance"] = ToolKind.Read, ["a tool/x"] = ToolKind.Read }));
        var d = Draft("""{"id":"d","agent_id":"a","status":"draft","version":"1","cards":[{"id":"crd_1","kinds_said":"ks_1"},{"kinds_said":["x"]}]}""");
        Assert.Equal(("crd_1", "ks_1"), (d.Cards![0].Id, d.Cards[0].KindsSaid));
        Assert.Null(d.Cards[1].KindsSaid);
    }

    [Fact]
    public void The_confirm_carries_the_kinds_beside_the_version_never_half_a_pair()
    {
        var kiff = new Tafs.Core.Coach.ApprovalKiff("drf_1", "v3");
        Assert.Equal("""{"version":"v3"}""", System.Text.Encoding.UTF8.GetString(CoachApproval.ConfirmRequest(kiff)!.Value.Body));
        var picked = new KindsPicked(new Dictionary<string, string> { ["stripe_get_balance"] = "read" }, new Dictionary<string, string> { ["crd_1"] = "ks_1" });
        var (path, body) = CoachApproval.ConfirmRequest(kiff, picked)!.Value;
        Assert.Equal("/v1/me/agent-drafts/drf_1/confirm", path);
        Assert.Equal("""{"kinds":{"stripe_get_balance":"read"},"kinds_said":{"crd_1":"ks_1"},"version":"v3"}""", System.Text.Encoding.UTF8.GetString(body));
        Assert.Null(CoachApproval.ConfirmRequest(kiff, picked with { Said = new Dictionary<string, string>() }));
        Assert.Null(CoachApproval.ConfirmRequest(kiff, picked with { Kinds = new Dictionary<string, string>() }));
    }

    [Fact]
    public void A_late_preview_for_earlier_picks_never_replaces_or_drops_the_current_one()
    {
        var d = Draft(UnknownReadFloor);
        var key = ToolKinds.PickKey(d);
        var kept = new KindPicks();
        // Said, taken back, said again: read 1 was for the first picks, read 2 for these, the same picks.
        Assert.True(kept.SayReads(d, "details"));
        var (first, seq1) = (kept.For(d), kept.Seq);
        Assert.True(kept.SayReads(d, "details"));
        Assert.True(kept.SayReads(d, "details"));
        var (now, seq2) = (kept.For(d), kept.Seq);
        Assert.True(ToolKinds.SamePicks(first, now));
        kept.TookPreview(key, now, seq2, Draft(Previewed()), null, "changed");
        kept.TookPreview(key, first, seq1, Draft(Previewed().Replace("ks_abc", "ks_old")), null, "changed");
        kept.TookPreview(key, first, seq1, null, "KIFF is offline", "changed");
        Assert.Equal("ks_abc", kept.ToConfirm(d).Picked!.Said["crd_1"]);
        // A late answer for other picks changes nothing either.
        kept.TookPreview(key, new Dictionary<string, ToolKind> { ["label"] = ToolKind.Irreversible }, seq2, null, "KIFF is offline", "changed");
        Assert.Equal("ks_abc", kept.ToConfirm(d).Picked!.Said["crd_1"]);
        Assert.Null(kept.WhyFor(d));
    }

    [Fact]
    public void A_refused_preview_or_one_at_another_version_drops_the_picks_and_says_why()
    {
        var d = Draft(UnknownReadFloor);
        var key = ToolKinds.PickKey(d);
        var kept = new KindPicks();
        Assert.True(kept.SayReads(d, "details"));
        kept.TookPreview(key, kept.For(d), kept.Seq, null, "KIFF is offline", "changed");
        Assert.Empty(kept.For(d));
        Assert.Equal((true, (KindsPicked?)null), kept.ToConfirm(d));
        Assert.Equal("KIFF is offline", kept.WhyFor(d));
        // Picking again clears the reason; a preview at another version drops the picks with the Card's words.
        Assert.True(kept.SayReads(d, "details"));
        Assert.Null(kept.WhyFor(d));
        kept.TookPreview(key, kept.For(d), kept.Seq, Draft(Previewed("v3")), null, "The Card changed");
        Assert.Empty(kept.For(d));
        Assert.Equal("The Card changed", kept.WhyFor(d));
        // The panel says it under the kinds.
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("? kinds with { Refused = kindPicks.WhyFor(draft) } : null;", page);
        Assert.Contains("if (byKind is not null && !kindsFold) card.Children.Add(KindsSection(byKind, draft.Id));", page);
        Assert.Contains("kindPicks.TookPreview(ToolKinds.PickKey(draft), picks, seq, preview, why,", page);
    }

    /// <summary>
    /// The list by kind says the card's lines a second time, so it goes under Details. Attack: it goes there too where its person has
    /// something to answer in it, and nobody opens it before the yes.
    /// </summary>
    [Fact]
    public void The_list_by_kind_folds_only_where_kiff_knows_every_tool_and_nothing_is_said()
    {
        const string known = """{"action":"list","title":"List mails","tool_class":"read","kind_choices":["read"],"kind_floor":"read","kind_known":true,"gate":"none"}""";
        const string unknown = """{"action":"details","title":"API details","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"asks"}""";
        KindLines Of(params string[] tools) => ToolKinds.Lines(En, ToolKinds.Rows(Cards(string.Join(",", tools))), "Outlook")!;
        var all = Of(known);
        Assert.Equal(Sureness.Known, all.Groups.Single().Rows.Single().Sureness);
        Assert.True(all.Folds);
        // Everything that asks something of its person, or answers them, stays in sight.
        Assert.False((all with { Refused = "The Card changed" }).Folds);
        Assert.False(Of(known, unknown).Folds);
        KindLines With(Func<KindRowLine, KindRowLine> change) =>
            all with { Groups = [all.Groups[0] with { Rows = [change(all.Groups[0].Rows[0])] }] };
        Assert.False(With(r => r with { Sureness = Sureness.Guessed }).Folds);
        Assert.False(With(r => r with { Sureness = Sureness.Unknown }).Folds);
        Assert.False(With(r => r with { Picked = true }).Folds);
        Assert.False(With(r => r with { SayReads = ("It only reads", "You say it only reads") }).Folds);
        // Folded, it's drawn under Details, whole; with no lines of KIFF's above to say it, it stays on the card.
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("var kindsFold = mayDo is not null && byKind is { Folds: true };", page);
        Assert.Contains("MayDoSection(mayDo, next, draft.Id, kindsFold ? KindsSection(byKind!, draft.Id) : null)", page);
        Assert.Contains("if (kinds is not null) lines.Children.Add(kinds);", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MayDoView.cs")));
    }

    [Fact]
    public void A_tool_kiff_doesnt_know_whose_class_is_a_read_is_never_offered_it_only_reads()
    {
        var rows = ToolKinds.Rows(Cards("""{"action":"lookup","title":"Look up","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true}"""));
        Assert.Equal(Sureness.Unknown, rows[0].Sureness);
        Assert.False(rows[0].SaysReads);
        Assert.Null(ToolKinds.SayReads(rows, None, "lookup"));
        var line = ToolKinds.Lines(En, rows, "Stripe")!.Groups.Single().Rows.Single();
        Assert.Null(line.SayReads);
        Assert.Equal("not known", line.Mark);
    }

    const string SetupReadsPreview = """
        {"id":"setup-reads-g1","subject":"setup","grants":[
          {"action":"stripe_get_balance","title":"Read the balance","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"asks"},
          {"action":"stripe_lookup","title":"Look up a payment","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"asks"},
          {"action":"stripe_update","title":"Update","tool_class":"write","kind_choices":["write","irreversible","delete"],"kind_floor":"write","kind_unknown":true,"gate":"asks"}],
          "lines":["Setup may read Stripe: up to 50 reads a day"]}
        """;

    [Fact]
    public void Where_no_pick_is_signed_the_row_that_would_offer_it_says_to_approve_on_the_phone()
    {
        var card = KiffDrafts.SetupReadsCard(JsonDocument.Parse(SetupReadsPreview).RootElement, "g1")!;
        var rows = ToolKinds.Rows([card]);
        KindRowLine Row(KindLines l, string a) => l.Groups.SelectMany(g => g.Rows).Single(r => r.Action == a);
        // Here (a draft's Card, which this PC confirms): offered, and told so.
        var here = ToolKinds.Lines(En, rows, "Stripe")!;
        Assert.NotNull(Row(here, "stripe_get_balance").SayReads);
        Assert.Equal("KIFF doesn't know what this tool does, so it asks you each time. Stripe marks it as read-only: if it only reads, you can say so.",
            Row(here, "stripe_get_balance").Why);
        // On the phone (Setup's read Card on a re-ask): never offered, and a pick passed in counts for nothing.
        var phone = ToolKinds.LinesOnPhone(En, rows, "Stripe")!;
        var balance = Row(phone, "stripe_get_balance");
        Assert.Null(balance.SayReads);
        Assert.False(balance.Picked);
        Assert.Null(balance.TakeBack);
        Assert.Equal("not known", balance.Mark);
        // No phone people have approves a re-ask yet, so the card never sends them to one: it just asks each time.
        Assert.Equal("KIFF doesn't know what this tool does, so it asks you each time.", balance.Why);
        Assert.DoesNotContain("phone", balance.Why);
        // No device offers it on these: they just ask each time, here too (no "you can say so" for a choice none shows).
        foreach (var a in new[] { "stripe_lookup", "stripe_update" })
        {
            Assert.Null(Row(phone, a).SayReads);
            Assert.Equal("KIFF doesn't know what this tool does, so it asks you each time.", Row(phone, a).Why);
            Assert.Equal("KIFF doesn't know what this tool does, so it asks you each time.", Row(here, a).Why);
        }
        Assert.Equal(here.UnknownCount, phone.UnknownCount);
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void A_reasks_card_sends_no_one_to_a_phone_in_any_app_language(string lang)
    {
        // Until an Android build and an iPhone/iPad build that approve a re-ask are both in customers' hands, the card says
        // only that the tool asks each time, in every language: never the phone line.
        var w = WordBook.Load(SharedFiles.Strings, lang);
        var card = KiffDrafts.SetupReadsCard(JsonDocument.Parse(SetupReadsPreview).RootElement, "g1")!;
        var why = ToolKinds.LinesOnPhone(w, ToolKinds.Rows([card]), "Stripe")!.Groups.SelectMany(g => g.Rows).Single(r => r.Action == "stripe_get_balance").Why!;
        Assert.Equal(w.Get("may_do.kind.unknown_why_write"), why);
        Assert.NotEqual(w.Get("may_do.kind.unknown_why_phone", ("app", "Stripe")), why);
        Assert.DoesNotContain("iPad", why);
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void A_two_word_vendor_shows_once_and_whole_in_the_held_phone_line_of_every_language(string lang)
    {
        // The phone line is held off the card for now (above); its words stay ready for the day it comes back.
        const string vendor = "Microsoft 365";
        var w = WordBook.Load(SharedFiles.Strings, lang);
        var why = w.Get("may_do.kind.unknown_why_phone", ("app", vendor));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(why, vendor));
        Assert.DoesNotContain("{", why);
        Assert.DoesNotContain("}", why);
        Assert.Contains("iPad", why);
        if (Locale.RightToLeft(lang))
            // Right to left, the whole name sits in one isolate, so "365" stays after "Microsoft".
            Assert.Contains("\u2068Microsoft 365\u2069", why, StringComparison.Ordinal);
        else
            Assert.DoesNotContain('\u2068', why);
        if (lang == "he")
            // Hebrew's direction mark stays in front of the name.
            Assert.Contains("\u200f\u2068Microsoft 365", why, StringComparison.Ordinal);
    }

    [Fact]
    public void Setups_read_card_is_previewed_for_every_tool_the_reask_names_with_no_pick()
    {
        Assert.Equal("/v1/me/setup-reads/preview?grant=g+1&tool=stripe_get_balance&tool=a+tool%2Fx",
            KiffDrafts.SetupReadsPreviewPath("g 1", ["stripe_get_balance", "a tool/x"]));
        Assert.Null(KiffDrafts.SetupReadsPreviewPath("g1", []));
        Assert.Null(KiffDrafts.SetupReadsPreviewPath("", ["a"]));
        var eleven = Enumerable.Range(0, 11).Select(i => $"t{i}").ToList();
        Assert.Null(KiffDrafts.SetupReadsPreviewPath("g1", eleven));
        Assert.NotNull(KiffDrafts.SetupReadsPreviewPath("g1", eleven[..10]));
    }

    [Fact]
    public void Setups_read_card_is_read_from_kiffs_preview_only_as_that_grants()
    {
        JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
        var one = SetupReadsPreview;
        Assert.Equal("setup-reads-g1", KiffDrafts.SetupReadsCard(J(one), "g1")!.Id);
        Assert.Equal(3, KiffDrafts.SetupReadsCard(J($$"""{"cards":[{"id":"setup-reads-g2","grants":[]},{{one}}]}"""), "g1")!.Grants!.Count);
        Assert.Null(KiffDrafts.SetupReadsCard(J(one), "g2"));
        Assert.Null(KiffDrafts.SetupReadsCard(J("""{"grants":[]}"""), "g1"));
        Assert.Null(KiffDrafts.SetupReadsCard(J("""{"cards":{}}"""), "g1"));
        Assert.Null(KiffDrafts.SetupReadsCard(J("""{"id":"setup-reads-g1","grants":[{"title":"no action"}]}"""), "g1"));
    }

    /// <summary>
    /// A Shopify order desk, connected, whose Setup is asked again for four reads: the order list KIFF knows is a read, a stock
    /// level KIFF doesn't know on a read floor under a write class, a customer search whose class is already a read, and a fraud
    /// check KIFF doesn't know on a write floor. From planque's re-ask to the lines: one preview read with every tool, only the
    /// stock level points to the phone, and nothing is offered here.
    /// </summary>
    [Fact]
    public void A_shopify_order_desk_s_reask_names_no_phone_while_no_phone_people_have_approves_it()
    {
        var ask = Tafs.Core.Kiff.PlanqueGrants.ReadsAsk(JsonDocument.Parse("""
            {"tools":["shopify_list_orders","shopify_get_inventory_level","shopify_search_customers","shopify_order_risk"],"digest":"sha256:shop-ask"}
            """).RootElement)!;
        Assert.Equal("/v1/me/setup-reads/preview?grant=g1&tool=shopify_list_orders&tool=shopify_get_inventory_level&tool=shopify_search_customers&tool=shopify_order_risk",
            KiffDrafts.SetupReadsPreviewPath("g1", ask.Tools));
        var answer = JsonDocument.Parse("""
            {"cards":[{"id":"setup-reads-g2","grants":[]},{"id":"setup-reads-g1","subject":"setup","grants":[
              {"action":"shopify_list_orders","title":"List orders","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind":"read","kind_known":true,"gate":"none"},
              {"action":"shopify_get_inventory_level","title":"Read a stock level","tool_class":"write","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"asks"},
              {"action":"shopify_search_customers","title":"Search customers","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"asks"},
              {"action":"shopify_order_risk","title":"Check an order's fraud risk","tool_class":"write","kind_choices":["write","irreversible","delete"],"kind_floor":"write","kind_unknown":true,"gate":"asks"}],
              "lines":["Setup may read Shopify: up to 50 reads a day"]}]}
            """).RootElement;
        var card = KiffDrafts.SetupReadsCard(answer, "g1")!;
        var rows = ToolKinds.LinesOnPhone(En, ToolKinds.Rows([card]), "Shopify")!.Groups.SelectMany(g => g.Rows).ToList();
        Assert.Equal(4, rows.Count);
        Assert.All(rows, r => { Assert.Null(r.SayReads); Assert.False(r.Picked); });
        KindRowLine Row(string a) => rows.Single(r => r.Action == a);
        Assert.Equal(Sureness.Known, Row("shopify_list_orders").Sureness);
        const string plain = "KIFF doesn't know what this tool does, so it asks you each time.";
        Assert.Equal(plain, Row("shopify_get_inventory_level").Why);
        Assert.Equal(plain, Row("shopify_search_customers").Why);
        Assert.Equal(plain, Row("shopify_order_risk").Why);
        Assert.DoesNotContain(rows, r => r.Why?.Contains("iPad") == true);
    }

    [Fact]
    public void The_panel_draws_a_reasks_kinds_and_never_approves_it_here()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        // Drawn from KIFF's preview for exactly that re-ask, pointed to the phone; never the draft's picks.
        Assert.Contains("setupReads.CardFor(grant!.Id, reask) is { } reads", page);
        Assert.Contains("ToolKinds.LinesOnPhone(w, ToolKinds.Rows([reads])", page);
        // Not read: why, with Try again, for exactly that re-ask; read only while neither is kept, and again on Try again.
        Assert.Contains("else if (setupReads.WhyFor(grant.Id, reask) is { } readsWhy) box.Children.Add(SetupReadsNotRead(grant.Id, readsWhy));", page);
        Assert.Contains("!setupReads.Wants(grant.Id, ask)", page);
        Assert.Contains("setupReads.Took(grant.Id, ask.Digest, SetupReadsPreviews.Read(App.Words, answer, grant.Id));", page);
        Assert.Contains("setupReads.ReadAgain(grant);", page);
        // Inside the panel, `Tafs` is the panel's own member, so the type is reached by its alias, never by `Tafs.Core…`.
        Assert.Contains("using SetupReadsPreviews = Tafs.Core.Approvals.SetupReadsPreviews;", page);
        Assert.DoesNotContain("Tafs.Core.Approvals.SetupReadsPreviews.", page);
        Assert.Contains("w.Get(\"coach.card_draft_not_read\", (\"why\", why))", page[page.IndexOf("UIElement SetupReadsNotRead(", StringComparison.Ordinal)..]);
        Assert.Contains("KiffDrafts.SetupReadsPreviewPath(grant.Id, ask.Tools)", page);
        // Approve hands over the card's grant, and Core is told whether it carries a re-ask at all, so the send path refuses it
        // (CoachApproval.ApproveAsync).
        Assert.Contains("kinds,\n            grantReads.For(shownThread, c)));", page.ReplaceLineEndings("\n"));
        var main = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("ApproveCardAsync(session, card, conversation, digest, version, words, noAppDraft, kinds, grant);", main);
        Assert.Contains("grantReasked: grant?.Reasked == true); }", main);
        Assert.DoesNotContain("Chrome: null", main);
        // Only the card that is the re-ask (no taf's Card) reads and draws Setup's reads, and sign-out forgets them.
        Assert.Contains(".Where(r => ApprovalCard.Reask(r.Card, r.Grant) is not null)", page);
        Assert.Contains("ApprovalCard.Reask(c, grant) is { } reask", page);
        var forget = page[page.IndexOf("public void Forget()", StringComparison.Ordinal)..];
        Assert.Contains("setupReads.Clear();", forget[..forget.IndexOf("\n    }", StringComparison.Ordinal)]);
        // No Approve for a re-ask on any PC, passkey or not: the gate line takes its place, and no tap goes to KIFF's window.
        Assert.Contains("if (Approves && !job && ApprovalCard.OffersApprove(c) && ApprovalCard.ApprovedHere(c, grant))", page);
        // The gate line is GateLine's, so a re-ask's card sends no one to another device; a card the phone is asked for takes the
        // ask's area in its place (3.1), and a re-ask's card is never one (ApprovalCard.PhoneGrantAsk).
        Assert.Contains("if (GrantAskArea(thread, c, grant, decline, signCard, signs) is { } onPhone) buttons = onPhone;", page);
        Assert.DoesNotContain("var gate = Words(w.Get(\"approval.device_can_not_approve_approve\")", page);
        Assert.DoesNotContain("ShownDigest", page);
        Assert.DoesNotContain("reasked", page);
        Assert.Contains("ApproveAsync(c, grant?.Digest, approvable?.DraftVersion ?? draft?.Version, shownWords, noAppDraft)", page);
        Assert.Contains("&& !(connected && draft is null)", page);
        Assert.Contains("CoachMode.KiffAt = path => KiffReadAsync(bearer, path);", main);
        Assert.Contains("CoachMode.KiffAt = null;", main);
    }

    const string RefundsDesk = """
        {"id":"drf_refunds","agent_id":"agt_desk","status":"draft","version":"v7","cards":[{"id":"crd_refunds","grants":[
          {"action":"stripe_get_balance","title":"Read the balance","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true},
          {"action":"stripe_list_charges","title":"List charges","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_floor":"read"},
          {"action":"stripe_create_refund","title":"Refund a charge","tool_class":"money","kind_choices":["money"]},
          {"action":"stripe_update_customer","title":"Update a customer","tool_class":"write","kind_choices":["write","irreversible","delete"],"kind_floor":"write","kind_unknown":true},
          {"action":"stripe_lookup","title":"Look up a payment","tool_class":"read","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true}]}]}
        """;

    [Fact]
    public void A_refunds_desk_draft_offers_it_only_reads_on_the_balance_alone_and_signs_it_with_kiffs_preview()
    {
        // A real Card: a refunds desk on Stripe, KIFF unsure of three of its five tools.
        var d = Draft(RefundsDesk);
        var rows = ToolKinds.Rows(d.Cards);
        Assert.Equal(
            ["Read: stripe_list_charges,stripe_lookup", "Write: stripe_update_customer", "Irreversible: stripe_get_balance", "Money: stripe_create_refund"],
            ToolKinds.Groups(rows).Select(g => $"{g.Kind}: {string.Join(",", g.Rows.Select(r => r.Action))}"));
        // Only the balance read: the lookup's class is already a read, the customer update is on a write floor.
        Assert.Equal(["stripe_get_balance"], rows.Where(r => r.SaysReads).Select(r => r.Action));
        foreach (var a in new[] { "stripe_list_charges", "stripe_create_refund", "stripe_update_customer", "stripe_lookup" })
            Assert.Null(ToolKinds.SayReads(rows, None, a));
        var picks = ToolKinds.SayReads(rows, None, "stripe_get_balance")!;
        Assert.Equal("/v1/me/agent-drafts/drf_refunds?kind=stripe_get_balance%3Aread", KiffDrafts.PickedPath(d.Id, picks));
        var preview = Draft(RefundsDesk.Replace("\"id\":\"crd_refunds\",", "\"id\":\"crd_refunds\",\"kinds_said\":\"ks_r7\","));
        Assert.False(ToolKinds.ToConfirm(d, picks, null).Ok);
        var (ok, picked) = ToolKinds.ToConfirm(d, picks, (picks, preview));
        Assert.True(ok);
        var (path, body) = CoachApproval.ConfirmRequest(new Tafs.Core.Coach.ApprovalKiff(d.Id, d.Version), picked)!.Value;
        Assert.Equal("/v1/me/agent-drafts/drf_refunds/confirm", path);
        Assert.Equal("""{"kinds":{"stripe_get_balance":"read"},"kinds_said":{"crd_refunds":"ks_r7"},"version":"v7"}""", System.Text.Encoding.UTF8.GetString(body));
    }

    /// <summary>
    /// One kind, two rules: a refund KIFF serves as asking and a payout lookup it serves as closed are two headings, never one
    /// heading over both; and two asks that hold for different values are two headings, each with KIFF's own words.
    /// </summary>
    [Fact]
    public void One_heading_never_holds_two_served_rules()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"refund","title":"Refund a payment","tool_class":"money","kind_choices":["money"],"gate":"asks"},
            {"action":"payouts","title":"Look up payouts","tool_class":"money","kind_choices":["money"],"gate":"closed"},
            {"action":"test_refund","title":"Refund a test payment","tool_class":"money","kind_choices":["money"],"gate":"asks","gate_when":"only when livemode is false"},
            {"action":"invite","title":"Invite a member","tool_class":"irreversible","kind_choices":["irreversible","delete"],"gate":"asks","gate_why":"access","gate_else":"limits"}
            """));
        var l = ToolKinds.Lines(En, rows, "Stripe")!;
        Assert.Equal(4, l.Groups.Count);
        Assert.Equal(["invite"], l.Groups[0].Rows.Select(r => r.Action));
        // The invite asks; what its tool does otherwise runs within the Card's limits, and that's what the heading says.
        Assert.Equal(En.Get("may_do.kind.irreversible") + " · " + En.Get("may_do.kind.opened_limits"), l.Groups[0].Heading);
        Assert.Equal([En.Get("may_do.kind.access_asks")], l.Groups[0].Lines);
        Assert.All(l.Groups.Skip(1), g => Assert.Empty(g.Lines));
        Assert.Equal([["refund"], ["test_refund"], ["payouts"]], l.Groups.Skip(1).Select(g => g.Rows.Select(r => r.Action).ToArray()));
        Assert.Contains("only when livemode is false", l.Groups[2].Heading);
        Assert.Equal("Money · " + En.Get("may_do.kind.closed"), l.Groups[3].Heading);
        // None on a stricter kind: the heading reads not known, and so does the row.
        var stricter = ToolKinds.Lines(En, ToolKinds.Rows(Cards("""{"action":"x","tool_class":"irreversible","kind_choices":["irreversible","delete"],"kind":"read","kind_floor":"irreversible","gate":"none"}""")), "Stripe")!;
        Assert.EndsWith(En.Get("may_do.kind.unknown"), stricter.Groups.Single().Heading);
        Assert.Equal(En.Get("may_do.kind.unknown"), stricter.Groups.Single().Rows.Single().Mark);
        // A reviewed tool KIFF served no gate for is not known, never its kind's softer line.
        var bare = ToolKinds.Lines(En, ToolKinds.Rows(Cards("""{"action":"x","tool_class":"irreversible","kind_choices":["irreversible","delete"],"kind_known":true}""")), "Stripe")!;
        Assert.Equal(En.Get("may_do.kind.unknown"), bare.Groups.Single().Rows.Single().Mark);
        Assert.Equal(En.Get("may_do.kind.unknown_why_gate_missing"), bare.Groups.Single().Rows.Single().Why);
        Assert.EndsWith(En.Get("may_do.kind.unknown"), bare.Groups.Single().Heading);
    }

    /// <summary>
    /// A new sheet runs by itself, and asks only in a folder others share: under Changes, its heading saying so and the ask on the line
    /// under it. A sheet whose shared calls are closed is another heading, and so is a tool whose every call lets somebody in.
    /// </summary>
    [Fact]
    public void A_heading_never_says_that_a_call_asks_when_it_runs()
    {
        const string Tool = "\"tool_class\":\"irreversible\",\"kind_choices\":[\"irreversible\",\"delete\"],\"gate_why\":\"access\"";
        var l = ToolKinds.Lines(En, ToolKinds.Rows(Cards($$"""
            {"action":"new_sheet","title":"New sheet",{{Tool}},"gate":"asks","gate_else":"none"},
            {"action":"add_row","title":"Add a row","tool_class":"write","kind_choices":["write","irreversible","delete"],"gate":"none"},
            {"action":"new_folder","title":"New folder",{{Tool}},"gate":"closed","gate_else":"none"},
            {"action":"share","title":"Share a file",{{Tool}},"gate":"asks"}
            """)), "Google Sheets")!;
        var change = En.Get("may_do.kind.change") + " · " + En.Get("may_do.kind.change_rule");
        Assert.Equal([change, change, change, En.Get("may_do.kind.irreversible") + " · " + En.Get("may_do.kind.asks_each")], l.Groups.Select(g => g.Heading));
        KindGroup Of(string action) => l.Groups.Single(g => g.Rows.Any(r => r.Action == action));
        Assert.Equal([En.Get("may_do.kind.access_asks")], Of("new_sheet").Lines);
        Assert.Empty(Of("add_row").Lines);
        Assert.Equal([En.Get("may_do.kind.access_closed")], Of("new_folder").Lines);
        Assert.Equal([En.Get("may_do.kind.access_every")], Of("share").Lines);
        // What the others get, not said yet: the heading and the row say not known.
        var unsaid = Assert.Single(ToolKinds.Lines(En, ToolKinds.Rows(Cards($$"""{"action":"x",{{Tool}},"gate":"asks","gate_else":"unknown"}""")), "Stripe")!.Groups);
        Assert.EndsWith(En.Get("may_do.kind.unknown"), unsaid.Heading);
        Assert.Equal(En.Get("may_do.kind.unknown"), Assert.Single(unsaid.Rows).Mark);
    }

    /// <summary>
    /// Past the vector: a gate KIFF can't say, or one this app doesn't know, never reads "asks" for the access calls; a gate_why
    /// this app doesn't read is not known; the guard limit splits no heading where it changes no line; and a tool KIFF doesn't
    /// know that a Card signs a read and counts keeps its mark with no why.
    /// </summary>
    [Fact]
    public void A_gate_this_pc_cant_read_is_never_drawn_softer()
    {
        ToolKindRow One(string g) => Assert.Single(ToolKinds.Rows(Cards(g)));
        var unknownAccess = One("""{"action":"x","tool_class":"irreversible","kind_choices":["irreversible","delete"],"gate":"unknown","gate_why":"access","gate_else":"limits"}""");
        Assert.Equal([En.Get("may_do.kind.access_else", ("rule", En.Get("may_do.kind.opened_limits")))], ToolKinds.AccessLines(En, unknownAccess));
        var futureAccess = One("""{"action":"x","tool_class":"irreversible","kind_choices":["irreversible","delete"],"gate":"denied","gate_why":"access"}""");
        Assert.Empty(ToolKinds.AccessLines(En, futureAccess));
        Assert.Equal(En.Get("may_do.kind.unknown"), ToolKinds.Rule(En, futureAccess));
        var otherWhy = One("""{"action":"x","tool_class":"irreversible","kind_choices":["irreversible","delete"],"gate":"asks","gate_why":"money","gate_else":"open"}""");
        Assert.Equal(Gate.Missing, otherWhy.Gate);
        Assert.Equal(En.Get("may_do.kind.unknown"), ToolKinds.Rule(En, otherWhy));
        var two = ToolKinds.Lines(En, ToolKinds.Rows(Cards("""
            {"action":"a","tool_class":"irreversible","kind_choices":["irreversible","delete"],"gate":"asks"},
            {"action":"b","tool_class":"irreversible","kind_choices":["irreversible","delete"],"gate":"asks","gate_limit":"guard"}
            """)), "Stripe")!;
        Assert.Equal(["a", "b"], Assert.Single(two.Groups).Rows.Select(r => r.Action));
        var counted = ToolKinds.Lines(En, ToolKinds.Rows(Cards("""{"action":"x","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true,"gate":"limits"}""")), "Stripe")!;
        var row = counted.Groups.Single().Rows.Single();
        Assert.Equal(En.Get("may_do.kind.unknown"), row.Mark);
        Assert.Null(row.Why);
        // The panel draws such a mark as a plain line, never drops it for want of a why.
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("if (!row.Picked) line.Children.Add(Words(mark, 12, \"TafsAmberWords\"));", page);
    }

    /// <summary>
    /// A tool KIFF doesn't know that the person already signed as only reading: KIFF serves <c>gate_from: person_read</c> beside
    /// its limits gate, and the row says "you said it only reads", never "not known" or "asks you each time", with nothing to
    /// pick or take back, on a re-ask's card too. Never worked out from <c>kind</c> and <c>kind_from</c>: with no mark, or a mark
    /// beside any other gate, the row is drawn as before.
    /// </summary>
    [Fact]
    public void A_read_the_person_signed_says_so_only_where_kiff_serves_it()
    {
        const string Signed = """{"action":"x","title":"Look up orders","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind":"read","kind_from":"person","kind_floor":"read","kind_unknown":true,"gate":"limits","gate_from":"person_read"}""";
        var said = Assert.Single(ToolKinds.Rows(Cards(Signed)));
        Assert.True(said.SaidReads);
        foreach (var l in new[] { ToolKinds.Lines(En, [said], "Stripe", None)!, ToolKinds.LinesOnPhone(En, [said], "Stripe")! })
        {
            var group = Assert.Single(l.Groups);
            // Under its class, never under Reads: KIFF classes the tool, and the mark names the person's word.
            Assert.Equal(En.Get("may_do.kind.irreversible") + " · " + En.Get("may_do.kind.opened_limits"), group.Heading);
            var row = Assert.Single(group.Rows);
            Assert.Equal(En.Get("may_do.kind.you_said_reads"), row.Mark);
            Assert.Null(row.Why);
            Assert.Null(row.SayReads);
            Assert.Null(row.TakeBack);
            Assert.False(row.Picked);
        }
        // No mark served: the same grant is drawn as KIFF's other fields say, never worked out from kind_from.
        foreach (var g in new[]
        {
            Signed.Replace(",\"gate_from\":\"person_read\"", ""),
            Signed.Replace("person_read", "someone_else"),
            Signed.Replace("\"gate\":\"limits\"", "\"gate\":\"asks\""),
            Signed.Replace("\"gate\":\"limits\"", "\"gate\":\"asks\",\"gate_why\":\"access\",\"gate_else\":\"limits\""),
        })
        {
            var row = Assert.Single(ToolKinds.Rows(Cards(g)));
            Assert.False(row.SaidReads, g);
            var drawn = Assert.Single(ToolKinds.Lines(En, [row], "Stripe", None)!.Groups);
            Assert.NotEqual(En.Get("may_do.kind.you_said_reads"), drawn.Rows.Single().Mark);
            // Unmarked, a signed read stays under Reads.
            Assert.StartsWith(En.Get("may_do.kind.read") + " · ", drawn.Heading);
        }
        // Signed a read but not marked (KIFF can't say yet whether a call hands out access, or some calls do): it reads already,
        // so "It only reads" isn't offered again, and its why never says the person can say so.
        foreach (var (g, why) in new (string, string?)[]
        {
            (Signed.Replace("\"gate\":\"limits\",\"gate_from\":\"person_read\"", "\"gate\":\"unknown\""), "may_do.kind.unknown_why_hands_out"),
            (Signed.Replace("\"gate\":\"limits\",\"gate_from\":\"person_read\"", "\"gate\":\"asks\",\"gate_why\":\"access\",\"gate_else\":\"limits\""), null),
        })
        {
            var row = Assert.Single(ToolKinds.Rows(Cards(g)));
            Assert.False(row.SaysReads, g);
            var line = Assert.Single(ToolKinds.Lines(En, [row], "Stripe", None)!.Groups).Rows.Single();
            Assert.Null(line.SayReads);
            Assert.Equal(why is null ? null : En.Get(why, ("app", "Stripe")), line.Why);
        }
    }

    /// <summary>
    /// The shared vector (tafs <c>vectors/card-gate.json</c>, one case for each combination KIFF's gate can take at kiff/cloud
    /// <c>card_gate.go</c>), the same on every app: each grant's row draws the rule KIFF serves, inside <c>rule_when</c> with
    /// KIFF's own words when it holds only for some values, the access lines under it in order, and the not-known why.
    /// </summary>
    [Fact]
    public void Every_case_of_the_shared_gate_vector_draws_as_it_says()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "card-gate.json")));
        var cases = doc.RootElement.GetProperty("cases").EnumerateArray().ToList();
        Assert.True(cases.Count >= 30, "the vector holds every case");
        string Word(string key, string? rule = null) =>
            key == "may_do.kind.access_else" ? En.Get(key, ("rule", Word(rule!))) : En.Get(key, ("app", "Stripe"));
        foreach (var c in cases)
        {
            var name = c.GetProperty("name").GetString()!;
            var grant = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(c.GetProperty("grant").GetRawText())!;
            grant["action"] = JsonDocument.Parse("\"t\"").RootElement.Clone();
            var row = Assert.Single(ToolKinds.Rows(Cards(JsonSerializer.Serialize(grant))));
            var rule = Word(c.GetProperty("rule").GetString()!);
            var expected = c.GetProperty("rule_when").GetBoolean()
                ? En.Get("may_do.kind.rule_when", ("rule", rule), ("when", grant["gate_when"].GetString()!))
                : rule;
            Assert.True(expected == ToolKinds.Rule(En, row), $"{name}: rule");
            var lines = c.GetProperty("lines").EnumerateArray()
                .Select(l => Word(l.GetProperty("key").GetString()!, l.TryGetProperty("rule", out var r) ? r.GetString() : null)).ToList();
            Assert.True(lines.SequenceEqual(ToolKinds.AccessLines(En, row)), $"{name}: lines");
            // The why as the section draws it, under the row's not-known mark; none for a row with no such mark.
            var why = c.GetProperty("why").ValueKind == JsonValueKind.Null ? null : Word(c.GetProperty("why").GetString()!);
            var line = ToolKinds.Lines(En, [row], "Stripe", None)!.Groups.Single().Rows.Single();
            Assert.True(why == (line.Mark == En.Get("may_do.kind.unknown") ? line.Why : null), $"{name}: why");
            Assert.True(ToolKinds.Lines(En, [row], "Stripe", None)!.Groups.Single().Lines.SequenceEqual(lines), $"{name}: the section's lines");
            // The row's own mark and the "It only reads" offer, where the case names them.
            var said = En.Get("may_do.kind.you_said_reads");
            if (c.TryGetProperty("mark", out var mark))
            {
                var want = mark.ValueKind == JsonValueKind.Null ? null : En.Get(mark.GetString()!);
                Assert.True(want == (line.Mark == said ? line.Mark : null), $"{name}: mark");
            }
            if (c.TryGetProperty("group", out var groupKey))
            {
                var heading = ToolKinds.Lines(En, [row], "Stripe", None)!.Groups.Single().Heading;
                Assert.True(heading.StartsWith(En.Get(groupKey.GetString()!) + " · "), $"{name}: group");
            }
            if (c.TryGetProperty("offers_read", out var offers))
                Assert.True(offers.GetBoolean() == (line.SayReads is not null), $"{name}: offers_read");
        }
    }

    /// <summary>Windows keeps no copy of KIFF's rule: nothing here works out a gate from a grant's openings or the Card's counts.</summary>
    [Fact]
    public void No_gate_is_worked_out_on_this_pc()
    {
        var src = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.Core", "Approvals", "ToolKinds.cs"));
        Assert.DoesNotContain(".Opens", src);
        Assert.DoesNotContain("Aggregates", src);
        Assert.Contains("? GateOf(g.Gate) : Gate.Missing", src);
    }

    /// <summary>A tool with no title is said in words, with nothing of the name that KIFF gives it left as it is; one with a title is said by it.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("\"  \"")]
    public void A_tool_with_no_title_is_said_in_words(string title)
    {
        var rows = ToolKinds.Rows(Cards($$"""{"action":"outlook_query_emails","title":{{title}},"tool_class":"read"},{"action":"create_refund","title":"Refund a payment","tool_class":"write"}"""));
        Assert.DoesNotContain("_", rows[0].Title);
        Assert.Equal(Tafs.Core.Record.KiffActivity.Name("outlook_query_emails", null), rows[0].Title);
        Assert.Equal(("outlook_query_emails", "Refund a payment"), (rows[0].Action, rows[1].Title));
    }
}
