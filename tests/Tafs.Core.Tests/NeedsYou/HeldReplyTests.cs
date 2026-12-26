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
        Assert.Equal(["t1"], HeldReply.Waiting(Tafs($"[{Waits}]")).Select(r => r.Taf.Id));
        // The last door with one is the newest, and its line, case and button go together: never one door's button under another's line.
        var second = Waits.Replace("Ben", "Ada").Replace("c-1", "c-2").Replace("run_1", "run_2").Replace(",\"reply_set_aside\":\"Set aside\"", "");
        Assert.Equal(new HeldReply("Refunds wrote a reply to Ada. It waits for you to send it.", "c-2", "run_2"), Reply($"[{Waits},{second}]"));
        Assert.False(Reply($"[{second}]")!.CanSetAside);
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
        Assert.Empty(HeldReply.Waiting(Tafs(doors)));
    }

    [Fact]
    public void Set_aside_is_asked_for_that_run_and_sends_nothing()
    {
        Assert.Equal("/v1/tafs/t1/doors/replies/run_1", HeldReply.SetAsidePath("t1", "run_1"));
        Assert.Equal("set_aside", JsonDocument.Parse(HeldReply.SetAsideBody).RootElement.GetProperty("action").GetString());
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.HeldReplies.cs"));
        // The row opens the taf at the case the reply is on; a refusal is said, and only an answer reads Home again.
        Assert.Contains("with { CaseOn = reply.Case }", window);
        Assert.Contains("if (answer.Answer is null) replyProblem[run] = answer.Why", window);
    }

    /// <summary>Attack: a section added to the page and left out of the list leaves its gap when it's empty.</summary>
    [Fact]
    public void Every_section_of_the_page_takes_no_room_when_its_empty()
    {
        var app = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        var sections = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "NeedsYouPage.xaml")), "<StackPanel x:Name=\"(\\w+)\" Spacing=\"14\" />").Select(m => m.Groups[1].Value).ToList();
        Assert.True(sections.Count >= 10, string.Join(", ", sections));
        Assert.Contains("foreach (var section in new[] { " + string.Join(", ", sections) + " })", File.ReadAllText(Path.Combine(app, "NeedsYouPage.xaml.cs")));
    }
}
