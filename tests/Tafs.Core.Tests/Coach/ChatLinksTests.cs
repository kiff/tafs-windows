using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A link in an answer as the iPad's ChatLinks and PageLinks (ChatLinksTests): what opens, what's refused (a user or
/// password, a hidden code point in the host, tafs' own scheme and services), every link in a taf's answer asking, and the
/// question naming the site the link really goes to first.
/// </summary>
[Part("coach")]
public class ChatLinksTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static readonly Uri Otto = new("https://www.otto.de/suche/55%20zoll%20fernseher/");

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<b>x</b>")]
    [InlineData("file:///etc/hosts")]
    [InlineData("tel:+15551234")]
    [InlineData("mailto:a@shop.example")]
    [InlineData("http://www.otto.de/")]
    public void Only_https_opens(string address)
    {
        var uri = new Uri(address);
        Assert.Equal(LinkRefusal.NotSecure, PageLinks.Refusal(uri));
        Assert.Equal(LinkStep.Blocked, PageLinks.Step(uri, LinkFrom.TafAnswer));
    }

    [Fact]
    public void A_search_address_s_encoded_spaces_open_as_on_the_iPad()
    {
        Assert.Null(PageLinks.Refusal(Otto));
        Assert.True(PageLinks.Opens(Otto));
        // A space written as one, or any other kind of space decoded, still never opens.
        Assert.False(PageLinks.Opens(new Uri("https://shop.example/a%C2%A0b")));
        Assert.False(PageLinks.Opens(new Uri("https://shop.example/a%E2%80%A8b")));
    }

    [Theory]
    [InlineData("sh%CD%8Fop.example")]
    [InlineData("sh%EF%B8%8Fop.example")]
    [InlineData("sh%E3%85%A4op.example")]
    [InlineData("sh%E1%A0%8Bop.example")]
    [InlineData("sh%EF%BE%A0op.example")]
    public void A_host_with_a_hidden_code_point_is_refused(string host)
    {
        // Where .NET won't parse the address, nothing is drawn as a link to open.
        if (!Uri.TryCreate("https://" + host + "/a", UriKind.Absolute, out var uri)) return;
        Assert.True(PageLinks.HidesCodePoints(uri), host);
        Assert.Equal(LinkRefusal.NotSecure, PageLinks.Refusal(uri));
    }

    [Fact]
    public void A_host_escape_that_doesn_t_decode_hides_what_follows_it()
    {
        Assert.False(PageLinks.HidesCodePoints(Otto));
        Assert.False(PageLinks.HidesCodePoints(new Uri("https://xn--bcher-kva.de/")));
        if (Uri.TryCreate("https://shop%FF%E2%80%AE.example/", UriKind.Absolute, out var undecodable))
        {
            Assert.True(PageLinks.HidesCodePoints(undecodable));
            Assert.Equal(LinkRefusal.NotSecure, PageLinks.Refusal(undecodable));
        }
    }

    [Fact]
    public void A_user_in_the_address_is_refused_and_the_real_host_named()
    {
        var u = new Uri("https://otto.de@evil.example/login");
        Assert.Equal(LinkRefusal.NotSecure, PageLinks.Refusal(u));
        Assert.Equal(LinkStep.Blocked, PageLinks.Step(u, LinkFrom.TafAnswer));
        Assert.StartsWith("\u2066evil.example\u2069\n\n", PageLinks.Message(En, u, LinkFrom.TafAnswer), StringComparison.Ordinal);
        Assert.Equal(LinkRefusal.NotSecure, PageLinks.Refusal(new Uri("https://a:b@shop.example/")));
    }

    [Theory]
    [InlineData("tafs://open")]
    [InlineData("https://kiff.dev/")]
    [InlineData("https://app.kiff.dev/approve?id=1")]
    [InlineData("https://planque.kiff.dev/signed-in")]
    [InlineData("https://KIFF.DEV./x")]
    [InlineData("https://cloud.tafs.kiff.dev/tafs")]
    [InlineData("https://ghjfunc5ppretjo22bl5izlnya0zrocm.lambda-url.eu-west-1.on.aws")]
    [InlineData("https://ghjfunc5ppretjo22bl5izlnya0zrocm.lambda-url.eu-west-1.on.aws/v1/stream?x=1")]
    [InlineData("https://GHJFUNC5PPRETJO22BL5IZLNYA0ZROCM.lambda-url.eu-west-1.on.aws./x")]
    [InlineData("https://planque.kiff.dev../x")]
    [InlineData("https://%6B%69%66%66.dev/")]
    [InlineData("https://planque%2Ekiff%2Edev/approve")]
    [InlineData("https://planque%252Ekiff%252Edev/x")]
    [InlineData("https://ki%C2%ADff.dev/x")]
    [InlineData("https://ki%E2%80%8Bff.dev/x")]
    [InlineData("https://kiff%EF%BB%BF.dev/x")]
    [InlineData("https://kiff%E2%81%A0.dev/x")]
    [InlineData("https://ki%CD%8Fff.dev/x")]
    public void Tafs_own_links_are_refused(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u)) return;
        Assert.Equal(LinkRefusal.Own, PageLinks.Refusal(u));
        Assert.Equal(LinkStep.Blocked, PageLinks.Step(u, LinkFrom.Answer));
    }

    [Fact]
    public void Tafs_cloud_s_stream_host_is_one_of_tafs_own()
    {
        Assert.Contains(Tafs.Core.Kiff.KeptSessions.TafsCloudStream.Host, PageLinks.OwnDomains);
        Assert.Null(PageLinks.Refusal(new Uri("https://other.lambda-url.eu-west-1.on.aws/")));
    }

    [Fact]
    public void An_address_whose_host_isn_t_written_after_a_double_slash_never_opens()
    {
        // .NET reads a backslash as a slash, so the host it parses is kiff.dev while the text has no "://".
        var own = new Uri("https:\\\\kiff.dev/x");
        Assert.Equal("kiff.dev", own.Host);
        Assert.Equal(LinkRefusal.Own, PageLinks.Refusal(own));
        var shop = new Uri("https:\\\\shop.example/x");
        Assert.Equal(LinkRefusal.NotSecure, PageLinks.Refusal(shop));
    }

    [Fact]
    public void A_character_outside_the_bmp_stays_whole_in_the_site_shown()
    {
        var u = new Uri("https://\U0001F600.example/");
        Assert.DoesNotContain('\uFFFD', PageLinks.Host(u) ?? "");
        Assert.DoesNotContain('\uFFFD', PageLinks.Message(En, u, LinkFrom.TafAnswer));
    }

    [Fact]
    public void Tafs_own_hosts_are_compared_as_a_browser_resolves_them()
    {
        Assert.Equal("planque.kiff.dev", PageLinks.Comparable("planque%2Ekiff%2Edev"));
        Assert.Equal("planque.kiff.dev", PageLinks.Comparable("planque%252Ekiff%252Edev"));
        Assert.Equal("kiff.dev", PageLinks.Comparable("KIFF.DEV."));
        Assert.Equal("kiff.dev", PageLinks.Comparable("\uFF4B\uFF49\uFF46\uFF46\u3002dev"));
        Assert.Equal("app.kiff.dev", PageLinks.Comparable("app\uFF0Ekiff\uFF61dev"));
        Assert.Null(PageLinks.Refusal(new Uri("https://notkiff.dev/")));
        Assert.Null(PageLinks.Refusal(new Uri("https://kiff.dev.shop.example/")));
        Assert.Equal("A link in a chat never opens tafs itself. This link goes to: \u2066https://kiff.dev/\u2069",
            PageLinks.BlockedBody(En, new Uri("https://kiff.dev/")));
        Assert.Null(PageLinks.Open(En, new Uri("https://kiff.dev/")));
    }

    [Fact]
    public void A_taf_s_answer_always_asks_and_Coach_s_plain_one_opens()
    {
        Assert.Equal(LinkStep.Ask, PageLinks.Step(Otto, LinkFrom.TafAnswer));
        Assert.Equal(LinkStep.Ask, PageLinks.Step(Otto, LinkFrom.TafPageTurn));
        Assert.Equal(LinkStep.Open, PageLinks.Step(Otto, LinkFrom.Answer));
        Assert.Equal("This link opens in your browser. It goes to: \u2066https://www.otto.de/suche/55%20zoll%20fernseher/\u2069",
            PageLinks.Body(En, Otto, LinkFrom.TafAnswer));
        Assert.Equal("It came from a page this taf read. It goes to: \u2066https://www.otto.de/suche/55%20zoll%20fernseher/\u2069",
            PageLinks.Body(En, Otto, LinkFrom.TafPageTurn));
        Assert.StartsWith("\u2066otto.de\u2069\n\n", PageLinks.Message(En, Otto, LinkFrom.TafAnswer), StringComparison.Ordinal);
        foreach (var language in WordBook.Shipped(SharedFiles.Strings))
        {
            var w = WordBook.Load(SharedFiles.Strings, language);
            foreach (var key in new[] { "chat.link_blocked_self_body", "chat.link_confirm_body_taf", "chat.link_confirm_body_plain" })
                Assert.True(w.Has(key), $"{key} in {language}");
        }
    }

    [Theory]
    [InlineData("otto.de.evil.example", "evil.example")]
    [InlineData("otto.de", "otto.de")]
    [InlineData("www.amazon.co.uk", "amazon.co.uk")]
    [InlineData("a.b.shop.com.au", "shop.com.au")]
    [InlineData("192.168.1.10", "192.168.1.10")]
    [InlineData("otto.github.io", "otto.github.io")]
    [InlineData("a.evil.github.io", "evil.github.io")]
    [InlineData("github.io", "github.io")]
    public void The_site_named_is_the_registrable_domain(string host, string site) => Assert.Equal(site, PageLinks.Registrable(host));

    [Fact]
    public void A_mixed_script_host_shows_as_punycode()
    {
        Assert.False(PageLinks.SingleScript("p\u0430ypal"));
        Assert.True(PageLinks.SingleScript("b\u00FCcher"));
        Assert.True(PageLinks.SingleScript("\u043F\u0440\u0438\u043C\u0435\u0440"));
        Assert.True(PageLinks.SingleScript("\u4F8B\u3048"));
        Assert.Equal("pypal-4ve", PageLinks.Punycode("p\u0430ypal"));
        Assert.Equal("pple-43d", PageLinks.Punycode("\u0430pple"));
        Assert.Equal("bcher-kva", PageLinks.Punycode("b\u00FCcher"));
        Assert.Equal("wgv71a119e", PageLinks.Punycode("\u65E5\u672C\u8A9E"));
        Assert.Equal("xn--pypal-4ve.com", PageLinks.Host(new Uri("https://xn--pypal-4ve.com/")));
        if (Uri.TryCreate("https://p\u0430ypal.com/", UriKind.Absolute, out var u)) Assert.Equal("xn--pypal-4ve.com", PageLinks.Host(u));
    }

    [Fact]
    public void A_bare_address_shows_capped_and_clean()
    {
        var shown = PageLinks.Readable(new Uri("https://shop.example/" + string.Concat(Enumerable.Repeat("abcdefghij/", 10))));
        Assert.Equal(PageLinks.Cap, shown.Length);
        Assert.StartsWith("shop.example/abcdefghij/", shown);
        Assert.EndsWith("…", shown);
        Assert.Equal("shop.example/ab", PageLinks.Readable(new Uri("https://shop.example/a%E2%80%AEb")));
        Assert.Equal("otto.de/suche/55 zoll fernseher", PageLinks.Readable(Otto));
        Assert.Equal("otto.de/a b?…", PageLinks.Readable(new Uri("https://www.otto.de/a%20b?x=1")));
        Assert.Equal("shop.example/a%ZZ", PageLinks.Readable(new Uri("https://shop.example/a%ZZ")));
    }

    [Fact]
    public void A_bare_address_counts_characters_as_the_iPad_does()
    {
        // e and a combining accent are one character: the cap counts 64 of them, never cuts one in two.
        var accents = PageLinks.Readable(new Uri("https://shop.example/" + string.Concat(Enumerable.Repeat("e%CC%81", 70))));
        Assert.Equal(PageLinks.Cap, new System.Globalization.StringInfo(accents).LengthInTextElements);
        Assert.EndsWith("e\u0301\u2026", accents);
        // A character with a hidden code point in it (a joined emoji's joiner) is left out whole, as the iPad's filter.
        Assert.Equal("shop.example/ab", PageLinks.Readable(new Uri("https://shop.example/a%F0%9F%91%A8%E2%80%8D%F0%9F%91%A9b")));
        Assert.Equal("shop.example/a\U0001F600b", PageLinks.Readable(new Uri("https://shop.example/a%F0%9F%98%80b")));
    }
}
