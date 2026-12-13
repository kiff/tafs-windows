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

    [Fact]
    public void Rows_come_from_kiffs_classes_in_the_cards_order()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"stripe_list_charges","title":"Look up payments","tool_class":"read","kind_known":true},
            {"action":"gmail_add_label","title":"Add a label","tool_class":"delete","kind_floor":"irreversible"},
            {"action":"stripe_api_details","tool_class":"irreversible","kind_floor":"read","kind_unknown":true},
            {"action":"stripe_get_balance","tool_class":"irreversible","kind_floor":"read"},
            {"action":"stripe_create_refund","title":"Refund a payment","tool_class":"money"},
            {"action":"no_class_here","title":"Not drawn"}
            """));
        Assert.Equal(["stripe_list_charges", "gmail_add_label", "stripe_api_details", "stripe_get_balance", "stripe_create_refund"],
            rows.Select(r => r.Action));
        Assert.Equal(Sureness.Known, rows[0].Sureness);
        Assert.Equal(Sureness.Guessed, rows[1].Sureness);
        Assert.Equal(Sureness.Unknown, rows[2].Sureness);
        // On a read floor: it only reads, or its class and stricter, never a change.
        Assert.Equal([ToolKind.Read, ToolKind.Irreversible, ToolKind.Delete], rows[2].Choices);
        Assert.Equal("stripe_api_details", rows[2].Title);
        // "Not known" is KIFF's own mark (kind_unknown), never worked out here from a read floor: that's a guess.
        Assert.Equal(Sureness.Guessed, rows[3].Sureness);
        Assert.Equal([ToolKind.Money], rows[4].Choices);
        Assert.Equal(Sureness.Unmarked, rows[4].Sureness);
    }

    [Fact]
    public void A_grants_own_kind_wins_and_the_groups_go_reads_first_money_last()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"refund","tool_class":"money"},{"action":"label","tool_class":"delete","kind":"write","kind_floor":"write"},
            {"action":"read","tool_class":"read"}
            """));
        Assert.Equal(ToolKind.Write, rows.Single(r => r.Action == "label").Kind);
        Assert.Equal([ToolKind.Read, ToolKind.Write, ToolKind.Money], ToolKinds.Groups(rows).Select(g => g.Kind));
    }

    [Fact]
    public void Each_action_once_and_odd_shapes_are_none_and_never_stop_the_draft()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"a","tool_class":"write"},{"action":"a","tool_class":"delete"},{"action":"b","tool_class":7},
            {"action":"c","tool_class":"write","kind_floor":{"x":1},"kind_known":"true","kind_unknown":"true"},{"action":"d","tool_class":"spend"}
            """));
        Assert.Equal(["a", "c"], rows.Select(r => r.Action));
        Assert.Equal(ToolKind.Write, rows[0].ToolClass);
        // A floor of another shape is the class, and known or not known only as a JSON true.
        Assert.Equal(Sureness.Unmarked, rows[1].Sureness);
    }

    [Fact]
    public void The_choices_run_from_the_floor_up_never_into_money()
    {
        Assert.Equal([ToolKind.Irreversible, ToolKind.Delete], ToolKinds.Choices(ToolKind.Irreversible, ToolKind.Delete));
        Assert.Equal([ToolKind.Money], ToolKinds.Choices(ToolKind.Read, ToolKind.Money));
        Assert.DoesNotContain(ToolKind.Write, ToolKinds.Choices(ToolKind.Read, ToolKind.Irreversible));
        Assert.Equal([ToolKind.Read, ToolKind.Write, ToolKind.Irreversible, ToolKind.Delete], ToolKinds.Choices(ToolKind.Read, ToolKind.Read));
        foreach (var floor in Enum.GetValues<ToolKind>())
            foreach (var cls in Enum.GetValues<ToolKind>())
                foreach (var k in ToolKinds.Choices(floor, cls))
                {
                    Assert.True(k >= floor || floor == ToolKind.Read, "never below the floor");
                    Assert.True(k != ToolKind.Money || cls == ToolKind.Money || floor == ToolKind.Money, "never into money");
                }
    }

    [Fact]
    public void A_pick_is_only_a_kind_the_row_offers_and_the_drafted_kind_takes_it_back()
    {
        var rows = ToolKinds.Rows(Cards("""
            {"action":"details","tool_class":"irreversible","kind_floor":"read"},
            {"action":"label","tool_class":"delete","kind_floor":"irreversible"},
            {"action":"refund","tool_class":"money"},{"action":"known","tool_class":"write","kind_known":true}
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
            {"action":"list","title":"Look up payments","tool_class":"read","kind_known":true},
            {"action":"label","title":"Add a label","tool_class":"delete","kind_floor":"irreversible"},
            {"action":"details","title":"API details","tool_class":"irreversible","kind_floor":"read","kind_unknown":true},
            {"action":"export","title":"Export a report","tool_class":"irreversible","kind_unknown":true},
            {"action":"refund","title":"Refund a payment","tool_class":"money"}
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
            Assert.False(string.IsNullOrWhiteSpace(ToolKinds.Rule(w, k)));
        }
        Assert.NotNull(ToolKinds.Lines(w, ToolKinds.Rows(Cards("""{"action":"x","tool_class":"irreversible","kind_floor":"read","kind_unknown":true}""")), "Stripe"));
    }

    // Coach's approval draws the section under the Card it signs, never under the one approved next.
    [Fact]
    public void Coachs_approval_draws_it_under_the_card_being_approved()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("if (!next && ToolKinds.Lines(w, ToolKinds.Rows(draft.Cards), ApprovalCard.VendorOrThe(w, grant?.Vendor ?? c.Service)) is { } kinds)", page);
    }

    // With no grant and no service, the "why" lines name "the vendor", as the approval's own line does.
    [Fact]
    public void With_no_vendor_to_name_the_lines_say_the_vendor()
    {
        var vendor = ApprovalCard.VendorOrThe(En, null);
        Assert.Equal(En.Get("coach.the_vendor"), vendor);
        Assert.Equal(ApprovalCard.VendorWords("stripe"), ApprovalCard.VendorOrThe(En, "stripe"));
        var l = ToolKinds.Lines(En, ToolKinds.Rows(Cards("""{"action":"list","tool_class":"read","kind_known":true}""")), vendor)!;
        var why = l.Groups.Single().Rows.Single().Why!;
        Assert.Contains(vendor, why);
        Assert.DoesNotContain("for .", why);
    }

    // Class write, signed irreversible, on a write floor: picks are held to the signed kind.
    [Fact]
    public void A_pick_is_held_to_the_signed_kind_not_the_class()
    {
        var rows = ToolKinds.Rows(Cards("""{"action":"send","tool_class":"write","kind_floor":"write","kind":"irreversible"}"""));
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
            {"action":"gmail_send","tool_class":"write","kind_floor":"write","kind":"read"},
            {"action":"stripe_get_balance","tool_class":"irreversible","kind_floor":"read","kind":"read"}
            """));
        // Below the floor: KIFF refuses it, so it's never drawn as a read.
        Assert.Equal(ToolKind.Write, rows[0].Kind);
        // At the floor: the person's lowered kind stands.
        Assert.Equal(ToolKind.Read, rows[1].Kind);
    }
}
