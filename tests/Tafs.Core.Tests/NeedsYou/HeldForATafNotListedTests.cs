using System.Text.Json;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// Attack: a taf made on another device asks something, and this PC heads it "A taf" with an Approve. Nobody can say whose it is, so
/// there's no yes to it here, by any way, until the account's own list names it. A no lets nothing through, and stays.
/// </summary>
[Part("approvals")]
public class HeldForATafNotListedTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>A call that says all it can of itself, a name among it, and that KIFF would let every answer pass.</summary>
    static readonly IReadOnlyList<KiffHold> Held = KiffHeld.Read(JsonDocument.Parse("""
        {"exceptions":[{"id":"ce_1","subject":"new-1","action":"OUTLOOK_QUERY_EMAILS","title":"Read inbox emails","entity_id":"e","status":"held",
          "breaches":[],"accounting_version":3,"reason_text":"Each call asks you first","askable":true,"allowable":true,"can_approve_once":true,"next_steps":["Look again tomorrow"],
          "taf_about":"Your refunds taf","arguments":{"folder":"inbox"},"created_at":"2026-12-27T07:48:35Z","expires_at":"2026-12-28T07:48:35Z"}]}
        """).RootElement)!;

    static HeldCall Call(bool listed, bool reading = false) =>
        KiffHeld.Calls(En, Held, agent => listed && agent == "new-1" ? ("Invoice copies", 2) : null, "setup-acme", reading)[0];

    [Fact]
    public void Unlisted_it_has_refuse_alone_and_its_approve_comes_with_the_name()
    {
        foreach (var call in new[] { Call(false), Call(false, reading: true) })
        {
            Assert.True(call.RefuseOnly);
            Assert.False(HeldAskScreen.Offers(call));
            Assert.False(HoldAllow.Allowable(call));
            Assert.Equal("A taf", call.Taf);
        }
        var named = Call(true);
        Assert.Equal(("Invoice copies", HeldFor.Named, false), (named.Taf, named.For, named.RefuseOnly));
        Assert.True(HeldAskScreen.Offers(named));
        Assert.True(HoldAllow.Allowable(named));
        Assert.Equal(new HeldAnswerLines(null, true), NeedsYouScreen.Answers(En, named, true, true, approves: false));
    }

    /// <summary>"Not read yet", "not there" and a call that can't be read each have their own words.</summary>
    [Fact]
    public void It_says_which_of_the_three_it_is()
    {
        Assert.Equal(new HeldAnswerLines("Loading your tafs…", false), NeedsYouScreen.Answers(En, Call(false, reading: true), true, true, approves: true));
        Assert.Equal(new HeldAnswerLines("This held call's taf isn't named here yet, so it can't be approved. You can still refuse it.", false),
            NeedsYouScreen.Answers(En, Call(false), true, true, approves: true));
        foreach (var partly in new[] { Call(true), Call(false), Call(false, reading: true) })
            Assert.Equal(new HeldAnswerLines("This held call can't be read, so it can't be approved. You can still refuse it.", false),
                NeedsYouScreen.Answers(En, partly with { PartlyRead = true }, true, true, approves: true));
    }

    /// <summary>Whatever the card shows, nothing but a no is signed or sent.</summary>
    [Fact]
    public async Task No_other_answer_leaves_this_PC()
    {
        async Task<(bool Taken, int Asked)> Answer(HeldCall call, HeldAnswer answer)
        {
            var asked = 0;
            Task<T> Count<T>(T said) { asked++; return Task.FromResult(said); }
            var said = await HeldAnswers.AnswerAsync(En, call, answer, "t", ApprovalMode.Passkey, "AQI", _ => Count(StepConfirmed.Yes),
                _ => Count(new System.Text.Json.Nodes.JsonObject()), _ => Count("c2ln"), (_, _) => Count((200, "{}")), () => "2026-12-27T08:00:00.000Z", () => true);
            return (said.Taken, asked);
        }
        foreach (var answer in new HeldAnswer[] { new HeldAnswer.ApproveOnce(), new HeldAnswer.ExtraRoom(), new HeldAnswer.NextStep("Look again tomorrow") })
            Assert.Equal((false, 0), await Answer(Call(false), answer));
        Assert.True((await Answer(Call(false), new HeldAnswer.Refuse())).Taken);
        Assert.True((await Answer(Call(true), new HeldAnswer.ApproveOnce())).Taken);
    }

    [Fact]
    public void Coach_has_its_name_with_no_place_on_the_list()
    {
        Assert.Equal(["new-1"], KiffHeld.Unnamed(Held, "setup-acme", _ => false));
        Assert.Empty(KiffHeld.Unnamed(Held, "setup-acme", agent => agent == "new-1"));
        Assert.Empty(KiffHeld.Unnamed(Held, "new-1", _ => false));
        Assert.False(KiffHeld.Calls(En, Held, _ => null, "new-1")[0].RefuseOnly);
    }

    [Fact]
    public void One_nobody_named_takes_no_yes_whoever_builds_it()
    {
        var call = KiffHeld.ToHeldCall(En, Held[0], null, 0);
        Assert.Equal(("A taf", HeldFor.Unknown, true), (call.Taf, call.For, call.RefuseOnly));
        Assert.Equal(HeldFor.Unknown, default);
    }

    [Fact]
    public void A_read_asked_for_before_the_answer_doesnt_bring_the_call_back()
    {
        Assert.Empty(HeldWatch.StillHeld(Held, ["ce_1"]));
        // Nothing answered since, or another one: what KIFF says is held is held.
        Assert.Equal(Held, HeldWatch.StillHeld(Held, []));
        Assert.Equal(Held, HeldWatch.StillHeld(Held, ["ce_2", null]));
        // The window counts what was answered before it asks, and leaves out only what was answered since.
        var window = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs")).ReplaceLineEndings("\n");
        Assert.Contains("var answeredBefore = answeredHere.Count;\n        var asked = await read(KiffHeld.Path);", window);
        Assert.Contains("HeldWatch.StillHeld(each.Holds, answeredHere.Skip(answeredBefore)", window);
    }
}
