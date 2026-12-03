using System.Text;
using System.Text.Json;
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

    /// <summary>A contract planque wrote, byte for byte as kiff/tafs keeps it at the pin.</summary>
    static string Contract(string name) => File.ReadAllText(SharedFiles.Contract(name));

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

    /// <summary>
    /// planque's answer as its contract writes it (sign-in-view.json). Its one-time URL is a fixed example: while it holds a
    /// placeholder that isn't an address ("&lt;one-time token&gt;"), the reader opens nothing from it, never a repaired form;
    /// the same answer with a real token opens, with planque's words.
    /// </summary>
    [Fact]
    public void The_contracts_view_opens_only_as_a_real_address_with_planques_words()
    {
        var body = Contract("sign-in-view.json");
        var answer = JsonDocument.Parse(body).RootElement;
        var sent = answer.GetProperty("view").GetString()!;
        var words = answer.GetProperty("words").GetString()!;
        Assert.StartsWith("https://planque.kiff.dev" + SiteSignIn.ViewPath, sent);
        Assert.NotEmpty(answer.GetProperty("expires").GetString()!);

        var (view, why) = SiteSignIn.Read(En, 200, body);
        if (sent.Contains('<'))
        {
            Assert.Null(view);
            Assert.Equal(En.Get("error.down"), why);
            (view, why) = SiteSignIn.Read(En, 200, body.Replace(sent, "https://planque.kiff.dev" + SiteSignIn.ViewPath + "tok_1"));
        }
        Assert.Null(why);
        Assert.True(SiteSignIn.Opens(view!.View));
        Assert.StartsWith("https://planque.kiff.dev" + SiteSignIn.ViewPath, view.View.AbsoluteUri);
        Assert.Equal(words, view.Words);
    }

    [Theory]
    [InlineData("https://planque.kiff.dev/browser/view/<one-time token>")]
    [InlineData("https://planque.kiff.dev/browser/view/tok 1")]
    [InlineData("https://planque.kiff.dev/browser/view/tok_%2")]
    [InlineData("https://planque.kiff.dev/browser/view/tok_%zz")]
    [InlineData("https://planque.kiff.dev/browser/view/t\u00f6k")]
    public void A_view_that_isnt_written_as_an_address_never_opens(string sent)
    {
        Assert.False(SiteSignIn.Written(sent));
        Assert.False(SiteSignIn.Opens(new Uri(sent)));
        var (view, why) = SiteSignIn.Read(En, 200, JsonSerializer.Serialize(new { view = sent }));
        Assert.Null(view);
        Assert.Equal(En.Get("error.down"), why);
    }

    /// <summary>
    /// What a taf's call gets while the view is open (sign-in-view-signing-in.json): a refusal by the connection, not sent. It
    /// is never a view: read as the phone's answer, it opens nothing.
    /// </summary>
    [Fact]
    public void A_tafs_call_while_signing_in_is_not_a_view()
    {
        var body = Contract("sign-in-view-signing-in.json");
        var answer = JsonDocument.Parse(body).RootElement;
        Assert.Equal(("signing_in", "connection", false),
            (answer.GetProperty("code").GetString(), answer.GetProperty("refused_by").GetString(), answer.GetProperty("sent").GetBoolean()));
        var (view, why) = SiteSignIn.Read(En, 200, body);
        Assert.Null(view);
        Assert.Equal(En.Get("error.ours"), why);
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
    /// planque's refusals as its contract writes them (sign-in-view-refused.json), each by its status: its <c>error</c> is
    /// for the log, never shown, so each reads as the plain line by what happened.
    /// </summary>
    [Theory]
    [InlineData("off_the_sites", 400, "error.ours")]
    [InlineData("no_such_browser_connection", 404, "error.ours")]
    [InlineData("no_worker_that_holds_a_view", 503, "error.down")]
    public void The_contracts_refusals_read_as_the_plain_line_never_planques_error(string name, int status, string key)
    {
        var refusal = JsonDocument.Parse(Contract("sign-in-view-refused.json")).RootElement.GetProperty(name);
        Assert.Equal(status, refusal.GetProperty("status").GetInt32());
        var answer = refusal.GetProperty("answer");
        var (view, why) = SiteSignIn.Read(En, status, answer.GetRawText());
        Assert.Null(view);
        Assert.Equal(En.Get(key), why);
        Assert.NotEqual(answer.GetProperty("error").GetString(), why);
    }

    [Fact]
    public void The_contract_has_no_refusal_this_reader_doesnt_test() =>
        Assert.Equal(["no_such_browser_connection", "no_worker_that_holds_a_view", "off_the_sites"],
            JsonDocument.Parse(Contract("sign-in-view-refused.json")).RootElement.EnumerateObject().Select(p => p.Name).Order());

    /// <summary>A refusal is planque's words when it sends them, else the plain line by status.</summary>
    [Theory]
    [InlineData(409, """{"words":"A view is already open."}""", null, "A view is already open.")]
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
