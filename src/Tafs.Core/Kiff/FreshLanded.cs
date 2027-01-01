using System.Security.Cryptography;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>
/// The account a new sign-in (<c>connect-fresh</c>) landed on, as planque serves it on the grant read alone by its person's own
/// session (<c>fresh_landed</c>), once it holds that sign-in after the vendor's page: nothing moves until its person's yes over
/// this account. <see cref="VendorAccount"/> is the vendor's own id for the account, or its login where the app's read gives no
/// id; <see cref="AccountName"/> is only shown, since two accounts can share one name. <see cref="Mode"/> is <c>live</c>,
/// <c>test</c>, <c>unread</c> for an app with modes that didn't say, or <c>none</c> for an app without.
/// <see cref="LandedSha256"/> is planque's hash over them, none where the list can't be read now.
/// </summary>
public sealed record FreshLanded(string? AccountName, string? VendorAccount, string Mode, IReadOnlyList<FreshMove> List, string? LandedSha256, string? Until)
{
    /// <summary>
    /// The hash this PC works out from what it drew (<see cref="FreshLandedOn.Sha256"/>), when it drew an account to bind: none
    /// where planque named no account, so no yes can be given over it.
    /// </summary>
    public string? DrawnSha256 => VendorAccount is { Length: > 0 } account ? FreshLandedOn.Sha256(account, Mode, List) : null;

    /// <summary>
    /// Whether a yes can be given over what was drawn: an account named, a hash served, and the same hash worked out here. Any
    /// other is a sign-in that moves nothing, and its person connects the app again.
    /// </summary>
    public bool CanBeGiven => DrawnSha256 is { } drawn && LandedSha256 == drawn;
}

/// <summary>
/// The yes over the account a new sign-in landed on (<c>connect-landed</c>), as planque's <c>landedSHA256</c> and every phone that
/// draws it: the shared cases are <c>vectors/fresh-landed.json</c>.
/// </summary>
public static class FreshLandedOn
{
    /// <summary>The modes planque names; a mode it didn't name is read as none at all, never as one of these.</summary>
    public static readonly IReadOnlySet<string> Modes = new HashSet<string> { "live", "test", "unread", "none" };

    /// <summary>
    /// planque's <c>fresh_landed</c> on a grant: none where it serves none, where it isn't an object, where its mode isn't one it
    /// names, or where its list can't be read whole (<see cref="FreshSignIn.Read"/>), since a part is never signed.
    /// </summary>
    public static FreshLanded? Read(JsonElement? landed)
    {
        if (landed is not { ValueKind: JsonValueKind.Object } o) return null;
        if (Lenient.Text(o, "mode") is not { } mode || !Modes.Contains(mode)) return null;
        if (FreshSignIn.Read(Lenient.Field(o, "list")) is not { } list) return null;
        return new FreshLanded(Lenient.Text(o, "account_name"), Lenient.Text(o, "vendor_account"), mode, list,
            Lenient.Text(o, "landed_sha256"), Lenient.Text(o, "until"));
    }

    /// <summary>
    /// sha256 in lowercase hex of the RFC 8785 bytes of <c>{"account": account, "list": the list's hash, "mode": mode}</c>, the list's
    /// hash being <see cref="FreshSignIn.Sha256"/>. The account's shown name is never in it.
    /// </summary>
    public static string Sha256(string account, string mode, IReadOnlyList<FreshMove> list)
    {
        var o = new JcsValue.Object(new Dictionary<string, JcsValue>
        {
            ["account"] = new JcsValue.Text(account),
            ["list"] = new JcsValue.Text(FreshSignIn.Sha256(list)),
            ["mode"] = new JcsValue.Text(mode),
        });
        return Convert.ToHexString(SHA256.HashData(Jcs.Canonical(o))).ToLowerInvariant();
    }
}
