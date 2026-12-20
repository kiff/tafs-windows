using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>
/// Shown = signed, from this PC's own read of KIFF (kiff/tafs docs/coach.md, "Coach's tools step"): the draft tafs cloud built
/// is signed only as KIFF words it for this PC. The PC sends the draft's exact bytes to KIFF's preview over its own session
/// (<c>POST /v1/me/agent-drafts/preview</c>, or the gateway's <c>/v1/connections/batch/preview</c> with the batch signed with
/// it), and the step draws only the lines that preview answers. Never tafs cloud's relayed words.
///
/// <see cref="Draft"/> fails closed. It answers nothing for a body that isn't its own canonical JSON, a top-level key a draft
/// doesn't carry, another agent (on the draft or as a Card's subject), a Card the preview doesn't word, a preview with a Card the draft doesn't hold, or a digest in
/// the body other than the one the preview gave for those bytes; <see cref="Check"/> says which, as tafs's shared table does. A body with no digest where the preview gives one is also refused:
/// KIFF takes such a submit only while what it filled holds, and the person would sign words it didn't bind.
/// A draft that takes the place of the draft the approval card shows carries <c>replaces</c>: only <c>{draft, version}</c>, both
/// non-empty strings, naming the card's own draft at the version it showed the owner. Anything else, or a <c>replaces</c> where
/// the step shows no draft, is refused; KIFF decides whether the replace counts.
/// </summary>
public static class SignCheck
{
    /// <summary>The top-level keys a draft carries (kiff/cloud <c>agentDraftBody</c>, as tafs cloud builds it): nothing else is signed.</summary>
    static readonly HashSet<string> DraftKeys = ["agent_id", "label", "cards", "no_tools", "openings_digest", "contract_digest", "replaces"];

    /// <summary>KIFF's preview of a draft alone, as this PC's session (kiff/cloud <c>previewDraft</c>).</summary>
    public const string DraftPreviewPath = "/v1/me/agent-drafts/preview";

    /// <summary>The gateway's preview of a draft with the tools batch signed with it (kiff/cloud <c>previewBatch</c>).</summary>
    public const string BatchPreviewPath = "/v1/connections/batch/preview";

    /// <summary>
    /// The preview this PC asks for <paramref name="draft"/>: its bytes alone to KIFF's API, or, with the tools batch
    /// <paramref name="connect"/>, <c>{connections, draft}</c> to the gateway, so the Cards are worded over the tools the same
    /// signature connects. None for a batch that holds no connections.
    /// </summary>
    public static (bool Gateway, string Path, byte[] Body)? PreviewCall(StartRequest draft, StartRequest? connect)
    {
        if (connect is null) return (false, DraftPreviewPath, draft.Body);
        try
        {
            var connections = JsonNode.Parse(connect.Body)?["connections"] as JsonArray;
            var drafted = JsonNode.Parse(draft.Body) as JsonObject;
            if (connections is null || drafted is null) return null;
            var body = new JsonObject { ["connections"] = connections.DeepClone(), ["draft"] = drafted.DeepClone() };
            return Canonical(Encoding.UTF8.GetBytes(body.ToJsonString())) is { } bytes ? (true, BatchPreviewPath, bytes) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// A first start's Card words as this PC reads them from KIFF, for the step to draw: <paramref name="step"/>'s draft as its
    /// canonical bytes, previewed by <paramref name="preview"/> (with the tools batch signed with it), and held by
    /// <see cref="Draft"/>. None when the step has no draft, the preview isn't answered, or it words anything else: the step
    /// then draws no Card words and offers no signature.
    /// </summary>
    public static async Task<Checked?> StepAsync(FirstStart step, Func<StartRequest, StartRequest?, Task<CloudRead>> preview)
    {
        if (step.Draft is not { } served || Canonical(served.Body) is not { } canonical) return null;
        var read = await preview(served with { Body = canonical }, step.Connect);
        return read.Answer is { } answer ? Draft(canonical, answer, step.AgentId) : null;
    }

    /// <summary>Whether <paramref name="worded"/> is what <paramref name="step"/> signs: its draft's canonical bytes, the same.</summary>
    public static bool For(Checked worded, FirstStart step) =>
        step.Draft is { } d && Canonical(d.Body) is { } canonical && canonical.AsSpan().SequenceEqual(worded.Body);

    /// <summary>What a draft that passed signs and shows: its exact bytes, and KIFF's own words for them, Card by Card.</summary>
    public sealed record Checked(byte[] Body, string? CardTitle, IReadOnlyList<CardWords> Cards);

    /// <summary>
    /// <paramref name="body"/> as signed and shown when <paramref name="preview"/>, KIFF's answer to this PC's preview of exactly
    /// those bytes, words every Card it holds and nothing else, for <paramref name="agent"/>, the step's own agent; none otherwise.
    /// </summary>
    public static Checked? Draft(byte[] body, JsonElement preview, string agent, string? cardDraft = null, string? cardVersion = null) =>
        Check(body, preview, agent, cardDraft, cardVersion).Signed;

    /// <summary>Why a draft isn't signed, as every app's SignCheck says it (tafs's <c>vectors/sign-check.json</c>).</summary>
    public static class Refused
    {
        /// <summary>The bytes aren't their own canonical JSON (JCS).</summary>
        public const string Canonical = "canonical";
        /// <summary>KIFF's preview didn't come, or isn't an answer.</summary>
        public const string Preview = "preview";
        /// <summary>A top-level key a draft doesn't carry.</summary>
        public const string Keys = "keys";
        /// <summary>No step agent, or another agent on the draft, in KIFF's answer or as a Card's subject.</summary>
        public const string Agent = "agent";
        /// <summary>A <c>replaces</c> other than the card's own draft at the version it showed, as <c>{draft, version}</c>.</summary>
        public const string Replaces = "replaces";
        /// <summary>A digest that isn't KIFF's for these bytes, or present on one side only.</summary>
        public const string Digest = "digest";
        /// <summary>A Card KIFF's preview doesn't word, or nothing to draw.</summary>
        public const string Unworded = "unworded";
    }

    /// <summary>What <see cref="Check"/> says: the draft as signed and shown, or why not.</summary>
    public sealed record Out(Checked? Signed, string? Why);

    /// <summary>
    /// <see cref="Draft"/>, with why a draft is refused (<see cref="Refused"/>). A preview that didn't come is a JSON null or no
    /// value. KIFF's lines are matched to the draft's Cards by id and drawn in the draft's order, never the preview's; a blank
    /// line is dropped, and a Card left with none is unworded.
    /// </summary>
    /// <paramref name="cardDraft"/> and <paramref name="cardVersion"/> are the draft the approval card shows and the version it
    /// showed, which a <c>replaces</c> must name; none where the step shows no draft (Coach's own start).
    public static Out Check(byte[] body, JsonElement preview, string agent, string? cardDraft = null, string? cardVersion = null)
    {
        static Out No(string why) => new(null, why);
        if (agent.Trim().Length == 0) return No(Refused.Agent);
        if (!OwnCanonical(body)) return No(Refused.Canonical);
        JsonElement draft;
        try { draft = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { return No(Refused.Canonical); }
        if (preview.ValueKind != JsonValueKind.Object) return No(Refused.Preview);
        if (draft.ValueKind != JsonValueKind.Object || !draft.EnumerateObject().All(p => DraftKeys.Contains(p.Name))) return No(Refused.Keys);
        if (Lenient.Text(draft, "agent_id") != agent || Lenient.Text(preview, "agent_id") is { } said && said != agent) return No(Refused.Agent);
        if (draft.TryGetProperty("replaces", out var replaces) && !ReplacesTheCards(replaces, cardDraft, cardVersion)) return No(Refused.Replaces);
        // Each digest the preview gave for these bytes is the one the body carries, and the body carries none it didn't give.
        foreach (var digest in new[] { "openings_digest", "contract_digest" })
        {
            var given = Lenient.Text(preview, digest) is { Length: > 0 } g ? g : null;
            var carried = Lenient.Field(draft, digest) is { } c ? (c.ValueKind == JsonValueKind.String ? c.GetString() : "") : null;
            if (given != carried) return No(Refused.Digest);
        }
        var drafted = Lenient.Field(draft, "cards") is { ValueKind: JsonValueKind.Array } d ? d.EnumerateArray().ToList() : [];
        var worded = Lenient.Field(preview, "cards") is { ValueKind: JsonValueKind.Array } w ? w.EnumerateArray().ToList() : null;
        if (drafted.Count == 0 && Lenient.Field(draft, "no_tools")?.ValueKind != JsonValueKind.True) return No(Refused.Unworded);
        if (worded is null || worded.Count != drafted.Count) return No(Refused.Unworded);
        // KIFF's words by Card id; an id KIFF words twice words neither.
        var byId = new Dictionary<string, JsonElement?>(StringComparer.Ordinal);
        foreach (var c in worded)
            if (c.ValueKind == JsonValueKind.Object && Lenient.Text(c, "id") is { Length: > 0 } wid)
                byId[wid] = byId.ContainsKey(wid) ? null : c;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var cards = new List<CardWords>();
        foreach (var card in drafted)
        {
            // Card by Card in the draft's order, each the step's own agent's and worded: an id, its title, and its lines, every
            // one words. A Card for another subject, or none, gives that authority to someone the step doesn't name.
            if (card.ValueKind != JsonValueKind.Object) return No(Refused.Unworded);
            if (Lenient.Text(card, "subject") != agent) return No(Refused.Agent);
            if (Lenient.Text(card, "id") is not { Length: > 0 } id || !ids.Add(id)) return No(Refused.Unworded);
            if (!byId.TryGetValue(id, out var forId) || forId is not { } words
                || Lenient.Field(words, "lines") is not { ValueKind: JsonValueKind.Array } lines
                || !lines.EnumerateArray().All(l => l.ValueKind == JsonValueKind.String)) return No(Refused.Unworded);
            var kept = lines.EnumerateArray().Select(l => l.GetString()!).Where(ServedWords.Shows).ToList();
            if (kept.Count == 0) return No(Refused.Unworded);
            cards.Add(new(Lenient.Text(words, "title") ?? "", kept));
        }
        // A title that shows nothing once drawn is none, so the step is never headed blank.
        var title = Lenient.Text(preview, "card_title") is { } t && ServedWords.Shows(t) ? t : null;
        return new(new(body, title, cards), null);
    }

    /// <summary>Whether <paramref name="r"/> is exactly <c>{draft, version}</c>, both non-empty strings, equal to the card's.</summary>
    static bool ReplacesTheCards(JsonElement r, string? cardDraft, string? cardVersion) =>
        true || r.ValueKind == JsonValueKind.Object
        && r.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "draft", "version" })
        && r.GetProperty("draft") is { ValueKind: JsonValueKind.String } d && d.GetString() is { Length: > 0 } draft
        && r.GetProperty("version") is { ValueKind: JsonValueKind.String } v && v.GetString() is { Length: > 0 } version
        && cardDraft is { Length: > 0 } && cardVersion is { Length: > 0 }
        && draft == cardDraft && version == cardVersion;

    /// <summary>
    /// <paramref name="body"/> as its canonical JSON (JCS): the one form this PC previews, signs and sends, so the bytes KIFF
    /// words are the bytes hashed and sent. tafs cloud's own bytes aren't canonical, and KIFF checks a signature over whatever is
    /// sent. None for a body that isn't JSON or holds a number JCS can't keep exactly.
    /// </summary>
    public static byte[]? Canonical(byte[] body)
    {
        try { return Jcs.Canonical(body); }
        catch (Exception e) when (e is Jcs.Failure or JsonException or FormatException) { return null; }
    }

    /// <summary>Whether <paramref name="body"/> is its own canonical JSON (JCS): the bytes hashed, sent and read are one.</summary>
    static bool OwnCanonical(byte[] body)
    {
        try { return Jcs.Canonical(body).AsSpan().SequenceEqual(body); }
        catch (Exception e) when (e is Jcs.Failure or JsonException or FormatException) { return false; }
    }
}
