using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>A reply that a taf wrote and that waits for its person to send it: a row in Needs you, which tafs cloud counts it in. A knock is none.</summary>
[Part("approvals")]
public class HeldReplyTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static IReadOnlyList<HomeTaf> Tafs(string doors) => HomeList.Read(En, JsonDocument.Parse($$"""
        {"tafs": [{"id": "t1", "name": "Refunds", "state": "idle", "color": 0, "waiting": 0, "doors": {{doors}}}]}
        """).RootElement, TimeZoneInfo.Utc).Tafs;

    static HeldReply? Reply(string doors) => Assert.Single(Tafs(doors)).Reply;

    const string Waits = """{"app":"email","open":true,"knocks":0,"replies":2,"reply_line":"Refunds wrote a reply to Ben. It waits for you to send it.","reply_case":"c-1","reply_run":"run_1","reply_set_aside":"Set aside"}""";

    [Fact]
    public void A_reply_that_waits_is_a_row_with_its_line_its_case_and_its_button()
    {
        var reply = Reply($"[{Waits}]");
        Assert.Equal(new HeldReply("Refunds wrote a reply to Ben. It waits for you to send it.", "c-1", "run_1", "Set aside"), reply);
        Assert.True(reply!.CanSetAside);
        Assert.Equal(["t1"], HeldReply.Waiting(Tafs($"[{Waits}]"), new HashSet<string>()).Select(r => r.Taf.Id));
        // The last door with one is the newest, and its line, case and button go together: never one door's button under another's line.
        var second = Waits.Replace("Ben", "Ada").Replace("c-1", "c-2").Replace("run_1", "run_2").Replace(",\"reply_set_aside\":\"Set aside\"", "");
        Assert.Equal(new HeldReply("Refunds wrote a reply to Ada. It waits for you to send it.", "c-2", "run_2"), Reply($"[{Waits},{second}]"));
        Assert.False(Reply($"[{second}]")!.CanSetAside);
    }

    /// <summary>
    /// Attack: Set aside is pressed, the taf's next reply to the same person reads word for word the same, and somebody presses again: two are
    /// set aside for one. The row is gone at the press, and only another run's row comes after it.
    /// </summary>
    [Fact]
    public void A_reply_being_set_aside_has_no_row_from_the_press_on()
    {
        var pressed = new HashSet<string> { "run_1" };
        Assert.Empty(HeldReply.Waiting(Tafs($"[{Waits}]"), pressed));
        Assert.Equal("run_2", Assert.Single(HeldReply.Waiting(Tafs($"[{Waits.Replace("run_1", "run_2")}]"), pressed)).Reply.Run);
        // One that can't be set aside has no run, and stays.
        Assert.Single(HeldReply.Waiting(Tafs($"[{Waits.Replace("\"reply_run\":\"run_1\",", "")}]"), pressed));
        // Drawn again at the press, before tafs cloud is asked, and once more when it answered: refused, the row is back with why.
        string Source(string f) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", f)).ReplaceLineEndings("\n");
        var act = Source("MainWindow.HeldReplies.cs");
        Assert.Contains("HeldReply.Waiting(home?.Tafs ?? [], replySettingAside)", act);
        Assert.Matches(@"replySettingAside\.Add\(run\)[^}]*ShowHeldReplies\(\);\s+ShowNeedsYouTotal\(\);\s+var answer = await send\(", act);
        // Refused, its row is back; gone through, it never is, whatever a Home that couldn't read that taf's doors still has of it.
        Assert.Matches(@"replyProblem\[run\] = answer\.Why \?\? App\.Words\.Get\(""error\.ours""\);\s+replySettingAside\.Remove\(run\);", act);
        Assert.Equal(1, act.Split("replySettingAside.Remove(").Length - 1);
        Assert.Matches(@"if \(reading != sessions\) return;\s+ShowHeldReplies\(\);\s+ShowNeedsYouTotal\(\);", act);
        // The number leaves with its row, while Home still counts that very reply.
        Assert.Contains("(home?.Tafs ?? []).Count(t => t.Reply is not null) - HeldReply.Waiting(home?.Tafs ?? [], replySettingAside).Count;", Source("MainWindow.NeedsYouTotal.cs"));
    }

    /// <summary>Attack: a knock waits on nothing of its person's, and is no row; nor is a door whose replies were all sent or set aside, or one with no line.</summary>
    [Theory]
    [InlineData("""[{"app":"email","open":true,"knocks":3}]""")]
    [InlineData("""[{"app":"email","open":true,"replies":0,"reply_line":"An old line"}]""")]
    [InlineData("""[{"app":"email","open":true,"replies":1}]""")]
    [InlineData("""[{"app":"email","open":true,"replies":1,"reply_line":"  "}]""")]
    [InlineData("""[7,"x",null]""")]
    [InlineData("null")]
    public void A_knock_or_a_door_with_no_reply_is_no_row(string doors)
    {
        Assert.Null(Reply(doors));
        Assert.Empty(HeldReply.Waiting(Tafs(doors), new HashSet<string>()));
    }

    [Fact]
    public void Set_aside_is_asked_for_that_run_and_sends_nothing()
    {
        Assert.Equal("/v1/tafs/t1/doors/replies/run_1", HeldReply.SetAsidePath("t1", "run_1"));
        Assert.Equal("set_aside", JsonDocument.Parse(HeldReply.SetAsideBody).RootElement.GetProperty("action").GetString());
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.HeldReplies.cs"));
        // The row opens the taf at the case the reply is on; a refusal is said, and only an answer reads Home again.
        Assert.Contains("with { CaseOn = reply.Case }", window);
        Assert.Matches(@"if \(answer\.Answer is null\)\s+\{\s+replyProblem\[run\] = answer\.Why", window);
    }

    /// <summary>
    /// Attack: a case opened under a long list, or a list that comes back above it when a late read ends. What's opened and the list are
    /// two places of the page, each other's opposite, and nothing opened is drawn into the list.
    /// </summary>
    [Fact]
    public void An_opened_case_takes_the_lists_place()
    {
        var app = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var pane = System.Xml.Linq.XDocument.Load(Path.Combine(app, "TafPage.xaml")).Descendants().Single(e => (string?)e.Attribute(x + "Name") == "ActivityPane");
        Assert.Equal(["ActivityOne", "ActivityList"], pane.Elements().Select(e => (string?)e.Attribute(x + "Name")));
        string Source(string f) => File.ReadAllText(Path.Combine(app, f)).ReplaceLineEndings("\n");
        var work = Source("TafPage.Work.cs");
        Assert.Contains("ActivityOne.Visibility = open ? Visibility.Visible : Visibility.Collapsed;\n        ActivityList.Visibility = open ? Visibility.Collapsed : Visibility.Visible;", work);
        foreach (var opened in new[] { "ShowRun(w, run);", "ActivityOne.Children.Add(CaseThread(w, thread));", "CaseComing(w, coming);" }) Assert.Contains(opened, work);
        // A page opened for one case reads it before its doors, its list and its record.
        var page = Source("TafPage.xaml.cs");
        var asked = page.IndexOf("if (opening is { CaseOn: { } on, Manages: true }) _ = OpenCaseAsync(on);", StringComparison.Ordinal);
        Assert.InRange(asked, 0, page.IndexOf("_ = LoadActivityAsync();", asked < 0 ? 0 : asked, StringComparison.Ordinal));
        // Only that one place shows or hides the two, and a run's page is drawn in it whole.
        foreach (var f in Directory.EnumerateFiles(app, "TafPage*.cs").Select(Path.GetFileName))
            if (f != "TafPage.Work.cs") Assert.DoesNotMatch(@"Activity(One|List)\.Visibility", Source(f!));
        Assert.DoesNotContain("WorkHost", Source("TafPage.Runs.cs")[Source("TafPage.Runs.cs").IndexOf("void ShowRun(", StringComparison.Ordinal)..]);
    }

    /// <summary>Attack: "Send" with no room beside its word, wherever the main button isn't as wide as its card: its room is its style's, as the outline button's.</summary>
    [Fact]
    public void The_main_button_has_the_outline_buttons_room()
    {
        System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var styles = System.Xml.Linq.XDocument.Load(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "Theme.xaml")).Descendants().Where(e => e.Name.LocalName == "Style").ToList();
        string? Room(string key) => styles.Single(e => (string?)e.Attribute(x + "Key") == key).Elements()
            .SingleOrDefault(e => (string?)e.Attribute("Property") == "Padding")?.Attribute("Value")?.Value;
        Assert.Equal("18,8", Room("TafsOutlineButton"));
        Assert.Equal("18,8", Room("TafsPrimaryOff"));
        // The main button is based on its look while off, and says no room of its own.
        Assert.Null(Room("TafsPrimary"));
    }

    /// <summary>Attack: a section added to the page and left out of the list leaves its gap when it's empty.</summary>
    [Fact]
    public void Every_section_of_the_page_takes_no_room_when_its_empty()
    {
        var app = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        var sections = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "NeedsYouPage.xaml")), "<StackPanel x:Name=\"(\\w+)\" Spacing=\"14\" />").Select(m => m.Groups[1].Value).ToList();
        // Set all aside, and the one list that every kind stands in, in Home's order.
        Assert.Equal(["CoachWaitingCards", "Waits"], sections);
        Assert.Contains("foreach (var section in new[] { " + string.Join(", ", sections) + " })", File.ReadAllText(Path.Combine(app, "NeedsYouPage.xaml.cs")));
    }
}
