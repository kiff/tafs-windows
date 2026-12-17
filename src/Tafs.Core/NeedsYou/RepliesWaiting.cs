using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.NeedsYou;

/// <summary>A waiting question's words, both tafs cloud's: the line that names it, and the button's.</summary>
public sealed record ReplyWaitingWords(string Line, string Open);

/// <summary>
/// A run of the person's own paused on its taf's question (<c>replies_waiting</c>, tafs docs/api.md "A taf's question"), as
/// Android's <c>ReplyWaiting</c>: the taf, the run, the chat the question waits in, and tafs cloud's words. Open opens the taf on
/// Chat, where a reply goes to the question.
/// </summary>
public sealed record ReplyWaiting(string TafId, string? TafName, string Run, string Session, string Question,
    IReadOnlyList<string> Choices, ReplyWaitingWords Words);

/// <summary>Home's waiting questions. The app decides nothing about them: tafs cloud lists them, and every word is its.</summary>
public static class RepliesWaiting
{
    /// <summary>
    /// Home's <c>replies_waiting</c>, each read on its own, as Android's <c>EachReplyWaiting</c>: one with no taf, run, chat, or
    /// either of its words is left out, never the rest, and so is a second for the same run. A list that doesn't read is none.
    /// </summary>
    public static IReadOnlyList<ReplyWaiting> Read(JsonElement home)
    {
        var seen = new HashSet<string>();
        return Lenient.Array(home, "replies_waiting").Select(Item).OfType<ReplyWaiting>().Where(r => seen.Add(r.Run)).ToList();
    }

    static ReplyWaiting? Item(JsonElement i)
    {
        if (Lenient.Field(i, "taf") is not { ValueKind: JsonValueKind.Object } taf || Filled(Lenient.Text(taf, "id")) is not { } tafId) return null;
        if (Filled(Lenient.Text(i, "run")) is not { } run || Filled(Lenient.Text(i, "session")) is not { } session) return null;
        if (Lenient.Field(i, "words") is not { ValueKind: JsonValueKind.Object } w
            || Shown(w, "line") is not { } line || Shown(w, "open") is not { } open) return null;
        var choices = Lenient.Array(i, "choices").Select(c => c.ValueKind == JsonValueKind.String ? BrowserWays.Shown(c.GetString()) : null)
            .OfType<string>().ToList();
        return new ReplyWaiting(tafId, Shown(taf, "name"), run, session, Shown(i, "question") ?? "", choices, new ReplyWaitingWords(line, open));
    }

    static string? Filled(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>tafs cloud's words as they show: direction characters taken out; none when blank.</summary>
    static string? Shown(JsonElement o, string name) => BrowserWays.Shown(Lenient.Text(o, name));
}
