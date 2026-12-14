using System.Globalization;
using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Account;

/// <summary>Where a person's download stands, as tafs cloud says it.</summary>
public enum DataExportStatus { None, Preparing, Ready, Failed }

/// <summary>
/// tafs cloud's answer for the person's download (<c>GET</c> or <c>POST /v1/me/data-export</c>): its status, when it was
/// asked, its size once ready, and a minute's link that only the person's session gets.
/// </summary>
public sealed record DataExportState(DataExportStatus Status, string? At = null, long? Size = null, Uri? Url = null, string? Expires = null);

/// <summary>
/// "Download my data" (design download-my-data-mockup, tafs cloud's <c>data-export-job.ts</c>, Android's
/// <c>DataExport</c>): one tap asks tafs cloud for one .zip with everything tafs, KIFF and planque keep about the person.
/// tafs cloud builds it; this PC only starts it, reads where it stands and saves it. planque's part is read by tafs cloud
/// with this device's own signatures, made at the tap: the person's own, and the account's only for an admin.
/// </summary>
public static class DataExport
{
    public const string Path = "/v1/me/data-export";

    /// <summary>How often the row reads again while it's preparing, as Android's.</summary>
    public static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    /// <summary>KIFF's capability that lets an admin export the account (its export today), and planque's account part.</summary>
    public const string AccountExport = "account.export";

    /// <summary>planque's export of the person's own part, which tafs cloud reads with this device's signature.</summary>
    public static string MinePath(string tenant) => $"/v1/accounts/{CloudRead.PathPart(tenant)}/export/mine";

    /// <summary>planque's export of the account, for an admin only.</summary>
    public static string AccountPath(string tenant) => $"/v1/accounts/{CloudRead.PathPart(tenant)}/export";

    /// <summary>Whether the account's planque part is signed for too: only for a person KIFF lets export the account.</summary>
    public static bool ExportsAccount(IEnumerable<string>? capabilities) => capabilities?.Contains(AccountExport) == true;

    /// <summary>KIFF's whole-account export, which tafs cloud reads with this device's signature: <c>GET</c>, no body.</summary>
    public const string KiffExportPath = "/v1/me/export";

    /// <summary>
    /// <c>kiff_signature</c>, only for an admin (KIFF's <c>account.export</c>): this PC's device key over KIFF's
    /// <c>GET /v1/me/export</c> with no body (<c>kiff.request.v1</c>, <c>t=…,v1=…</c>), as Android's from 192. Exporting
    /// approves nothing, so no prompt. tafs cloud passes it to KIFF as it came, and KIFF checks it and uses it once; this PC
    /// never calls KIFF's export itself. Anyone else gets none, and README.txt says the account's part is exported on kiff.dev.
    /// </summary>
    public static async Task<string?> KiffSignatureAsync(string tenant, IEnumerable<string>? capabilities, IKiffSigner key,
        Func<string> signedAt, CancellationToken cancel = default)
    {
        if (!ExportsAccount(capabilities)) return null;
        var at = signedAt();
        return KiffSigning.SignatureHeaderV1(at, await key.SignDerAsync(KiffSigning.RequestV1(tenant, "GET", KiffExportPath, [], at), cancel));
    }

    /// <summary>
    /// The tap's body: planque's signatures, each a <c>Planque-Device-Signature</c> value (<c>t=…,v1=…,d=…</c>), and an
    /// admin's <c>kiff_signature</c> (<see cref="KiffSignatureAsync"/>). With none, an empty object: tafs cloud then leaves
    /// planque's part and the account's KIFF part out, and README.txt says so.
    /// </summary>
    public static byte[] Body(string? mine, string? account = null, string? kiff = null)
    {
        var signatures = new Dictionary<string, string>();
        if (mine is { Length: > 0 }) signatures["mine"] = mine;
        if (account is { Length: > 0 }) signatures["account"] = account;
        var body = new Dictionary<string, object>();
        if (signatures.Count > 0) body["planque_signatures"] = signatures;
        if (kiff is { Length: > 0 }) body["kiff_signature"] = kiff;
        return body.Count == 0 ? "{}"u8.ToArray() : JsonSerializer.SerializeToUtf8Bytes(body);
    }

    /// <summary>
    /// What a read said: none when tafs cloud has no download for this account (a 404: <c>data_export_off</c>, or a tafs cloud
    /// from before it), and then the row stays Export my chats; else where it stands, or why it couldn't be read (<see cref="Why"/>).
    /// </summary>
    public static (bool Off, DataExportState? State, string? Why) Read(WordBook w, CloudRead read)
    {
        if (read.Status == 404) return (true, null, null);
        if (read.Answer is not { ValueKind: JsonValueKind.Object } a) return (false, null, Why(w, read));
        return (false, State(a), null);
    }

    /// <summary>
    /// Whether tafs cloud refused the read (401: the session ended; 403: not allowed). Reading again every 5 s can't change
    /// that answer, so the row says why and stops reading until Account shows again or the person taps.
    /// </summary>
    public static bool Refused(CloudRead read) => read.Status is 401 or 403;

    /// <summary>
    /// What the row says under it after a read of its state. A read that went through clears it; a refusal says why. A read
    /// that only failed (offline, a 5xx, an answer that couldn't be read) leaves what was said: one missed read in a 5 s poll
    /// is noise, and words under "Preparing…" would read as the download failing. The poll goes on, and Save's own fresh read
    /// still says why, as on the phones and the Mac.
    /// </summary>
    public static string? PolledWhy(CloudRead read, string? why, string? shown) => why is null ? null : Refused(read) ? why : shown;

    /// <summary>
    /// Whether a tap or a Save started on <paramref name="started"/> is still the account shown: the same calls, by reference.
    /// Account's opening is a record that a theme tap or the account's read replaces with <c>with</c>, so comparing openings
    /// would read those as another account and leave Save busy.
    /// </summary>
    public static bool SameCalls(object? shown, object? started) => started is not null && ReferenceEquals(shown, started);

    /// <summary>
    /// Whether the row reads again in 5 s: only while the download shown is preparing and the last read wasn't refused. A
    /// read that didn't go for another reason (offline, a 500) keeps reading.
    /// </summary>
    public static bool KeepsReading(DataExportState? shown, bool refused) => shown?.Status == DataExportStatus.Preparing && !refused;

    /// <summary>
    /// The tap, as the phones and the Mac make it: a start that got no answer (offline, or timed out) may still have reached tafs
    /// cloud and begun preparing, so the state is read once, and what that read says stands: preparing, a refusal, or offline
    /// when it gets no answer either. A start that was answered is never read again here.
    /// </summary>
    public static async Task<CloudRead> StartAsync(Func<Task<CloudRead>> start, Func<Task<CloudRead>> read)
    {
        var started = await start();
        if (started.Status != 0 || started.Answer is not null) return started;
        return await read();
    }

    /// <summary>
    /// Why a read or a tap didn't go, as the phones and the Mac say it: tafs cloud's <c>words</c> when it sent them, in the
    /// person's language; not reached, the app's offline line; else the status's plain line where there is one (signed out, not
    /// allowed), and otherwise that the download couldn't be prepared. Never tafs cloud's <c>error</c>, which is English and for
    /// the code: an expired session's tap says it's signed out.
    /// </summary>
    public static string Why(WordBook w, CloudRead read) => read.Words?.Trim() is { Length: > 0 } words ? words : read.Status switch
    {
        0 => read.Why ?? w.Get("error.offline"),
        401 => w.Get("error.youre_signed_out"),
        403 => w.Get("error.not_allowed"),
        _ => w.Get("export.download_failed"),
    };

    /// <summary>
    /// tafs cloud's status, read strictly where it matters: ready only with an https link, else it isn't ready to save; an
    /// unknown status is none, so the row offers to start again.
    /// </summary>
    public static DataExportState State(JsonElement answer)
    {
        var at = Lenient.Text(answer, "at");
        switch (Lenient.Text(answer, "status"))
        {
            case "preparing": return new(DataExportStatus.Preparing, at);
            case "failed": return new(DataExportStatus.Failed, at);
            case "ready":
                var link = Lenient.Text(answer, "url");
                if (link is null || !Uri.TryCreate(link, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps || url.UserInfo.Length > 0)
                    return new(DataExportStatus.Failed, at);
                long? size = Lenient.Field(answer, "size") is { ValueKind: JsonValueKind.Number } s && s.TryGetInt64(out var n) && n >= 0 ? n : null;
                return new(DataExportStatus.Ready, at, size, url, Lenient.Text(answer, "expires"));
            default: return new(DataExportStatus.None, at);
        }
    }

    /// <summary>
    /// Whether a read that didn't go leaves Export my chats as it is: tafs cloud hasn't said where the download stands yet (none
    /// shown), and this read didn't say either (offline, a 500). A 404 is off, read as such; a state is drawn.
    /// </summary>
    public static bool KeepsExport(bool off, DataExportState? state, DataExportState? shown) => !off && state is null && shown is null;

    /// <summary>The row's line under it for each status, in the shared words; none when there's nothing to say.</summary>
    public static string? Line(WordBook w, DataExportState? state) => state?.Status switch
    {
        DataExportStatus.Preparing => w.Get("export.download_preparing"),
        DataExportStatus.Ready => w.Get("export.download_ready", ("size", state.Size is { } n ? Size(n, w.Language) : "")).TrimEnd(' ', '·'),
        DataExportStatus.Failed => w.Get("export.download_failed"),
        _ => null,
    };

    /// <summary>
    /// What Save says when its fresh read after the pick isn't a ready download with its link. A download no longer kept
    /// (none: its 24 hours are over, or a new one replaced it) says so in the shared line, as the phones and the Mac do: it
    /// was made, so never "couldn't be prepared", and never nothing after the person picked a place. A preparing or failed
    /// one is left to its row's own line; a read that didn't go says why, or that it's on our side.
    /// </summary>
    public static string? SaveRefused(WordBook w, DataExportState? state, string? why) => state?.Status switch
    {
        DataExportStatus.None => w.Get("export.download_gone"),
        null => why ?? w.Get("error.ours"),
        _ => why,
    };

    /// <summary>How a Save that had its link didn't finish.</summary>
    public enum SaveFailure
    {
        /// <summary>The download stopped: the link ran out, the network went, or tafs cloud didn't send it whole.</summary>
        Stopped,
        /// <summary>This PC couldn't write the file: a full disk, or a place it may not write.</summary>
        NotWritten,
    }

    /// <summary>
    /// What Save says when it had its link and didn't finish, in the shared lines the phones and the Mac say: a download
    /// that stopped asks to check the connection, and a file this PC couldn't write asks for space or another place.
    /// Never "error.ours" (the server answered), and never the system's own message, which isn't in the person's words.
    /// </summary>
    public static string SaveFailed(WordBook w, SaveFailure how) => how switch
    {
        SaveFailure.NotWritten => w.Get("export.download_not_saved", ("device", w.Get("device.windows"))),
        _ => w.Get("export.download_stopped"),
    };

    /// <summary>Under Ready only: how long the download is kept, and that a new one replaces it.</summary>
    public static string? KeptLine(WordBook w, DataExportState? state) =>
        state?.Status == DataExportStatus.Ready ? w.Get("export.download_kept") : null;

    /// <summary>
    /// A download's size as people read it: KB under a megabyte, MB under a gigabyte, then GB, its number written as the
    /// app's language writes numbers ("5,5 MB" in French).
    /// </summary>
    public static string Size(long bytes, string language = "en")
    {
        const double K = 1024, M = K * 1024, G = M * 1024;
        var culture = Locale.Culture(language);
        string One(double v) => v < 10 ? v.ToString("0.0", culture) : Math.Round(v).ToString(culture);
        return bytes switch
        {
            < (long)M => $"{Math.Max(1, (long)Math.Round(bytes / K)).ToString(culture)} KB",
            < (long)G => $"{One(bytes / M)} MB",
            _ => $"{One(bytes / G)} GB",
        };
    }

    /// <summary>
    /// Whether the file at the picked path is the empty one Windows' save dialog put there for a new name: nothing in it,
    /// and made once the dialog opened ([askedUtc]). A save that doesn't finish removes that one, so no empty .zip is left
    /// behind, and never a file the person already had (one made before the dialog, or with anything in it).
    /// </summary>
    public static bool MadeByTheDialog(long length, DateTime createdUtc, DateTime askedUtc) => length == 0 && createdUtc >= askedUtc;

    /// <summary>The file's name, <c>tafs-data-{date}.zip</c>, for the day it was asked on this computer's clock:
    /// the person's own day, as the Mac and iPhone name it, not tafs cloud's UTC day.</summary>
    public static string FileName(DataExportState state) => FileName(state, TimeZoneInfo.Local);

    /// <summary>The file's name for the day it was asked in <paramref name="zone"/>.</summary>
    public static string FileName(DataExportState state, TimeZoneInfo zone) =>
        DateTimeOffset.TryParse(state.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? $"tafs-data-{TimeZoneInfo.ConvertTime(at, zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.zip"
            : "tafs-data.zip";
}
