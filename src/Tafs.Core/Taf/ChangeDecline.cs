using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>What a no to a change came to: tafs cloud's word for it, or why it isn't kept.</summary>
public sealed record ChangeDeclined(string? Words, string? Why = null);

/// <summary>
/// Decline on a change's card (<c>POST /v1/tafs/{id}/versions/{n}/decline</c>, kiff/tafs <c>docs/api.md</c>): the version ends, on every
/// device, and every older one that still waits with it. Nothing is signed: a no lets nothing through.
/// </summary>
public static class ChangeDecline
{
    public static string Path(string taf, int n) =>
        TafVersions.Path(taf) + "/" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/decline";

    /// <summary>
    /// tafs cloud's answer. A no is kept only where it names this version among those it ended: any other answer isn't one, and the card
    /// goes on waiting, with why under it.
    /// </summary>
    public static ChangeDeclined Of(WordBook w, int n, CloudRead answer)
    {
        if (answer.Answer is not { ValueKind: JsonValueKind.Object } a) return new(null, answer.Why ?? w.Get("error.ours"));
        var ended = Lenient.Array(a, "declined").Any(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var k) && k == n);
        return ended ? new(Lenient.Text(a, "words") ?? w.Get("coach.answer.declined_short")) : new(null, w.Get("error.ours"));
    }
}
