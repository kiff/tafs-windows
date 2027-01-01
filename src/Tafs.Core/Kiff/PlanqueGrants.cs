using System.Security.Cryptography;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>One tool a grant asks for: its tool at the vendor, its name in KIFF, its title for people, and whether it only reads.</summary>
public sealed record GrantTool(string Tool, string? Name = null, string? Title = null, bool? ReadOnly = null, bool? SetupReads = null)
{
    /// <summary>One of the taf's own tools, not Setup's read.</summary>
    public bool Tafs => SetupReads != true;
    /// <summary>Its name in KIFF and at the relay: the Card's action.</summary>
    public string Action => Name ?? Tool;
}

/// <summary>What a grant asks for: the vendor's server, the taf's agent, its tools, a managed provider's connector, and its kind (<c>api_key</c>).</summary>
public sealed record GrantRequest(string Server, string Agent, IReadOnlyList<GrantTool> Tools, string? Provider = null, string? Toolkit = null,
    bool HasConnector = false, string? Kind = null);

/// <summary>A connection's health for people, as planque writes it: <c>state</c>, <c>ok</c> only while it works, and its words.</summary>
public sealed record GrantHealth(string State, bool Ok, string Words);

/// <summary>One thing the person can do with a connection now, as planque offers it: its id, words, how, and what it stops.</summary>
public sealed record GrantAction(string Id, string Words, string How, string? Stops);

/// <summary>
/// A grant as planque lists it (the iPad's <c>PlanqueClient.Grant</c>): what a taf asks to connect, its status, the words the
/// person reads before approving, and its digest. <see cref="DigestMatches"/> is set by the read, never read from planque: the
/// digest is the hash of what it covers as received, and only then may it be approved.
/// </summary>
/// <summary>A browser connection's Chrome: planque's id for it, its name as paired, and the sites the connection opens.</summary>
public sealed record ChromeConnection(string ChromeId, string? ChromeName, IReadOnlyList<string> Sites);

/// <summary>planque's <c>setup_reads_ask</c> on a grant: every Setup read on it, in KIFF's names, sorted, and the digest the approve signs.</summary>
public sealed record SetupReadsAsk(IReadOnlyList<string> Tools, string Digest);

/// <summary>
/// A file an app that reaches only picked files may act on (Google Sheets with <c>drive.file</c>): planque's id for it and its
/// title as planque keeps it.
/// </summary>
public sealed record PickedFile(string Id, string Title)
{
    /// <summary>The title as drawn, with no direction mark or other hidden character; the id when no title is left.</summary>
    public string ShownTitle
    {
        get
        {
            var b = new System.Text.StringBuilder(Title.Length);
            for (var i = 0; i < Title.Length; i += char.IsSurrogatePair(Title, i) ? 2 : 1)
            {
                var piece = char.IsSurrogatePair(Title, i) ? Title.Substring(i, 2) : Title[i].ToString();
                if (!Tafs.Core.Account.BuyingProfile.HasHidden(piece)) b.Append(piece);
            }
            var shown = b.ToString().Trim();
            return shown.Length > 0 ? shown : Id;
        }
    }
}

/// <summary>
/// A pick waiting for this PC's signature (planque's <c>picking</c>): the files picked on planque's page, and whether it's a
/// change of a connected grant's files (<c>change</c>) or this sign-in's.
/// </summary>
public sealed record Picking(IReadOnlyList<PickedFile> Files, bool Change);

/// <summary>
/// Where a connection's browser runs, read from <c>request.browser</c> alone (as Linux's <c>connections::Browser</c>): none sent,
/// KIFF's hosted browser (no <c>driver</c>), the owner's own Chrome (<c>driver: extension</c>, with or without a paired Chrome's
/// id), or a shape this PC can't read.
/// </summary>
public enum GrantBrowser { None, Hosted, OwnChrome, Unread }

public sealed record PlanqueGrant(string Id, string Status, string Text, string Digest, GrantRequest Request, IReadOnlyList<(string At, string What)> Events)
{
    public string? StatusWords { get; init; }
    /// <summary>
    /// <see cref="StatusWords"/> when they say something: planque's words for where it stands, in the person's language. planque's
    /// <c>reason</c> is English, for its log, so it isn't kept here and no screen can draw it.
    /// </summary>
    public string? Said => StatusWords?.Trim() is { Length: > 0 } said ? said : null;
    /// <summary>
    /// Its person said no to the request, on any device or in the chat (planque's <c>failed_cause</c>, <c>declined</c>): a no, and
    /// nothing that broke. planque keeps the status <c>failed</c> beside it; a cause this PC doesn't know leaves it failed.
    /// </summary>
    public bool Declined { get; init; }
    /// <summary>Where this connection's browser runs (<see cref="GrantBrowser"/>), whatever else <c>request.browser</c> carries.</summary>
    public GrantBrowser Browser { get; init; }
    /// <summary>
    /// A browser connection on the owner's own Chrome (<c>request.browser</c>, <c>driver: extension</c>): the Chrome it runs in,
    /// that Chrome's name as paired, and its sites. None for any other connection (docs/chrome.md, "Your Chrome" 4).
    /// </summary>
    public ChromeConnection? Chrome { get; init; }
    public IReadOnlyList<string>? Terms { get; init; }
    /// <summary>
    /// The account it works in, as a person reads it: planque's <c>account</c>, and for an app joined through the sign-in partner its
    /// <c>account_name</c>, since there <c>account</c> is the partner's own id for the connection (<c>ca_…</c>), which means nothing to anybody.
    /// </summary>
    public string? Account { get; init; }
    public string? Title { get; init; }
    public IReadOnlyList<string>? UsedBy { get; init; }
    public GrantHealth? Health { get; init; }
    public IReadOnlyList<GrantAction>? Actions { get; init; }
    public IReadOnlyList<string>? Tools { get; init; }
    public bool? SignedIn { get; init; }
    /// <summary>
    /// planque's <c>sign_in_tap</c>: signing in here gives nothing by itself, so the person's own session opens it, with no
    /// signature (<see cref="ApprovalWindow.SignInOpenPath"/>). Only planque's own <c>true</c> says so; left out, it's signed as ever. And
    /// only on a grant that asks for the sign-in alone, as this PC reads it: with a tool, a browser, a profile or Setup's reads in it,
    /// a mark set wrongly opens nothing.
    /// </summary>
    public bool SignInTap
    {
        get => signInTap && Request.Tools.Count == 0 && Browser == GrantBrowser.None && Profile is null && !Reasked;
        init => signInTap = value;
    }
    readonly bool signInTap;
    public string? HeldUntil { get; init; }
    public string? Entry { get; init; }
    public string? Provider { get; init; }
    public string? AgentName { get; init; }
    public string? VendorName { get; init; }
    /// <summary>
    /// How planque signs it in again once signed out (the iPad's <c>reconnect</c>): <c>fresh</c>, a new sign-in that can't be
    /// compared with the old account (<c>connect-fresh</c>); else, or absent, on the same account.
    /// </summary>
    public string? Reconnect { get; init; }
    /// <summary>
    /// What a new sign-in brings back, in planque's order (<c>fresh_moves</c>), served only on the grant read alone by its person's own
    /// session (<see cref="FreshSignIn"/>); none on the list, and none from a planque before it.
    /// </summary>
    public IReadOnlyList<FreshMove>? FreshMoves { get; init; }
    /// <summary>
    /// Whether planque served <c>fresh_moves</c> at all: one served that can't be read whole (<see cref="FreshMoves"/> none) is no list,
    /// and never the same as one not served.
    /// </summary>
    public bool FreshMovesServed { get; init; }
    /// <summary>
    /// The account a new sign-in landed on, once planque holds that sign-in for its person's yes over it (<c>fresh_landed</c>,
    /// <see cref="FreshLandedOn"/>): served on the grant read alone; none where planque holds none, or serves one that can't be read.
    /// </summary>
    public FreshLanded? FreshLanded { get; init; }
    /// <summary>Whether planque served <c>fresh_landed</c> at all: one served that can't be read is a hold no yes can be given over.</summary>
    public bool FreshLandedServed { get; init; }
    public bool DigestMatches { get; init; }
    /// <summary>
    /// The digest of the request alone, worked out by this PC from the request as received, whatever language planque listed the
    /// grant in: the one a draft names its connections by (<c>AgentDraft.Connects</c>). None for a request JCS refuses.
    /// </summary>
    public string? RequestDigest { get; init; }
    /// <summary>The connection's <c>kiff.profile.v1</c> in the request, as planque sent it: its digest covers it.</summary>
    public JcsValue? Profile { get; init; }
    /// <summary>
    /// Setup's reads asked again on this connection (planque's re-ask): waiting for the owner's approve, which re-issues
    /// Setup's read Card. Read leniently (<see cref="PlanqueGrants.ReadsAsk"/>).
    /// </summary>
    public SetupReadsAsk? SetupReadsAsk { get; init; }
    /// <summary>
    /// Whether planque sent any <c>setup_reads_ask</c> at all, well-formed or not: what keeps a re-ask from being approved or
    /// sent from this PC, so a malformed one fails closed (<see cref="SetupReadsAsk"/> alone is for drawing its kinds).
    /// </summary>
    public bool Reasked { get; init; }
    /// <summary>
    /// For an app that reaches only the files the owner picks: the files it may act on, as planque keeps them. None for any
    /// other app, and none for a Sheets connection approved before picks, which keeps its old sign-in until connected anew.
    /// </summary>
    public IReadOnlyList<PickedFile>? Picked { get; init; }
    /// <summary>A pick waiting for this PC's signature, read leniently (<see cref="PlanqueGrants.PickingOf"/>).</summary>
    public Picking? Picking { get; init; }

    /// <summary>It reaches only the files the owner picked, and has some: its row lists them and offers to change them.</summary>
    public bool PicksFiles => Picked is { Count: > 0 };
    /// <summary>The files picked for this sign-in, signed with its confirm (exactly these); none for any other sign-in.</summary>
    public IReadOnlyList<PickedFile>? PickedForSignIn => Picking is { Change: false, Files.Count: > 0 } p ? p.Files : null;
    /// <summary>The files a change picked, waiting to be signed on their own.</summary>
    public IReadOnlyList<PickedFile>? PickedForChange => Picking is { Change: true, Files.Count: > 0 } p ? p.Files : null;
    /// <summary>Files as one line, by their titles, in the order planque keeps them.</summary>
    public static string ShownTitles(IEnumerable<PickedFile> files) => string.Join(", ", files.Select(f => f.ShownTitle));

    /// <summary>The vendor's name, as planque gives it, else its server.</summary>
    public string Vendor => VendorName ?? Request.Server;
    public bool Connected => Status == "connected";
    public bool Listed => Status == "listed";
    public bool NeedsReconnect => Status == "needs_reconnect";
    public bool TakesKey => Request.Kind == "api_key";
    /// <summary>Sign in again is a new sign-in (<c>connect-fresh</c>), never a reconnect planque would refuse.</summary>
    public bool ReconnectsFresh => Reconnect == "fresh";
    /// <summary>
    /// A managed provider's connection, connected (the iPad's <c>signsInThroughProvider</c>): planque can't sign it in again in
    /// place, since it can't tell which account a new sign-in at the provider is, so it's removed and connected again instead.
    /// </summary>
    public bool SignsInThroughProvider => Request.HasConnector && Connected && !TakesKey;
    public bool HoldsSignIn => Listed || (Status == "pending" && SignedIn == true);
}

/// <summary>
/// planque's grants, read as this device (the iPad's <c>PlanqueClient.grants</c>): <c>GET /v1/accounts/{tenant}/grants</c>
/// on planque, signed with <c>Planque-Device-Signature</c> and never with KIFF's token. Each grant's digest is checked here.
/// </summary>
public static class PlanqueGrants
{
    /// <summary>
    /// The account's grants, read as strictly as the iPad's decoder: one it can't read fails the whole read (none). Each
    /// one's digest is checked against what it covers (<see cref="DigestCovers"/>), from the answer's own bytes, numbers as
    /// written. Each grant is paired with its own entry in those bytes, by its place in the list, never looked up by its id:
    /// with a repeated id, one request's digest could vouch for another's. So a repeated id, or bytes that list another
    /// number of grants, fails the read.
    /// </summary>
    public static IReadOnlyList<PlanqueGrant>? Read(byte[] answer)
    {
        return ReadList(answer);
    }

    /// <summary>
    /// One grant read alone (<c>GET …/grants/{id}</c>, <see cref="AlonePath"/>), read and checked as one entry of the list is, its
    /// digest over the entry as sent: what the list doesn't carry, such as a new sign-in's <see cref="PlanqueGrant.FreshMoves"/>.
    /// None when the answer isn't that grant.
    /// </summary>
    public static PlanqueGrant? ReadAlone(byte[] answer, string id)
    {
        var list = ReadList([.. "{\"grants\":["u8, .. answer, .. "]}"u8]);
        return list is [var one] && one.Id == id ? one : null;
    }

    /// <summary>Where one grant is read alone.</summary>
    public static string AlonePath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant);

    static IReadOnlyList<PlanqueGrant>? ReadList(byte[] answer)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(answer);
            root = doc.RootElement.Clone();
        }
        catch (JsonException) { return null; }
        if (!Shape.Required(root, "grants", v => v.ValueKind == JsonValueKind.Array)) return null;
        var grants = new List<PlanqueGrant>();
        foreach (var g in root.GetProperty("grants").EnumerateArray())
        {
            if (Grant(g) is not { } grant) return null;
            grants.Add(grant);
        }
        if (grants.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count() != grants.Count) return null;
        IReadOnlyList<JcsValue>? raws;
        try { raws = Jcs.Parse(answer)["grants"]?.AsArray; }
        // Bytes JCS can't read: every grant is read, and none matches.
        catch (Jcs.Failure) { return grants; }
        if (raws is null || raws.Count != grants.Count) return null;
        return grants.Select((grant, i) =>
        {
            var raw = raws[i];
            if (raw["id"]?.AsString != grant.Id || raw["request"] is not { } request) return grant;
            grant = grant with { Profile = request["profile"], RequestDigest = DigestOf(request) };
            if (DigestCovers(raw) is not { } covered) return grant;
            return grant with { DigestMatches = DigestOf(covered) is { } digest && digest == grant.Digest };
        }).ToList();
    }

    /// <summary>The SHA-256 of a value's canonical JSON, as planque writes it. None for one JCS refuses.</summary>
    static string? DigestOf(JcsValue value)
    {
        try { return Convert.ToHexString(SHA256.HashData(Jcs.Canonical(value))).ToLowerInvariant(); }
        catch (Jcs.Failure) { return null; }
    }

    /// <summary>
    /// What a grant's digest covers, as its <c>digest_v</c> says: with none, the request alone; with 2, the request with the
    /// words the person reads and their language, <c>{"lang", "request", "text"}</c>. None for a version this app doesn't know,
    /// or a v2 grant without its words or language: its digest then never matches, and nothing the person couldn't have read
    /// is approved.
    /// </summary>
    public static JcsValue? DigestCovers(JcsValue raw)
    {
        if (raw["request"] is not { } request) return null;
        return raw["digest_v"] switch
        {
            null => request,
            JcsValue.Number { Literal: "2" } when raw["lang"] is { AsString: { Length: > 0 } } lang && raw["text"] is { AsString: not null } text =>
                new JcsValue.Object(new Dictionary<string, JcsValue> { ["lang"] = lang, ["request"] = request, ["text"] = text }),
            _ => null,
        };
    }

    internal static GrantBrowser BrowserOf(JsonElement? b) => b switch
    {
        null or { ValueKind: JsonValueKind.Null } => GrantBrowser.None,
        { ValueKind: JsonValueKind.Object } o => Lenient.Field(o, "driver") switch
        {
            null or { ValueKind: JsonValueKind.Null } => GrantBrowser.Hosted,
            { ValueKind: JsonValueKind.String } d when d.GetString() == "extension" => GrantBrowser.OwnChrome,
            _ => GrantBrowser.Unread,
        },
        _ => GrantBrowser.Unread,
    };

    static PlanqueGrant? Grant(JsonElement g)
    {
        string[] required = ["id", "status", "text", "digest"];
        string[] optional = ["status_words", "account", "title", "held_until", "entry", "provider", "agent_name", "vendor", "reconnect", "account_name"];
        if (!required.All(n => Shape.Required(g, n, Shape.Text)) || !optional.All(n => Shape.Optional(g, n, Shape.Text))
            || !Shape.Optional(g, "signed_in", Shape.Bool)
            || !new[] { "terms", "used_by", "tools" }.All(n => Shape.Optional(g, n, v => Shape.List(v, Shape.Text)))
            || !Shape.Optional(g, "actions", v => v.ValueKind == JsonValueKind.Array)
            || !Shape.Required(g, "events", v => Shape.List(v, e => Shape.Required(e, "at", Shape.Text) && Shape.Required(e, "what", Shape.Text)))
            || !Shape.Required(g, "request", IsRequest)) return null;
        string? T(JsonElement o, string n) => Lenient.Text(o, n);
        IReadOnlyList<string>? Words(string n) => Lenient.Field(g, n) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(e => e.GetString()!).ToList() : null;
        var r = g.GetProperty("request");
        var connector = Lenient.Field(r, "connector") is { ValueKind: JsonValueKind.Object } c ? c : (JsonElement?)null;
        var request = new GrantRequest(T(r, "server")!, T(r, "agent")!,
            r.GetProperty("tools").EnumerateArray().Select(t => new GrantTool(T(t, "tool")!, T(t, "name"), T(t, "title"), Flag(t, "read_only"), Flag(t, "setup_reads"))).ToList(),
            connector is { } p ? T(p, "provider") : null, connector is { } k ? T(k, "toolkit") : null, connector is not null, T(r, "kind"));
        return new PlanqueGrant(T(g, "id")!, T(g, "status")!, T(g, "text")!, T(g, "digest")!, request,
            g.GetProperty("events").EnumerateArray().Select(e => (T(e, "at")!, T(e, "what")!)).ToList())
        {
            StatusWords = T(g, "status_words"),
            Declined = T(g, "status") == "failed" && T(g, "failed_cause") == "declined",
            Browser = BrowserOf(Lenient.Field(r, "browser")),
            Chrome = Lenient.Field(r, "browser") is { ValueKind: JsonValueKind.Object } b && T(b, "driver") == "extension" && T(b, "chrome") is { Length: > 0 } chromeId
                ? new ChromeConnection(chromeId, T(b, "chrome_name"),
                    Lenient.Array(b, "sites").Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList())
                : null, Terms = Words("terms"), Account = connector is null ? T(g, "account") : T(g, "account_name"), Title = T(g, "title"), UsedBy = Words("used_by"),
            Health = Lenient.Field(g, "health") is { ValueKind: not JsonValueKind.Null } h ? Health(h) : null,
            Actions = Lenient.Field(g, "actions") is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(Action).ToList() : null,
            Tools = Words("tools"), SignedIn = Flag(g, "signed_in"), SignInTap = Flag(g, "sign_in_tap") == true, HeldUntil = T(g, "held_until"), Entry = T(g, "entry"),
            Provider = T(g, "provider"), AgentName = T(g, "agent_name"), VendorName = T(g, "vendor"), Reconnect = T(g, "reconnect"),
            FreshMoves = FreshSignIn.Read(Lenient.Field(g, "fresh_moves")),
            FreshMovesServed = Lenient.Field(g, "fresh_moves") is { ValueKind: not JsonValueKind.Null },
            FreshLanded = FreshLandedOn.Read(Lenient.Field(g, "fresh_landed")),
            FreshLandedServed = Lenient.Field(g, "fresh_landed") is { ValueKind: not JsonValueKind.Null },
            SetupReadsAsk = ReadsAsk(Lenient.Field(g, "setup_reads_ask")),
            Reasked = Lenient.Field(g, "setup_reads_ask") is { ValueKind: not JsonValueKind.Null },
            Picked = Files(Lenient.Field(g, "picked")),
            Picking = PickingOf(Lenient.Field(g, "picking")),
        };
    }

    /// <summary>
    /// A list of picked files: each entry an object with an id (its title, if any, words); anything but a list is none, and an
    /// entry with no id is no file. It never fails the grant's read.
    /// </summary>
    static IReadOnlyList<PickedFile>? Files(JsonElement? a)
    {
        if (a is not { ValueKind: JsonValueKind.Array } list) return null;
        return list.EnumerateArray()
            .Where(f => f.ValueKind == JsonValueKind.Object && Lenient.Text(f, "id") is { Length: > 0 })
            .Select(f => new PickedFile(Lenient.Text(f, "id")!, Lenient.Text(f, "title") ?? ""))
            .ToList();
    }

    /// <summary>
    /// A grant's <c>picking</c>: its files, and <c>change</c> (absent is false). None when it's any other shape, its files
    /// aren't a list, none has an id, or <c>change</c> isn't true or false. It never fails the grant's read.
    /// </summary>
    public static Picking? PickingOf(JsonElement? a)
    {
        if (a is not { ValueKind: JsonValueKind.Object } o || Files(Lenient.Field(o, "files")) is not { Count: > 0 } files) return null;
        var change = Lenient.Field(o, "change");
        if (change is { ValueKind: not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null) }) return null;
        return new Picking(files, change is { ValueKind: JsonValueKind.True });
    }

    /// <summary>
    /// A grant's <c>setup_reads_ask</c>: its tools and digest, or none when it's any other shape, has no tools or no digest. It
    /// never fails the grant's read.
    /// </summary>
    public static SetupReadsAsk? ReadsAsk(JsonElement? a)
    {
        if (a is not { ValueKind: JsonValueKind.Object } o) return null;
        if (Lenient.Field(o, "digest") is not { ValueKind: JsonValueKind.String } d || d.GetString() is not { } digest || digest.Trim().Length == 0) return null;
        if (Lenient.Field(o, "tools") is not { ValueKind: JsonValueKind.Array } t) return null;
        var tools = new List<string>();
        foreach (var e in t.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.String || e.GetString() is not { } name || name.Trim().Length == 0) return null;
            tools.Add(name);
        }
        return tools.Count == 0 ? null : new SetupReadsAsk(tools, digest);
    }

    /// <summary>
    /// The request as the iPad's decoder takes it: its server, agent and tools (each with its tool) required; a connector, if
    /// any, an object of words.
    /// </summary>
    static bool IsRequest(JsonElement r) =>
        Shape.Required(r, "server", Shape.Text) && Shape.Required(r, "agent", Shape.Text) && Shape.Optional(r, "kind", Shape.Text)
        && Shape.Optional(r, "connector", c => c.ValueKind == JsonValueKind.Object && Shape.Optional(c, "provider", Shape.Text) && Shape.Optional(c, "toolkit", Shape.Text))
        && Shape.Required(r, "tools", v => Shape.List(v, t => Shape.Required(t, "tool", Shape.Text) && Shape.Optional(t, "name", Shape.Text)
            && Shape.Optional(t, "title", Shape.Text) && Shape.Optional(t, "read_only", Shape.Bool) && Shape.Optional(t, "setup_reads", Shape.Bool)));

    static bool? Flag(JsonElement o, string n) => Lenient.Field(o, n) is { ValueKind: JsonValueKind.True or JsonValueKind.False } v ? v.GetBoolean() : null;

    /// <summary>Health, read leniently, as the iPad's: anything it can't read is empty, never a failed read.</summary>
    static GrantHealth Health(JsonElement h) =>
        new(Lenient.Text(h, "state") ?? "", Lenient.Bool(h, "ok"), (Lenient.Text(h, "words") ?? "").Trim());

    /// <summary>An action, read leniently, as the iPad's: each of its words trimmed, none when it isn't words.</summary>
    static GrantAction Action(JsonElement a)
    {
        string W(string n) => (Lenient.Text(a, n) ?? "").Trim();
        return new(W("id"), W("words"), W("how"), W("stops") is { Length: > 0 } s ? s : null);
    }
}
