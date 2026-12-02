using System.Text;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

/// <summary>
/// planque's live sign-in view (Sign in again), as the iPad's siteSignIn and SiteSignInView.opens: asked for fresh, signed
/// by this device, and opened only on planque's own https origin, under its views.
/// </summary>
[Part("pairing")]
public class SiteSignInTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Fact]
    public void The_path_escapes_the_grant()
    {
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/sign-in", SiteSignIn.Path("ten_1", "grt_1"));
        Assert.Equal("/v1/accounts/ten_1/grants/g%2F1/sign-in", SiteSignIn.Path("ten_1", "g/1"));
    }

    /// <summary>The device signs planque's seven lines for exactly this POST and <c>{}</c>.</summary>
    [Fact]
    public void The_signed_message_is_the_post_and_its_empty_object()
    {
        Assert.Equal("{}", Encoding.UTF8.GetString(SiteSignIn.Body));
        var message = PlanqueProof.Message(PlanqueProof.Api, "ten_1", "POST", SiteSignIn.Path("ten_1", "grt_1"), SiteSignIn.Body, "t");
        Assert.Equal(
            "planque.request.v1\nhttps://planque.kiff.dev\nten_1\nPOST\n/v1/accounts/ten_1/grants/grt_1/sign-in\n"
            + "44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a\nt",
            Encoding.UTF8.GetString(message));
    }

    [Theory]
    [InlineData("https://planque.kiff.dev/browser/view/abc", true)]
    [InlineData("https://planque.kiff.dev:443/browser/view/abc", true)]
    [InlineData("https://PLANQUE.kiff.dev/browser/view/abc", true)]
    [InlineData("http://planque.kiff.dev/browser/view/abc", false)]
    [InlineData("https://planque.kiff.dev.evil.example/browser/view/abc", false)]
    [InlineData("https://evil-planque.kiff.dev/browser/view/abc", false)]
    [InlineData("https://planque.kiff.dev:8443/browser/view/abc", false)]
    [InlineData("https://other.example/browser/view/abc", false)]
    [InlineData("https://u@planque.kiff.dev/browser/view/abc", false)]
    // On planque, but not one of its views.
    [InlineData("https://planque.kiff.dev/v1/accounts/ten_1/grants", false)]
    [InlineData("https://planque.kiff.dev/browser/view/", false)]
    [InlineData("https://planque.kiff.dev/browser/viewer/abc", false)]
    public void A_view_opens_only_on_planques_origin_under_its_views(string view, bool opens) =>
        Assert.Equal(opens, SiteSignIn.Opens(new Uri(view)));

    [Theory]
    [InlineData("about:blank", true)]
    [InlineData("https://planque.kiff.dev/browser/view/abc", true)]
    [InlineData("https://planque.kiff.dev/browser/view/abc/site", true)]
    [InlineData("https://shop.example/login", false)]
    [InlineData("http://planque.kiff.dev/browser/view/abc", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_open_view_stays_on_planque(string? uri, bool allowed) => Assert.Equal(allowed, SiteSignIn.Allowed(uri));

    /// <summary>planque's answer, as its contract writes it (sign-in-view.json), with the one-time token a placeholder.</summary>
    [Fact]
    public void The_view_and_planques_words_are_read()
    {
        var (view, why) = SiteSignIn.Read(En, 200, """
            {"expires":"2026-12-02T20:10:00Z","view":"https://planque.kiff.dev/browser/view/tok_1",
             "words":"Sign in to the site yourself in the view. Nothing you type is seen by the taf. Tap Done when you're signed in."}
            """);
        Assert.Null(why);
        Assert.Equal("https://planque.kiff.dev/browser/view/tok_1", view!.View.AbsoluteUri);
        Assert.Equal("Sign in to the site yourself in the view. Nothing you type is seen by the taf. Tap Done when you're signed in.", view.Words);
    }

    [Fact]
    public void Planques_words_are_shown_plain()
    {
        var (view, _) = SiteSignIn.Read(En, 200, """{"view":"https://planque.kiff.dev/browser/view/1","words":"\u202ESign in"}""");
        Assert.Equal("Sign in", view!.Words);
        Assert.Null(SiteSignIn.Read(En, 200, """{"view":"https://planque.kiff.dev/browser/view/1","words":7}""").View!.Words);
    }

    [Theory]
    [InlineData("""{"view":"https://other.example/browser/view/1"}""", "error.down")]
    [InlineData("""{"view":"/browser/view/1"}""", "error.down")]
    [InlineData("""{"view":"https://planque.kiff.dev/elsewhere"}""", "error.down")]
    [InlineData("""{"words":"x"}""", "error.ours")]
    [InlineData("""{"view":7}""", "error.ours")]
    [InlineData("not json", "error.ours")]
    public void An_answer_with_no_view_to_open_says_why(string body, string key)
    {
        var (view, why) = SiteSignIn.Read(En, 200, body);
        Assert.Null(view);
        Assert.Equal(En.Get(key), why);
    }

    /// <summary>
    /// A refusal is planque's words when it sends them; its <c>error</c> is for the log, so the contract's refusals
    /// (sign-in-view-refused.json) read as the plain line by status.
    /// </summary>
    [Theory]
    [InlineData(409, """{"words":"A view is already open."}""", null, "A view is already open.")]
    [InlineData(400, """{"error":"url: other.example isn't one of the sites this connection may use (shop.example)"}""", "error.ours", null)]
    [InlineData(404, """{"error":"no such grant"}""", "error.ours", null)]
    [InlineData(503, """{"error":"this installation's browser can't hold a sign-in view"}""", "error.down", null)]
    [InlineData(401, "{}", "error.youre_signed_out", null)]
    [InlineData(403, "", "error.not_allowed", null)]
    [InlineData(409, "{}", "error.changed", null)]
    [InlineData(429, "{}", "error.busy", null)]
    [InlineData(0, "", "error.offline", null)]
    public void A_refusal_is_planques_words_else_the_plain_line(int status, string body, string? key, string? words)
    {
        var (view, why) = SiteSignIn.Read(En, status, body);
        Assert.Null(view);
        Assert.Equal(words ?? En.Get(key!), why);
    }
}
