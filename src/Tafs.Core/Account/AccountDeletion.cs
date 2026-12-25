using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Account;

/// <summary>What deleting the account came to: deleted (the session ends), not (and why), or stopped by a sign-out.</summary>
public enum Deleted { Yes, No, Stopped }

/// <summary>
/// Deleting the account, as the iPad's <c>deleteAccount</c> (App Store guideline 5.1.1(v)): the person confirms
/// with Windows Hello, KIFF's approval window for planque's erase is opened (so a Hello closed on it erases nothing anywhere),
/// then tafs cloud erases every taf and what it and kiff/agents keep (<c>POST /v1/account/delete</c>), then
/// planque forgets the account's connections (<c>DELETE /v1/accounts/{tenant}</c>, signed by the device), then KIFF, last,
/// since it ends this PC's session (<c>POST /v1/me/delete</c>, a signed setup call). Each step can be asked again, so when one
/// fails the person tries again and it goes on from there.
/// </summary>
public static class AccountDeletion
{
    public const string CloudPath = "/v1/account/delete";
    public const string KiffPath = "/v1/me/delete";

    public static string PlanquePath(string tenant) => $"/v1/accounts/{CloudRead.PathPart(tenant)}";

    /// <summary>The bodies tafs cloud's and KIFF's deletes take: an empty object.</summary>
    public static byte[] Body() => "{}"u8.ToArray();

    /// <param name="confirm">Windows Hello with the iPad's prompt ("Delete your account").</param>
    /// <param name="cloudDelete">tafs cloud's erase: its answer, <c>{done, failed?}</c>.</param>
    /// <param name="planqueWindow">Opens KIFF's approval window planque's erase is signed in, before anything is erased: then
    /// <c>Erase</c> sends planque's erase in it and answers its status, with KIFF's words when it refused to open the window again
    /// (the first one having ended), or, KIFF refusing the window, <c>Refused</c> is its words and there's no <c>Erase</c>. Hello closed on the window (opening it, or opening it again once it ended) throws
    /// <see cref="OperationCanceledException"/>, and nothing was sent. None on a PC that can't open that window (no passkey, so
    /// Key mode): planque refuses a computer's erase outside one, so nothing is asked, not even Windows Hello, and tafs cloud
    /// keeps every taf rather than being erased ahead of a refusal.</param>
    /// <param name="kiffDelete">KIFF's delete with its <c>KIFF-Device-Signature</c>: its status.</param>
    /// <param name="signDer">The session's device key over a message.</param>
    public static async Task<(Deleted Done, string? Why)> DeleteAsync(WordBook w, string tenant, Func<string, Task<StepConfirmed>> confirm,
        Func<Task<CloudRead>> cloudDelete, Func<Task<(Func<Task<(int Status, string? Refused)>>? Erase, string? Refused)>>? planqueWindow, Func<string, Task<int>> kiffDelete,
        Func<byte[], Task<byte[]>> signDer, Func<string> signedAt, Func<bool> current)
    {
        if (planqueWindow is null) return (Deleted.No, w.Get("approval.go_on_on_phone", ("place", w.Get("settings.title"))));
        var confirmed = await confirm(w.Get("settings.delete_account.prompt"));
        if (!current()) return (Deleted.Stopped, null);
        // Closed or failing: nothing is deleted, and it says so. ("Cancelled. Nothing changed." replaces this once it's pinned.)
        if (confirmed != StepConfirmed.Yes) return (Deleted.No, w.Get("common.not_sent_unconfirmed"));

        // 1. KIFF's approval window planque's erase is signed in, opened before anything is erased anywhere: Hello closed on
        // it, or KIFF refusing it, leaves every taf and connection as it was.
        Func<Task<(int Status, string? Refused)>> planqueErase;
        try
        {
            var (erase, refused) = await planqueWindow();
            if (!current()) return (Deleted.Stopped, null);
            if (erase is null)
                return (Deleted.No, w.Get("settings.delete_account.not_erased", ("why", refused ?? KiffErrors.Words(w, 403))));
            planqueErase = erase;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            if (!current()) return (Deleted.Stopped, null);
            return (Deleted.No, w.Get("settings.delete_account.not_erased", ("why", KiffErrors.Words(w, 0))));
        }
        catch (OperationCanceledException)
        {
            if (!current()) return (Deleted.Stopped, null);
            return (Deleted.No, w.Get("common.not_sent_unconfirmed"));
        }

        // 2. tafs cloud erases every taf, and what it and kiff/agents keep.
        var erased = await cloudDelete();
        if (!current()) return (Deleted.Stopped, null);
        if (erased.Status == 403) return (Deleted.No, w.Get("settings.delete_account.owner_only"));
        if (erased.Answer is not { } answer)
            return (Deleted.No, w.Get("settings.delete_account.not_erased", ("why", erased.Why ?? w.Get("error.ours"))));
        if (!(answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True))
            return (Deleted.No, w.Get("settings.delete_account.not_erased_yet"));

        // 3. planque forgets the account's connections, signed by this device, in the window opened in step 1.
        (int Status, string? Refused) forgot;
        try { forgot = await planqueErase(); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { forgot = (0, null); }
        // The window ended meanwhile and Windows Hello closed on opening it again: nothing was sent to planque.
        catch (OperationCanceledException)
        {
            if (!current()) return (Deleted.Stopped, null);
            return (Deleted.No, w.Get("settings.delete_account.connections_left", ("why", w.Get("common.not_sent_unconfirmed"))));
        }
        if (!current()) return (Deleted.Stopped, null);
        // KIFF refusing the window opened again says its own words, as step 1 does; anything else reads as its status.
        if (forgot.Status is < 200 or > 299)
            return (Deleted.No, w.Get("settings.delete_account.connections_left", ("why", forgot.Refused ?? KiffErrors.Words(w, forgot.Status))));

        // 4. KIFF, last: a signed setup call over exactly its request. It ends this PC's session with the account.
        var at = signedAt();
        int deleted;
        try
        {
            var header = KiffSigning.SignatureHeaderV1(at, await signDer(KiffSigning.RequestV1(tenant, "POST", KiffPath, Body(), at)));
            deleted = await kiffDelete(header);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { deleted = 0; }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
            or InvalidOperationException or UnauthorizedAccessException)
        {
            return (Deleted.No, w.Get("settings.delete_account.kiff_not_deleted", ("why", w.Get("common.not_sent_unconfirmed"))));
        }
        if (!current()) return (Deleted.Stopped, null);
        if (deleted is < 200 or > 299)
            return (Deleted.No, w.Get("settings.delete_account.kiff_not_deleted", ("why", KiffErrors.Words(w, deleted))));
        return (Deleted.Yes, null);
    }
}
