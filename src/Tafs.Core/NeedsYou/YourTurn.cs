using System.Text.Json;
using System.Text.RegularExpressions;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.NeedsYou;

/// <summary>Every word on a "Your turn" row is tafs cloud's, in the person's language, the taf's ask quoted in it.</summary>
public sealed record YourTurnWords(string Title, string Ask, string Until, string Open, string NotNow);

/// <summary>
/// A step a taf handed its owner in the hosted browser, as tafs cloud's Home lists it (<c>your_turns</c>,
/// runtime/src/cloud/hands.ts <c>handsOf</c>): the person does it in planque's live view, opened with Open, or puts it off
/// with Not now. <see cref="Grant"/> and <see cref="Hand"/> are what the device signs both asks with.
/// </summary>
public sealed record YourTurn(string Grant, string Hand, string Site, string Since, string Expires, string TafId, string TafName, YourTurnWords Words);

/// <summary>Reading Home's "Your turn" steps, and planque's answer to Open.</summary>
public static class YourTurns
{
    /// <summary>At most this many are read, as tafs cloud lists them: a hand-over lapses in ten minutes.</summary>
    public const int Max = 20;

    static readonly Regex Id = new("^[A-Za-z0-9_.:-]{1,128}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Home's <c>your_turns</c>, oldest first. None, null or anything not a list is none. Each one is read alone, and one with
    /// no grant or hand that reads as an id, no taf, or no title, Open or Not now to draw is left out (as Android reads them).
    /// </summary>
    public static IReadOnlyList<YourTurn> Read(JsonElement home)
    {
        if (home.ValueKind != JsonValueKind.Object || Lenient.Field(home, "your_turns") is not { ValueKind: JsonValueKind.Array } list) return [];
        var turns = new List<YourTurn>();
        foreach (var t in list.EnumerateArray().Take(Max))
            if (ReadOne(t) is { } turn) turns.Add(turn);
        return [.. turns.OrderBy(t => t.Since, StringComparer.Ordinal)];
    }

    static YourTurn? ReadOne(JsonElement t)
    {
        if (t.ValueKind != JsonValueKind.Object || Lenient.Text(t, "grant") is not { } grant || !Id.IsMatch(grant)
            || Lenient.Text(t, "hand") is not { } hand || !Id.IsMatch(hand)
            || Lenient.Field(t, "taf") is not { ValueKind: JsonValueKind.Object } taf || Lenient.Text(taf, "id") is not { Length: > 0 } tafId
            || Lenient.Field(t, "words") is not { ValueKind: JsonValueKind.Object } w
            || Said(w, "title") is not { } title || Said(w, "open") is not { } open || Said(w, "not_now") is not { } notNow)
            return null;
        return new(grant, hand, Lenient.Text(t, "site") ?? "", Lenient.Text(t, "since") ?? "", Lenient.Text(t, "expires") ?? "", tafId,
            Lenient.Text(taf, "name") ?? "", new YourTurnWords(title, Said(w, "ask") ?? "", Said(w, "until") ?? "", open, notNow));
    }

    static string? Said(JsonElement e, string name) => Lenient.Text(e, name)?.Trim() is { Length: > 0 } s ? s : null;

    /// <summary>Whether planque said the step no longer waits (410): done, put off or lapsed. It leaves the list with no line.</summary>
    public static bool Gone(int status) => status == 410;

    /// <summary>
    /// planque's answer to Open, read as a sign-in's view is (<see cref="SiteSignIn.Read"/>): opened only on planque's own views.
    /// A step that no longer waits is no view and no line.
    /// </summary>
    public static (SiteSignInView? View, string? Why) ReadView(WordBook w, int status, string body) =>
        Gone(status) ? (null, null) : SiteSignIn.Read(w, status, body);
}
