using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.NeedsYou;

/// <summary>A refusal card's words, every one tafs cloud's: its title, its line, and the button's.</summary>
public sealed record RefusalWords(string Title, string Body, string Add);

/// <summary>
/// A taf's fill and click that KIFF refused because it's closed on its Card, as Home lists it for Needs you (<c>refusals</c>;
/// docs/api.md, "Needs you, refusals"): its words, and the message its button writes in Coach about <see cref="AskTaf"/> for
/// the owner to send. Coach drafts the Card's change; the owner signs it. The phones' <c>RefusalItem</c>.
/// </summary>
public sealed record Refusal(string Id, string AskTaf, string AskMessage, string? TafName, RefusalWords Words);

/// <summary>Home's refusals. Nothing here is sent: the button only writes tafs cloud's message in Coach's box.</summary>
public static class Refusals
{
    /// <summary>
    /// Home's <c>refusals</c>, each read on its own, as the phones' <c>EachRefusal</c>: one of a kind or action this app
    /// doesn't know, or without the ask and every word its button needs, is left out, never the rest; so is a repeat of an id
    /// already read. A list that doesn't read is none.
    /// </summary>
    public static IReadOnlyList<Refusal> Read(JsonElement home)
    {
        var seen = new HashSet<string>();
        return Lenient.Array(home, "refusals").Select(Item).OfType<Refusal>().Where(r => seen.Add(r.Id)).ToList();
    }

    static Refusal? Item(JsonElement i)
    {
        if (Lenient.Text(i, "kind") != "refusal" || Lenient.Text(i, "action") != "open_card") return null;
        if (Lenient.Text(i, "id") is not { } id || string.IsNullOrWhiteSpace(id)) return null;
        if (Lenient.Field(i, "ask") is not { ValueKind: JsonValueKind.Object } ask
            || Lenient.Text(ask, "taf") is not { } askTaf || string.IsNullOrWhiteSpace(askTaf) || Shown(ask, "message") is not { } message) return null;
        if (Lenient.Field(i, "words") is not { ValueKind: JsonValueKind.Object } w
            || Shown(w, "title") is not { } title || Shown(w, "body") is not { } body || Shown(w, "add") is not { } add) return null;
        // The taf's name only names Coach's conversation, and only when it's the taf asked about.
        var name = Lenient.Field(i, "taf") is { ValueKind: JsonValueKind.Object } taf && Lenient.Text(taf, "id") == askTaf
            ? Shown(taf, "name") : null;
        return new Refusal(id, askTaf, message, name, new RefusalWords(title, body, add));
    }

    /// <summary>tafs cloud's words as they show: direction characters taken out; none when blank.</summary>
    static string? Shown(JsonElement o, string name) => BrowserWays.Shown(Lenient.Text(o, name));
}
