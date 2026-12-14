using System.Globalization;
using System.Text;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>
/// Where a chat link is: in Coach's answer, from a page turn, or still being written; or in a taf's answer, from a page turn or
/// not. A taf's links may come from any page it read, so every one asks. <see cref="StillWriting"/> is for Coach's answer
/// drawn as it streams, as the iPad's: Windows reads Coach's answer again once it's written, so nothing passes it yet.
/// </summary>
public enum LinkFrom { Answer, PageTurn, StillWriting, TafAnswer, TafPageTurn }

/// <summary>What a click on a chat link does: open it, ask first, or say it won't open.</summary>
public enum LinkStep { Open, Ask, Blocked }

/// <summary>Why a link doesn't open (the iPad's <c>ChatLinks.Refusal</c>).</summary>
public enum LinkRefusal
{
    /// <summary>Not a clean <c>https</c> address, one with a user or password in it, or one whose host hides a code point.</summary>
    NotSecure,
    /// <summary>tafs' own scheme or one of its services' domains.</summary>
    Own,
}

/// <summary>
/// A link in a chat's answer, as the iPad's <c>PageLinks</c>, <c>ChatLinks</c> and <c>PageLinkGuard</c> (kiff/tafs docs/chat.md,
/// "Links in an answer"). A link that isn't a clean <c>https</c> address, has a user or password in it, hides a code point in its
/// host, or goes to tafs' own scheme or services (<see cref="Refusal"/>) opens nothing, in any answer: "This link won't open",
/// its whole address and Cancel alone. A clean one always asks in a taf's answer, whose links may come from any page it read;
/// in Coach's it asks from a page turn or while the answer is still being written, and otherwise opens at once. The question
/// names the site the link really goes to on its own line first (<see cref="Message"/>), then the whole address.
/// </summary>
public static class PageLinks
{
    /// <summary>
    /// tafs' own scheme and its services' domains, subdomains included: KIFF's (the app's sign-in, approvals and API), tafs
    /// cloud's (its stream's too) and planque's, as the iPad's <c>ChatLinks.ownDomains</c>. A link to one opens tafs itself, or acts on the owner's account in a browser (a sign-in or
    /// approval link), so a page can't hand one over.
    /// </summary>
    public static readonly IReadOnlySet<string> OwnSchemes = new HashSet<string>(["tafs"]);
    public static readonly IReadOnlyList<string> OwnDomains =
        new[] { "kiff.dev", Kiff.KeptSessions.TafsCloud.Host, Kiff.KeptSessions.TafsCloudStream.Host, Kiff.PlanqueProof.Api.Host }.Select(h => h.ToLowerInvariant()).Distinct().ToList();

    /// <summary>Hosts under which anyone can publish their own site, so the site is the label before them.</summary>
    static readonly HashSet<string> SharedSuffixes =
    [
        "github.io", "gitlab.io", "netlify.app", "vercel.app", "pages.dev", "workers.dev", "web.app", "firebaseapp.com",
        "herokuapp.com", "appspot.com", "blogspot.com", "azurewebsites.net", "cloudfront.net", "amazonaws.com", "glitch.me",
        "onrender.com", "fly.dev", "ngrok.io", "ngrok-free.app", "wordpress.com", "wixsite.com", "myshopify.com",
    ];

    static readonly HashSet<string> SecondLevels = ["co", "com", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gob", "nic", "ltd", "plc", "mil"];

    /// <summary>
    /// What a click does: never open what <see cref="Refusal"/> refuses; in a taf's answer, always ask; in Coach's, ask from a
    /// page turn or while it's still being written.
    /// </summary>
    public static LinkStep Step(Uri address, LinkFrom from) =>
        Refusal(address) is not null ? LinkStep.Blocked : from == LinkFrom.Answer ? LinkStep.Open : LinkStep.Ask;

    /// <summary>Why <paramref name="address"/> won't open, or none when it would: tafs' own first, then anything not clean.</summary>
    public static LinkRefusal? Refusal(Uri address)
    {
        if (IsOwn(address)) return LinkRefusal.Own;
        if (!Opens(address) || address.UserInfo.Length > 0 || HidesCodePoints(address)) return LinkRefusal.NotSecure;
        return null;
    }

    /// <summary>
    /// An <c>https</c> address with a host, and nothing in it that could make what's read differ from what opens, as the iPad's
    /// <c>PageLinks.opens</c>: no control, format (a direction mark or override, an isolate) or line-breaking character, as
    /// written or percent-decoded; no space as written; no space in the host, decoded too; and no space but the plain one
    /// anywhere decoded. A percent-encoded plain space in the path or query is fine: it's how a search address writes its
    /// words. An escape that doesn't decode (an invalid UTF-8 byte, a cut-off sequence) isn't clean: what can't be read never
    /// opens. Plain <c>http</c> goes unencrypted; another scheme (<c>tel:</c>, <c>javascript:</c>, an app's) opens something
    /// other than a page. An address whose host can't be read as written (no <c>://</c>) isn't clean either: what's compared
    /// must be what opens.
    /// </summary>
    public static bool Opens(Uri address)
    {
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps || address.Host.Length == 0) return false;
        var written = address.OriginalString;
        if (RawHost(written) is not { Length: > 0 } raw || Decoded(raw) is not { } host || Decoded(written) is not { } decoded) return false;
        return !Hides(written, spaces: true) && !Hides(host, spaces: true) && !Hides(decoded, spaces: false);
    }

    static bool Hides(string text, bool spaces)
    {
        foreach (var r in text.EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(r))
            {
                case UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator:
                    return true;
                case UnicodeCategory.SpaceSeparator when spaces || r.Value != ' ':
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether the host holds a default-ignorable code point, as written or decoded: one a browser's host parsing drops (a
    /// combining grapheme joiner, a variation selector, a Hangul filler). A real site never needs one, so the address may read
    /// as one site and open another. A host escape that doesn't decode hides what's behind it, so it counts.
    /// </summary>
    public static bool HidesCodePoints(Uri address)
    {
        if (RawHost(address.OriginalString) is not { Length: > 0 } host) return false;
        while (true)
        {
            if (host.EnumerateRunes().Any(r => DefaultIgnorable(r.Value))) return true;
            if (Decoded(host) is not { } decoded) return true;
            if (decoded == host) return false;
            host = decoded;
        }
    }

    /// <summary>
    /// tafs' own scheme, or a host that's one of its domains or under one, compared as a browser resolves it
    /// (<see cref="Comparable"/>): the host as written, and the host as parsed, in Unicode and in punycode, so a caller that
    /// hands over an address written another way still finds tafs' own.
    /// </summary>
    public static bool IsOwn(Uri address)
    {
        if (address.IsAbsoluteUri && OwnSchemes.Contains(address.Scheme.ToLowerInvariant())) return true;
        bool Own(string? raw) => raw is { Length: > 0 } && Comparable(raw) is var host
            && OwnDomains.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
        return Own(RawHost(address.OriginalString)) || address.IsAbsoluteUri && (Own(address.Host) || Own(address.IdnHost));
    }

    /// <summary>
    /// A host as a browser would resolve it, for comparing: percent-escapes decoded until nothing changes, compatibility forms
    /// folded (fullwidth letters), default-ignorable code points taken out (a soft hyphen, a zero-width space, a word joiner, a
    /// byte-order mark, a grapheme joiner), the other full stops a browser reads as dots made dots, lowercased, with no dot at
    /// either end.
    /// </summary>
    public static string Comparable(string raw)
    {
        var host = raw;
        while (Uri.UnescapeDataString(host) is var decoded && decoded != host) host = decoded;
        host = host.Normalize(NormalizationForm.FormKC);
        host = string.Concat(host.EnumerateRunes().Where(r => !DefaultIgnorable(r.Value)).Select(r => r.ToString()));
        host = host.Replace('\u3002', '.').Replace('\uFF0E', '.').Replace('\uFF61', '.').ToLowerInvariant();
        return host.Trim('.');
    }

    /// <summary>Unicode's Default_Ignorable_Code_Point (DerivedCoreProperties.txt): what a browser's host parsing drops.</summary>
    static bool DefaultIgnorable(int v) => v is 0x00AD or 0x034F or 0x061C or (>= 0x115F and <= 0x1160) or (>= 0x17B4 and <= 0x17B5)
        or (>= 0x180B and <= 0x180F) or (>= 0x200B and <= 0x200F) or (>= 0x202A and <= 0x202E) or (>= 0x2060 and <= 0x206F)
        or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFEFF or 0xFFA0 or (>= 0xFFF0 and <= 0xFFF8) or (>= 0x1BCA0 and <= 0x1BCA3)
        or (>= 0x1D173 and <= 0x1D17A) or (>= 0xE0000 and <= 0xE0FFF);

    /// <summary>The host as written in the address, escapes and all: after any user and before any port. None without an authority.</summary>
    static string? RawHost(string address)
    {
        var start = address.IndexOf("://", StringComparison.Ordinal);
        if (start < 0) return null;
        var rest = address[(start + 3)..];
        var end = rest.IndexOfAny(['/', '?', '#', '\\']);
        var authority = end < 0 ? rest : rest[..end];
        var at = authority.LastIndexOf('@');
        var host = at < 0 ? authority : authority[(at + 1)..];
        if (host.StartsWith('[')) return host.IndexOf(']') is var close and > 0 ? host[..(close + 1)] : host;
        var colon = host.LastIndexOf(':');
        return colon >= 0 && host[(colon + 1)..].All(char.IsAsciiDigit) ? host[..colon] : host;
    }

    /// <summary>
    /// One percent-decoding, as Foundation's <c>removingPercentEncoding</c>: none for an escape that isn't one or bytes that
    /// aren't UTF-8. The text between escapes is encoded a run at a time, so a character outside the BMP stays whole.
    /// </summary>
    static string? Decoded(string text)
    {
        var bytes = new List<byte>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '%')
            {
                var run = text.IndexOf('%', i) is var next and >= 0 ? next - i : text.Length - i;
                bytes.AddRange(Encoding.UTF8.GetBytes(text.Substring(i, run)));
                i += run - 1;
                continue;
            }
            if (i + 2 >= text.Length || !byte.TryParse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b)) return null;
            bytes.Add(b);
            i += 2;
        }
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes.ToArray()); }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>
    /// The address as the confirm shows it: whole, and isolated left to right (U+2066 … U+2069), so in Arabic, Hebrew or Urdu
    /// the sentence around it can't reorder its parts into an address that isn't the one that opens. It's the escaped form,
    /// the one that's launched: a direction mark or override, a space or a control inside it shows as its <c>%</c> code, so
    /// nothing in the address can hide where it goes. Its host as <c>vectors/link-hosts.json</c> says: a host whose every
    /// label is in one script (<see cref="SingleScript"/>) as its letters, with its punycode in brackets after the whole
    /// address; one with a label that mixes scripts, or that doesn't decode, as punycode alone; an ASCII host as it is.
    /// </summary>
    public static string Shown(Uri address) => "\u2066" + Written(address) + "\u2069";

    /// <summary>The host in punycode; one .NET couldn't put in ASCII shows as its codes, never as letters.</summary>
    static string AsciiHost(Uri address) => address.IdnHost.All(char.IsAscii) ? address.IdnHost : Uri.EscapeDataString(address.Host);

    /// <summary>
    /// The address built from its escaped parts with the host in punycode: the scheme and any user part as the parser read
    /// them, the host, a port that isn't the scheme's own, the path and query, and the fragment.
    /// </summary>
    internal static string FromParts(Uri address) =>
        address.GetComponents(UriComponents.Scheme | UriComponents.UserInfo, UriFormat.UriEscaped) + AsciiHost(address)
        + (address.IsDefaultPort ? "" : ":" + address.Port.ToString(System.Globalization.CultureInfo.InvariantCulture))
        + address.PathAndQuery + address.Fragment;

    static string Written(Uri address)
    {
        var escaped = address.AbsoluteUri;
        if (address.HostNameType != UriHostNameType.Dns || address.Host.Length == 0) return escaped;
        // AbsoluteUri writes the host as Unicode, where the parser placed it: after the scheme's "//" and any user part,
        // never a copy of the host written into that part.
        var at = address.GetComponents(UriComponents.Scheme | UriComponents.UserInfo, UriFormat.UriEscaped).Length;
        var shown = address.Host;
        // Where the host isn't found as AbsoluteUri wrote it, the address is built again from its parts with the host in
        // punycode: never AbsoluteUri's letters with nothing beside them.
        if (!escaped.AsSpan(at).StartsWith(shown, StringComparison.Ordinal)) return FromParts(address);
        var rest = escaped[(at + shown.Length)..];
        var ascii = AsciiHost(address);
        if (ascii != address.IdnHost) return escaped[..at] + ascii + rest;
        string letters;
        try { letters = new System.Globalization.IdnMapping().GetUnicode(ascii); }
        catch (ArgumentException) { letters = ascii; }
        if (letters == ascii || !letters.Split('.').All(SingleScript)) return escaped[..at] + ascii + rest;
        return escaped[..at] + letters + rest + " (" + ascii + ")";
    }

    /// <summary>The most characters a bare address shows in the chat (the iPad's <c>ChatLinks.cap</c>).</summary>
    public const int Cap = 64;

    /// <summary>
    /// A bare address as the chat shows it, as the iPad's <c>ChatLinks.shown</c>: the host first (<see cref="Host"/>), the path
    /// percent-decoded without its last slash, the query as "?…", no direction mark, control, format or line-breaking
    /// character, and at most <see cref="Cap"/> characters as a reader counts them, cut with "…". What opens is the address itself, never these words.
    /// </summary>
    public static string Readable(Uri address)
    {
        var path = Decoded(address.AbsolutePath) ?? address.AbsolutePath;
        if (path.EndsWith('/')) path = path[..^1];
        var shown = (Host(address) ?? address.AbsoluteUri) + path + (address.Query.Length > 0 ? "?\u2026" : "");
        // Counted and kept as the iPad's characters (grapheme clusters): one with a hidden code point in it is left out whole.
        var kept = new List<string>();
        var each = StringInfo.GetTextElementEnumerator(Locale.WithoutDirection(shown));
        while (each.MoveNext())
        {
            var character = each.GetTextElement();
            if (!character.EnumerateRunes().Any(r => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
                kept.Add(character);
        }
        return kept.Count > Cap ? string.Concat(kept.Take(Cap - 1)) + "\u2026" : string.Concat(kept);
    }

    /// <summary>
    /// A link's whole host in the form every app shows where a link really goes (the host half of <c>vectors/link-hosts.json</c>):
    /// a host whose every label is in one script (<see cref="SingleScript"/>) as its letters with its punycode in brackets; one
    /// with a label that mixes scripts, is in a script not listed, or doesn't decode, as punycode alone; an ASCII host as it is.
    /// An address by number as it is. Read as a browser reads it (UTS 46, nontransitional). None for an address with no host, or
    /// a host with no punycode form to show.
    /// </summary>
    public static string? HostShown(Uri address)
    {
        if (!address.IsAbsoluteUri) return null;
        if (address.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6) return address.Host;
        if (address.HostNameType != UriHostNameType.Dns || address.IdnHost.ToLowerInvariant() is not { Length: > 0 } ascii
            || !ascii.All(char.IsAscii))
            return null;
        string letters;
        try { letters = new IdnMapping().GetUnicode(ascii); }
        catch (ArgumentException) { return ascii; }
        return letters == ascii || !letters.Split('.').All(SingleScript) ? ascii : letters + " (" + ascii + ")";
    }

    /// <summary>
    /// The host as the question shows it, as the iPad's <c>ChatLinks.host</c>: lowercased, a label that mixes scripts in
    /// punycode, no "www.". None for an address with no host.
    /// </summary>
    public static string? Host(Uri address)
    {
        if (!address.IsAbsoluteUri || address.Host.ToLowerInvariant() is not { Length: > 0 } encoded) return null;
        var raw = Decoded(encoded) ?? encoded;
        var host = string.Join('.', raw.Split('.').Select(l => l.All(char.IsAscii) || SingleScript(l) ? l : "xn--" + (Punycode(l) ?? l)));
        return host.StartsWith("www.", StringComparison.Ordinal) && host.Length > 4 ? host[4..] : host;
    }

    /// <summary>
    /// The part of a host someone registered, which is what the owner should read: its last two labels, or three under a
    /// country's second level (<c>shop.co.uk</c>) or a host anyone can publish under (<c>someone.github.io</c>). An IP address
    /// is itself.
    /// </summary>
    public static string Registrable(string host)
    {
        var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length <= 2 || labels.All(l => int.TryParse(l, NumberStyles.None, CultureInfo.InvariantCulture, out _))) return host;
        var n = labels.Length;
        var shared = SharedSuffixes.Contains(labels[n - 2] + "." + labels[n - 1]);
        var take = shared || (labels[n - 1].Length == 2 && SecondLevels.Contains(labels[n - 2])) ? 3 : 2;
        return string.Join('.', labels[^take..]);
    }

    /// <summary>
    /// Whether a host label's letters are all in one script (digits and hyphens go with any). Han, kana and Hangul count as one,
    /// as Japanese and Korean names mix them. A letter in no script listed here counts as mixing.
    /// </summary>
    public static bool SingleScript(string label)
    {
        int? seen = null;
        foreach (var r in label.EnumerateRunes())
        {
            if (r.IsAscii && !Rune.IsLetter(r)) continue;
            if (Script(r.Value) is not { } script) return false;
            if (seen is { } s && s != script) return false;
            seen = script;
        }
        return true;
    }

    static int? Script(int v) => v switch
    {
        >= 0x41 and <= 0x5A or >= 0x61 and <= 0x7A or >= 0xC0 and <= 0x24F or >= 0x1E00 and <= 0x1EFF => 1, // Latin
        >= 0x370 and <= 0x3FF or >= 0x1F00 and <= 0x1FFF => 2,                                             // Greek
        >= 0x400 and <= 0x52F => 3,                                                                         // Cyrillic
        >= 0x530 and <= 0x58F => 4,                                                                         // Armenian
        >= 0x590 and <= 0x5FF => 5,                                                                         // Hebrew
        >= 0x600 and <= 0x6FF or >= 0x750 and <= 0x77F => 6,                                               // Arabic
        >= 0x900 and <= 0x97F => 7,                                                                         // Devanagari
        >= 0x980 and <= 0x9FF => 8,                                                                         // Bengali
        >= 0xE00 and <= 0xE7F => 9,                                                                         // Thai
        >= 0x10A0 and <= 0x10FF => 10,                                                                      // Georgian
        >= 0x3040 and <= 0x30FF or >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xAC00 and <= 0xD7AF => 11, // Han, kana, Hangul
        _ => null,
    };

    /// <summary>RFC 3492's encoder, as the iPad's <c>Punycode.encode</c>: the label's ASCII, a hyphen when there is any, then the rest as deltas.</summary>
    public static string? Punycode(string label)
    {
        const int Base = 36, TMin = 1, TMax = 26, Skew = 38, Damp = 700;
        var input = label.EnumerateRunes().Select(r => r.Value).ToArray();
        var output = new StringBuilder();
        foreach (var c in input.Where(c => c < 0x80)) output.Append((char)c);
        var basic = output.Length;
        var handled = basic;
        if (basic > 0) output.Append('-');
        int n = 0x80, bias = 72;
        long delta = 0;
        static char Digit(int d) => (char)(d < 26 ? d + 97 : d + 22);
        static int Adapt(long d, int count, bool first)
        {
            d = first ? d / Damp : d / 2;
            d += d / count;
            var k = 0;
            while (d > ((Base - TMin) * TMax) / 2) { d /= Base - TMin; k += Base; }
            return (int)(k + (Base - TMin + 1) * d / (d + Skew));
        }
        while (handled < input.Length)
        {
            var m = input.Where(c => c >= n).DefaultIfEmpty(-1).Min();
            if (m < 0) return null;
            delta += (long)(m - n) * (handled + 1);
            if (delta > int.MaxValue) return null;
            n = m;
            foreach (var c in input)
            {
                if (c < n) delta++;
                if (c != n) continue;
                var q = delta;
                for (var k = Base; ; k += Base)
                {
                    var t = k <= bias ? TMin : k >= bias + TMax ? TMax : k - bias;
                    if (q < t) break;
                    output.Append(Digit((int)(t + (q - t) % (Base - t))));
                    q = (q - t) / (Base - t);
                }
                output.Append(Digit((int)q));
                bias = Adapt(delta, handled + 1, handled == basic);
                delta = 0;
                handled++;
            }
            delta++;
            n++;
        }
        return output.ToString();
    }

    /// <summary>"Open this link?" (<c>chat.link_confirm_title</c>).</summary>
    public static string Title(WordBook w) => w.Get("chat.link_confirm_title");

    /// <summary>
    /// The question's line, by where the link is, the address <see cref="Shown"/>: from a page Coach read
    /// (<c>chat.link_confirm_body</c>), in Coach's answer still being written (<c>chat.link_confirm_body_live</c>), from a page a
    /// taf read (<c>chat.link_confirm_body_taf</c>), or any other link in a taf's answer (<c>chat.link_confirm_body_plain</c>).
    /// </summary>
    public static string Body(WordBook w, Uri address, LinkFrom from = LinkFrom.PageTurn) => w.Get(from switch
    {
        LinkFrom.StillWriting => "chat.link_confirm_body_live",
        LinkFrom.TafPageTurn => "chat.link_confirm_body_taf",
        LinkFrom.TafAnswer => "chat.link_confirm_body_plain",
        _ => "chat.link_confirm_body",
    }, ("address", Shown(address)));

    /// <summary>"This link won't open" (<c>chat.link_blocked_title</c>).</summary>
    public static string BlockedTitle(WordBook w) => w.Get("chat.link_blocked_title");

    /// <summary>
    /// Why it won't open, the address <see cref="Shown"/>: a chat never opens tafs itself (<c>chat.link_blocked_self_body</c>),
    /// else tafs opens only secure web pages from a chat (<c>chat.link_blocked_body</c>).
    /// </summary>
    public static string BlockedBody(WordBook w, Uri address) =>
        w.Get(Refusal(address) == LinkRefusal.Own ? "chat.link_blocked_self_body" : "chat.link_blocked_body", ("address", Shown(address)));

    /// <summary>
    /// What the dialog says: the site the link really goes to on its own line first, left to right (the registrable part of the
    /// host after any user, so a long path, a subdomain or the link's words can't hide it), then why it won't open or the
    /// question's line. Only the line, with no site, for an address with no host.
    /// </summary>
    public static string Message(WordBook w, Uri address, LinkFrom from)
    {
        var line = Step(address, from) == LinkStep.Blocked ? BlockedBody(w, address) : Body(w, address, from);
        return Host(address) is { } host ? "\u2066" + Registrable(host) + "\u2069\n\n" + line : line;
    }

    /// <summary>"Open" (<c>chat.link_confirm_open</c>), only for an address <see cref="Refusal"/> lets open; else none, and Cancel alone.</summary>
    public static string? Open(WordBook w, Uri address) => Refusal(address) is null ? w.Get("chat.link_confirm_open") : null;
}
