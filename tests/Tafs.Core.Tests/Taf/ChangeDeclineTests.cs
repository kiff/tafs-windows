using System.Text.RegularExpressions;
using System.Text.Json;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Home;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>A no to a change: kept only where tafs cloud says that this version ended, and then said on its card and in the list.</summary>
[Part("record")]
public class ChangeDeclineTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CloudRead Said(int status, string body) => CloudRead.Answered(En, status, body);

    /// <summary>What tafs cloud really answers, as its own tests write it.</summary>
    static JsonElement Real(string file) => ContractFile.Answer(SharedFiles.Contract(file + ".json"));

    [Fact]
    public void What_tafs_cloud_really_answers_is_a_no_that_is_kept_and_a_yes_after_it_says_so()
    {
        Assert.Equal(new ChangeDeclined("Declined"), ChangeDecline.Of(En, 2, Said(200, Real("version-declined").GetRawText())));
        var late = Said(409, Real("version-declined-yes").GetRawText());
        Assert.Null(late.Answer);
        Assert.Equal("You said no to this one, so it can't be approved any more. Ask Coach for a new one.", late.Words);
        var list = TafVersions.Read(Real("taf-versions-declined"))!;
        Assert.Equal([false, true], list.Versions.Select(v => v.Declined));
        Assert.Equal("Declined", list.DeclinedOf(En, 2));
    }

    [Fact]
    public void It_goes_to_that_version_of_that_taf() =>
        Assert.Equal("/v1/tafs/taf-rae/versions/2/decline", ChangeDecline.Path("taf-rae", 2));

    [Theory]
    [InlineData("""{"declined":[2,3],"words":"Abgelehnt"}""", 3, "Abgelehnt")]
    [InlineData("""{"declined":[2],"newer":3,"words":"Declined"}""", 2, "Declined")]
    [InlineData("""{"declined":[2]}""", 2, "Declined")]
    public void A_no_that_is_kept_says_so_in_tafs_clouds_word(string body, int n, string words) =>
        Assert.Equal(new ChangeDeclined(words), ChangeDecline.Of(En, n, Said(200, body)));

    /// <summary>Attack: an answer that isn't a no to this version is drawn as one, and what can still be installed reads "Declined".</summary>
    [Theory]
    [InlineData("""{"declined":[2],"words":"Declined"}""")]
    [InlineData("""{"declined":[],"words":"Declined"}""")]
    [InlineData("""{"declined":3,"words":"Declined"}""")]
    [InlineData("""{"words":"Declined"}""")]
    [InlineData("""[]""")]
    public void An_answer_that_names_another_version_or_none_keeps_nothing(string body)
    {
        var said = ChangeDecline.Of(En, 3, Said(200, body));
        Assert.Null(said.Words);
        Assert.NotNull(said.Why);
    }

    [Theory]
    [InlineData(409, """{"error":"approved already","code":"already_approved","words":"Already approved"}""", "Already approved")]
    [InlineData(503, """{"error":"not kept","code":"no_not_kept","words":"Your no isn't kept yet, so this could still be approved. Try again in a moment."}""", "Your no isn't kept yet, so this could still be approved. Try again in a moment.")]
    public void A_no_that_is_not_kept_says_why(int status, string body, string why) =>
        Assert.Equal(new ChangeDeclined(null, why), ChangeDecline.Of(En, 3, Said(status, body)));

    /// <summary>
    /// A change that has a Card of its own to sign comes as a "New version" card, whose yes is on the taf's Versions: its no stands on it all the
    /// same, while that version waits. Not over a version that's live, going live, turned down or older than the live one.
    /// </summary>
    [Fact]
    public void A_no_stands_on_a_change_for_as_long_as_it_waits()
    {
        static TafVersions List(string more = "") => TafVersions.Read(JsonDocument.Parse($$"""
            {"versions":[
              {"n":1,"created":"2026-12-20T08:00:00Z"},
              {"n":2,"created":"2026-12-21T08:00:00Z","live":true},
              {"n":3,"created":"2026-12-26T08:00:00Z","declined":true},
              {"n":4,"created":"2026-12-26T09:00:00Z"}]{{more}}}
            """).RootElement)!;
        Assert.Equal([4], Enumerable.Range(1, 5).Where(List().Waits));
        Assert.Equal(4, List(",\"switching\":{\"n\":4}").Switching);
        Assert.False(List(",\"switching\":{\"n\":4}").Waits(4));
        // Said at once from the answer to the no, before the list is read again.
        var after = List().TurnedDown(4, "Abgelehnt");
        Assert.False(after.Waits(4));
        Assert.Equal("Abgelehnt", after.DeclinedOf(En, 4));
        Assert.Equal([false, false, true, true], after.Versions.Select(v => v.Declined));
        // Drawn by the app, which no test here opens: that both cards of a change and its row have the one button is held by their code.
        string App(string file) => File.ReadAllText(Path.Combine(Tafs.Core.Tests.Ci.RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("listed?.Waits(version) == true && Installing?.Invoke(improved.Id) is { } install) panel.Children.Add(DeclineButton(", App("CoachPanel.xaml.cs"));
        Assert.Contains("var no = DeclineButton(open, named, install);", App("CoachPanel.Knob.cs"));
        Assert.Contains("versions?.Waits(v.N) != true ? null : ChangeNo.Button(", App("TafPage.Install.cs"));
        Assert.Contains("if (DeclineButton(v) is { } no) actions.Children.Add(no);", App("TafPage.Versions.cs"));
        // Read out with its version, as Install is: several can wait on one page.
        Assert.Contains("AutomationProperties.SetName(no, App.Words.Get(\"coach.answer.decline\") + \", \" + App.Words.Get(\"version.number\"", App("ChangeNo.cs"));
    }

    /// <summary>Two devices: a change waits on this PC, on Coach's card or its row, and its no or its yes is given on the phone.</summary>
    [Fact]
    public void A_change_ended_on_another_device_takes_its_buttons_from_here()
    {
        static TafVersions List(string three, string more = "") => TafVersions.Read(JsonDocument.Parse($$"""
            {"versions":[{"n":1,"created":"2026-12-20T08:00:00Z"},{"n":2,"created":"2026-12-21T08:00:00Z"{{(three.Contains("live") ? "" : ",\"live\":true")}}},
              {"n":3,"created":"2026-12-26T09:00:00Z"{{three}}}]{{more}}}
            """).RootElement)!;
        var here = List("");
        Assert.True(here.Waits(3));
        Assert.True(here.EndedIn(List(",\"declined\":true")));
        Assert.True(here.EndedIn(List(",\"live\":true")));
        Assert.True(here.EndedIn(List("", ",\"switching\":{\"n\":3}")));
        // It waits still: nothing is drawn anew over what's being read. And one that had ended here ends no second time.
        Assert.False(here.EndedIn(List("")));
        Assert.False(List(",\"declined\":true").EndedIn(List(",\"declined\":true")));
        // Both places ask once Home was read, which is the app's, and no test here opens it.
        static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("knobEnded.GetValueOrDefault(taf).Read?.EndedIn(since) != true) continue;", App("CoachPanel.Knob.cs"));
        Assert.Contains("versions?.EndedIn(since) != true) return;", App("TafPage.Install.cs"));
        Assert.Contains("if (OnScreen?.Id == taf.Id) _ = ReadWaitingVersionsAsync();", App("TafPage.xaml.cs"));
    }

    [Fact]
    public void Turned_down_and_replaced_are_two_ends()
    {
        var list = TafVersions.Read(JsonDocument.Parse("""
            {"versions":[
              {"n":1,"created":"2026-12-20T08:00:00Z","live":true},
              {"n":2,"created":"2026-12-26T08:00:00Z","declined":true,"declined_words":"Abgelehnt"},
              {"n":3,"created":"2026-12-26T09:00:00Z","declined":true},
              {"n":4,"created":"2026-12-26T10:00:00Z"}]}
            """).RootElement)!;
        Assert.Equal("Abgelehnt", list.DeclinedOf(En, 2));
        Assert.Equal("Declined", list.DeclinedOf(En, 3));
        Assert.Null(list.DeclinedOf(En, 4));
        Assert.Null(list.DeclinedOf(En, 9));
        Assert.Equal([false, true, true, false], list.Versions.Select(v => v.Declined));
    }

    /// <summary>One that was turned down has neither Install nor Try it, and its card says which end it was before it says "replaced".</summary>
    [Fact]
    public void Nothing_is_offered_for_one_that_was_turned_down()
    {
        static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        Assert.Contains("if (v.Live || v.Declined || opening?.Installing is null) return null;", App("TafPage.Install.cs"));
        Assert.Contains("if (v.Live || v.Declined || opening?.Trying is not { } trying) return null;", App("TafPage.Trial.cs"));
        Assert.Contains("versions?.DeclinedOf(w, v.N) is { } declined", App("TafPage.Versions.cs"));
        Assert.Contains("list.DeclinedOf(w, over) is { } said ?", App("CoachPanel.Knob.cs"));
    }

    /// <summary>What stands beside Decline, in the list of versions and on a change's card, wraps, so that the last button isn't cut off in a narrow window.</summary>
    [Fact]
    public void A_versions_buttons_wrap_where_they_do_not_fit()
    {
        string Page(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("var actions = TrialButtons(w, v) ?? new WrapRow();", Page("TafPage.Versions.cs"));
        Assert.Contains("WrapRow? TrialButtons(", Page("TafPage.Trial.cs"));
        Assert.Contains("new WrapRow { Children = { no, see, change } }", Page("CoachPanel.Knob.cs"));
    }

    /// <summary>No page puts two buttons in a row that can't wrap: a horizontal panel cuts off what doesn't fit.</summary>
    [Fact]
    public void Two_buttons_side_by_side_always_wrap()
    {
        var cut = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (Match row in Regex.Matches(text, @"var (\w+) = new StackPanel \{ Orientation = Orientation\.Horizontal"))
            {
                var name = row.Groups[1].Value;
                var rest = text[(row.Index + row.Length)..];
                if (Regex.Match(rest, $@"var {name} = ") is { Success: true } next) rest = rest[..next.Index];
                rest = rest[..Math.Min(rest.Length, 4000)];
                var buttons = Regex.Matches(rest, $@"\b{name}\.Children\.Add\((\w+)\)").Select(m => m.Groups[1].Value).Distinct()
                    .Count(b => Regex.IsMatch(rest, $@"\b{b} = new Button\b|var {b} = Button\("));
                if (buttons > 1) cut.Add($"{Path.GetFileName(file)}: {name}, {buttons} buttons");
            }
        }
        // A photo that waits to be sent, and the small cross beside it: never wider than 300, and one thing.
        Assert.Equal(["AttachTray.cs: row, 2 buttons"], cut);
    }

    /// <summary>A worded button's own words go on to a second line where the button is narrower than they are, and lose no letter.</summary>
    [Theory]
    [InlineData("TafsOutlineButton")]
    [InlineData("TafsBox")] // the coloured button is drawn by it, on and off
    public void A_buttons_own_words_wrap(string style)
    {
        var theme = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "Theme.xaml"));
        var from = theme.IndexOf($"<Style x:Key=\"{style}\"", StringComparison.Ordinal);
        Assert.True(from >= 0);
        var look = theme[from..theme.IndexOf("</Style>", from, StringComparison.Ordinal)];
        Assert.Contains("<ContentPresenter TextWrapping=\"Wrap\"", look);
    }
}
