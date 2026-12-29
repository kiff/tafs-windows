using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Home;

/// <summary>What came of a taf's job the last time it ran, from Home's own answer: a result, none yet, and not read are three things.</summary>
[Part("home")]
public class LastResultTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly DateTimeOffset LastRun = new(2026, 10, 16, 9, 30, 0, TimeSpan.Zero);

    static string Said(string taf, DateTimeOffset? lastRun = null) =>
        LastResult.Words(En, LastResult.Read(JsonDocument.Parse(taf).RootElement), lastRun, TimeZoneInfo.Utc, LastRun);

    [Theory]
    [InlineData("""{"session":"s","at":"2026-10-16T09:30:00Z","status":"idle","line":"Evidence went on the disputes; one waits for you."}""", "Evidence went on the disputes; one waits for you.")]
    [InlineData("""{"session":"s","at":"2026-10-16T09:30:00Z","status":"idle","line":"Done: 3 refunds","error":"Stopped"}""", "Done: 3 refunds")]
    [InlineData("""{"session":"s","at":"2026-10-16T09:30:00Z","status":"terminated","error":"The taf stopped before it finished: the app didn't answer."}""", "The taf stopped before it finished: the app didn't answer.")]
    [InlineData("""{"session":"","at":"2026-10-16T09:30:00Z","error":"No app connected"}""", "No app connected")]
    [InlineData("""{"session":"s","at":"2026-10-16T09:30:00Z","status":"running"}""", "Last ran at 09:30")]
    [InlineData("""{"session":"s","at":"2026-10-16T09:30:00Z","status":"idle","line":" "}""", "Last ran at 09:30")]
    public void It_says_what_came_of_it_else_why_it_stopped_else_when_it_ran(string result, string said) =>
        Assert.Equal(said, Said($$"""{"last_result":{{result}}}"""));

    /// <summary>
    /// Attack: a result that couldn't be read is told as "Nothing yet", so its person thinks that the taf never worked. Only tafs cloud's own
    /// <c>null</c> says so.
    /// </summary>
    [Fact]
    public void Nothing_yet_is_said_only_where_tafs_cloud_says_so()
    {
        Assert.Equal("Nothing yet", Said("""{"last_result":null}"""));
        Assert.Equal("–", Said("{}"));
        Assert.Equal("–", Said("""{"last_result":"soon"}"""));
        Assert.Equal("Last ran at 09:30", Said("{}", LastRun));
        // It ran for what somebody asked in its chat, and never at its job yet: that's still nothing yet.
        Assert.Equal("Nothing yet", Said("""{"last_result":null}""", LastRun));
    }

    /// <summary>Attack: the Overview goes on asking for each taf's runs, 106 of them each time anything moved.</summary>
    [Fact]
    public void Homes_one_answer_carries_every_tafs()
    {
        var home = HomeList.Read(En, JsonDocument.Parse("""
            {"tafs":[{"id":"a","name":"A","state":"idle","last_result":{"session":"s","at":"2026-10-16T09:30:00Z","line":"3 refunds sent"}},
                     {"id":"b","name":"B","state":"idle","last_result":null},{"id":"c","name":"C","state":"idle"}]}
            """).RootElement, TimeZoneInfo.Utc);
        Assert.Equal(["3 refunds sent", "Nothing yet", "–"], HomeList.Rows(En, home, TimeZoneInfo.Utc).Select(r => r.LastResult));
        Assert.DoesNotContain("LoadReportAsync", RepoFiles.Read("src/Tafs.App/MainWindow.xaml.cs"));
        Assert.DoesNotContain("/runs\"", RepoFiles.Read("src/Tafs.App/MainWindow.xaml.cs"));
    }
}
