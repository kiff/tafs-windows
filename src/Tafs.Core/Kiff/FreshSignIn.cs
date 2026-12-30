using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>One connection a new sign-in brings back, as planque serves it (<c>fresh_moves</c>): its id, and its taf's name ("" for none).</summary>
public sealed record FreshMove(string Id, string Taf);

/// <summary>
/// A new sign-in (<c>connect-fresh</c>) that brings back more than the connection tapped, as Android's <c>FreshMoves</c>: planque
/// lists, on the grant read alone, each connection it would move with it; the person reads that list, and their yes sends its hash
/// (<c>with_sha256</c>), which planque works out of the list it would move and refuses over another. The shared cases are
/// <c>vectors/fresh-moves.json</c>.
/// </summary>
public static class FreshSignIn
{
    /// <summary>
    /// planque's list on a grant (<c>fresh_moves</c>), in its order: none where it serves none (a planque from before the list, or a
    /// grant that isn't fresh), and none where any entry isn't an object with a text id, since a list read in part is never signed.
    /// </summary>
    public static IReadOnlyList<FreshMove>? Read(JsonElement? moves)
    {
        if (moves is not { ValueKind: JsonValueKind.Array } list) return null;
        var read = new List<FreshMove>();
        foreach (var m in list.EnumerateArray())
        {
            if (m.ValueKind != JsonValueKind.Object || Lenient.Text(m, "id") is not { Length: > 0 } id) return null;
            read.Add(new FreshMove(id, Lenient.Text(m, "taf") ?? ""));
        }
        return read;
    }

    /// <summary>sha256 in lowercase hex of each connection's id, a tab, its taf's name and a line break, in the list's order, as UTF-8.</summary>
    public static string Sha256(IReadOnlyList<FreshMove> moves)
    {
        var text = new StringBuilder();
        foreach (var m in moves) text.Append(m.Id).Append('\t').Append(m.Taf).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }
}
