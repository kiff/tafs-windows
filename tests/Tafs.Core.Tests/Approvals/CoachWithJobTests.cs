using System.Text.Json;
using Tafs.Core.Approvals;

namespace Tafs.Core.Tests.Approvals;

/// <summary>Coach's own tools on a job's card: what a yes signs is what its person could read, or it isn't offered.</summary>
[Part("approvals")]
public class CoachWithJobTests
{
    static readonly string Digest = new('a', 64);
    const string Ahead = """{"tool":"tafs_list","name":"See your tafs","does":"Reads your tafs' names and states.","a_day":200,"past":"asks","limit":"200 calls a day, then it asks you"}""";
    const string Asks = """{"tool":"taf_task","name":"Give a taf a task","does":"Hands one of your tafs something to do."}""";
    const string Line = "Coach can see your tafs, check them and draft changes. Anything more, it asks you first.";

    static CoachWithJob? Read(string ahead = Ahead, string asks = Asks, string? digest = null, string line = Line, string each = "Each tool and its limits") =>
        CoachWithJob.Read(JsonDocument.Parse($$"""{"id":"d","coach":{"digest":"{{digest ?? Digest}}","line":"{{line}}","each":"{{each}}","goes_ahead":[{{ahead}}],"asks_first":[{{asks}}] } }""").RootElement);

    [Fact]
    public void The_offer_reads_in_KIFFs_words_with_each_limit()
    {
        var c = Read()!;
        Assert.Equal((Digest, Line, "Each tool and its limits"), (c.Digest, c.Line, c.Each));
        Assert.Equal(new CoachToolLine("See your tafs", "Reads your tafs' names and states.", "200 calls a day, then it asks you"), Assert.Single(c.GoesAhead));
        Assert.Equal(new CoachToolLine("Give a taf a task", "Hands one of your tafs something to do.", null), Assert.Single(c.AsksFirst));
    }

    /// <summary>The offer as KIFF writes it, whole: its seven tools that go ahead, each with its limit, and the six that ask each time.</summary>
    [Fact]
    public void KIFFs_own_offer_reads_whole()
    {
        var file = Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "coach-with-job", "offer.json");
        var c = CoachWithJob.Read(JsonDocument.Parse(File.ReadAllText(file)).RootElement)!;
        Assert.Equal((7, 6), (c.GoesAhead.Count, c.AsksFirst.Count));
        Assert.Equal(("See your tafs", "500 calls a day, then calls are refused"), (c.GoesAhead[0].Name, c.GoesAhead[0].Limit));
        Assert.All(c.AsksFirst, t => Assert.Null(t.Limit));
        // Drawn on the job's card with all of it, and asked for only by a PC that signs the job itself.
        string Source(string f) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", f)).ReplaceLineEndings("\n");
        var drawn = Source("CoachPanel.WithJob.cs");
        foreach (var said in new[] { "coach.Line", "coach.Each, tools", "coach.GoesAhead", "coach.AsksFirst", "tool.Name", "tool.Does", "tool.Limit" }) Assert.Contains(said, drawn);
        Assert.Contains("if (c.CoachTools(noAppDraft) is { } withJob) card.Children.Add(WithJobSection(withJob, draft.Id));", Source("CoachPanel.xaml.cs"));
        // And on the page that a first taf's Card has to itself before its yes: a new account is who KIFF offers them to.
        Assert.Contains("OwnCard(noAppDraft ?? drafts.GetValueOrDefault(own), c.CoachTools(noAppDraft))", Source("CoachPanel.xaml.cs"));
        Assert.Contains("if (withJob is not null) card.Children.Add(WithJobSection(withJob, draft.Id));", Source("CoachPanel.xaml.cs"));
        Assert.Contains("CoachStart.MayStart(session) ? Tafs.Core.Approvals.KiffDrafts.WithCoachPath(id)", Source("MainWindow.xaml.cs"));
    }

    /// <summary>Attack: one tool of the list isn't drawn, or its limit isn't, and the yes signs it all the same.</summary>
    [Theory]
    [InlineData(",\"limit\":\"200 calls a day, then it asks you\"", "")]
    [InlineData("See your tafs", "\\u202e")]
    [InlineData("Reads your tafs' names and states.", "")]
    [InlineData("\"name\"", "\"title\"")]
    public void One_tool_that_doesnt_read_and_nothing_is_offered(string from, string to)
    {
        Assert.Contains(from, Ahead);
        Assert.Null(Read(ahead: Ahead.Replace(from, to) + "," + Ahead));
    }

    [Fact]
    public void No_offer_with_no_list_no_line_or_no_digest()
    {
        Assert.Null(CoachWithJob.Read(JsonDocument.Parse("""{"id":"d"}""").RootElement));
        Assert.Null(CoachWithJob.Read(JsonDocument.Parse("""{"id":"d","coach":[]}""").RootElement));
        Assert.Null(Read(ahead: "", asks: ""));
        Assert.Null(Read(ahead: "7"));
        Assert.Null(Read(line: " "));
        Assert.Null(Read(each: " "));
        foreach (var bad in new[] { "", "abc", new string('g', 64), new string('A', 64), new string('a', 65) }) Assert.Null(Read(digest: bad));
        // One that asks each time says no limit of its own.
        Assert.Null(Read(asks: Ahead));
    }
}
