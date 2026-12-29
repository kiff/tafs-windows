using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>A taf's Card tab from KIFF's own lines for its Cards in force: what asks first, what's left, what goes ahead, what it can't.</summary>
[Part("record")]
public class CardsInForceTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CardTab? Read(string answer) => CardsInForce.Read(En, JsonDocument.Parse(answer).RootElement);

    static string Line(string group, string category, string words, string more = "") => $$"""{"group":"{{group}}","category":"{{category}}","words":"{{words}}"{{more}}}""";

    static CardTab Tab(string more, params string[] lines) => Read($$"""{"agent":"rae","cards":1,"category_lines":[{{string.Join(",", lines)}}]{{more}}}""")!;

    static readonly string[] Refunds =
    [
        Line("goes_ahead", "money", "Refunds a payment, up to €204 each and €408 a day"), Line("goes_ahead", "read", "Looks up the payments and customers the job needs"),
        Line("asks_first", "money", "A refund over €204, or past €408 in a day"), Line("asks_first", "limit", "If you don't answer within 1 day, nothing is done."),
        Line("cant", "send", "Can't write to anyone"),
    ];

    [Fact]
    public void What_asks_stands_large_and_its_terms_small()
    {
        var tab = Tab("", Refunds);
        var asks = Assert.Single(tab.Asks);
        Assert.Equal(("Asks you first", "A refund over €204, or past €408 in a day"), (asks.Heading, Assert.Single(asks.Lines)));
        Assert.Equal(["If you don't answer within 1 day, nothing is done."], tab.Terms);
        Assert.Equal(["Refunds a payment, up to €204 each and €408 a day", "Looks up the payments and customers the job needs"], tab.Ahead!.Lines);
        Assert.Equal(["Can't write to anyone"], tab.Cant!.Lines);
        Assert.Empty(tab.More);
        Assert.Null(tab.Nothing);
    }

    /// <summary>Where a Card's own terms are all that asks, they're what's said, and never the small print of nothing.</summary>
    [Fact]
    public void Terms_alone_are_what_asks()
    {
        var tab = Tab("", Line("goes_ahead", "send", "Answers a customer by email"), Line("asks_first", "limit", "More than 20 emails to customers in a day"));
        Assert.Equal(["More than 20 emails to customers in a day"], Assert.Single(tab.Asks).Lines);
        Assert.Empty(tab.Terms);
    }

    /// <summary>What's handed to its person stands in the band too, under its own heading.</summary>
    [Fact]
    public void What_is_handed_over_stands_in_the_band() =>
        Assert.Equal(["Asks you first", "Hands to you"], Tab("", Line("hands_to_you", "identity", "Signing in"), Line("asks_first", "send", "Sending")).Asks.Select(a => a.Heading));

    /// <summary>The heading is in the Card's language, as its lines are, whatever this PC's is.</summary>
    [Fact]
    public void A_card_is_read_in_one_language() => Assert.Equal("Vous demande d'abord",
        Tab("", Line("asks_first", "change", "Ajouter un événement à votre agenda", ",\"group_words\":\"Vous demande d'abord\"")).Asks[0].Heading);

    /// <summary>Attack: with no line that asks, the tab says by itself that nothing does. Only KIFF says so.</summary>
    [Fact]
    public void Only_kiff_says_that_nothing_asks()
    {
        var reads = Line("goes_ahead", "read", "Lists the emails you got yesterday");
        Assert.Null(Tab("", reads).Nothing);
        Assert.Equal("Nothing asks you first.", Tab(",\"asks_none\":\"Nothing asks you first.\"", reads).Nothing);
        // One word that nothing does, beside a line that asks, is KIFF's to mend and never shown.
        Assert.Null(Tab(",\"asks_none\":\"Nothing asks you first.\"", Refunds).Nothing);
    }

    /// <summary>That it only reads is as true of a taf that asks, so it stands by itself, and never stands in for "nothing asks".</summary>
    [Fact]
    public void That_it_only_reads_stands_by_itself()
    {
        const string reads = ",\"only_reads\":\"In its apps it only reads.\"";
        var alone = Tab(reads, Line("goes_ahead", "read", "Lists the emails you got yesterday"));
        Assert.Equal((null, "In its apps it only reads."), (alone.Nothing, alone.OnlyReads));
        Assert.Equal("In its apps it only reads.", Tab(reads, Line("asks_first", "read", "Reading more than 20 emails in a day")).OnlyReads);
        Assert.Null(Tab("", Refunds).OnlyReads);
    }

    /// <summary>
    /// Most tafs that only read: KIFF's own stop is on the Card, and its two lines stand under "Asks you first" (kiff/cloud's
    /// TestACardAsItsIssuedSaysWhatAsks). Attack: "If it ever runs far more than usual in a day" is drawn large, as what its person set.
    /// </summary>
    [Fact]
    public void Kiffs_own_stop_is_the_small_print_under_its_sentence()
    {
        const string says = "Nothing asks you first, unless it runs far more than usual in a day.";
        string[] stop = ["If it ever runs far more than usual in a day, KIFF asks you first.", "If you don't answer within 10 minutes, nothing is done."];
        var tab = Tab($",\"asks_none\":\"{says}\"", Line("goes_ahead", "read", "Lists the emails you got yesterday"), Line("asks_first", "limit", stop[0]), Line("asks_first", "limit", stop[1]));
        Assert.Equal((0, says), (tab.Asks.Count, tab.Nothing));
        Assert.Equal(stop, tab.Terms);
    }

    /// <summary>A meter only for a limit that KIFF read and worded; any other draws nothing, and never a full or an empty one.</summary>
    [Theory]
    [InlineData("""{"status":"ok","limit":40800,"remaining":27800,"left_words":"€278 of €408 left today"}""", "€278 of €408 left today 68")]
    [InlineData("""{"status":"ok","limit":20,"remaining":0,"left_words":"0 of 20 left today"}""", "0 of 20 left today 0")]
    [InlineData("""{"status":"ok","limit":20,"remaining":14}""", null)]
    [InlineData("""{"status":"unavailable","limit":20,"left_words":"14 of 20 left today"}""", null)]
    [InlineData("""{"status":"per_item","limit":1,"remaining":1,"left_words":"1 of 1 left"}""", null)]
    [InlineData("""{"status":"ok","limit":0,"remaining":0,"left_words":"0 of 0 left"}""", null)]
    [InlineData("""{"status":"ok","limit":20,"remaining":21,"left_words":"21 of 20 left"}""", null)]
    [InlineData("""{"status":"ok","limit":20,"left_words":"left"}""", null)]
    public void A_limit_says_what_is_left_only_where_kiff_does(string limit, string? drawn) =>
        Assert.Equal(drawn, Tab($",\"limits\":[{limit}]", Refunds).Limits.Select(l => $"{l.Words} {l.Part * 100:0}").SingleOrDefault());

    /// <summary>Attack: a Card that's over, which Home lists too, gives the tab an end that's behind it, or terms that hold no more.</summary>
    [Fact]
    public void Only_the_cards_in_force_give_their_end_and_their_terms()
    {
        Assert.Contains("cards.Where(card => card.Active).Select(card => card.Expires)", Tafs.Core.Tests.Ci.RepoFiles.Read("src/Tafs.App/TafPage.CardTab.cs"));
        Assert.Contains("foreach (var card in inForce) AddCardNotes(card, inForce.Count > 1);", Tafs.Core.Tests.Ci.RepoFiles.Read("src/Tafs.App/TafPage.xaml.cs"));
    }

    /// <summary>
    /// "Halt it any time below." stands only where nothing asks, over Halt's own row, and goes once that row reads that the taf is halted. A
    /// sentence for lines that weren't read isn't one that nothing asks.
    /// </summary>
    [Fact]
    public void What_still_stops_it_is_said_only_over_the_row_that_does()
    {
        var tab = Tafs.Core.Tests.Ci.RepoFiles.Read("src/Tafs.App/TafPage.CardTab.cs");
        Assert.Contains("haltAnyTime = c.Nothing is not null && opening?.Halt is not null && !revoked ?", tab);
        Assert.Contains("CardBand(new CardTab([], [said], null, null, [], null, [], null))", tab);
        Assert.Matches(@"State != Tafs\.Core\.Taf\.HaltState\.Running\)\s*\{[^}]*haltAnyTime is \{ \} said\) said\.Visibility = Visibility\.Collapsed;", Tafs.Core.Tests.Ci.RepoFiles.Read("src/Tafs.App/TafPage.xaml.cs"));
    }

    /// <summary>Two limits on one taf each say what they're of, in the Card's own line.</summary>
    [Fact]
    public void A_limit_says_what_it_is_of() => Assert.Equal(["Refunds, up to €50 each", null], Tab("""
        ,"limits":[{"status":"ok","limit":20000,"remaining":12000,"left_words":"€120 of €200 left","of_words":"Refunds, up to €50 each"},
                   {"status":"ok","limit":20,"remaining":14,"left_words":"14 of 20 left today"}]
        """, Refunds).Limits.Select(l => l.Of));

    /// <summary>Where KIFF couldn't read or word the lines, its sentence stands above the Cards as signed; a sentence with no such state is none.</summary>
    [Theory]
    [InlineData("""{"unread":"not_read","unread_words":"What it may do can't be read just now. Try again in a moment."}""", "What it may do can't be read just now. Try again in a moment.")]
    [InlineData("""{"unread":"not_read"}""", null)]
    [InlineData("""{"unread_words":"What it may do can't be read just now."}""", null)]
    [InlineData("[]", null)]
    public void Lines_that_could_not_be_read_say_so(string answer, string? said) => Assert.Equal(said, CardsInForce.Unread(JsonDocument.Parse(answer).RootElement));

    /// <summary>Four lines, then the rest one tap away; five are all shown, since "1 more" takes the room of the one it hides.</summary>
    [Theory]
    [InlineData(4, 4, 0)]
    [InlineData(5, 5, 0)]
    [InlineData(6, 4, 2)]
    [InlineData(10, 4, 6)]
    public void What_goes_ahead_shows_four_lines_and_folds_the_rest(int lines, int sight, int more)
    {
        var tab = Tab("", Enumerable.Range(1, lines).Select(i => Line("goes_ahead", "read", "Reads " + i)).ToArray());
        Assert.Equal((sight, more), (tab.Ahead!.Lines.Count, tab.More.Count));
        Assert.Equal(Enumerable.Range(1, lines).Select(i => "Reads " + i), tab.Ahead.Lines.Concat(tab.More));
    }

    /// <summary>What KIFF folds is one tap away, under its own group's name: a tool that asks never reads as one that goes ahead.</summary>
    [Fact]
    public void What_kiff_folds_keeps_its_group()
    {
        var tab = Tab("", Line("goes_ahead", "read", "Looks things up"), Line("goes_ahead", "tools", "List emails, Read an email", ",\"folded\":true"),
            Line("asks_first", "send", "Sending"), Line("asks_first", "tools", "Send an email", ",\"folded\":true"));
        Assert.Equal(["List emails, Read an email", "Asks you first: Send an email"], tab.More);
    }

    /// <summary>Each way there's no answer to draw: the Cards stand as before, and nothing is left out in silence.</summary>
    [Theory]
    [InlineData("""{"agent":"rae","cards":1,"unread":"not_read"}""")]
    [InlineData("""{"agent":"rae","cards":1,"unread":"not_worded","category_lines":[{"group":"goes_ahead","category":"read","words":"Reads"}]}""")]
    [InlineData("""{"agent":"rae","cards":0}""")]
    [InlineData("""{"error":"not found"}""")]
    [InlineData("""{"category_lines":[{"group":"goes_ahead","category":"read","words":"Reads"},{"group":"sometimes","category":"send","words":"Sends"}]}""")]
    [InlineData("""{"category_lines":[{"group":"goes_ahead","category":"read","words":"Reads"},{"group":"asks_first","category":"send","words":" "}]}""")]
    [InlineData("[]")]
    public void With_no_whole_answer_there_is_no_tab(string answer) => Assert.Null(Read(answer));

    [Fact]
    public void It_asks_for_what_is_left_too() => Assert.Equal("/v1/me/agents/taf%2Frae/card-lines?include=use", CardsInForce.Path("taf/rae"));
}
