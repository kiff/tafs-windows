using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Pairing;

/// <summary>Where the pairing screen stands.</summary>
public enum PairingStep
{
    /// <summary>The QR and the check code are up; the phone hasn't approved yet.</summary>
    Waiting,
    Expired,
    Failed,
    /// <summary>The phone's approve was refused, and KIFF told this PC, the one that proves the refused key: said, with a new code to show.</summary>
    Refused,
    /// <summary>KIFF wasn't reached.</summary>
    Offline,
    Added,
}

/// <summary>The lines the pairing screen shows at one step. A null line isn't shown.</summary>
public sealed record PairingLines(
    string Title,
    string? Steps,
    string? CheckLead,
    string? CheckCode,
    string Status,
    string? NewCode,
    bool ShowsQr);

/// <summary>The notice a view-only session shows above every screen (§4.3).</summary>
public sealed record ViewOnlyLines(string Title, string Lead, string Add);

/// <summary>
/// The pairing screen (desktop spec §4.2): this computer shows a QR, the person scans it with the tafs
/// phone app, checks the code and approves with the fingerprint, and the screen waits for KIFF.
/// Every line comes from the word book; nothing here touches the network.
/// </summary>
public static class PairingScreen
{
    /// <summary>KIFF's limit on a device name.</summary>
    public const int NameLimit = 64;

    /// <summary>This computer, in the person's language: "Windows PC".</summary>
    public static string Device(WordBook w) => w.Get("device.windows");

    /// <summary>
    /// The name this computer goes by at KIFF, "tafs on Reception": it's read on other devices, the phone it asks first of
    /// all, so it says the PC's own name and never "this PC". Within KIFF's limit and with no control character, which KIFF
    /// refuses, nor a direction mark, which nobody sees: a long name is cut, and never the line around it. With no name to read, "tafs on Windows PC".
    /// </summary>
    /// <param name="computer">The PC's name, as Windows has it (<see cref="ThisComputer"/>).</param>
    public static string DeviceName(WordBook w, string computer)
    {
        string Line(string of) => Locale.WithoutDirection(w.Get("pair.device_name_of", ("name", of)));
        var name = Locale.WithoutDirection(string.Concat(computer.Where(c => !char.IsControl(c)))).Trim();
        if (name.Length == 0) name = Device(w);
        var room = NameLimit - Line("").Length;
        if (name.Length > room) name = name[..(char.IsHighSurrogate(name[room - 1]) ? room - 1 : room)].TrimEnd();
        return Line(name);
    }

    /// <summary>This PC's name as its person or Windows gave it, whole; the short one where Windows can't say it.</summary>
    public static string ThisComputer()
    {
        try { return System.Net.Dns.GetHostName(); }
        catch (System.Net.Sockets.SocketException) { return Environment.MachineName; }
    }

    /// <summary>
    /// Where the screen opens: Added for a PC whose kept session approves (a relaunch after pairing), so the same key never
    /// goes in a new QR, which KIFF would refuse as already registered. Otherwise a new code.
    /// </summary>
    /// <summary>
    /// The card before Windows Hello's passkey prompt: why this PC makes a passkey, and the button that then asks Windows.
    /// tafs's own words for it (<c>pair.passkey_why_*</c>) once they're shared; until then the lines it already has: what
    /// the passkey lets this PC do, and that Windows asks once.
    /// </summary>
    public static (string Title, string Body, string Go) PasskeyWhy(WordBook w)
    {
        var device = ("device", Device(w));
        var biometry = ("biometry", Coach.CoachScreen.Biometry);
        string Line(string key, Func<string> otherwise) => w.Has(key) ? w.Get(key, device, biometry) : otherwise();
        return (
            Line("pair.passkey_why_title", () => w.Get("settings.devices.pair_gives_hello", device)),
            Line("pair.passkey_why_body", () => w.Get("coach.starting_asks", biometry)),
            Line("pair.passkey_why_go", () => w.Get("common.continue")));
    }

    /// <summary>
    /// What the card says about skipping it, as every optional security step must before it asks: that the passkey is optional
    /// and what happens without it (approvals go to the phone), and the button that pairs without one. Both from tafs's words
    /// (<c>pair.passkey_why_optional</c>, and the shared <c>approval.security_key.use_phone</c>, "Use my phone") and shown only together, so the card never offers a
    /// way out it doesn't explain. Null until the words are shared.
    /// </summary>
    public static (string Line, string Skip)? PasskeyOptional(WordBook w)
    {
        if (!w.Has("pair.passkey_why_optional") || !w.Has("approval.security_key.use_phone")) return null;
        var device = ("device", Device(w));
        return (w.Get("pair.passkey_why_optional", device), w.Get("approval.security_key.use_phone"));
    }

    /// <summary>Whether the card comes first: a PC that makes a passkey (Windows Hello is there), with a code to show.</summary>
    public static bool AsksWhyFirst(KeptSession? kept, bool helloAvailable, bool offline) =>
        helloAvailable && !offline && Opening(kept) == PairingStep.Waiting;

    /// <summary>
    /// Where the screen opens: added only for a session that approves with this PC's own passkey
    /// (<see cref="Tafs.Core.NeedsYou.HeldAnswers.Approves"/>). Waiting for any other: a view-only one, a PC added with a phone, and
    /// one signed in through the browser, which KIFF calls a passkey session though this PC holds no passkey yet.
    /// </summary>
    public static PairingStep Opening(KeptSession? kept) => kept is { } k && Tafs.Core.NeedsYou.HeldAnswers.Approves(k.Mode, k.PasskeyId) ? PairingStep.Added : PairingStep.Waiting;

    /// <summary>Where a claim's answer leaves the screen. Pending and slow_down keep it waiting.</summary>
    public static PairingStep After(ClaimStatus status) => status switch
    {
        ClaimStatus.Pending or ClaimStatus.SlowDown => PairingStep.Waiting,
        ClaimStatus.Expired => PairingStep.Expired,
        ClaimStatus.Refused => PairingStep.Refused,
        ClaimStatus.Paired => PairingStep.Added,
        _ => PairingStep.Failed,
    };

    /// <summary>
    /// A refused pairing, in tafs's words (<c>pair.refused_*</c>): the phone didn't add this PC, and why, by KIFF's reason
    /// (<c>key_registered</c> or the claim's <c>already_paired</c>: it's already paired with the account), then a new code to scan. Before those words are shared,
    /// the failed line with KIFF's 403.
    /// </summary>
    /// <param name="reason">KIFF's reason code, as <see cref="ClaimResult.Reason"/>.</param>
    static PairingLines Refused(WordBook w, string? reason, string newCode)
    {
        var device = ("device", Device(w));
        if (!w.Has("pair.refused_title") || !w.Has("pair.refused_other"))
            return new PairingLines(w.Get("pair.title", device), null, null, null,
                w.Get("pair.failed", device, ("why", w.Get("error.kiff_answered", ("status", "403")))), newCode, false);
        // key_registered (the phone's refusal) and already_paired (the claim's 409) say the same: this PC's key is already the account's.
        var said = reason is "key_registered" or "already_paired" && w.Has("pair.refused_key_registered") ? "pair.refused_key_registered" : "pair.refused_other";
        return new PairingLines(w.Get("pair.refused_title", device), null, null, null, w.Get(said, device), newCode, false);
    }

    /// <summary>
    /// Why a claim failed, in the person's words: KIFF's status, never its body (a 200 holds the token).
    /// </summary>
    public static string Why(WordBook w, ClaimResult result)
    {
        // The terms changed since the welcome's tick: the welcome unticks its box and says so.
        if (result.Status == ClaimStatus.TermsOutdated) return w.Get("onboarding.terms_changed");
        var status = result.Status == ClaimStatus.InvalidProof
            ? "403"
            : new string((result.Detail ?? "").TakeWhile(char.IsAsciiDigit).ToArray());
        return w.Get("error.kiff_answered", ("status", status.Length > 0 ? status : "?"));
    }

    /// <param name="offer">The offer shown; null when none could be made (Failed, Offline), or for a PC already paired (Added).</param>
    public static PairingLines Lines(WordBook w, PairingStep step, PairingOffer? offer, string? why = null)
    {
        if (offer is null && step is PairingStep.Waiting) throw new ArgumentNullException(nameof(offer));
        var device = ("device", Device(w));
        var title = w.Get("pair.title", device);
        var newCode = w.Get("pair.new_code");
        return step switch
        {
            // The steps name the phone's own menu, in the same language: Account, Devices, Add a device.
            PairingStep.Waiting => new PairingLines(title,
                w.Get("pair.steps",
                    ("account", w.Get("settings.title")),
                    ("devices", w.Get("settings.devices.title")),
                    ("pair", w.Get("settings.devices.pair"))),
                w.Get("pair.check_code_lead", device),
                offer!.CheckCode(),
                w.Get("pair.waiting"),
                NewCode: null,
                ShowsQr: true),
            PairingStep.Expired => new PairingLines(title, null, null, null, w.Get("pair.code_expired"), newCode, false),
            PairingStep.Failed => new PairingLines(title, null, null, null,
                w.Get("pair.failed", device, ("why", why ?? throw new ArgumentNullException(nameof(why)))), newCode, false),
            PairingStep.Offline => new PairingLines(title, null, null, null, w.Get("error.offline"), newCode, false),
            PairingStep.Refused => Refused(w, why, newCode),
            // With its own passkey, this PC approves itself through Windows Hello. With neither key nor passkey of its
            // own, it signs nothing here, and its phone is asked.
            PairingStep.Added => new PairingLines(title, null, null, null,
                w.Get(offer is null || offer.Kind == ApprovalKind.Hello || offer.Credential is not null ? "pair.added" : "pair.asks_phone_only", device),
                null, false),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
    }

    /// <summary>
    /// A P-256 public key whose private half exists nowhere: a point found from a random x, never from a
    /// secret. The screen shows it until the device key moves to the TPM; nothing can sign a claim for it.
    /// </summary>
    public static byte[] KeyWithNoPrivateHalf()
    {
        var p = BigInteger.Parse("0ffffffff00000001000000000000000000000000ffffffffffffffffffffffff", NumberStyles.HexNumber);
        var b = BigInteger.Parse("05ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b", NumberStyles.HexNumber);
        while (true)
        {
            var x = new BigInteger(RandomNumberGenerator.GetBytes(32), isUnsigned: true, isBigEndian: true) % p;
            var rhs = ((BigInteger.ModPow(x, 3, p) - 3 * x + b) % p + p) % p;
            var y = BigInteger.ModPow(rhs, (p + 1) / 4, p); // p ≡ 3 (mod 4)
            if (BigInteger.ModPow(y, 2, p) == rhs) return SpkiPrefix.Concat(Fixed32(x)).Concat(Fixed32(y)).ToArray();
            // About half of all x have no point: try another.
        }
    }

    /// <summary>SubjectPublicKeyInfo for an uncompressed P-256 point, up to the 0x04.</summary>
    static readonly byte[] SpkiPrefix = Convert.FromHexString("3059301306072a8648ce3d020106082a8648ce3d03010703420004");

    static byte[] Fixed32(BigInteger n)
    {
        var bytes = n.ToByteArray(isUnsigned: true, isBigEndian: true);
        return new byte[32 - bytes.Length].Concat(bytes).ToArray();
    }

    /// <summary>
    /// What stands on a PC that signs nothing itself. Its phone is asked whether the PC was added with it or signed in through the
    /// browser, so the line says where the yes is given, and never that adding the PC comes first. Adding it stays their choice.
    /// </summary>
    public static ViewOnlyLines ViewOnly(WordBook w)
    {
        var device = ("device", Device(w));
        return new ViewOnlyLines(w.Get("pair.view_only.title"), w.Get("pair.asks_phone_only", device), w.Get("pair.view_only.add", device));
    }
}
