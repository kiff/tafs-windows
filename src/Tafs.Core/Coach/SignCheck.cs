using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;

namespace Tafs.Core.Coach;

/// <summary>
/// Shown = signed, from this PC's own read of KIFF (kiff/tafs docs/coach.md, "Coach's tools step"): the draft tafs cloud built
/// is signed only as KIFF words it for this PC. The PC sends the draft's exact bytes to KIFF's preview over its own session
/// (<c>POST /v1/me/agent-drafts/preview</c>, or the gateway's <c>/v1/connections/batch/preview</c> with the batch signed with
/// it), and the step draws only the lines that preview answers. Never tafs cloud's relayed words.
///
/// <see cref="Draft"/> fails closed. It answers nothing for a body that isn't its own canonical JSON, a top-level key a draft
/// doesn't carry, another agent (on the draft or as a Card's subject), a Card the preview doesn't word, a preview with a Card the draft doesn't hold, or a digest in
/// the body other than the one the preview gave for those bytes. A body with no digest where the preview gives one is also refused:
/// KIFF takes such a submit only while what it filled holds, and the person would sign words it didn't bind.
/// </summary>
public static class SignCheck
{
    /// <summary>The top-level keys a draft carries (kiff/cloud <c>agentDraftBody</c>, as tafs cloud builds it): nothing else is signed.</summary>
    static readonly HashSet<string> DraftKeys = ["agent_id", "label", "cards", "no_tools", "openings_digest", "contract_digest"];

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
    public static Checked? Draft(byte[] body, JsonElement preview, string agent)
    {
        if (agent.Length == 0 || !OwnCanonical(body)) return null;
        JsonElement draft;
        try { draft = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { return null; }
        if (draft.ValueKind != JsonValueKind.Object || preview.ValueKind != JsonValueKind.Object) return null;
        if (!draft.EnumerateObject().All(p => DraftKeys.Contains(p.Name))) return null;
        if (Lenient.Text(draft, "agent_id") != agent || Lenient.Text(preview, "agent_id") is { } said && said != agent) return null;
        // Each digest the preview gave for these bytes is the one the body carries, and the body carries none it didn't give.
        foreach (var digest in new[] { "openings_digest", "contract_digest" })
        {
            var given = Lenient.Text(preview, digest) is { Length: > 0 } g ? g : null;
            var carried = Lenient.Field(draft, digest) is { } c ? (c.ValueKind == JsonValueKind.String ? c.GetString() : "") : null;
            if (given != carried) return null;
        }
        var drafted = Lenient.Field(draft, "cards") is { ValueKind: JsonValueKind.Array } d ? d.EnumerateArray().ToList() : [];
        var worded = Lenient.Field(preview, "cards") is { ValueKind: JsonValueKind.Array } w ? w.EnumerateArray().ToList() : null;
        if (worded is null || worded.Count != drafted.Count) return null;
        if (drafted.Count == 0 && Lenient.Field(draft, "no_tools")?.ValueKind != JsonValueKind.True) return null;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var cards = new List<CardWords>();
        for (var i = 0; i < drafted.Count; i++)
        {
            // Card by Card in the draft's order, each the step's own agent's and worded: an id, its title, and its lines, every
            // one words. A Card for another subject, or none, gives that authority to someone the step doesn't name.
            if (drafted[i].ValueKind != JsonValueKind.Object || Lenient.Text(drafted[i], "id") is not { Length: > 0 } id
                || Lenient.Text(drafted[i], "subject") != agent || !ids.Add(id) || worded[i].ValueKind != JsonValueKind.Object || Lenient.Text(worded[i], "id") != id
                || Lenient.Field(worded[i], "lines") is not { ValueKind: JsonValueKind.Array } lines || lines.GetArrayLength() == 0
                || !lines.EnumerateArray().All(l => l.ValueKind == JsonValueKind.String && l.GetString()!.Trim().Length > 0)) return null;
            cards.Add(new(Lenient.Text(worded[i], "title") ?? "", lines.EnumerateArray().Select(l => l.GetString()!).ToList()));
        }
        return new(body, Lenient.Text(preview, "card_title"), cards);
    }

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
