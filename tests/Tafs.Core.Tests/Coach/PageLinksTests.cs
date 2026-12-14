using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A link from a page turn asks before it opens, as the phones' PageLinkGuard: only a taf's answer that tafs cloud marks
/// <c>page_turn: true</c>, the whole address shown left to right, and only https opened.
/// </summary>
[Part("coach")]
public class PageLinksTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static IReadOnlyList<ChatMessage> Messages(string json) =>
        CoachThread.Read(JsonDocument.Parse(json).RootElement)!.Items.Select(i => i.Message).OfType<ChatMessage>().ToList();

    [Fact]
    public void Only_a_taf_s_answer_marked_page_turn_true_asks()
    {
        var messages = Messages("""
            {"messages": [
              {"at": "2026-11-24T08:00:00Z", "from": "owner", "text": "What's on this page?", "session": "s1", "id": "s1.in", "reading": "shop.example", "page_turn": true},
              {"at": "2026-11-24T08:00:05Z", "from": "taf", "text": "See [the offer](https://shop.example/o)", "session": "s1", "page_turn": true},
              {"at": "2026-11-24T08:01:00Z", "from": "taf", "text": "A plain answer", "session": "s1"},
              {"at": "2026-11-24T08:02:00Z", "from": "taf", "text": "Not a flag", "session": "s1", "page_turn": "true"},
              {"at": "2026-11-24T08:03:00Z", "from": "taf", "text": "Off", "session": "s1", "page_turn": false}]}
            """);
        Assert.Equal([false, true, false, false, false], messages.Select(m => m.PageTurn));
    }

    [Theory]
    [InlineData("https://shop.example/offer?id=1", true)]
    [InlineData("http://shop.example/offer", false)]
    [InlineData("mailto:someone@shop.example", false)]
    [InlineData("ftp://shop.example/file", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("tel:+3312345678", false)]
    [InlineData("file:///C:/Windows/notepad.exe", false)]
    public void Only_https_is_opened(string address, bool opens)
    {
        var uri = new Uri(address);
        Assert.Equal(opens, PageLinks.Opens(uri));
        Assert.Equal(opens ? En.Get("chat.link_confirm_open") : null, PageLinks.Open(En, uri));
    }

    /// <summary>
    /// In Arabic, Hebrew and Urdu, right-to-left letters or a right-to-left override in a link's path or query show as their
    /// <c>%</c> codes inside the one isolated run, so none of them can reorder what the person reads of the address.
    /// </summary>
    [Theory]
    [InlineData("https://shop.example/\u0645\u0646\u062A\u062C/1", "https://shop.example/%D9%85%D9%86%D8%AA%D8%AC/1")]
    [InlineData("https://shop.example/a\u202Egnp.exe", "https://shop.example/a%E2%80%AEgnp.exe")]
    [InlineData("https://shop.example/a?q=\u05E9\u05DC\u05D5\u05DD", "https://shop.example/a?q=%D7%A9%D7%9C%D7%95%D7%9D")]
    public void A_right_to_left_path_or_query_shows_as_its_codes_in_one_run_in_every_right_to_left_language(string written, string shown)
    {
        foreach (var language in new[] { "ar", "he", "ur" })
        {
            var body = PageLinks.Body(WordBook.Load(SharedFiles.Strings, language), new Uri(written));
            Assert.Contains("\u2068" + shown + "\u2069", body, StringComparison.Ordinal);
            Assert.Single(body, c => c == '\u2068');
        }
    }

    /// <summary>
    /// Every case of the shared host table (<c>shared/vectors/link-hosts.json</c>) shows as it says: an ASCII host as it is, a
    /// one-script host as its letters with its punycode after the address, a mixed label or a script not listed as punycode
    /// alone, the path and the query as their <c>%</c> codes.
    /// </summary>
    [Fact]
    public void Every_case_of_the_shared_host_table_shows_as_it_says()
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "link-hosts.json")))!;
        var cases = vector["cases"]!.AsArray();
        Assert.True(cases.Count > 20);
        foreach (var c in cases)
        {
            var address = (string)c!["address"]!;
            Assert.True(Uri.TryCreate(address, UriKind.Absolute, out var uri), address);
            Assert.Equal("\u2066" + (string)c["shown"]! + "\u2069", PageLinks.Shown(uri!));
        }
    }

    /// <summary>
    /// The host is found where the parser put it, after any user part: a lookalike behind "x@" shows in punycode as it does
    /// without one, and a copy of the host written into the user part never takes the letters.
    /// </summary>
    [Theory]
    [InlineData("https://x@p\u0430ypal.com/", "https://x@xn--pypal-4ve.com/")]
    [InlineData("https://user:pw@caf\u00e9.example/a", "https://user:pw@caf\u00e9.example/a (xn--caf-dma.example)")]
    [InlineData("https://caf\u00e9.example@caf\u00e9.example/", "https://caf%C3%A9.example@caf\u00e9.example/ (xn--caf-dma.example)")]
    public void A_user_part_never_moves_where_the_host_shows(string written, string shown)
    {
        var uri = new Uri(written);
        Assert.Equal("\u2066" + shown + "\u2069", PageLinks.Shown(uri));
    }

    /// <summary>
    /// The fallback, for a host not found where AbsoluteUri wrote it, fails closed: the same address rebuilt from its parts,
    /// with the host in punycode and never in letters. Over every case of the shared host table, it's the address the confirm
    /// shows with the letters and their brackets taken off.
    /// </summary>
    [Fact]
    public void The_fallback_rebuilds_the_address_with_its_host_in_punycode()
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "link-hosts.json")))!;
        foreach (var c in vector["cases"]!.AsArray())
        {
            var uri = new Uri((string)c!["address"]!);
            if (uri.HostNameType != UriHostNameType.Dns) continue;
            var built = PageLinks.FromParts(uri);
            Assert.True(built.All(char.IsAscii), built);
            var shown = (string)c["shown"]!;
            var bracket = shown.LastIndexOf(" (xn--", StringComparison.Ordinal);
            var expected = bracket < 0 ? shown : shown[..bracket].Replace(new System.Globalization.IdnMapping().GetUnicode(uri.IdnHost), uri.IdnHost, StringComparison.Ordinal);
            Assert.Equal(expected, built);
        }
        Assert.Equal("https://x@xn--pypal-4ve.com:8443/a%20b?c=1#d", PageLinks.FromParts(new Uri("https://x@p\u0430ypal.com:8443/a b?c=1#d")));
        Assert.Equal("https://user:pw@xn--caf-dma.example/", PageLinks.FromParts(new Uri("https://user:pw@caf\u00e9.example/")));
        Assert.Equal("http://shop.example/", PageLinks.FromParts(new Uri("http://shop.example:80/")));
        // No address .NET parses was found to reach the fallback (the user part, a port, an IDN, an RTL label all find the
        // host), so it's checked in the source: Written falls back to these parts, never to AbsoluteUri's letters.
        var source = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.Core", "Coach", "PageLinks.cs")).ReplaceLineEndings("\n");
        Assert.Contains("if (!escaped.AsSpan(at).StartsWith(shown, StringComparison.Ordinal)) return FromParts(address);", source);
    }

    [Fact]
    public void The_confirm_shows_the_whole_address_isolated_left_to_right()
    {
        var uri = new Uri("https://shop.example/a/b?c=1#d");
        Assert.Equal("\u2066https://shop.example/a/b?c=1#d\u2069", PageLinks.Shown(uri));
        Assert.Equal("Open this link?", PageLinks.Title(En));
        Assert.Equal("It came from a page Coach read. It goes to: \u2066https://shop.example/a/b?c=1#d\u2069", PageLinks.Body(En, uri));
        // In a right-to-left language too, the address stays one isolated run: the line's own isolate (U+2068 … U+2069) takes
        // the place of U+2066, and the scheme's first letter sets it left to right. Compared ordinally: a culture compare skips
        // both isolates and would pass with neither there.
        var ar = WordBook.Load(SharedFiles.Strings, "ar");
        var body = PageLinks.Body(ar, uri);
        Assert.Contains("\u2068https://shop.example/a/b?c=1#d\u2069", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2066", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Its_words_are_in_every_shipped_language()
    {
        foreach (var language in WordBook.Shipped(SharedFiles.Strings))
        {
            var w = WordBook.Load(SharedFiles.Strings, language);
            foreach (var key in new[] { "chat.link_confirm_title", "chat.link_confirm_body", "chat.link_confirm_open", "common.cancel" })
                Assert.True(w.Has(key), $"{key} in {language}");
            Assert.Contains("https://x.example/", PageLinks.Body(w, new Uri("https://x.example/")));
        }
    }

    /// <summary>
    /// What could hide where an address goes shows as its % code, and the address can't be opened from the confirm: as written
    /// or percent-decoded, a space, a control or a format character gets Cancel alone.
    /// </summary>
    [Theory]
    [InlineData("https://shop.example/a\u202Egnp.exe", "https://shop.example/a%E2%80%AEgnp.exe")]
    [InlineData("https://shop.example/a\u200Fb", "https://shop.example/a%E2%80%8Fb")]
    [InlineData("https://shop.example/a b", "https://shop.example/a%20b")]
    [InlineData("https://shop.example/x", "https://shop.example/%07x")]
    [InlineData("https://shop.example/a%E2%80%AEb", "https://shop.example/a%E2%80%AEb")]
    [InlineData("https://shop.example/a%E2%81%A6b", "https://shop.example/a%E2%81%A6b")]
    public void A_direction_mark_a_space_or_a_control_shows_as_its_code_and_never_opens(string written, string shown)
    {
        var uri = new Uri(written);
        Assert.Equal("\u2066" + shown + "\u2069", PageLinks.Shown(uri));
        Assert.False(PageLinks.Opens(uri));
        Assert.Null(PageLinks.Open(En, uri));
        Assert.Equal(shown, uri.AbsoluteUri);
    }

    /// <summary>
    /// The 09:23 ruling: any chat link that isn't clean https says it won't open, in any answer; a clean one opens at once in an
    /// answer, and asks first from a page turn or an answer still being written.
    /// </summary>
    [Theory]
    [InlineData("https://shop.example/o", LinkFrom.Answer, LinkStep.Open)]
    [InlineData("https://shop.example/o", LinkFrom.PageTurn, LinkStep.Ask)]
    [InlineData("https://shop.example/o", LinkFrom.StillWriting, LinkStep.Ask)]
    [InlineData("http://shop.example/o", LinkFrom.Answer, LinkStep.Blocked)]
    [InlineData("mailto:a@shop.example", LinkFrom.Answer, LinkStep.Blocked)]
    [InlineData("http://shop.example/o", LinkFrom.PageTurn, LinkStep.Blocked)]
    [InlineData("https://shop.example/a%E2%80%AEb", LinkFrom.Answer, LinkStep.Blocked)]
    public void Each_link_s_click_by_where_it_is(string address, LinkFrom from, LinkStep step) =>
        Assert.Equal(step, PageLinks.Step(new Uri(address), from));

    [Fact]
    public void A_link_that_won_t_open_and_one_in_an_answer_still_being_written_say_so()
    {
        var https = new Uri("https://shop.example/o");
        var http = new Uri("http://shop.example/o");
        Assert.Equal("This link won't open", PageLinks.BlockedTitle(En));
        Assert.Equal("tafs opens only secure web pages from a chat. This link goes to: \u2066http://shop.example/o\u2069", PageLinks.BlockedBody(En, http));
        Assert.Equal("This answer is still being written. This link goes to: \u2066https://shop.example/o\u2069", PageLinks.Body(En, https, LinkFrom.StillWriting));
        Assert.StartsWith("It came from a page Coach read.", PageLinks.Body(En, https, LinkFrom.PageTurn));
        foreach (var language in WordBook.Shipped(SharedFiles.Strings))
        {
            var w = WordBook.Load(SharedFiles.Strings, language);
            foreach (var key in new[] { "chat.link_blocked_title", "chat.link_blocked_body", "chat.link_confirm_body_live" })
                Assert.True(w.Has(key), $"{key} in {language}");
            Assert.Contains("http://shop.example/o", PageLinks.BlockedBody(w, http));
            Assert.Contains("https://shop.example/o", PageLinks.Body(w, https, LinkFrom.StillWriting));
        }
    }
}
