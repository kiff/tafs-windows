using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// A halt as the iPad's TafsCloud.Halt and HaltScreen: its routes, each state read as sent, the words, who sees every taf's
/// halt, and who manages a taf as KIFF says.
/// </summary>
[Part("record")]
public class HaltTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static Halt? Read(string json) => Halt.Read(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void A_taf_s_halt_and_every_taf_s_have_their_routes()
    {
        Assert.Equal("/v1/tafs/taf_1/halt", Halt.Path("taf_1"));
        Assert.Equal("/v1/tafs/a%2Fb/halt", Halt.Path("a/b"));
        Assert.Equal("/v1/halt", Halt.Path(null));
    }

    const string Halted = """{"state":"halted","runtime":true,"kiff":true,"planque":true,"account":false}""";

    /// <summary>
    /// Halt all's ⓘ sheet and Resume's line beside the halt, as tafs cloud's English serves them (<c>GET /v1/halt</c>'s
    /// <c>sheet</c> and <c>held_line</c>): each read only when whole or words, and either one wrong takes nothing of the halt with it.
    /// </summary>
    [Fact]
    public void Halt_all_s_sheet_and_Resume_s_line_are_read_beside_the_halt()
    {
        var h = Read($$"""
            {"halt":{{Halted}},"held_count":3,
            "sheet":{"title":"Halt all","sections":[
              {"heading":"What it does","text":"Stops every taf at once, Coach included: nothing runs and nothing is sent until you resume."},
              {"heading":"What waits","text":"Mail to their doors and app events wait, up to 48 hours. When you resume, they run on their own, oldest first. To keep a door's mail from running, close its door before you resume."},
              {"heading":"When to use it","text":"When a taf does what it shouldn't and everything has to stop now. To stop one taf starting on its own, use Pause every start."}]},
            "held_line":"3 messages wait: they run as soon as you resume, oldest first."}
            """)!;
        Assert.Equal(HaltState.Halted, h.State);
        Assert.Equal("Halt all", h.Sheet!.Title);
        Assert.Equal(["What it does", "What waits", "When to use it"], h.Sheet.Sections.Select(s => s.Heading));
        Assert.Equal("3 messages wait: they run as soon as you resume, oldest first.", h.HeldLine);

        // None served (a taf's own halt, nothing waiting, a language without the words): none.
        var plain = Read($$"""{"halt":{{Halted}},"held_count":0}""")!;
        Assert.Null(plain.Sheet);
        Assert.Null(plain.HeldLine);

        // Half a sheet, or a line that isn't words: none, and the halt is read all the same.
        foreach (var (sheet, line) in new[]
        {
            ("""{"title":"Halt all","sections":[{"heading":"What it does","text":" "}]}""", "\"  \""),
            ("""{"title":"","sections":[{"heading":"a","text":"b"}]}""", "3"),
            ("\"Halt all\"", "[\"x\"]"),
            ("[1]", "null"),
        })
        {
            var r = Read($$"""{"halt":{{Halted}},"sheet":{{sheet}},"held_line":{{line}}}""");
            Assert.NotNull(r);
            Assert.Equal(HaltState.Halted, r.State);
            Assert.Null(r.Sheet);
            Assert.Null(r.HeldLine);
        }
    }

    /// <summary>Each state as sent; halted_at and stopped absent or null when not given; anything else fails the read.</summary>
    [Fact]
    public void A_halt_reads_as_sent()
    {
        Assert.Equal(Halt.Running, Read("""{"halt":{"state":"running","runtime":false,"kiff":false,"planque":false,"account":false}}"""));
        Assert.Equal(new Halt(HaltState.Halting, null, true, false, false, false, 2),
            Read("""{"halt":{"state":"halting","halted_at":null,"runtime":true,"kiff":false,"planque":false,"account":false,"stopped":2}}"""));
        Assert.Equal(new Halt(HaltState.Halted, new DateTimeOffset(2026, 11, 15, 18, 5, 0, TimeSpan.Zero), true, true, true, true),
            Read("""{"halt":{"state":"halted","halted_at":"2026-11-15T18:05:00Z","runtime":true,"kiff":true,"planque":true,"account":true}}"""));
        Assert.Null(Read("""{"halt":{"state":"paused","runtime":true,"kiff":true,"planque":true,"account":false}}"""));
        Assert.Null(Read("""{"halt":{"state":"halted","runtime":true,"kiff":true,"account":false}}"""));
        Assert.Null(Read("""{"halt":{"state":"halted","runtime":"yes","kiff":true,"planque":true,"account":false}}"""));
        Assert.Null(Read("""{"halt":{"state":"halted","halted_at":"soon","runtime":true,"kiff":true,"planque":true,"account":false}}"""));
        Assert.Null(Read("""{"state":"running"}"""));
    }

    /// <summary>The iPad's headline and explanation, for a taf and for every taf; since when, in this PC's time.</summary>
    [Fact]
    public void The_screen_s_words_are_the_iPad_s()
    {
        var since = new Halt(HaltState.Halted, new DateTimeOffset(2026, 11, 15, 18, 5, 0, TimeSpan.Zero), true, true, true, false);
        var halting = Halt.Running with { State = HaltState.Halting };
        Assert.Equal(("Running", "Halting stops it until you resume. A call already sent may still arrive."),
            (Halt.Headline(En, Halt.Running), Halt.Explanation(En, Halt.Running, false, TimeZoneInfo.Utc)));
        Assert.Equal("Halting stops your tafs until you resume. A call already sent may still arrive.", Halt.Explanation(En, Halt.Running, true, TimeZoneInfo.Utc));
        Assert.Equal(("Halting…", "Nothing new starts. Halted shows once KIFF and the connection both confirm."),
            (Halt.Headline(En, halting), Halt.Explanation(En, halting, false, TimeZoneInfo.Utc)));
        Assert.Equal(("Halted", "Since 18:05. Resuming starts only new work."), (Halt.Headline(En, since), Halt.Explanation(En, since, false, TimeZoneInfo.Utc, since.HaltedAt)));
        // Another day's hour never reads as today's.
        Assert.Equal("Since Sun, Nov 15 at 18:05. Resuming starts only new work.", Halt.Explanation(En, since, false, TimeZoneInfo.Utc, since.HaltedAt!.Value.AddDays(3)));
        Assert.Equal("Since Sun, Nov 15, 2026 at 18:05. Resuming starts only new work.", Halt.Explanation(En, since, false, TimeZoneInfo.Utc, since.HaltedAt!.Value.AddDays(60)));
        Assert.Equal("Halted. Resuming starts only new work.", Halt.Explanation(En, since with { HaltedAt = null }, false, TimeZoneInfo.Utc));
        Assert.Equal(("Stop it until you resume", "Halted"), (Halt.RowLine(En, Halt.Running), Halt.RowLine(En, since)));
        // One nobody could read says neither, and no caller puts "running" in its place.
        Assert.Equal("", Halt.RowLine(En, null));
        foreach (var app in Directory.GetFiles(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App"), "*.cs"))
            Assert.DoesNotContain(": Halt.Running", File.ReadAllText(app));
    }

    /// <summary>
    /// Every taf's halt shows to someone who manages Cards (cards.manage, or when KIFF doesn't say), while a taf runs, and
    /// whenever the account is halted or halting, tafs or not.
    /// </summary>
    [Fact]
    public void Who_sees_every_taf_s_halt()
    {
        var halted = Halt.Running with { State = HaltState.Halted };
        Assert.True(Halt.ShowsAccountHalt(true, true, Halt.Running));
        Assert.False(Halt.ShowsAccountHalt(true, false, Halt.Running));
        Assert.True(Halt.ShowsAccountHalt(true, false, halted));
        Assert.False(Halt.ShowsAccountHalt(false, true, halted));
        Assert.True(Halt.ManagesCards(["cards.manage"]));
        Assert.False(Halt.ManagesCards(["members.manage"]));
        Assert.True(Halt.ManagesCards(null));
    }

    /// <summary>Who manages a taf, by its agent, as KIFF's access says; an access that doesn't read says nothing.</summary>
    [Fact]
    public void Who_manages_a_taf()
    {
        static JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
        var manage = CoachAccess.Manage(J("""{"agents":{"rae":{"use":true,"oversee":true,"manage":true},"setup":{"use":true,"oversee":false,"manage":false,"groups":["g1"]}}}"""))!;
        Assert.True(manage["rae"]);
        Assert.False(manage["setup"]);
        Assert.Null(CoachAccess.Manage(J("""{"agents":{"rae":{"use":true,"oversee":true}}}""")));
        Assert.Null(CoachAccess.Manage(J("""{"agents":{"rae":{"use":true,"oversee":true,"manage":"yes"}}}""")));
        Assert.Null(CoachAccess.Manage(null));
    }

    /// <summary>A revoked taf has no Halt row, as the iPad's taf.state != .revoked: tafs cloud's "stopped", or a state it doesn't know.</summary>
    [Theory]
    [InlineData("stopped", false)]
    [InlineData("revoked", false)]
    [InlineData("something new", false)]
    [InlineData("working", true)]
    [InlineData("idle", true)]
    [InlineData("halted", true)]
    [InlineData("paused", true)]
    public void A_revoked_taf_has_no_halt_row(string state, bool row) =>
        Assert.Equal(row, Halt.HasRow(new Tafs.Core.Home.HomeTaf("t", "Refunds", 0, state, "", null, [], 0, null, null, Agent: "ag")));

    /// <summary>
    /// Attack: somebody halted a taf, its halt can't be read, and the screen says "Running" with no way to resume. Halting stands all the
    /// same: it only takes authority away.
    /// </summary>
    [Fact]
    public void A_halt_that_wasnt_read_is_never_said_to_be_running()
    {
        var w = Tafs.Core.Words.WordBook.Load(Strings.SharedFiles.Strings, "en");
        Assert.Equal("Loading…", Halt.Unread(w, "Refunds", null));
        Assert.Equal("Refunds couldn't be read: No answer.", Halt.Unread(w, "Refunds", "No answer."));
        var page = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "HaltPage.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("if (read.Answer is { } answer && Halt.Read(answer) is { } h) (halt, known) = (h, true); else unread = read.Why ?? App.Words.Get(\"error.ours\");", page);
        // Each opening begins on "not known", another taf's halt with it.
        Assert.Contains("(known, unread) = (false, null);", page);
        Assert.Contains("Headline.Text = known ? Halt.Headline(w, halt) : \"\";", page);
        Assert.Contains("opening.Taf is null, TimeZoneInfo.Local) : Halt.Unread(w, TafName.Text, unread);", page);
        Assert.Contains("HaltButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;", page);
        // A halt or a resume that was taken says how it stands, whatever was read before.
        Assert.Equal(3, page.Split("(halt, known) = (h, true);").Length - 1);
    }
}
