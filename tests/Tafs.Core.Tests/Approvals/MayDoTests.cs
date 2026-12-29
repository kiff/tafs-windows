using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Approvals;

/// <summary>
/// What the Card being approved may do, by category, in KIFF's words (design/card-lines.md, the Apple frames), as the iPhone's
/// CardLinesTests and Linux's: the four groups in order, each line as served with its category's name, read whole or not at all,
/// and only the draft as shown: with picks, KIFF's preview once it's read, never the unpicked draft's in its place.
/// </summary>
[Part("approvals")]
public class MayDoTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly IReadOnlyDictionary<string, ToolKind> None = new Dictionary<string, ToolKind>();

    /// <summary>Served out of the approval's order, with a line of a category KIFF adds later.</summary>
    const string Lines = """
        [{"group":"cant","category":"send","words":"Can't write to anyone: it has no tool for it"},
         {"group":"asks_first","category":"unclear","words":"Anything it can't read clearly asks you first"},
         {"group":"goes_ahead","category":"money","words":"\u202eRefunds a payment, up to €40 each"},
         {"group":"goes_ahead","category":"read","words":"Looks up the payments the job needs"},
         {"group":"asks_first","category":"teleport","words":"Moves things it hasn't named"}]
        """;

    static AgentDraft Draft(string? lines, string version = "v2")
    {
        var more = lines is null ? "" : $",\"category_lines\":{lines}";
        return KiffDrafts.Read(JsonDocument.Parse($$$"""
            {"id":"drf_1","agent_id":"a","status":"draft","version":"{{{version}}}","cards":[{"id":"crd_1","lines":["Refund a payment: up to €5 each"],"grants":[
              {"action":"details","title":"API details","tool_class":"irreversible","kind_choices":["read","irreversible","delete"],"kind_floor":"read","kind_unknown":true},
              {"action":"refund","title":"Refund a payment","tool_class":"money","kind_choices":["money"]}]}]{{{more}}}}
            """).RootElement.Clone())!;
    }

    [Fact]
    public void The_card_says_what_it_may_do_by_category_in_kiffs_words()
    {
        var d = Draft(Lines);
        Assert.Equal(["Refund a payment: up to €5 each"], d.CardLines.SelectMany(l => l));
        var m = MayDo.Drawn(En, d, new KindPicks(), next: false)!;
        Assert.Equal("What this taf may do", m.Heading);
        Assert.Equal(["Goes ahead", "Asks you first", "Can't"], m.Groups.Select(g => g.Title));
        var goes = m.Groups[0].Lines;
        Assert.Equal("Refunds a payment, up to €40 each", goes[0].Words);
        var asks = m.Groups[1].Lines;
        Assert.Equal("teleport", asks[1].Category);
        Assert.Single(m.Groups[2].Lines);
        Assert.Equal(MayDoGroup.Cant, m.Groups[2].Group);
        Assert.Equal(En.Get("may_do.one_approval"), m.OneApproval);
        // What each line belongs to is one tap away, once each; "unclear", and a category KIFF adds later, name nothing.
        Assert.Equal(["Money", "Read or navigate, results pages included", En.Get("card.category.send")], m.Details);
    }

    /// <summary>
    /// A Card in Dutch on a PC in English is Dutch to its headings and its categories' names, as KIFF words them beside each line. Attack: half of it
    /// stands in the PC's language, so its person signs in two; or a heading whose words draw nothing leaves the group with none.
    /// </summary>
    [Fact]
    public void A_cards_headings_and_names_are_in_its_own_language()
    {
        var m = MayDo.Drawn(En, Draft("""
            [{"group":"goes_ahead","group_words":"Gaat door","category":"read","category_words":"Lezen","words":"De e-mails van gisteren opvragen"},
             {"group":"asks_first","group_words":"\u202e","category":"money","words":"Een terugbetaling boven €50"},
             {"group":"cant","group_words":"Kan niet","category":"closed","category_words":"Gesloten","words":"Het kan niets versturen"}]
            """), new KindPicks(), next: false)!;
        Assert.Equal(["Gaat door", "Asks you first", "Kan niet"], m.Groups.Select(g => g.Title));
        Assert.Equal(["Lezen", "Money"], m.Details);
    }

    /// <summary>
    /// The shorter card, as KIFF serves it for a taf that only reads: the step it can't tell is folded, on the same card and word for
    /// word. Attack: a line goes under Details that KIFF never marked, or one that it did mark is nowhere.
    /// </summary>
    [Fact]
    public void A_line_kiff_folds_is_under_details_word_for_word_and_no_other()
    {
        const string unclear = "If it can't tell what a step would do, it doesn't do it.";
        string Served(string mark) => $$"""
            [{"group":"goes_ahead","category":"read","words":"Read in Outlook: goes ahead"},
             {"group":"cant","category":"unclear","words":"{{unclear}}"{{mark}}},
             {"group":"cant","category":"closed","words":"It can't send, change or share anything."}]
            """;
        var m = MayDo.Drawn(En, Draft(Served(",\"folded\":true")), new KindPicks(), next: false)!;
        Assert.Equal(["Read in Outlook: goes ahead", "It can't send, change or share anything."], m.Groups.SelectMany(g => g.Lines).Select(l => l.Words));
        Assert.Equal([unclear, "Read or navigate, results pages included"], m.Details);
        // Unmarked, or marked with anything but true: in sight, as an older app draws it.
        foreach (var mark in new[] { "", ",\"folded\":false", ",\"folded\":\"true\"", ",\"folded\":1", ",\"folded\":null" })
        {
            m = MayDo.Drawn(En, Draft(Served(mark)), new KindPicks(), next: false)!;
            Assert.Contains(unclear, m.Groups.SelectMany(g => g.Lines).Select(l => l.Words));
            Assert.DoesNotContain(unclear, m.Details);
        }
        // KIFF's own answer, as its test writes it: each of its lines is there once, and the one it folds is the first under Details.
        var served = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("kiff-agent-draft-from-hold.json"))).RootElement.GetProperty("answer");
        var draft = KiffDrafts.Read(served)!;
        var folded = draft.MayDoLines.Where(l => l.Folded).Select(l => l.Words).ToList();
        Assert.Equal([unclear], folded);
        m = MayDo.Drawn(En, draft, new KindPicks(), next: false)!;
        Assert.Equal(folded, m.Details.Take(1));
        Assert.Equal(draft.MayDoLines.Select(l => l.Words).Order(), m.Groups.SelectMany(g => g.Lines).Select(l => l.Words).Concat(folded).Order());
        // Every line that was served is drawn once, above or under Details; and never a card with nothing in sight.
        m = MayDo.Drawn(En, Draft($$"""[{"group":"cant","category":"unclear","words":"{{unclear}}","folded":true}]"""), new KindPicks(), next: false)!;
        Assert.Equal(unclear, m.Groups.Single().Lines.Single().Words);
        Assert.Empty(m.Details);
        string Source(string f) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", f)).ReplaceLineEndings("\n");
        Assert.Contains("foreach (var line in m.Details) lines.Children.Add(Words(line, 13, \"TafsSoftText\"));", Source("MayDoView.cs"));
        // Beside the open card, its lines aren't said twice.
        Assert.Contains("foreach (var line in !card.Signed ? [] : card.Lines.Count > 0", Source("CoachPanel.Shape.cs"));
    }

    /// <summary>A kind of line KIFF adds later is drawn as it's worded, where it's served: it takes no other line away, and no Approve with it.</summary>
    [Fact]
    public void A_line_of_a_kind_nobody_here_knows_is_drawn_with_the_others()
    {
        const string more = "Lets refund charge go by itself: €200 in total a day";
        var m = MayDo.Drawn(En, Draft($$"""[{"group":"goes_ahead","category":"nobody_knows","words":"{{more}}"},{"group":"cant","category":"no_longer","words":"No longer: list files"}]"""), new KindPicks(), next: false)!;
        Assert.Equal([more, "No longer: list files"], m.Groups.SelectMany(g => g.Lines).Select(l => l.Words));
        Assert.Empty(m.Details);
    }

    /// <summary>
    /// A Card that buys, its terms listed beside its line. Attack: an app cuts the line at the dot an address holds; a figure stands under
    /// Details; terms that say less than the line that's signed are drawn in its place.
    /// </summary>
    [Fact]
    public void A_buying_lines_terms_are_drawn_one_by_one_and_only_as_the_line_says_them()
    {
        const string buys = "Buys by itself up to €30.00 each", fills = "to buy, it fills in and clicks on the shop's pages by itself",
            week = "at most €100.00 in any 7 days", to = "delivers only to Test Buyer · 2nd floor, 1 Rue de Test, 75001 Paris, FR";
        var line = string.Join(" · ", buys, fills, week, to);
        string Term(string words, string more = "", string? kind = null) => $$"""{"kind":"{{kind ?? (words == fills ? "fills_in" : "buys")}}","words":"{{words}}"{{more}}}""";
        MayDoShown Drawn(string terms) => MayDo.Drawn(En, Draft($$"""[{"group":"goes_ahead","category":"money","words":"{{line}}"{{terms}}}]"""), new KindPicks(), next: false)!;
        const string folded = ",\"folded\":true";

        var m = Drawn($",\"terms\":[{Term(buys)},{Term(fills, folded)},{Term(week)},{Term(to)}]");
        Assert.Equal([buys, week, to], m.Groups.Single().Lines.Single().Parts);
        Assert.Equal([fills, "Money"], m.Details);
        Assert.Equal(line, m.Groups.Single().Lines.Single().Words);

        // One left out, changed, out of order, or that doesn't read; no list: the line whole, and nothing of it folded.
        foreach (var terms in new[]
        {
            "", ",\"terms\":[]", ",\"terms\":\"no\"", $",\"terms\":[{Term(buys)},{Term(fills, folded)},{Term(to)}]",
            $",\"terms\":[{Term(buys)},{Term(fills, folded)},{Term("at most €900.00 in any 7 days")},{Term(to)}]",
            $",\"terms\":[{Term(fills, folded)},{Term(buys)},{Term(week)},{Term(to)}]",
            $",\"terms\":[{Term(buys)},{Term(fills, folded)},7,{Term(to)}]",
        })
        {
            m = Drawn(terms);
            Assert.Equal([line], m.Groups.Single().Lines.Single().Parts);
            Assert.Equal(["Money"], m.Details);
        }
        // Whatever is marked, only how it buys folds: every other kind, and one this app doesn't know, stays in sight.
        foreach (var kind in new[] { "buys", "ways", "limit", "asks", "refused", "shops", "delivers", "order_for", "new_kind" })
        {
            m = Drawn($",\"terms\":[{Term(buys, folded, kind)},{Term(fills, folded)},{Term(week, folded, kind)},{Term(to, folded, kind)}]");
            Assert.Equal([buys, week, to], m.Groups.Single().Lines.Single().Parts);
            Assert.Equal([fills, "Money"], m.Details);
        }
        // Only KIFF's own true folds a term.
        m = Drawn($",\"terms\":[{Term(buys)},{Term(fills, ",\"folded\":\"true\"")},{Term(week)},{Term(to)}]");
        Assert.Equal([buys, fills, week, to], m.Groups.Single().Lines.Single().Parts);
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MayDoView.cs"));
        Assert.Contains("foreach (var part in line.Parts) said.Children.Add(Words(part, 14, \"TafsInkText\"));", panel);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("[]")]
    [InlineData("\"Goes ahead\"")]
    [InlineData("""{"group":"maybe","category":"read","words":"Not a group"}""")]
    [InlineData("""{"group":"cant","category":"send","words":"  "}""")]
    [InlineData("""{"group":"cant","category":" ","words":"No category"}""")]
    [InlineData("""{"group":"cant","words":"No category"}""")]
    [InlineData("""{"group":"cant","category":"send","words":"\u202e\u2066"}""")]
    [InlineData("""{"group":"cant","category":"send","words":7}""")]
    [InlineData("\"Can't send\"")]
    public void One_line_that_doesnt_read_and_none_is_kept_and_the_draft_still_reads(string? bad)
    {
        // A whole value, or one line added to lines that read: never a list with a permission missing.
        var lines = bad is null || !bad.StartsWith('{') && bad != "\"Can't send\"" ? bad : Lines.TrimEnd().TrimEnd(']') + "," + bad + "]";
        var d = Draft(lines);
        Assert.Empty(d.MayDoLines);
        Assert.Null(MayDo.Drawn(En, d, new KindPicks(), next: false));
        Assert.Equal(["Refund a payment: up to €5 each"], d.CardLines.SelectMany(l => l));
    }

    [Fact]
    public void With_picks_the_lines_drawn_are_the_previews_own()
    {
        var d = Draft(Lines);
        var kept = new KindPicks();
        Assert.True(kept.SayReads(d, "details"));
        var key = ToolKinds.PickKey(d);
        // Picks made and KIFF's preview for them not read yet: the draft as drafted, as its Cards' lines are (Approve reads the
        // preview again instead of signing).
        Assert.Null(kept.PreviewOf(d));
        Assert.Equal(3, MayDo.Drawn(En, d, kept, next: false)!.Groups.Count);
        // KIFF's preview for these picks, with no lines: drawn from its Cards, never the unpicked draft's lines.
        kept.TookPreview(key, kept.For(d), kept.Seq, Draft(null), null, "changed");
        Assert.NotNull(kept.PreviewOf(d));
        Assert.Null(MayDo.Drawn(En, d, kept, next: false));
        // A preview with its own lines: those.
        kept.TookPreview(key, kept.For(d), kept.Seq, Draft("""[{"group":"goes_ahead","category":"read","words":"Reads the API details"}]"""), null, "changed");
        var m = MayDo.Drawn(En, d, kept, next: false)!;
        Assert.Equal("Reads the API details", m.Groups.Single().Lines.Single().Words);
        // The Card approved next is the draft as KIFF sent it.
        Assert.Equal(3, MayDo.Drawn(En, d, kept, next: true)!.Groups.Count);
    }

    /// <summary>"One approval" is said of the approval that signs the Card: never on the connection's, whose Card is approved next.</summary>
    [Fact]
    public void One_approval_is_said_only_where_the_card_is_signed()
    {
        var d = Draft(Lines);
        Assert.Equal(En.Get("may_do.one_approval"), MayDo.Drawn(En, d, new KindPicks(), next: false)!.OneApproval);
        Assert.Null(MayDo.Drawn(En, d, new KindPicks(), next: true)!.OneApproval);
    }

    [Fact]
    public void Every_shipped_language_has_the_titles_and_the_names()
    {
        foreach (var language in WordBook.Shipped(SharedFiles.Strings))
        {
            var w = WordBook.Load(SharedFiles.Strings, language);
            var m = MayDo.Shown(w, Draft(Lines).MayDoLines)!;
            Assert.All(m.Groups, g => Assert.NotEmpty(g.Title));
            Assert.NotEmpty(m.Heading);
            Assert.NotEmpty(m.OneApproval!);
            Assert.Equal(3, m.Details.Count);
            Assert.All(m.Details, Assert.NotEmpty);
        }
    }

    /// <summary>KIFF serves a draft's lines as <c>category_lines</c>; a top-level <c>lines</c> is no longer read, so it can't stand in for them.</summary>
    [Fact]
    public void A_drafts_lines_are_read_from_category_lines_only()
    {
        const string line = "[{\"group\":\"goes_ahead\",\"category\":\"read\",\"words\":\"Looks up the payments\"}]";
        IReadOnlyList<MayDoLine> Of(string key) =>
            MayDo.Read(JsonDocument.Parse("{\"id\":\"d\",\"" + key + "\":" + line + "}").RootElement);
        Assert.Equal("Looks up the payments", Assert.Single(Of("category_lines")).Words);
        Assert.Empty(Of("lines"));
        // A line whose words draw nothing is no line, so none are kept (table B, B2g/B2h).
        var unseen = MayDo.Read(JsonDocument.Parse("{\"id\":\"d\",\"category_lines\":[{\"group\":\"goes_ahead\",\"category\":\"read\",\"words\":\"\\u200B\"}]}").RootElement);
        Assert.Empty(unseen);
    }

    /// <summary>
    /// Attack: a figure its person said is on the Card and not on the screen, since its line is of a kind the app doesn't draw. On KIFF's own
    /// answer: each line of a limit stands in sight, word for word, above the yes, and none under Details.
    /// </summary>
    [Fact]
    public void Every_figure_of_KIFFs_own_answer_stands_above_the_yes()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "contracts", "kiff-agent-draft-from-hold.json")));
        var draft = KiffDrafts.Read(file.RootElement.GetProperty("answer").Clone())!;
        var figures = file.RootElement.GetProperty("answer").GetProperty("category_lines").EnumerateArray()
            .Where(l => l.GetProperty("category").GetString() == "limit").Select(l => l.GetProperty("words").GetString()!).ToList();
        Assert.Equal(3, figures.Count(f => f.Contains('€')));

        var m = MayDo.Drawn(En, draft, new KindPicks(), next: false)!;
        var sight = m.Groups.SelectMany(g => g.Lines).SelectMany(l => l.Parts).ToList();
        Assert.All(figures, f => Assert.Contains(f, sight));
        Assert.Empty(figures.Intersect(m.Details));
    }
}
