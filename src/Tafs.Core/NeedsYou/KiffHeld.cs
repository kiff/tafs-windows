using System.Globalization;
using System.Text;
using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Record;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.NeedsYou;

/// <summary>One breach of a Card a held call names, as the iPad's <c>CardException.Breach</c>.</summary>
public sealed record HoldBreach(string Outcome, string? Reason = null, long? Limit = null, string? Quantity = null, string? Unit = null,
    int? Scale = null, bool? UnitAmbiguous = null, long? Used = null, long? Draw = null, string? Window = null, string? Per = null,
    string? Value = null);

/// <summary>
/// A call KIFF held, as the iPad's <c>KIFFClient.CardException</c>: what it is, the Card's breaches, its parameters and their
/// units, its arguments as text, and the taf's own words, kept as KIFF sends them.
/// </summary>
public sealed record KiffHold(
    string Id, string Subject, string Action, string EntityId, string Status, IReadOnlyList<HoldBreach> Breaches,
    IReadOnlyDictionary<string, long>? Parameters, string? Reason, IReadOnlyDictionary<string, (string Unit, int Scale)>? ParameterUnits,
    IReadOnlyList<string>? NextSteps, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, int? AccountingVersion)
{
    public string? Title { get; init; }
    public IReadOnlyDictionary<string, string>? Arguments { get; init; }
    /// <summary>Each argument whole, as KIFF keeps it: Details writes a list or object in full (contracts/held-arguments.json).</summary>
    public IReadOnlyDictionary<string, JsonElement>? ArgumentValues { get; init; }
    public string? ProposalId { get; init; }
    public string? ReasonText { get; init; }
    public bool? CanApproveOnce { get; init; }
    /// <summary>
    /// Whether this PC may ask the phone to approve it once (<c>askable</c>), by KIFF's own rule for an approve-once ask
    /// (kiff/cloud docs/held-call-asks.md): never a purchase, a sealed fill, an install, a hold past its time or one approving
    /// once can't pass. None from an older KIFF: then it isn't asked, since this PC keeps no copy of the rule.
    /// </summary>
    public bool? Askable { get; init; }
    /// <summary>Why it isn't (<c>askable_reason</c>), when KIFF says.</summary>
    public string? AskableReason { get; init; }
    /// <summary>
    /// Whether a Card change can lift it (<c>allowable</c>), by KIFF's own rule (kiff/cloud allowable.go): what "Allow this
    /// from now on" is offered from. None from an older KIFF: then it isn't offered, since this PC keeps no copy of the rule.
    /// </summary>
    public bool? Allowable { get; init; }
    /// <summary>KIFF's kind of hold: <c>card_unit</c> is a Card unit's exception, which Needs you leaves to its own panel.</summary>
    public string? Kind { get; init; }
    public string? TafAbout { get; init; }
    public string? TafReason { get; init; }
    /// <summary>
    /// A browser step that fills a sealed value (its <c>browser</c> block carries <c>sealed_fill</c> or <c>fill</c>): allowed only
    /// with the paired phone's release (docs/chrome.md, "never an allowing answer without its release"), which a PC can't make.
    /// </summary>
    public bool NeedsRelease { get; init; }

    /// <summary>A purchase (KIFF's <c>purchase</c> on the hold): answered on the phone alone, over what it drew.</summary>
    public bool Purchase { get; init; }

    /// <summary>The held browser step it is, when it's one (<see cref="BrowserStep"/>).</summary>
    public BrowserStep? Browser { get; init; }

    /// <summary>The held mail send as it will leave, when KIFF names it whole (<see cref="HeldMail.Of"/>).</summary>
    public HeldMail? Mail { get; init; }

    /// <summary>What a money call moves, as KIFF read it (<c>moves</c>, read apart: <see cref="HeldMoves.Of"/>).</summary>
    public HeldMoves? Moves { get; init; }

    /// <summary>
    /// Something the owner must see before saying yes was sent but can't be read here (<see cref="KiffHeld.PartlyRead"/>): the
    /// call is listed with Refuse only (<c>needs_you.held_unreadable</c>), never approved, given extra room or allowed.
    /// </summary>
    public bool PartlyRead { get; init; }
}

/// <summary>KIFF's held calls as read one by one: those that read, and how many didn't (<c>needs_you.held_unread</c>).</summary>
public sealed record HeldRead(IReadOnlyList<KiffHold> Holds, int Unread);

/// <summary>
/// KIFF's held calls, read and worded as the iPad's <c>KIFFClient.heldCalls</c> and <c>KIFFMapping.held</c>: the reason
/// in KIFF's own words when it sends them, else the Card's, with amounts written as the app writes money; what the call
/// is on under Details; and the taf's own words, made safe to draw.
/// </summary>
public static class KiffHeld
{
    /// <summary>The account's calls KIFF holds now.</summary>
    public const string Path = "/v1/me/card-exceptions?status=held";

    /// <summary>The arguments KIFF's gateway adds to every call, never listed again under Details.</summary>
    static readonly HashSet<string> KiffOwnArguments = ["kiff_operation_id", "kiff_about", "kiff_reason"];

    /// <summary>
    /// <c>{"exceptions": […]}</c>, as the iPad's synthesized decoder reads <c>CardException</c>: a hold missing what it needs
    /// (its id, subject, action, entity, status, breaches or time), or any field of the wrong kind where it's there and not
    /// null, fails the read. Only the taf's words (the iPad's <c>LenientItem</c>) and the arguments (<c>ArgumentText</c>, which
    /// never fails) are read leniently.
    /// </summary>
    public static IReadOnlyList<KiffHold>? Read(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("exceptions", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var holds = new List<KiffHold>();
        foreach (var e in list.EnumerateArray())
        {
            if (Hold(e) is not { } hold) return null;
            holds.Add(hold);
        }
        return holds;
    }

    /// <summary>
    /// <c>{"exceptions": […]}</c> read hold by hold, as the iPad's <c>heldRead</c>: a hold that doesn't decode is left out and
    /// counted, never the list, and Needs you says how many (<c>needs_you.held_unread</c>). None when the answer itself isn't
    /// that list.
    /// </summary>
    public static HeldRead? ReadEach(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("exceptions", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var holds = new List<KiffHold>();
        var unread = 0;
        foreach (var e in list.EnumerateArray())
        {
            if (Hold(e) is { } hold) holds.Add(hold);
            else unread++;
        }
        return new(holds, unread);
    }

    /// <summary>
    /// Whether something the owner must see before saying yes was sent but can't be read or drawn here, by the same field list
    /// on every app, from KIFF's <c>withHeldWords</c>: KIFF's line for the call (<c>summary</c>), the amount and its
    /// text, every argument written out (<c>details</c>, where a send's recipient is), the mail, and whether KIFF could read
    /// the arguments at all. A field that's absent or null is no field. <c>arguments</c> that aren't an object, or KIFF's lines
    /// for them with none to match, count too. The taf's own words (<c>taf_about</c>, <c>taf_reason</c>) count neither way.
    /// KIFF's words for why it's held (<c>reason_text</c>) must be there too: a hold without them, or with only blank ones, is
    /// Refuse only, as on the iPhone (<c>partlyRead</c>'s <c>kiffReason == nil</c>), since the owner can't read why.
    /// </summary>
    public static bool PartlyRead(JsonElement e)
    {
        bool Sent(string name, out JsonElement v) => e.TryGetProperty(name, out v) && v.ValueKind != JsonValueKind.Null;
        bool Unread(string name, Func<JsonElement, bool> reads) => Sent(name, out var v) && !reads(v);
        var argumentsSent = Sent("arguments", out var arguments);
        return Unread("summary", Shape.Text) || Unread("amount", Amount) || Unread("amount_text", Shape.Text)
            || Unread("details", v => Shape.List(v, Shape.Text)) || Unread("mail", MailReads)
            || Unread("arguments_unavailable", Shape.Bool) || Sent("arguments_unavailable", out var u) && u.ValueKind == JsonValueKind.True
            || argumentsSent && arguments.ValueKind != JsonValueKind.Object
            || Sent("details", out var d) && d.ValueKind == JsonValueKind.Array && d.GetArrayLength() > 0 && !argumentsSent
            || !(Sent("reason_text", out var why) && why.ValueKind == JsonValueKind.String && Shown(why.GetString()) is not null);
    }

    /// <summary>KIFF's amount as it sends it, as the iPad's <c>HeldAmount</c>: the minor units, their unit (none or text), and decimal places.</summary>
    static bool Amount(JsonElement v) =>
        v.ValueKind == JsonValueKind.Object && Shape.Required(v, "minor", Shape.Int) && Shape.Optional(v, "unit", Shape.Text)
        && Shape.Required(v, "scale", Shape.Int);

    /// <summary>
    /// A held mail send as the iPad's <c>MailBlock</c> reads it, whole or not at all: To with at least one address and none
    /// empty, Cc and Bcc as lists of text, From and Subject as text, the body, the format as text, each file with its name and
    /// the file it sends (and a size that's a count, as a number or digits), and the three flags.
    /// </summary>
    internal static bool MailReads(JsonElement v)
    {
        static bool Shown(JsonElement t) => t.ValueKind == JsonValueKind.String && TafWords(t.GetString(), int.MaxValue) is { Length: > 0 };
        static bool Size(JsonElement t) =>
            t.ValueKind == JsonValueKind.Number ? t.TryGetInt64(out var n) && n >= 0
            : t.ValueKind == JsonValueKind.String && long.TryParse(t.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out _);
        static bool File(JsonElement f) =>
            f.ValueKind == JsonValueKind.Object && Shape.Required(f, "name", Shown) && Shape.Required(f, "s3key", Shown) && Shape.Optional(f, "size", Size);
        return v.ValueKind == JsonValueKind.Object
            && v.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.Array && to.GetArrayLength() > 0 && to.EnumerateArray().All(Shown)
            && new[] { "cc", "bcc" }.All(f => Shape.Optional(v, f, l => Shape.List(l, Shape.Text)))
            && new[] { "from", "subject", "format" }.All(f => Shape.Optional(v, f, Shape.Text))
            && Shape.Required(v, "body", Shape.Text)
            && Shape.Optional(v, "attachments", l => Shape.List(l, File))
            && new[] { "reply", "draft", "signature" }.All(f => Shape.Optional(v, f, Shape.Bool));
    }

    /// <summary>One hold, as <c>GET /v1/me/card-exceptions/{id}</c> answers it, or none when it doesn't decode.</summary>
    public static KiffHold? Hold(JsonElement e)
    {
        if (!Fits(e)) return null;
        string? S(string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var breaches = e.GetProperty("breaches").EnumerateArray().Select(b => new HoldBreach(S2(b, "outcome")!, S2(b, "reason"), Long(b, "limit"),
            S2(b, "quantity"), S2(b, "unit"), (int?)Long(b, "scale"), Flag(b, "unit_ambiguous"), Long(b, "used"), Long(b, "draw"),
            S2(b, "window"), S2(b, "per"), S2(b, "value"))).ToList();
        Dictionary<string, long>? parameters = e.TryGetProperty("parameters", out var p) && p.ValueKind == JsonValueKind.Object
            ? p.EnumerateObject().ToDictionary(x => x.Name, x => Whole(x.Value)) : null;
        Dictionary<string, (string, int)>? units = e.TryGetProperty("parameter_units", out var u) && u.ValueKind == JsonValueKind.Object
            ? u.EnumerateObject().ToDictionary(x => x.Name, x => (x.Value.GetProperty("unit").GetString()!, (int)Whole(x.Value.GetProperty("scale")))) : null;
        Dictionary<string, string>? arguments = e.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object
            ? LastWins(a, ArgumentText) : null;
        Dictionary<string, JsonElement>? argumentValues = a.ValueKind == JsonValueKind.Object && arguments is not null
            ? LastWins(a, x => x.Clone()) : null;
        List<string>? next = e.TryGetProperty("next_steps", out var n) && n.ValueKind == JsonValueKind.Array
            ? n.EnumerateArray().Select(x => x.GetString()!).ToList() : null;
        return new(S("id")!, S("subject")!, S("action")!, S("entity_id")!, S("status")!, breaches, parameters, S("reason"), units, next,
            KiffActivity.Parse(S("created_at")!)!.Value, S("expires_at") is { } expires ? KiffActivity.Parse(expires) : null,
            (int?)Long(e, "accounting_version"))
        {
            Title = S("title"), Arguments = arguments, ArgumentValues = argumentValues, ProposalId = S("proposal_id"), ReasonText = Shown(S("reason_text")),
            CanApproveOnce = Flag(e, "can_approve_once"), Askable = Flag(e, "askable"), AskableReason = S("askable_reason"), Allowable = Flag(e, "allowable"), TafAbout = S("taf_about"), TafReason = S("taf_reason"), Kind = S("kind"),
            NeedsRelease = Fill(e), Browser = BrowserOf(e), Mail = HeldMail.Of(e), PartlyRead = PartlyRead(e),
            Purchase = e.TryGetProperty("purchase", out var purchase) && purchase.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined),
            Moves = HeldMoves.Of(e),
        };
    }

    /// <summary>
    /// A held browser step, as the iPad's <c>KIFFMapping.browserStep</c>: the site and the act are needed, else there's none
    /// (never the hold). Every line is planque's or the page's, made one plain line and cut as the iPad cuts it
    /// (<see cref="TafWords"/>): the site at 253, its origin 300, the act 200, the page's title 200 and text 600, the
    /// Chrome's name 80, and at most 20 basket lines ("2 × Mug · 12.50", the item at 160 and its price at 30).
    /// </summary>
    static BrowserStep? BrowserOf(JsonElement e)
    {
        if (!e.TryGetProperty("browser", out var b) || b.ValueKind != JsonValueKind.Object) return null;
        string? Text(JsonElement o, string name, int max) =>
            o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? TafWords(v.GetString(), max) : null;
        JsonElement Part(string name) => b.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
        if (Text(b, "site", 253) is not { } site || Text(b, "action_words", 200) is not { } act) return null;
        var context = Part("context");
        var checkout = Part("checkout");
        var basket = checkout.ValueKind == JsonValueKind.Object && checkout.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Array
            ? lines.EnumerateArray().Select(BasketLine).OfType<string>().Take(20).ToList()
            : [];
        return new BrowserStep(site, Text(b, "origin", 300), act, Text(context, "title", 200), Text(context, "text", 600), basket,
            Text(Part("chrome"), "name", 80));
    }

    /// <summary>One basket line, as the iPad's <c>basketLine</c>: the item, "2 × " before it when more than one, " · " and its price.</summary>
    static string? BasketLine(JsonElement line)
    {
        if (line.ValueKind != JsonValueKind.Object || !line.TryGetProperty("item", out var i) || i.ValueKind != JsonValueKind.String
            || TafWords(i.GetString(), 160) is not { } item) return null;
        var text = item;
        if (line.TryGetProperty("quantity", out var q) && q.ValueKind == JsonValueKind.Number && q.TryGetInt64(out var n) && n > 1)
            text = n.ToString(System.Globalization.CultureInfo.InvariantCulture) + " × " + text;
        if (line.TryGetProperty("price", out var p) && p.ValueKind is JsonValueKind.String or JsonValueKind.Number && TafWords(ArgumentText(p), 30) is { } price)
            text += " · " + price;
        return text;
    }

    /// <summary>
    /// A hold's shape as Swift's decoder checks <c>CardException</c> (KIFFClient.swift): the required fields there and of
    /// their kind, every optional one absent, null or of its kind, times as ISO 8601 with an offset or Z.
    /// </summary>
    static bool Fits(JsonElement e)
    {
        static bool At(JsonElement v) => KiffActivity.IsAt(v);
        static bool Object(JsonElement v) => v.ValueKind == JsonValueKind.Object;
        static bool Breach(JsonElement b) =>
            Shape.Required(b, "outcome", Shape.Text) && new[] { "reason", "quantity", "unit", "window", "per", "value" }.All(f => Shape.Optional(b, f, Shape.Text))
            && new[] { "limit", "scale", "used", "draw" }.All(f => Shape.Optional(b, f, Shape.Int))
            && new[] { "unit_unavailable", "unit_ambiguous" }.All(f => Shape.Optional(b, f, Shape.Bool));
        return Object(e)
            && new[] { "id", "subject", "action", "entity_id", "status" }.All(f => Shape.Required(e, f, Shape.Text))
            && Shape.Required(e, "created_at", At) && Shape.Required(e, "breaches", v => Shape.List(v, Breach))
            && Shape.Optional(e, "parameters", v => Object(v) && v.EnumerateObject().All(x => Shape.Int(x.Value)))
            && Shape.Optional(e, "parameter_units", v => Object(v) && v.EnumerateObject().All(x =>
                Shape.Required(x.Value, "unit", Shape.Text) && Shape.Required(x.Value, "scale", Shape.Int)))
            && Shape.Optional(e, "next_steps", v => Shape.List(v, Shape.Text))
            && Shape.Optional(e, "expires_at", At) && Shape.Optional(e, "last_at", At)
            && new[] { "reason", "title", "proposal_id", "reason_text", "kind", "askable_reason" }.All(f => Shape.Optional(e, f, Shape.Text))
            && new[] { "accounting_version", "count" }.All(f => Shape.Optional(e, f, Shape.Int))
            && new[] { "can_approve_once", "units_unavailable", "askable", "allowable" }.All(f => Shape.Optional(e, f, Shape.Bool));
    }

    static string? S2(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>A whole number as Swift reads an <c>Int64</c>: 40 and 40.0 alike (<see cref="Shape.Int"/> checked it's whole).</summary>
    static long Whole(JsonElement v) => v.TryGetInt64(out var l) ? l : (long)v.GetDouble();

    static long? Long(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? Whole(v) : null;

    static bool? Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    /// <summary>
    /// An argument as text, as the iPad's <c>ArgumentText</c>: a string as it is, a number written plainly from its own text
    /// (<see cref="PlainLiteral"/>: "0.000015", never "1.5e-05"; past 100 digits, as sent), a flag written out, anything else
    /// "…". Never through a double: <c>GetDouble</c> throws on a number out of its range (a taf's <c>1e400</c>), and one such
    /// argument would fail the whole held list's read.
    /// </summary>
    public static string ArgumentText(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()!,
        JsonValueKind.Number => PlainLiteral(v.GetRawText()),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => "…",
    };

    /// <summary>
    /// A held call's name, as the iPad's <c>KIFFMapping.says</c>: its title, with its action in words unless the title names
    /// the action's last word. planque's four letters ending a tool's name ("create_refund_repg") never show.
    /// </summary>
    public static string Says(string action, string? title)
    {
        var name = KiffActivity.Name(action, title);
        var words = CoachChat.ToolWords(action);
        var titleWords = new HashSet<string>(new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var parts = words.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!string.IsNullOrEmpty(title) && parts.Count > 1 && parts[^1] is { Length: 4 } last && !titleWords.Contains(last) && last.All(char.IsLetterOrDigit))
        {
            parts.RemoveAt(parts.Count - 1);
            words = string.Join(' ', parts);
        }
        if (parts.Count == 0) return name;
        return titleWords.Contains(parts[^1]) ? name : $"{name} · {words}";
    }

    /// <summary>
    /// The one breach a held call names, as the iPad's <c>reasonBreach</c>: over both a one-call limit and a total, and not
    /// approvable once, it's the total.
    /// </summary>
    public static HoldBreach? ReasonBreach(KiffHold e) =>
        e.CanApproveOnce == false && e.Breaches.FirstOrDefault(b => b.Outcome != "per_action_exceeded") is { } total ? total : e.Breaches.FirstOrDefault();

    /// <summary>
    /// Why it's held: KIFF's own words for people, in the reader's language (cloud's held breaches); else what the outcome
    /// means, in words. Never a breach's or the hold's reason as sent: that is KIFF's text for machines, in English. This
    /// PC words none of a Card's limits itself.
    /// </summary>
    public static string Reason(WordBook w, KiffHold e) =>
        Shown(e.ReasonText) is { } why ? OneLine(why) : OutcomeText(w, ReasonBreach(e)?.Outcome);

    /// <summary>
    /// Why it's held on its card: KIFF's words with their line breaks kept (<see cref="AsDrawn"/>), else the outcome's words,
    /// as <see cref="Reason"/> (tafs's <c>vectors/held-shown.json</c>, <c>reason_lines</c>).
    /// </summary>
    public static string ReasonLines(WordBook w, KiffHold e) =>
        Shown(e.ReasonText) is { } why ? AsDrawn(why) : OutcomeText(w, ReasonBreach(e)?.Outcome);

    /// <summary>
    /// KIFF's words when something of them shows once drawn, else none: blank words, or only direction marks, control
    /// characters and characters that draw nothing (<see cref="ServedWords.Shows"/>), are no words, so the hold reads as
    /// having no reason and stays Refuse only (the held-shown table's B2 rows).
    /// </summary>
    public static string? Shown(string? text) => text is not null && ServedWords.Shows(text) ? text : null;

    /// <summary>
    /// KIFF's words on one line, as lists draw them (the held-shown table's <c>reason</c>): direction marks dropped, every
    /// control character and line separator (a line break, U+2028, U+2029) a space, and KIFF's own spaces as sent, none
    /// folded or trimmed.
    /// </summary>
    public static string OneLine(string text) =>
        new(text.Where(c => !DirectionMark(c)).Select(c => char.IsControl(c) || LineSeparator(c) ? ' ' : c).ToArray());

    /// <summary>
    /// KIFF's words as the card draws them (the held-shown table's <c>reason_lines</c>): direction marks dropped, a line feed,
    /// a CR LF, a lone CR, U+2028 or U+2029 one line break, any other control character a space, KIFF's own spaces as sent.
    /// </summary>
    public static string AsDrawn(string text) =>
        new(text.Replace("\r\n", "\n").Replace('\r', '\n').Where(c => !DirectionMark(c))
            .Select(c => LineSeparator(c) ? '\n' : c == '\n' || !char.IsControl(c) ? c : ' ').ToArray());

    /// <summary>The Unicode line and paragraph separators, U+2028 and U+2029: a line break as drawn.</summary>
    static bool LineSeparator(char c) => c is '\u2028' or '\u2029';

    /// <summary>The direction marks and embeddings drawn words never carry: U+200E, U+200F, U+061C, U+202A–U+202E, U+2066–U+2069.</summary>
    static bool DirectionMark(char c) => c is '\u200E' or '\u200F' or '\u061C' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    /// <summary>
    /// The amount above the answer (the iPad's <c>amount(of:)</c>): a parameter KIFF declares a unit for, in it; otherwise
    /// the parameter a breach sums, as a bare number; otherwise none.
    /// </summary>
    public static KiffAmount? Amount(KiffHold e)
    {
        if (AmountKey(e) is not { } key || e.Parameters is not { } parameters) return null;
        var value = parameters[key];
        return e.ParameterUnits?.FirstOrDefault(u => string.Equals(u.Key, key, StringComparison.OrdinalIgnoreCase)) is { Key: not null } unit
            ? new KiffAmount(value, unit.Value.Unit, unit.Value.Scale) : new KiffAmount(value, null, 0);
    }

    /// <summary>
    /// The one parameter the amount line draws: the first, in code point order, that KIFF declares a unit for, else the one a
    /// breach sums; else none. Only that one is left out of Details, so every other figure the call carries is written there.
    /// </summary>
    public static string? AmountKey(KiffHold e)
    {
        if (e.Parameters is not { Count: > 0 } parameters) return null;
        var units = new HashSet<string>((e.ParameterUnits?.Keys ?? []).Select(k => k.ToLowerInvariant()));
        var sorted = parameters.Keys.Order(StringComparer.Ordinal).ToList();
        if (sorted.FirstOrDefault(k => units.Contains(k.ToLowerInvariant())) is { } declared) return declared;
        var summed = e.Breaches.Select(b => b.Quantity is { } q && KiffDrafts.IsSum(q) && q.EndsWith(')') ? q[4..^1].ToLowerInvariant() : null)
            .Where(s => s is not null).ToHashSet();
        return sorted.FirstOrDefault(k => summed.Contains(k.ToLowerInvariant()));
    }

    /// <summary>
    /// What a held gateway call is on, as KIFF keeps its arguments ("payment_intent: pi_…"), as the iPad's <c>details</c>:
    /// one line an argument, and a list or object written out in full below its name, each item (1, 2, …) or field on its
    /// own line, two spaces deeper each level, keys in code point order at every level (contracts/held-arguments.json).
    /// Nothing the call carries is ever folded to "…": a held browser call's <c>steps</c> are what the owner signs
    /// (red-team, 27 Nov). Not the one parameter the amount line draws above (<see cref="AmountKey"/>), nor KIFF's own
    /// arguments; every other one is written, a percent or a month count KIFF also lists in <c>parameters</c> too, or it would
    /// show nowhere. An empty string at the top says nothing.
    /// </summary>
    public static IReadOnlyList<string> Details(KiffHold e)
    {
        // The one argument the amount line stands for: the exact name first, else the first in code point order that differs
        // only in case, and only while its value is the figure drawn above. Any other spelling of it (an "Amount" beside an
        // "amount"), or one whose value isn't that figure, is written: what goes to the vendor is never left unseen.
        var keys = (IEnumerable<string>?)e.ArgumentValues?.Keys ?? e.Arguments?.Keys ?? [];
        var drawn = AmountKey(e) is { } key && e.Parameters is { } parameters
            && (keys.FirstOrDefault(k => k == key) ?? keys.Order(CodePoints).FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)))
                is { } candidate && SameFigure(e, candidate, parameters[key])
            ? candidate : null;
        bool Listed(string k) => k != drawn && !KiffOwnArguments.Contains(k.ToLowerInvariant());
        if (e.ArgumentValues is { } values)
            return values.Keys.Order(CodePoints).Where(Listed)
                .Where(k => !(values[k].ValueKind == JsonValueKind.String && values[k].GetString()!.Length == 0))
                .SelectMany(k => ArgumentLines(Visible(k), values[k], 0)).ToList();
        if (e.Arguments is not { } arguments) return [];
        return arguments.Keys.Order(CodePoints).Where(k => Listed(k) && arguments[k].Length > 0)
            .Select(k => $"{Visible(k)}: {Visible(arguments[k])}").ToList();
    }

    /// <summary>Whether the argument <paramref name="key"/> carries exactly KIFF's figure <paramref name="figure"/>: a whole number equal to it.</summary>
    static bool SameFigure(KiffHold e, string key, long figure) =>
        e.ArgumentValues is { } values && values.TryGetValue(key, out var v)
            ? v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) && n == figure
            : e.Arguments is { } arguments && arguments.TryGetValue(key, out var text)
              && text == figure.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// <paramref name="label"/>'s value as lines, as every app writes them: a plain value on its label's line; a list's items
    /// (1, 2, …) and an object's fields below it, two spaces deeper each level. An empty string below the top is written
    /// <c>""</c>, so a fill with nothing still shows.
    /// </summary>
    public static IEnumerable<string> ArgumentLines(string label, JsonElement v, int depth)
    {
        var pad = new string(' ', depth * 2);
        switch (v.ValueKind)
        {
            case JsonValueKind.Array when v.GetArrayLength() == 0:
                return [$"{pad}{label}: []"];
            case JsonValueKind.Array:
                return v.EnumerateArray().Select((item, i) => ArgumentLines((i + 1).ToString(CultureInfo.InvariantCulture), item, depth + 1))
                    .SelectMany(x => x).Prepend($"{pad}{label}:");
            case JsonValueKind.Object when !v.EnumerateObject().Any():
                return [$"{pad}{label}: {{}}"];
            case JsonValueKind.Object:
                var fields = LastWins(v, x => x);
                return fields.Keys.Order(CodePoints).SelectMany(k => ArgumentLines(Visible(k), fields[k], depth + 1)).Prepend($"{pad}{label}:");
            case JsonValueKind.String when v.GetString()!.Length == 0:
                return [$"{pad}{label}: \"\""];
            case JsonValueKind.Null:
                return [$"{pad}{label}: null"];
            case JsonValueKind.Number:
                return [$"{pad}{label}: {ExactNumber(v)}"];
            default:
                return [$"{pad}{label}: {Visible(ArgumentText(v))}"];
        }
    }

    /// <summary>
    /// An object's fields by name, a key sent twice keeping the last, which is what runs (KIFF's decoder keeps the last). A
    /// repeated key never fails the read.
    /// </summary>
    static Dictionary<string, T> LastWins<T>(JsonElement obj, Func<JsonElement, T> value)
    {
        var d = new Dictionary<string, T>();
        foreach (var x in obj.EnumerateObject()) d[x.Name] = value(x.Value);
        return d;
    }

    /// <summary>The most digits a number is written out in; past it, the number shows as sent (case 7 of the contract).</summary>
    const long PlainDigitsMax = 100;

    /// <summary>
    /// A number as sent, written plainly from its own text, every digit kept: no exponent ("1.5e-05" as "0.000015"), and no
    /// trailing zero after the point ("1.50" as "1.5", "2.0" as "2"). One whose plain form would take more than
    /// <see cref="PlainDigitsMax"/> digits (the 0 before a point and the zeros after it counted) is written as sent: "1e99"
    /// is written out, "1e100" and "1e-400" stay, and a taf's 1e999999999 is never a billion zeros. No number type is
    /// involved, so nothing is rounded.
    /// </summary>
    internal static string ExactNumber(JsonElement v) => PlainLiteral(v.GetRawText());

    internal static string PlainLiteral(string sent)
    {
        var n = sent;
        var sign = "";
        if (n.StartsWith('-')) (sign, n) = ("-", n[1..]);
        var e = n.IndexOfAny(['e', 'E']);
        var mant = e >= 0 ? n[..e] : n;
        var point = mant.IndexOf('.');
        var whole = point >= 0 ? mant[..point] : mant;
        var frac = point >= 0 ? mant[(point + 1)..] : "";
        var digits = (whole + frac).TrimStart('0');
        // A zero is 0 however it's sent ("0e500", and one whose exponent is past Int64, too).
        if (digits.Length == 0) return "0";
        long exp = 0;
        if (e >= 0 && !long.TryParse(n[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exp)) return sent;
        // Past these, the number can't be written in PlainDigitsMax digits: no arithmetic on an exponent that large.
        if (exp > PlainDigitsMax + mant.Length || exp < -PlainDigitsMax - mant.Length) return sent;
        var scale = frac.Length - exp;
        var significant = digits.TrimEnd('0');
        scale -= digits.Length - significant.Length;
        digits = significant;
        var written = scale <= 0 ? digits.Length - scale : Math.Max(digits.Length, scale + 1);
        if (written > PlainDigitsMax) return sent;
        if (scale <= 0) return sign + digits + new string('0', (int)-scale);
        if (scale >= digits.Length) return sign + "0." + new string('0', (int)scale - digits.Length) + digits;
        return sign + digits[..^(int)scale] + "." + digits[^(int)scale..];
    }

    /// <summary>
    /// A line from KIFF or a taf as Details draws it: no direction mark, so nothing can reorder what's beside it, and any
    /// other control character (a line break) as a space, so a value can't draw a line of its own.
    /// </summary>
    public static string Visible(string text)
    {
        var b = new System.Text.StringBuilder(text.Length);
        foreach (var r in text.EnumerateRunes())
        {
            if (Tafs.Core.Files.FileText.IsDirection(r.Value)) continue;
            if (Rune.GetUnicodeCategory(r) == UnicodeCategory.Control) b.Append(' ');
            else b.Append(r.ToString());
        }
        return b.ToString();
    }

    /// <summary>Keys in Unicode code point order, the same on every app (ordinal order sorts by UTF-16 units).</summary>
    static readonly Comparer<string> CodePoints = Comparer<string>.Create((x, y) =>
    {
        using var a = x.EnumerateRunes().GetEnumerator();
        using var b = y.EnumerateRunes().GetEnumerator();
        while (true)
        {
            var more = a.MoveNext();
            var moreY = b.MoveNext();
            if (!more || !moreY) return more.CompareTo(moreY);
            var c = a.Current.Value.CompareTo(b.Current.Value);
            if (c != 0) return c;
        }
    });

    /// <summary>What a breach's outcome means, in the Card's words (the iPad's <c>outcomeText</c>).</summary>
    public static string OutcomeText(WordBook w, string? outcome) => w.Get(outcome switch
    {
        "per_action_exceeded" => "card.outcome.over_one_action",
        "limit_reached" => "card.outcome.over_total",
        "resource_not_on_card" => "card.outcome.not_a_resource",
        _ => "card.outcome.outside",
    });

    /// <summary>
    /// A line the taf wrote, made safe to draw (the iPad's <c>tafWords</c>): one plain line, control and format characters
    /// (Apple's control set, U+202E included) and breaks as spaces, runs of space as one, cut to <paramref name="max"/> with "…". None when nothing's left.
    /// </summary>
    public static string? TafWords(string? text, int max)
    {
        if (text is null) return null;
        var flat = new string(text.Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format || c is (char)0x2028 or (char)0x2029 ? ' ' : c).ToArray());
        var line = string.Join(' ', flat.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (line.Length == 0) return null;
        var chars = System.Globalization.StringInfo.ParseCombiningCharacters(line);
        return chars.Length > max ? line[..chars[max - 1]] + "…" : line;
    }

    /// <summary>
    /// Coach's hold of a version to install, as the iPad's <c>KIFFMapping.install(of:coach:)</c>: held for Coach's agent
    /// (<see cref="IsCoach"/>: <paramref name="coach"/>, as tafs cloud names it, <see cref="CoachStart.AgentOf"/>, or Setup's
    /// own agent, as Needs you names Coach's holds), the action <c>version_install</c>, a <c>taf</c> argument and a version
    /// <c>n</c> above 0. Another agent's is an ordinary held call (and a <c>version_install</c> is still never approved once,
    /// by its action: <see cref="HeldCall.IsInstall"/>).
    /// </summary>
    public static VersionInstall? InstallOf(KiffHold e, string? coach) =>
        IsCoach(e.Subject, coach) && e.Action == "version_install" && e.Arguments is { } args
        && args.TryGetValue("taf", out var taf) && taf.Length > 0
        && args.TryGetValue("n", out var n) && int.TryParse(n, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number > 0
            ? new VersionInstall(taf, number) : null;

    /// <summary>
    /// Whether the hold's <c>browser</c> block asks for a fill (<c>sealed_fill</c>, or <c>fill</c>): read as anything there but null,
    /// so a fill in a shape this app doesn't know still counts as one, never as a plain step to allow. A <c>browser</c> block
    /// that isn't an object (it can't be read) counts too, as on Linux and the Mac: never allowed here on a guess.
    /// </summary>
    static bool Fill(JsonElement e) =>
        e.TryGetProperty("browser", out var b) && b.ValueKind != JsonValueKind.Null
        && (b.ValueKind != JsonValueKind.Object || new[] { "sealed_fill", "fill" }.Any(k => b.TryGetProperty(k, out var f) && f.ValueKind != JsonValueKind.Null));

    /// <summary>
    /// A held call as Needs you draws it (the iPad's <c>KIFFMapping.held</c>): its taf's name and colour, what it asks (with
    /// its entity when KIFF kept no arguments), the amount, why, when it lapses (ten minutes after it was held when KIFF
    /// doesn't say), its next steps, what it's on, and the taf's own words.
    /// </summary>
    /// <param name="taf">Its name on the account's own list, or Coach's; none is "A taf", whose call takes no yes (<see cref="HeldCall.For"/>).</param>
    public static HeldCall ToHeldCall(WordBook w, KiffHold e, string? taf, int tafColor, string? coach = null)
    {
        var name = Says(e.Action, e.Title);
        var summary = e.Arguments is null ? $"{name} {e.EntityId}" : name;
        // A money call's amount is KIFF's own (moves, as Android's and the iPhone's): its text when KIFF read it in a currency,
        // none when it couldn't (the card says so in its place), never a figure worked out here; with no moves, as before.
        var amount = e.Moves is { } moves ? (moves.Read ? moves.Text : null) : Amount(e)?.Formatted(w);
        return new(taf ?? w.Get("needs_you.a_taf"), tafColor, summary, amount, "", Reason(w, e), e.ExpiresAt ?? e.CreatedAt.AddMinutes(10),
            e.NextSteps ?? [], TafWords(e.TafAbout, 120), TafWords(e.TafReason, 280))
        {
            ReasonLines = ReasonLines(w, e),
            Details = Details(e), KiffId = e.Id, ProposalId = e.ProposalId, AccountingVersion = e.AccountingVersion, ApprovableOnce = (e.CanApproveOnce ?? true) && !e.PartlyRead,
            PartlyRead = e.PartlyRead, Action = e.Action, Agent = e.Subject, Allowable = e.Allowable == true && !e.PartlyRead,
            Install = InstallOf(e, coach), NeedsRelease = e.NeedsRelease, Browser = e.Browser, Mail = e.Mail, Purchase = e.Purchase, Askable = e.Askable == true,
            Moves = e.Moves, For = taf is null ? HeldFor.Unknown : HeldFor.Named,
        };
    }

    /// <summary>
    /// Needs you's held calls, as the iPad's <c>show</c>: every hold but a Card unit's, each under its taf by its agent in
    /// KIFF (<paramref name="taf"/>), else under the agent's own name.
    /// </summary>
    /// <summary>
    /// The held calls Needs you shows, in KIFF's order, Card units' left to their own panel. Each under its holder, as the
    /// iPad's <c>holderName(…) ?? aTaf</c>: the taf on Home's list by its agent in KIFF, with its avatar; Coach for Setup's
    /// agent; else "A taf", with no avatar. Only a taf's calls are listed in the sidebar (the iPad's HomeSplitView).
    /// </summary>
    /// <param name="reading">Whether the account's list is being read again for an agent it has no taf for (<see cref="Unnamed"/>).</param>
    public static IReadOnlyList<HeldCall> Calls(WordBook w, IReadOnlyList<KiffHold> holds, Func<string, (string Name, int Colour)?> taf,
        string? coach = null, bool reading = false) =>
        holds.Where(h => h.Kind != "card_unit").Select(h => taf(h.Subject) is { } t
            ? ToHeldCall(w, h, t.Name, t.Colour, coach)
            : IsCoach(h.Subject, coach) ? ToHeldCall(w, h, w.Get("coach.title"), 0, coach) with { Listed = false, Avatar = true }
            : ToHeldCall(w, h, null, 0, coach) with { Listed = false, Avatar = false, For = reading ? HeldFor.BeingRead : HeldFor.Unknown }).ToList();

    /// <summary>
    /// The agents these holds are for that no taf on the account's list has, nor Coach: a taf made on another device since the list was
    /// read. Their calls take no yes until the list names them.
    /// </summary>
    public static IReadOnlyList<string> Unnamed(IEnumerable<KiffHold> holds, string? coach, Func<string, bool> listed) =>
        holds.Where(h => h.Kind != "card_unit" && !IsCoach(h.Subject, coach) && !listed(h.Subject)).Select(h => h.Subject).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Whether a hold is Coach's: Setup's own agent, or Coach's agent as tafs cloud names it, when read.</summary>
    public static bool IsCoach(string subject, string? coach) => subject == SetupAgent || (!string.IsNullOrWhiteSpace(coach) && subject == coach);

    /// <summary>
    /// Whether Coach's agent is to be read (again) for these holds: one is for an agent that is
    /// neither Coach's as known (<paramref name="coach"/>, or Setup's own) nor a listed taf's (<paramref name="listed"/>), so it
    /// may be Coach's under an agent not read yet, as after Coach is started again. Otherwise it isn't read.
    /// </summary>
    public static bool NeedsCoachAgent(IEnumerable<KiffHold> holds, string? coach, Func<string, bool> listed) =>
        Unnamed(holds, coach, listed).Count > 0;

    /// <summary>Coach's agent in KIFF (the iPad's <c>setupAgent</c>).</summary>
    public const string SetupAgent = "setup";

}
