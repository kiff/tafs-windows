using System.Globalization;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// A sign-in item's words, every one tafs cloud's: the line above the title (none from a tafs cloud before it), the title and
/// line, Sign in again's words, the other button's (Later, or Skip this run), and Why? with its label, the label only with a why.
/// </summary>
public sealed record SignInNeedWords(string? Eyebrow, string Title, string Line, string SignIn, string Other, string? Why, string? WhyTitle);

/// <summary>
/// A saved sign-in that needs the owner, as Home lists it for Needs you (<c>sign_ins</c>; docs/api.md, "Needs you, and the run
/// that waits"): soon (<c>sign_in_soon</c>, with Later), or stopped, holding a run before it starts (<c>sign_in_stopped</c>,
/// with Skip this run). The iPad's <c>SignInNeed</c>.
/// </summary>
public sealed record SignInNeed(string Kind, string Grant, string Site, string TafId, string TafName, SignInNeedWords Words, string? HomeId = null)
{
    /// <summary>
    /// Per taf: two tafs held on one site are two items, each with its own run and its own Skip. Home's own id for it where it
    /// sends one, the same that Needs you's order names it by (<see cref="NeedsYouOrder"/>); else one made of the same four.
    /// </summary>
    public string Id => HomeId ?? Kind + "|" + Grant + "|" + Site + "|" + TafId;

    public bool Stopped => Kind == "sign_in_stopped";
}

/// <summary>Home's sign-in items, and Later and Skip this run, sent to tafs cloud as the session (nothing is signed).</summary>
public static class SignInNeeds
{
    /// <summary>
    /// Home's <c>sign_ins</c>, each read on its own: one of a kind this app doesn't draw, without its connection, site or taf,
    /// or without every word it needs (its title, line, Sign in again, and Later or Skip this run) is left out, never the rest.
    /// A list that doesn't read is none. Its times are never read: tafs cloud's line says them.
    /// </summary>
    public static IReadOnlyList<SignInNeed> Read(JsonElement home) =>
        Lenient.Array(home, "sign_ins").Select(Item).OfType<SignInNeed>().ToList();

    static SignInNeed? Item(JsonElement i)
    {
        if (Lenient.Text(i, "kind") is not { } kind || kind is not ("sign_in_soon" or "sign_in_stopped")) return null;
        if (Shown(i, "grant") is not { } grant || Shown(i, "site") is not { } site) return null;
        // The taf is read whole, as the iPad's {id, name}: both text, and an id that isn't only spaces. Without it there's no
        // run to skip and no one to name.
        if (Lenient.Field(i, "taf") is not { ValueKind: JsonValueKind.Object } taf
            || Lenient.Text(taf, "id") is not { } id || Lenient.Text(taf, "name") is not { } name || TrimSpaces(id).Length == 0) return null;
        if (Lenient.Field(i, "words") is not { ValueKind: JsonValueKind.Object } w) return null;
        var stopped = kind == "sign_in_stopped";
        if (Shown(w, "title") is not { } title || Shown(w, "line") is not { } line || Shown(w, "sign_in") is not { } signIn
            || Shown(w, stopped ? "skip" : "later") is not { } other) return null;
        var why = Shown(w, "why");
        return new SignInNeed(kind, grant, site, id, name,
            new SignInNeedWords(Shown(w, "eyebrow"), title, line, signIn, other, why, why is null ? null : Shown(w, "why_title")),
            Lenient.Text(i, "id")?.Trim() is { Length: > 0 } home ? home : null);
    }

    static string? Shown(JsonElement o, string name) => Lenient.Text(o, name) is { } s ? BrowserWays.Shown(s) : null;

    /// <summary>Swift's <c>.whitespaces</c>: spaces and tabs, never line breaks.</summary>
    static string TrimSpaces(string s)
    {
        static bool Space(char c) => c == '\t' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;
        int start = 0, end = s.Length;
        while (start < end && Space(s[start])) start++;
        while (end > start && Space(s[end - 1])) end--;
        return s[start..end];
    }

    /// <summary>Later on a sign-in that needs the owner soon: hidden until planque's next check of that site.</summary>
    public static string LaterPath(string grant, string site) =>
        $"/v1/needs-you/sign-in/{CloudRead.PathPart(grant)}/{CloudRead.PathPart(site)}/later";

    /// <summary>Skip this run, on the run a stopped sign-in holds: that run's item goes.</summary>
    public static string SkipPath(string taf) => $"/v1/tafs/{CloudRead.PathPart(taf)}/held-sign-in/skip";

    /// <summary>The other button's call: Skip this run for a stopped sign-in, Later for one that needs the owner soon.</summary>
    public static string PutOffPath(SignInNeed need) => need.Stopped ? SkipPath(need.TafId) : LaterPath(need.Grant, need.Site);
}
