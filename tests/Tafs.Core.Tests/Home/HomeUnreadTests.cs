using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Home;

/// <summary>What tafs cloud couldn't read of Home is named, and keeps what it showed: an empty list, a halt that's gone and "Nothing needs you" are never made of a read that failed.</summary>
[Part("home")]
public class HomeUnreadTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>As tafs cloud answers it (contracts/home-unread.json), with the state that it works out from the rest where a halt wasn't read.</summary>
    const string Served = """{"unread":["needs_you","refusals","replies_waiting","your_steps"],"tafs":[{"id":"taf-aaaa0000000000000000","name":"Rae","unread":["state"],"state":"working","last_result":null}]}""";

    static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement;
    static HomeAnswer Read(string s) => HomeList.Read(En, Json(s), TimeZoneInfo.Utc);

    [Theory]
    [InlineData(Served, true)]
    [InlineData("""{"unread":["ran_out"]}""", false)]
    [InlineData("""{"unread":["setting_up","phone_lines"]}""", false)]
    [InlineData("""{"unread":["coach_waiting"]}""", true)]
    [InlineData("""{"unread":["needs_you"]}""", true)]
    [InlineData("""{"unread":["needs_you","ran_out"]}""", false)]
    [InlineData("""{"tafs":[{"id":"t","name":"Rae","state":"idle","unread":["doors"]}]}""", true)]
    [InlineData("""{"tafs":[{"id":"t","name":"Rae","state":"idle","unread":["state"]}]}""", false)]
    [InlineData("""{"unread":[7,null]}""", false)]
    [InlineData("""{"unread":"needs_you"}""", false)]
    [InlineData("""{"tafs":[]}""", false)]
    public void Needs_you_says_so_only_for_what_it_lists(string home, bool said) => Assert.Equal(said, HomeUnread.Read(Json(home)).OfNeedsYou(Read(home).Tafs));

    [Fact]
    public void The_servers_own_sample_keeps_what_stood()
    {
        var answer = Tafs.Core.Contracts.ContractFile.Answer(SharedFiles.Contract("home-unread.json"));
        var unread = HomeUnread.Read(answer);
        Assert.True(unread.OfNeedsYou([]) && unread.Names("needs_you") && unread.Names("your_steps") && !unread.Names("ran_out"));
        var before = Read("""{"tafs":[{"id":"taf-aaaa0000000000000000","name":"Rae","state":"halted"}]}""");
        Assert.Equal("halted", Assert.Single(unread.Over(HomeList.Read(En, answer, TimeZoneInfo.Utc), before).Tafs).State);
    }

    /// <summary>Attack: a halted taf reads as working for a minute, because its halt was what couldn't be read.</summary>
    [Fact]
    public void A_state_that_was_not_read_stays_as_it_was()
    {
        var before = Read("""{"tafs":[{"id":"taf-aaaa0000000000000000","name":"Rae","state":"halted"},{"id":"taf-b","name":"Ana","state":"idle"}],"setting_up":[{"name":"Half"}]}""");
        var unread = HomeUnread.Read(Json(Served));
        var drawn = unread.Over(Read(Served), before);
        Assert.Equal(("halted", "Halted · resume it from Halt"), (Assert.Single(drawn.Tafs).State, drawn.Tafs[0].Now));
        // What was read is what it says now: Ana is gone, and nothing is half set up any more.
        Assert.Empty(drawn.SettingUp);
        Assert.Single(new HomeUnread(new HashSet<string> { "setting_up" }).Over(Read(Served), before).SettingUp);
        // With nothing before it, it stands as it came.
        Assert.Equal("working", unread.Over(Read(Served), null).Tafs[0].State);
        Assert.Equal("working", unread.Over(Read(Served), before with { Tafs = [] }).Tafs[0].State);
    }

    [Fact]
    public void A_reply_that_waits_stands_while_its_doors_are_not_read()
    {
        const string door = """{"tafs":[{"id":"t","name":"Rae","state":"idle","doors":[{"replies":1,"reply_line":"Ana asks when it ships","reply_run":"r"}]}]}""";
        var now = Read("""{"tafs":[{"id":"t","name":"Rae","state":"working","unread":["doors"]}]}""");
        var drawn = Assert.Single(HomeUnread.None.Over(now, Read(door)).Tafs);
        Assert.Equal(("working", true), (drawn.State, drawn.Reply is not null));
        Assert.Null(Assert.Single(HomeUnread.None.Over(Read("""{"tafs":[{"id":"t","name":"Rae","state":"working"}]}"""), Read(door)).Tafs).Reply);
    }

    /// <summary>Attack: what's read again only when something changed never is, where the read that failed changed nothing.</summary>
    [Theory]
    [InlineData("""{"tafs":[{"id":"t","name":"Rae","state":"idle"}]}""", false)]
    [InlineData("""{"tafs":[{"id":"t","name":"Rae","state":"idle","unread":["state"]}]}""", true)]
    [InlineData("""{"unread":["setting_up"]}""", true)]
    public void One_that_is_not_whole_is_asked_for_again(string home, bool again) => Assert.Equal(again, HomeUnread.Read(Json(home)).Partly(Read(home).Tafs));

    /// <summary>The questions that ran out keep what stood, and say for themselves that they couldn't be read.</summary>
    [Fact]
    public void Those_that_ran_out_say_it_themselves()
    {
        var before = new RanOuts([new("h1", "t", "Rae", "Send it", null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, false)], false);
        var now = RanOuts.Read(Json("{}")).Over(before, unread: true);
        Assert.Equal(("h1", true), (Assert.Single(now.Rows).Id, now.Unread));
        Assert.Empty(RanOuts.Read(Json("{}")).Over(before, unread: false).Rows);
    }

    /// <summary>The page says it in the line that a failed read of the held calls has, that read's own reason first, and isn't empty then.</summary>
    [Fact]
    public void The_page_says_that_it_could_not_be_read()
    {
        var went = new HeldList(Read: true);
        Assert.Null(NeedsYouScreen.NotRead(En, went));
        Assert.Equal("Needs you couldn't be read: It isn't working on our side right now. Try again later.", NeedsYouScreen.NotRead(En, went, homeUnread: true));
        Assert.Contains("no internet", NeedsYouScreen.NotRead(En, went with { Why = "no internet" }, homeUnread: true));
        Assert.Contains("Empty.Visibility = !HomeUnread && NeedsYouScreen.NothingWaits(", RepoFiles.Read("src/Tafs.App/NeedsYouPage.xaml.cs"));
        var window = RepoFiles.Read("src/Tafs.App/MainWindow.xaml.cs");
        foreach (var part in new[] { "your_steps", "coach_waiting", "sign_ins", "reconnects", "refusals", "replies_waiting" }) Assert.Contains($"if (Came(\"{part}\")", window);
        // Another account's Home, left in memory by a sign-out, never stands in for this one's.
        Assert.Contains("var before = homeOf == sessions ? home : null;", window);
        // One that couldn't be read never keeps the other from being taken: a hand-over ends in ten minutes.
        Assert.Contains("ReadHands(answer, Came(\"your_turns\"), Came(\"held_sends\"));", window);
        // With no total from Home, the count is of what's listed, and never an old one.
        Assert.Contains("        homeNeedsYou = NeedsYouTotal.Read(answer);", window);
        Assert.Contains("if (inFront && homePartly && unreachable is null && homesAsked == 0", window);
    }
}
