using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

[Part("approvals")]
public class NeedsYouScreenTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 15, 1, 0, 0, TimeSpan.Zero);
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    static HeldCall Call(TimeSpan left, string? about = null, string? reason = null) =>
        new("Refunds", 0, "Refund order #4502", "€480", "", "Over €150 each", Now + left, [], about, reason);

    [Theory]
    [InlineData(577, "9:37 left")]
    [InlineData(59, "0:59 left")]
    [InlineData(3723, "1:02:03 left")]
    [InlineData(0, "expired")]
    [InlineData(-30, "expired")]
    public void The_countdown_reads_minutes_and_seconds_then_expired(int seconds, string expected) =>
        Assert.Equal(expected, NeedsYouScreen.Left(En, Call(TimeSpan.FromSeconds(seconds)), Now));

    /// <summary>"Nothing is waiting." is a promise: said only of a list that was read, and whose last read went.</summary>
    [Theory]
    [InlineData(true, null, 0, true)]
    [InlineData(true, null, 1, false)]
    [InlineData(false, null, 0, false)]
    [InlineData(false, "It didn't reach the server.", 0, false)]
    [InlineData(true, "It didn't reach the server.", 0, false)]
    public void Nothing_waits_is_said_only_of_a_list_that_was_read(bool read, string? why, int shown, bool said) =>
        Assert.Equal(said, NeedsYouScreen.NothingWaits(new(read, why), shown));

    [Fact]
    public void A_list_that_couldnt_be_read_says_why()
    {
        Assert.Equal("Needs you couldn't be read: It didn't reach the server.", NeedsYouScreen.NotRead(En, new(true, "It didn't reach the server.")));
        Assert.Null(NeedsYouScreen.NotRead(En, new(true)));
        Assert.Null(NeedsYouScreen.NotRead(En, new(false)));
    }

    /// <summary>
    /// Attack: what somebody may do can't be read for once, and they're shown the answers and the alerts of someone who may do it all,
    /// for as long as that read counts.
    /// </summary>
    [Fact]
    public void Rights_that_werent_read_stay_as_they_were_and_are_read_again()
    {
        var window = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("if (Tafs.Core.Account.Rights.Of(answer) is not { } said) return false;", window);
        // One place keeps them, whoever read them: Needs you, "Did this happen?" and Coach.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(window, @"\(rights, meReadAt\) = \(said, DateTimeOffset\.UtcNow\)"));
        Assert.Contains("if (rights.AnswersHolds && App.Sessions.Kept()?.Tenant is { } tenant && alerts.IsOn(tenant))", window);
        // Never read this session: the page says why, for the held calls and for "Did this happen?", and draws no answer.
        Assert.Contains("heldWhy = rights.IsRead ? null : unread ??", window);
        Assert.Contains("unprovenWhy = rights.IsRead ? null : unread ??", window);
        Assert.Contains("return new(rights.IsRead ? rights.AnswersHolds : null, ", window);
        Assert.Equal(new HeldAnswerLines(null, false), NeedsYouScreen.Answers(En, Call(TimeSpan.FromMinutes(5)), mayAnswerHolds: null, managesCards: false, approves: false));
    }

    /// <summary>
    /// Attack: "Did this happen?" can't be read, and "Nothing is waiting." stands over a payment that waits for its person's word; or
    /// the page opens empty before anything was read, which says the same.
    /// </summary>
    [Fact]
    public void Nothing_waits_is_not_said_over_a_payment_nobody_could_read_nor_by_an_empty_page()
    {
        Assert.Equal("Loading…", NeedsYouScreen.Reading(En, new(false)));
        Assert.Null(NeedsYouScreen.Reading(En, new(false, "No answer.")));
        Assert.Null(NeedsYouScreen.Reading(En, new(true)));
        string Source(string file) => string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var window = Source("MainWindow.xaml.cs");
        Assert.Contains("HeldList HeldAsRead => new(heldRead || sampleHeld, heldWhy ?? unprovenWhy);", window);
        Assert.Contains("(unproven, unprovenWhy) = (calls, null); else if (said is null) unprovenWhy = rights.IsRead ? null : unread ?? App.Words.Get(\"error.ours\"); else unprovenWhy = said.Why ?? App.Words.Get(\"error.ours\"); ShowHeld(held);", window);
        Assert.Contains("(heldWhy, unprovenWhy) = (null, null);", window);
        // The line goes by itself once KIFF answers again.
        Assert.Contains("ShowHeld(calls); // KIFF answers again: \"Did this happen?\" is read too, where it couldn't be, and nobody has to press Try again. if (unprovenWhy is not null) _ = ReadUnprovenAsync(reading);", window);
        Assert.Contains("Reading.Text = NeedsYouScreen.Reading(w, list) ?? \"\";", Source("NeedsYouPage.xaml.cs"));
    }

    /// <summary>Both reads that can fail, Home's own and KIFF's, say so on the page, and Try again works before any read went.</summary>
    [Fact]
    public void Each_failed_read_reaches_the_page()
    {
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("HeldNotRead(homeRead);", window, StringComparison.Ordinal);
        Assert.Contains("HeldNotRead(asked);", window, StringComparison.Ordinal);
        Assert.Contains("(cloudRead ?? homeAskedBy) is not { } read", window, StringComparison.Ordinal);
    }

    /// <summary>The countdown's "expired" and the answers giving way turn at the same moment.</summary>
    [Theory]
    [InlineData(1000, false)]
    [InlineData(999, true)]
    [InlineData(500, true)]
    [InlineData(0, true)]
    public void The_countdown_and_the_answers_turn_together(int milliseconds, bool expired)
    {
        var call = Call(TimeSpan.FromMilliseconds(milliseconds));
        var lines = NeedsYouScreen.Card(En, call, Now);
        Assert.Equal(expired, NeedsYouScreen.IsExpired(call, Now));
        Assert.Equal(expired, lines.Left == "expired");
        Assert.Equal(!expired, lines.Answerable);
    }

    [Fact]
    public void While_it_can_be_answered_nothing_is_sent_until_you_approve()
    {
        var lines = NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5)), Now);
        Assert.True(lines.Answerable);
        Assert.Equal("Nothing is sent until you approve.", lines.Footer);
        Assert.Equal(("Refunds", "R", "€480", "Over €150 each"), (lines.Holder, lines.Initial, lines.Amount, lines.Reason));
        Assert.Null(lines.Context);
        Assert.Null(lines.TafSays);
    }

    /// <summary>
    /// The design book's page 3: with no money the summary leads; KIFF's ask has its own band on every held call, a purchase too,
    /// drawn after Details, right above "Nothing is sent" and the answers, and no longer up with the amount.
    /// </summary>
    [Fact]
    public void The_action_leads_without_money_and_the_ask_sits_in_its_band_above_the_answers()
    {
        var money = NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5)), Now);
        Assert.True(money.LeadsWithMoney);
        Assert.False(money.SummaryLeads);
        Assert.True(money.AsksInBand);
        var none = NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5)) with { Amount = null }, Now);
        Assert.False(none.LeadsWithMoney);
        Assert.True(none.SummaryLeads, "no amount: the summary leads");
        var unread = NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5)) with { Amount = null, Moves = new HeldMoves(false, null) }, Now);
        Assert.True(unread.LeadsWithMoney, "KIFF's couldn't-read line stands where the amount would");
        Assert.True(NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5)) with { Purchase = true }, Now).AsksInBand, "a purchase too: no purchase body here says why");
        Assert.False(NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5)) with { Reason = " " }, Now).AsksInBand, "no ask, no band");

        var xaml = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "HeldCallCard.xaml"));
        var details = xaml.IndexOf("<Expander", StringComparison.Ordinal);
        var band = xaml.IndexOf("Shown(Lines.AsksInBand)", StringComparison.Ordinal);
        var footer = xaml.IndexOf("Lines.Footer", StringComparison.Ordinal);
        var answers = xaml.IndexOf("Content=\"{x:Bind Answers}\"", StringComparison.Ordinal);
        Assert.True(details > 0 && details < band && band < footer && footer < answers, "after Details, above the footer and the answers");
        Assert.Equal(1, xaml.Split("Lines.Reason").Length - 1);
        Assert.Contains("Shown(Lines.SummaryLeads)}\"\n                   FontSize=\"22\" FontWeight=\"Bold\"", xaml);
        Assert.DoesNotContain("TextTrimming", xaml);
    }

    [Fact]
    public void Once_it_lapses_KIFF_refused_it_and_there_is_nothing_to_answer()
    {
        var lines = NeedsYouScreen.Card(En, Call(TimeSpan.FromSeconds(-1)), Now);
        Assert.False(lines.Answerable);
        Assert.Equal("Expired. Nobody answered in time, so KIFF refused it and nothing was sent.", lines.Footer);
        Assert.Equal("expired", lines.Left);
    }

    [Fact]
    public void The_taf_s_own_words_sit_under_their_own_heading_and_never_replace_KIFF_s()
    {
        var lines = NeedsYouScreen.Card(En, Call(TimeSpan.FromMinutes(5), about: "Order 1042", reason: "Arrived broken"), Now);
        Assert.Equal("The taf says", lines.TafSays);
        Assert.Equal(("Order 1042", "Arrived broken"), (lines.TafAbout, lines.TafReason));
        Assert.Equal(("Refund order #4502", "€480", "Over €150 each"), (lines.Summary, lines.Amount, lines.Reason));
    }

    [Fact]
    public void In_the_sidebar_and_on_the_Overview_a_held_call_is_one_line_and_its_time()
    {
        var call = NeedsYouScreen.Sample(En, Now)[0] with { ExpiresAt = new DateTimeOffset(2026, 11, 15, 0, 27, 0, TimeSpan.Zero) };
        Assert.Equal(("Deploys: Run migration 0042_orders_index", "Schema migrations: always asks you · answer by 00:27"),
            NeedsYouScreen.SidebarRow(En, call, TimeZoneInfo.Utc, Now));
        Assert.Equal(("Deploys · Run migration 0042_orders_index", "answer by 00:27"), NeedsYouScreen.OverviewRow(En, call, TimeZoneInfo.Utc, Now));
        var paris = TimeZoneInfo.CreateCustomTimeZone("Paris", TimeSpan.FromHours(1), "Paris", "Paris");
        Assert.Equal("answer by 01:27", NeedsYouScreen.AnswerBy(En, call, paris, Now));
        // A call held for days names the day it lapses: a time alone would read as today.
        var later = call with { ExpiresAt = call.ExpiresAt.AddDays(2) };
        Assert.Equal("answer by Tue, Nov 17 00:27", NeedsYouScreen.AnswerBy(En, later, TimeZoneInfo.Utc, Now));
        Assert.Equal("Schema migrations: always asks you · answer by Tue, Nov 17 00:27", NeedsYouScreen.SidebarRow(En, later, TimeZoneInfo.Utc, Now).Line);
    }

    [Fact]
    public void Until_this_PC_approves_the_answers_are_words_and_the_way_to_add_it()
    {
        var gate = NeedsYouScreen.Gate(En, added: false);
        Assert.Contains("Approve on your phone", gate.Lead);
        Assert.Equal("Add this Windows PC", gate.Add);
    }

    [Fact]
    public void The_samples_are_the_iPad_s_three_calls()
    {
        var calls = NeedsYouScreen.Sample(En, Now);
        Assert.Equal(new[] { "Deploys", "Late parcels", "Support replies" }, calls.Select(c => c.Taf));
        Assert.Equal(new[] { 1, 3, 4 }, calls.Select(c => c.TafColor));
        Assert.Equal("Run migration 0042_orders_index", calls[0].Summary);
        Assert.Equal("Schema migrations: always asks you", calls[0].Reason);
        Assert.Equal(("Send a new parcel for order #5098", "Reships: always asks you"), (calls[1].Summary, calls[1].Reason));
        Assert.Equal(("Promise a replacement on ticket #7802", "Promises: always asks you"), (calls[2].Summary, calls[2].Reason));
        Assert.Equal(new[] { "Wait one more day" }, calls[1].NextSteps);
        Assert.Equal(new[] { "Ask for a photo first" }, calls[2].NextSteps);
        // No sample call moves money.
        Assert.All(calls, c => Assert.Null(c.Amount));
        Assert.All(calls, c => Assert.Equal("9:37 left", NeedsYouScreen.Left(En, c, Now)));
    }

    /// <summary>The spaces are the system's own (Windows and ICU pick different no-break spaces), so they're compared as spaces.</summary>
    [Theory]
    [InlineData("en", "€8,400")]
    [InlineData("fr", "8 400 €")]
    public void Euros_are_written_the_language_s_way(string language, string expected)
    {
        var euros = NeedsYouScreen.Euros(WordBook.Load(SharedFiles.Strings, language), 8_400);
        Assert.Equal(expected.Replace(" ", ""), string.Concat(euros.Where(c => !char.IsWhiteSpace(c))));
        Assert.True(expected.Count(c => c == ' ') == euros.Count(char.IsWhiteSpace), $"{language}: {euros}");
    }

    [Fact]
    // CLDR's pt, as the iPad formats it: the symbol first, as in Brazil.
    public void Portuguese_money_is_written_as_CLDR_s_pt() =>
        Assert.StartsWith("€", NeedsYouScreen.Euros(WordBook.Load(SharedFiles.Strings, "pt"), 8_400));

    [Fact]
    public void A_taf_s_initial_and_colour()
    {
        Assert.Equal("É", NeedsYouScreen.Initial("équipe"));
        Assert.Equal(0xE51255u, TafColors.Of(1));
        Assert.Equal(TafColors.Of(0), TafColors.Of(6));
        Assert.Equal(TafColors.Of(5), TafColors.Of(-1));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_line_is_there_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var calls = NeedsYouScreen.Sample(w, Now);
        var cards = calls.Select(c => NeedsYouScreen.Card(w, c, Now))
            .Concat([NeedsYouScreen.Card(w, calls[0] with { ExpiresAt = Now }, Now)]);
        var empty = NeedsYouScreen.Empty(w);
        var all = cards.SelectMany(l => new[] { l.Holder, l.Left, l.Summary, l.Reason, l.Footer, l.Amount ?? "x", l.Context ?? "x" })
            .Concat(calls.SelectMany(c => c.NextSteps))
            .Concat([NeedsYouScreen.Title(w), empty.Lead, empty.Hint, NeedsYouScreen.Gate(w, false).Lead, NeedsYouScreen.Gate(w, true).Lead])
            .Concat(calls.SelectMany(c => new[] { NeedsYouScreen.SidebarRow(w, c, TimeZoneInfo.Utc).Line, NeedsYouScreen.OverviewRow(w, c, TimeZoneInfo.Utc).AnswerBy }));
        Assert.All(all, line => { Assert.False(string.IsNullOrWhiteSpace(line)); Assert.DoesNotContain("{", line); });
    }

    /// <summary>A knock at a taf's door waits for the owner too: each taf with any, in Home's order, with how many.</summary>
    [Fact]
    public void Tafs_with_knocks_at_their_doors_are_listed_with_how_many()
    {
        var tafs = Tafs.Core.Home.HomeList.Read(En, System.Text.Json.JsonDocument.Parse("""
            {"tafs": [{"id": "t1", "name": "Refunds", "state": "idle", "color": 0, "waiting": 0,
                       "doors": [{"app": "email", "open": true, "knocks": 2}, {"app": "slack", "open": true, "knocks": 1}]},
                      {"id": "t2", "name": "Quiet", "state": "idle", "color": 0, "waiting": 0, "doors": [{"app": "email", "open": true}]},
                      {"id": "t3", "name": "Inbox", "state": "idle", "color": 0, "waiting": 0, "doors": [{"app": "email", "open": false, "knocks": 1}]},
                      {"id": "t4", "name": "Odd", "state": "idle", "color": 0, "waiting": 0, "doors": [{"knocks": -4}, "x"]},
                      {"id": "t5", "name": "None", "state": "idle", "color": 0, "waiting": 0}]}
            """).RootElement, TimeZoneInfo.Utc).Tafs;
        Assert.Equal([3, 0, 1, 0, 0], tafs.Select(t => t.Knocks));
        Assert.Equal([("t1", "3 knocks at its doors. Nothing was done."), ("t3", "Someone knocked at its door. Nothing was done.")],
            NeedsYouScreen.Knocked(En, tafs).Select(k => (k.Taf.Id, k.Line)));
    }
}
