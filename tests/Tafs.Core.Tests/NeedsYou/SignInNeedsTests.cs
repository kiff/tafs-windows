using System.Text.Json;
using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>Needs you's sign-in items, as the iPad's BrowserWaysTests read them: Later for soon, Skip this run for stopped.</summary>
[Part("approvals")]
public class SignInNeedsTests
{
    static IReadOnlyList<SignInNeed> Read(string signIns) =>
        SignInNeeds.Read(JsonDocument.Parse("{\"sign_ins\":" + signIns + "}").RootElement.Clone());

    // As kiff/tafs' contracts/home-sign-ins.json sends them.
    const string Home = """
        [{"kind":"sign_in_stopped","grant":"grt_cloud","site":"shop.example","taf":{"id":"taf-aaaa0000000000000000","name":"Rae"},
          "run_at":"2026-11-28T06:00:00.000Z",
          "words":{"eyebrow":"Sign-in · stopped working","title":"Your sign-in at shop.example","line":"Rae's 06:00 run waits for you.",
                   "sign_in":"Sign in again","skip":"Skip this run","why":"The site asked to sign in again.","why_title":"Why?"}},
         {"kind":"sign_in_soon","grant":"grt_cloud","site":"portal.example","taf":{"id":"taf-aaaa0000000000000000","name":"Rae"},
          "needs_you_by":"2026-11-30T06:00:00.000Z",
          "words":{"eyebrow":"Sign-in · needs you soon","title":"Your sign-in at portal.example","line":"Needs you by Mon 30 Nov",
                   "sign_in":"Sign in again","later":"Later","why":"The site set your saved sign-in to end on 30 Nov.","why_title":"Why?"}}]
        """;

    [Fact]
    public void Home_reads_a_stopped_hold_with_Skip_and_a_soon_sign_in_with_Later()
    {
        var items = Read(Home);

        Assert.Equal(2, items.Count);
        var stopped = items[0];
        Assert.True(stopped.Stopped);
        Assert.Equal(("taf-aaaa0000000000000000", "Rae"), (stopped.TafId, stopped.TafName));
        Assert.Equal(new SignInNeedWords("Sign-in · stopped working", "Your sign-in at shop.example", "Rae's 06:00 run waits for you.",
            "Sign in again", "Skip this run", "The site asked to sign in again.", "Why?"), stopped.Words);
        var soon = items[1];
        Assert.False(soon.Stopped);
        Assert.Equal(("Later", "Needs you by Mon 30 Nov"), (soon.Words.Other, soon.Words.Line));
        // Two items on one connection and taf, different sites: each its own id.
        Assert.NotEqual(stopped.Id, soon.Id);
        Assert.Equal("sign_in_soon|grt_cloud|portal.example|taf-aaaa0000000000000000", soon.Id);
    }

    [Theory]
    [InlineData("""{"kind":"urgent","grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","skip":"Skip"}}""")]
    [InlineData("""{"kind":"sign_in_stopped","grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","later":"Later"}}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":"s","taf":{"id":" \t ","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":"s","words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":"s","taf":{"id":"t","name":5},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":"Sign in again"}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":{"title":" ","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"kind":"sign_in_soon","grant":"g","site":7,"taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    [InlineData("""{"kind":"sign_in_soon","site":"s","taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}""")]
    public void An_item_without_everything_it_needs_is_left_out_never_the_rest(string item)
    {
        var items = Read("[" + item + "," + Home.Trim()[1..]);
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void A_taf_id_after_a_line_break_is_still_an_id_and_its_name_may_be_blank()
    {
        // Swift's .whitespaces trims spaces and tabs, never line breaks.
        var item = Read("""[{"kind":"sign_in_soon","grant":"g","site":"s","taf":{"id":"\n","name":""},"words":{"title":"t","line":"l","sign_in":"s","later":"l"}}]""");
        Assert.Equal(("\n", ""), (item.Single().TafId, item.Single().TafName));
    }

    [Fact]
    public void Why_title_comes_only_with_a_why_and_an_older_tafs_cloud_sends_no_eyebrow()
    {
        var item = Read("""[{"kind":"sign_in_stopped","grant":"g","site":"s","taf":{"id":"t","name":"n"},"words":{"title":"t","line":"l","sign_in":"s","skip":"Skip","why_title":"Why?"}}]""").Single();
        Assert.Equal((null, null, null), (item.Words.Eyebrow, item.Words.Why, item.Words.WhyTitle));
    }

    [Theory]
    [InlineData("""{"not":"a list"}""")]
    [InlineData("null")]
    public void A_list_that_doesnt_read_is_none(string signIns) => Assert.Empty(Read(signIns));

    [Fact]
    public void Home_without_sign_ins_has_none() =>
        Assert.Empty(SignInNeeds.Read(JsonDocument.Parse("""{"tafs":[]}""").RootElement.Clone()));

    [Fact]
    public void Later_and_Skip_this_run_are_tafs_clouds_paths_each_part_escaped()
    {
        Assert.Equal("/v1/needs-you/sign-in/g%2F1/a%20b.example/later", SignInNeeds.LaterPath("g/1", "a b.example"));
        Assert.Equal("/v1/tafs/taf_sample_payroll/held-sign-in/skip", SignInNeeds.SkipPath("taf_sample_payroll"));
        var items = Read(Home);
        Assert.Equal("/v1/tafs/taf-aaaa0000000000000000/held-sign-in/skip", SignInNeeds.PutOffPath(items[0]));
        Assert.Equal("/v1/needs-you/sign-in/grt_cloud/portal.example/later", SignInNeeds.PutOffPath(items[1]));
    }
}
