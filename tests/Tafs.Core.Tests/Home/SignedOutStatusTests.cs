using System.Text.Json;
using System.Text.RegularExpressions;
using Tafs.Core.Home;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Home;

/// <summary>
/// While tafs cloud flags a taf's work line (<c>work.attention</c>: an app it uses is signed out), that line is the taf's
/// status: on the Overview, in the sidebar and on its page, with no "Working" or "Ready" of its own and no next run
/// (kiff/tafs docs/api.md, Home, rule (b)).
/// </summary>
[Part("home")]
public class SignedOutStatusTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static HomeAnswer Home(bool attention, string status = "idle") => HomeList.Read(En, JsonDocument.Parse($$$"""
        {"tafs": [{"id": "t1", "name": "Rae", "state": "working", "color": 0, "waiting": 0, "next_run_words": "Next run Fri 16 Oct 12:30",
          "relevant_now": true,
          "work": {"status": "{{{status}}}", "line": "Outlook needs you to sign in again", "attention": {{{(attention ? "true" : "false")}}}}}]}
        """).RootElement, TimeZoneInfo.Utc);

    [Fact]
    public void A_flagged_work_line_is_the_taf_s_status_on_every_row()
    {
        var home = Home(attention: true);
        var taf = Assert.Single(home.Tafs);
        Assert.True(taf.WorkAttention);
        Assert.Equal("Outlook needs you to sign in again", taf.Attention);
        foreach (var row in new[] { Assert.Single(HomeList.Rows(En, home, TimeZoneInfo.Utc)), Assert.Single(HomeList.YourTafs(En, home, DateTimeOffset.UtcNow)) })
        {
            // Its line, never the next run; and its face never Working, which would read as all's well.
            Assert.Equal("Outlook needs you to sign in again", row.Now);
            Assert.Equal(Tafs.Core.Voice.MascotState.Idle, row.Face);
        }
        var head = TafScreen.Head(En, taf.Name, taf.Colour, taf.StateKey, taf.WorkAttention ? taf.Attention : null);
        Assert.Equal("Outlook needs you to sign in again", head.Attention);
    }

    [Fact]
    public void Without_the_flag_the_rows_and_head_are_as_before()
    {
        var home = Home(attention: false, status: "working");
        var taf = Assert.Single(home.Tafs);
        Assert.False(taf.WorkAttention);
        var row = Assert.Single(HomeList.Rows(En, home, TimeZoneInfo.Utc));
        Assert.Equal("Next run Fri 16 Oct 12:30", row.Now);
        Assert.Equal(Tafs.Core.Voice.MascotState.Working, row.Face);
        Assert.Null(TafScreen.Head(En, taf.Name, taf.Colour, taf.StateKey).Attention);
        // A flag with no line to say is no flag.
        Assert.Null(TafScreen.Head(En, taf.Name, taf.Colour, taf.StateKey, "  ").Attention);
        var blank = HomeList.Read(En, JsonDocument.Parse("""
            {"tafs": [{"id": "t1", "name": "Rae", "state": "working", "color": 0, "waiting": 0, "work": {"status": "idle", "line": " ", "attention": true}}]}
            """).RootElement, TimeZoneInfo.Utc);
        Assert.False(Assert.Single(blank.Tafs).WorkAttention);
    }

    /// <summary>Only Working and Ready give way to the line: a waiting, paused, halted or stopped taf keeps its own words.</summary>
    [Theory]
    [InlineData("waiting", "taf.now.waiting_on_you")]
    [InlineData("paused", "taf.state.paused")]
    [InlineData("halted", "taf.now.halted")]
    [InlineData("revoked", "taf.now.card_not_active")]
    public void A_taf_that_is_not_working_or_ready_keeps_its_own_words(string state, string own)
    {
        var home = HomeList.Read(En, JsonDocument.Parse($$$"""
            {"tafs": [{"id": "t1", "name": "Rae", "state": "{{{state}}}", "color": 0, "waiting": 0, "relevant_now": true,
              "work": {"status": "idle", "line": "Outlook needs you to sign in again", "attention": true}}]}
            """).RootElement, TimeZoneInfo.Utc);
        var taf = Assert.Single(home.Tafs);
        Assert.False(taf.WorkAttention, state);
        var row = Assert.Single(HomeList.Rows(En, home, TimeZoneInfo.Utc));
        Assert.Equal(En.Get(own), row.Now);
        Assert.NotEqual("Outlook needs you to sign in again", row.Now);
        Assert.Equal(state, row.State);
        // The sidebar's row too: the line is never its status, whatever reads it.
        Assert.Null(taf.Attention);
        var side = Assert.Single(HomeList.YourTafs(En, home, DateTimeOffset.UtcNow));
        Assert.Equal(En.Get(own), side.Now);
        Assert.Null(TafScreen.Head(En, taf.Name, taf.Colour, taf.StateKey, taf.WorkAttention ? taf.Attention : null).Attention);
    }

    static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));

    static string Code(string source) => string.Join('\n', source.Split('\n').Select(l => Regex.Replace(l, @"//.*$", "")));

    /// <summary>The app builds on CI only: its taf page is read from its code, as the app's other source checks do.</summary>
    [Fact]
    public void The_taf_page_says_the_flagged_line_in_place_of_its_chip_and_next_run()
    {
        Assert.Contains("TafScreen.Head(w, taf.Name, taf.Colour, taf.StateKey, taf.WorkAttention ? taf.Attention : null)", Code(App("MainWindow.xaml.cs")));
        var page = Code(App("TafPage.xaml.cs"));
        Assert.Contains("var flagged = opening?.Head.Attention is not null;", page);
        Assert.Contains("WorkingChip.Visibility = !paused && !revoked && !waiting && !flagged ? Visibility.Visible : Visibility.Collapsed;", page);
        Assert.Contains("if (!paused && opening?.Head.Attention is { } attention) inside.Children.Add(Words(attention, 15, \"TafsAmberWords\"));",
            Code(App("TafPage.Work.cs")));
    }
}
