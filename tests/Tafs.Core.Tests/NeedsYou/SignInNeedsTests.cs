using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>Needs you's sign-in items, as the iPad's BrowserWaysTests read them: Later for soon, Skip this run for stopped.</summary>
[Part("approvals")]
public class SignInNeedsTests
{
    static IReadOnlyList<SignInNeed> Read(string signIns) =>
        SignInNeeds.Read(JsonDocument.Parse("{\"sign_ins\":" + signIns + "}").RootElement.Clone());

    /// <summary>A contract tafs cloud's tests wrote, at the pin: its <c>answer</c>.</summary>
    static JsonElement Contract(string name) =>
        JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract(name))).RootElement.GetProperty("answer").Clone();

    /// <summary>Home's <c>sign_ins</c> as contracts/home-sign-ins.json sends them.</summary>
    static readonly JsonElement HomeAnswer = Contract("home-sign-ins.json");
    static readonly string Home = HomeAnswer.GetProperty("sign_ins").GetRawText();

    [Fact]
    public void Home_reads_a_stopped_hold_with_Skip_and_a_soon_sign_in_with_Later()
    {
        var items = SignInNeeds.Read(HomeAnswer);
        var sent = HomeAnswer.GetProperty("sign_ins").EnumerateArray().ToList();

        Assert.Equal(2, items.Count);
        var stopped = items[0];
        var stoppedWords = sent[0].GetProperty("words");
        Assert.True(stopped.Stopped);
        Assert.Equal(("sign_in_stopped", "grt_cloud", "shop.example"), (stopped.Kind, stopped.Grant, stopped.Site));
        Assert.Equal(("taf-aaaa0000000000000000", "Rae"), (stopped.TafId, stopped.TafName));
        Assert.Equal(new SignInNeedWords(Text(stoppedWords, "eyebrow"), Text(stoppedWords, "title")!, Text(stoppedWords, "line")!,
            Text(stoppedWords, "sign_in")!, Text(stoppedWords, "skip")!, Text(stoppedWords, "why"), Text(stoppedWords, "why_title")), stopped.Words);
        // tafs cloud sends no why for this stopped one: the row stands with no "Why?".
        Assert.Equal(("Sign-in · stopped working", "Skip this run", (string?)null), (stopped.Words.Eyebrow, stopped.Words.Other, stopped.Words.WhyTitle));

        var soon = items[1];
        var soonWords = sent[1].GetProperty("words");
        Assert.False(soon.Stopped);
        Assert.Equal(("sign_in_soon", "grt_cloud", "portal.example"), (soon.Kind, soon.Grant, soon.Site));
        Assert.Equal(("Later", "Needs you by Mon 30 Nov"), (soon.Words.Other, soon.Words.Line));
        Assert.Equal((Text(soonWords, "title"), Text(soonWords, "why")), (soon.Words.Title, soon.Words.Why));
        // Two items on one connection and taf, different sites: each its own id, Home's own, the one Needs you's order names it by.
        Assert.NotEqual(stopped.Id, soon.Id);
        Assert.Equal("sign_in_soon:taf-aaaa0000000000000000:grt_cloud:portal.example", soon.Id);
    }

    static string? Text(JsonElement o, string name) => o.TryGetProperty(name, out var v) ? v.GetString() : null;

    /// <summary>
    /// Later (needs-you-sign-in-later.json) and Skip this run (held-sign-in-skip.json), each a 200 at the path the app sends
    /// it to: Later names the very item Home listed, Skip this run the run its stopped sign-in held, and either answer is the
    /// put-off done, so its card stays gone.
    /// </summary>
    [Fact]
    public void Later_and_Skip_this_run_answer_for_the_items_Home_listed()
    {
        var items = SignInNeeds.Read(HomeAnswer);
        var (stopped, soon) = (items[0], items[1]);

        var later = Contract("needs-you-sign-in-later.json");
        var hidden = later.GetProperty("later");
        Assert.Equal((soon.Grant, soon.Site), (hidden.GetProperty("grant").GetString(), hidden.GetProperty("site").GetString()));
        Assert.Equal(SignInNeeds.LaterPath(hidden.GetProperty("grant").GetString()!, hidden.GetProperty("site").GetString()!), SignInNeeds.PutOffPath(soon));
        Assert.NotEmpty(hidden.GetProperty("until_check_after").GetString()!);
        Assert.NotNull(CloudRead.Of(later).Answer);

        var skip = Contract("held-sign-in-skip.json");
        var held = HomeAnswer.GetProperty("sign_ins")[0].GetProperty("run_at").GetString();
        Assert.Equal(held, skip.GetProperty("skipped").GetString());
        Assert.Equal(SignInNeeds.SkipPath(stopped.TafId), SignInNeeds.PutOffPath(stopped));
        Assert.NotNull(CloudRead.Of(skip).Answer);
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
