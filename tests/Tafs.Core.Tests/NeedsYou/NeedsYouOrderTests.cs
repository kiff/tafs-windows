using System.Text.Json;
using Tafs.Core.Tests.Ci;
using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>Needs you in Home's one order (<c>needs_you_order</c>), as tafs cloud writes it (tests/fixtures/needs-you-order).</summary>
[Part("approvals")]
public class NeedsYouOrderTests
{
    static JsonElement Home(string file) => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(RepoFiles.Root, "tests", "fixtures", "needs-you-order", file))).RootElement.GetProperty("answer").Clone();
    static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();
    static NeedsYouRef R(string list, string id) => new(list, id);

    [Fact]
    public void Home_says_its_order_and_none_is_never_an_empty_one()
    {
        var signIns = Home("home-sign-ins.json");
        Assert.Equal([R("sign_ins", "sign_in_stopped:taf-aaaa0000000000000000:grt_cloud:shop.example"),
            R("sign_ins", "sign_in_soon:taf-aaaa0000000000000000:grt_cloud:portal.example")], NeedsYouOrder.Read(signIns));
        // Each sign-in is named by Home's own id for it, so two of one grant are two places, and its card is keyed the same.
        Assert.Equal(NeedsYouOrder.Read(signIns)!.Select(r => r.Id).Order(), SignInNeeds.Read(signIns).Select(n => n.Id).Order());
        // Nothing waits: an order with nothing in it, which isn't the same as none sent.
        Assert.Empty(NeedsYouOrder.Read(Home("home.json"))!);
        Assert.Null(NeedsYouOrder.Read(Json("""{"needs_you":{"count":1}}""")));
        Assert.Null(NeedsYouOrder.Read(Json("""{"needs_you_order":{"list":"x","id":"y"}}""")));
    }

    [Fact]
    public void An_entry_that_doesnt_read_is_left_out_alone_and_each_is_once()
    {
        var read = NeedsYouOrder.Read(Json("""{"needs_you_order":[{"list":"your_steps","id":"h1"},7,{"list":"","id":"x"},{"list":"refusals"},{"list":"your_steps","id":"h1"},{"list":"kiff_held","id":"e1"}]}"""));
        Assert.Equal([R("your_steps", "h1"), R(NeedsYouOrder.KiffHeld, "e1")], read);
    }

    /// <summary>Attack: the newest request stands far down, under kinds that came first on the page.</summary>
    [Fact]
    public void Cards_stand_in_Homes_order_and_none_is_dropped()
    {
        var drawn = new (NeedsYouRef, string)[]
        {
            (R("your_steps", "h1"), "step"), (R("coach_waiting", "s1"), "coach"), (R("refusals", "r1"), "refusal"),
            (R(NeedsYouOrder.Unproven, "p1"), "unproven"), (R(NeedsYouOrder.KiffHeld, "e1"), "held named"),
            (R(NeedsYouOrder.KiffHeld, "e2"), "held new"), (R("held_replies", "taf-1"), "reply"),
        };
        var order = new[] { R("refusals", "r1"), R(NeedsYouOrder.KiffHeld, "e1"), R("your_steps", "h1"), R("coach_waiting", "s1"), R("gone", "x") };
        // "Did this happen?" and a held call the order doesn't name come first; then the order; then what it doesn't name.
        Assert.Equal(["unproven", "held new", "refusal", "held named", "step", "coach", "reply"], NeedsYouOrder.Arrange(order, drawn));
        // With no order, the page's own order stands.
        Assert.Equal(drawn.Select(d => d.Item2), NeedsYouOrder.Arrange(null, drawn));
        Assert.Empty(NeedsYouOrder.Arrange(order, Array.Empty<(NeedsYouRef, string)>()));
    }
}
