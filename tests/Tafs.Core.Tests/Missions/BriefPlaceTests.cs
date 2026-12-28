using System.Text.Json;
using Tafs.Core.Missions;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;
using static Tafs.Core.Missions.BriefPlace;

namespace Tafs.Core.Tests.Missions;

/// <summary>Your brief and Needs you share a row: which one stands there after a read, and never a swap under its reader.</summary>
[Part("home")]
public class BriefPlaceTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CloudRead Sent(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement);

    const string OneDecision = """{"decisions":[{"id":"hold:ce_1","question":"Read inbox emails?","answers":[{"words":"Approve","answer":"approve"}],"ref":{"kind":"hold","id":"ce_1"}}]}""";

    [Fact]
    public void A_first_brief_leaves_needs_you_open_for_whoever_reads_it()
    {
        // As it was met: Needs you open with no brief, a taf's look comes in, and Home is read again for its name.
        var brief = After(null, Sent(OneDecision));
        Assert.NotNull(brief);
        Assert.Equal(Then.NeedsYouUnderIt, On(Open.NeedsYou, brief is not null));
    }

    [Fact]
    public void An_open_brief_stays_while_there_is_one_and_needs_you_comes_once_its_empty()
    {
        Assert.Equal(Then.Stays, On(Open.Brief, hasBrief: true));
        Assert.Equal(Then.NeedsYou, On(Open.Brief, hasBrief: false));
        Assert.Equal(Then.Stays, On(Open.NeedsYou, hasBrief: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_page_on_that_row_isnt_touched(bool hasBrief) => Assert.Equal(Then.Stays, On(Open.Other, hasBrief));

    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(429)]
    public void A_brief_that_wasnt_read_isnt_a_brief_with_nothing_in_it(int status)
    {
        var last = After(null, Sent(OneDecision));
        Assert.Same(last, After(last, new CloudRead(null, "not read", status)));
        Assert.Null(After(null, new CloudRead(null, "not read", status)));
    }

    [Fact]
    public void An_answer_that_says_there_is_none_ends_it()
    {
        var last = After(null, Sent(OneDecision));
        Assert.Null(After(last, Sent("""{"decisions":[],"done":[]}""")));
        Assert.Null(After(last, CloudRead.Answered(En, 404, """{"error":"not_found"}""")));
    }

    [Fact]
    public void An_answer_that_isnt_a_brief_leaves_the_last_one()
    {
        var last = After(null, Sent(OneDecision));
        Assert.Same(last, After(last, Sent("[]")));
    }

    const string TwoCalls = """{"decisions":[{"id":"hold:ce_1","question":"Read inbox emails?","answers":[{"words":"Approve","answer":"approve"}],"ref":{"kind":"hold","id":"ce_1"}},{"id":"hold:ce_2","question":"Send the reply?","answers":[{"words":"Approve","answer":"approve"}],"ref":{"kind":"hold","id":"ce_2"}},{"id":"step:h_1","question":"Sign in?","answers":[{"words":"Open","answer":"open"}],"ref":{"kind":"step","id":"h_1"}}]}""";

    static IReadOnlyList<string> Asks(Brief? b) => b!.Decisions.Select(d => d.Id).ToList();

    [Fact]
    public void A_call_answered_on_the_phone_leaves_an_open_brief_with_its_buttons()
    {
        var (brief, calls) = (After(null, Sent(TwoCalls)), new CallsOver());
        Assert.Empty(calls.Read(["ce_1", "ce_2"], unread: 0));
        Assert.Equal(["ce_1"], calls.Read(["ce_2"], unread: 0));
        Assert.Equal(["hold:ce_2", "step:h_1"], Asks(Without(brief, calls.Ids)));
        // A read of the brief that was made before the answer still names it, and doesn't bring it back.
        Assert.Equal(["hold:ce_2", "step:h_1"], Asks(Without(After(brief, Sent(TwoCalls)), calls.Ids)));
        // On KIFF's list again, it waits again.
        calls.Read(["ce_1", "ce_2"], unread: 0);
        Assert.Same(brief, Without(brief, calls.Ids));
    }

    [Fact]
    public void A_call_is_over_only_where_kiffs_own_list_had_it_and_hasnt_any_more()
    {
        // Never on this PC's list yet: the brief came first.
        Assert.Empty(new CallsOver().Read([], unread: 0));
        var calls = new CallsOver();
        calls.Read(["ce_1", "ce_2", null], unread: 0);
        // A call that couldn't be read may be that very one.
        Assert.Empty(calls.Read(["ce_2"], unread: 1));
        Assert.Empty(calls.Ids);
    }

    [Fact]
    public void One_answered_while_another_couldnt_be_read_leaves_at_the_next_whole_list()
    {
        var calls = new CallsOver();
        calls.Read(["ce_1", "ce_2"], unread: 0);
        // ce_1 is answered, and ce_2 can't be read this time; ce_3 is new, and gone by the next one.
        Assert.Empty(calls.Read(["ce_3"], unread: 1));
        Assert.Equal(["ce_1", "ce_3"], calls.Read(["ce_2"], unread: 0).Order());
        Assert.Equal(["ce_1", "ce_3"], calls.Ids.Order());
    }

    [Fact]
    public void Another_account_starts_with_none()
    {
        var calls = new CallsOver();
        calls.Read(["ce_1", "ce_2"], unread: 0);
        calls.Read(["ce_2"], unread: 0);
        calls.Forget();
        Assert.Empty(calls.Ids);
        Assert.Empty(calls.Read([], unread: 0));
    }

    [Fact]
    public void A_label_that_ran_empty_has_the_whole_brief_read()
    {
        const string nothing = """{"decisions":[],"done":[]}""";
        Assert.True(RanEmpty("lb_1", Sent(nothing)));
        // The whole brief with nothing in it is none, one with something stays, and one that wasn't read says nothing.
        Assert.False(RanEmpty(null, Sent(nothing)));
        Assert.False(RanEmpty("lb_1", Sent(OneDecision)));
        Assert.False(RanEmpty("lb_1", new CloudRead(null, "not read", 503)));
    }

    [Fact]
    public void What_isnt_a_held_call_stays_whatever_its_id()
    {
        var brief = After(null, Sent(TwoCalls));
        Assert.Same(brief, Without(brief, new HashSet<string> { "h_1" }));
        Assert.Null(Without(null, new HashSet<string> { "ce_1" }));
    }

    [Fact]
    public void The_window_tells_an_open_brief_of_each_read_of_the_held_calls_and_of_the_brief()
    {
        // Drawn by the app, which no test here opens: that the two reads reach the page is held by its code.
        var app = Path.Combine(Tafs.Core.Tests.Ci.RepoFiles.Root, "src", "Tafs.App");
        var brief = File.ReadAllText(Path.Combine(app, "MainWindow.Brief.cs"));
        Assert.Contains("if (Pages.Content is BriefPage page && brief is { } b) page.Take(BriefOpeningOf(b));", brief);
        Assert.Contains("ShowBrief(BriefPlace.After(brief, answer));", brief);
        Assert.Contains("if (BriefPlace.RanEmpty(label, answer))", brief);
        Assert.Contains("if (reading != sessions || choice != briefChoices || answer", brief);
        var window = File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs"));
        Assert.Contains("var over = HeldCallsInBrief(calls);", window);
        // Signing out empties the list, which reads as every call being over: what's kept of them goes after it.
        Assert.True(window.IndexOf("if (!sampleHeld) ShowHeld([]);", StringComparison.Ordinal) < window.IndexOf("callsOver.Forget();", StringComparison.Ordinal));
    }

    /// <summary>A taf whose look was answered on the phone said "Waiting for you" here until somebody pressed something: Home alone says that it goes on.</summary>
    [Fact]
    public void A_call_that_is_over_has_home_read_again_once()
    {
        var window = File.ReadAllText(Path.Combine(Tafs.Core.Tests.Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("if (homeIsOlder && !again && cloudRead is { } goesOn) _ = ReadHomeAsync(goesOn);", window);
        // The read that Home's own brings with it asks for no second one, but for a call that came behind Home's answer: once, since the
        // next read has it already.
        Assert.Contains("_ = ReadHeldAsync(listed, reading, withHome: true);", window);
        var calls = new CallsOver();
        calls.Read(["ce_1"], unread: 0);
        Assert.NotEmpty(calls.Read([], unread: 0));
        Assert.Empty(calls.Read([], unread: 0));
    }
}
