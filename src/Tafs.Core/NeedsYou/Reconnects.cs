using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// An app a taf uses that signed it out, as Home lists it for Needs you (<c>reconnects</c> on <c>GET /v1/home?can=reconnect</c>), the
/// iPad's <c>Reconnect</c>: the brief's "Sign in again" with its own row, by the same <paramref name="Id"/>, in tafs cloud's words.
/// <paramref name="Grant"/> is this taf's own signed-out connection, the one that's signed in again, never another taf's on the same
/// app; none where tafs cloud names none, and Connect apps opens instead.
/// </summary>
public sealed record Reconnect(string Id, string TafId, string TafName, string Vendor, string? Grant, string Title, string Line, string SignIn)
{
    /// <summary>
    /// Home's list, each read on its own: one of another kind, or without its taf, its app or a word it needs, is left out, never the
    /// rest. Each once, by its id.
    /// </summary>
    public static IReadOnlyList<Reconnect> Read(JsonElement home) =>
        Lenient.Array(home, "reconnects").Select(Item).OfType<Reconnect>().DistinctBy(r => r.Id).ToList();

    static Reconnect? Item(JsonElement i) =>
        Lenient.Text(i, "kind") == "reconnect" && Shown(i, "id") is { } id && Shown(i, "vendor") is { } vendor
        && Lenient.Field(i, "taf") is { ValueKind: JsonValueKind.Object } taf && Shown(taf, "id") is { } of && Lenient.Text(taf, "name") is { } name
        && Lenient.Field(i, "words") is { ValueKind: JsonValueKind.Object } w
        && Shown(w, "title") is { } title && Shown(w, "line") is { } line && Shown(w, "sign_in") is { } signIn
            ? new(id, of, name, vendor, Shown(i, "grant"), title, line, signIn) : null;

    static string? Shown(JsonElement o, string name) => Lenient.Text(o, name) is { } s ? BrowserWays.Shown(s) : null;
}
