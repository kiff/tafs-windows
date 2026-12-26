using System.Security.Cryptography;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;

namespace Tafs.App;

/// <summary>
/// This PC's session, kept in the current Windows user's local app data, sealed with Windows' data protection for that
/// user (DPAPI): another Windows user, or the file copied to another PC, can't open it.
/// </summary>
sealed class SessionStore(bool madeUp) : ISessionStore
{
    /// <summary>tafs's own folder in this Windows user's local app data.</summary>
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs");
    static readonly string File = Path.Combine(Folder, "session");
    static readonly byte[] Purpose = "tafs session v1"u8.ToArray();

    /// <summary>On made-up data nothing is written or removed either: what this PC keeps stays as it was.</summary>
    void NotMadeUp() { if (madeUp) throw new IOException("made-up data keeps no session"); }

    public void CheckWritable()
    {
        NotMadeUp();
        var probe = Path.Combine(Folder, "probe");
        Directory.CreateDirectory(Folder);
        System.IO.File.WriteAllBytes(probe, ProtectedData.Protect([1], Purpose, DataProtectionScope.CurrentUser));
        System.IO.File.Delete(probe);
    }

    public void Save(byte[] data)
    {
        NotMadeUp();
        Directory.CreateDirectory(Folder);
        System.IO.File.WriteAllBytes(File, ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser));
    }

    /// <summary>What's kept; none on made-up data (<see cref="KeptSessions.MadeUp"/>).</summary>
    public byte[]? Load()
    {
        if (madeUp) return null;
        try { return ProtectedData.Unprotect(System.IO.File.ReadAllBytes(File), Purpose, DataProtectionScope.CurrentUser); }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { return null; }
    }

    public void Delete() { if (!madeUp) System.IO.File.Delete(File); }

    /// <summary>The session kept for KIFF's API, if there's one.</summary>
    public KeptSession? Kept() => KeptSessions.Read(Load(), DeviceSignIn.Api, DateTimeOffset.UtcNow);

    /// <summary>
    /// Keeps <paramref name="next"/>, then signs out the session it replaced at KIFF and removes that session's key from
    /// the TPM, as KIFF's steps for moving from view to approver say. Throws when the store refuses: nothing is done then.
    /// </summary>
    public async Task KeepAsync(KeptSession next)
    {
        if (KeptSessions.Replace(this, DeviceSignIn.Api, next, DateTimeOffset.UtcNow) is not { } old) return;
        try
        {
            await KiffHttp.PostAsync(KeptSessions.LogoutPath, "{}"u8.ToArray(), bearer: old.AccessToken);
        }
        catch (HttpRequestException)
        {
            // Offline: the old session ends with its 90 days, or from Devices on the phone.
        }
        try { TpmKey.Delete(old.KeyName); } catch (CryptographicException) { }
    }

    /// <summary>
    /// Signs this PC out: the session ends at KIFF (bearer only), and the kept session goes. Its TPM key goes as
    /// <see cref="KeptSessions.KeyGoes"/> says: this PC's device key stays unless the account was deleted.
    /// When the person chose Sign out, KIFF's answer decides, as the shared flow says (<see cref="KeptSessions.Forgets"/>):
    /// a 2xx or a 401 forgets the session here; any other answer, or none, keeps it and its key, and returns KIFF's status
    /// (<c>0</c> when KIFF wasn't reached) for the screen to say why. A session KIFF refused, or an account deleted, is
    /// forgotten whatever KIFF answers now. Returns null once the session is forgotten.
    /// </summary>
    public async Task<int?> SignOutAsync(SessionEnd why)
    {
        if (Kept() is not { } kept) return null;
        int status;
        try { status = (await KiffHttp.PostAsync(KeptSessions.LogoutPath, "{}"u8.ToArray(), bearer: kept.AccessToken)).Status; }
        catch (HttpRequestException) { status = 0; }
        if (!KeptSessions.Forgets(why, status)) return status;
        try
        {
            Delete(); // may throw: the store refused
        }
        finally
        {
            // A key that goes, goes whatever the store did, so a refused Delete() never leaves sign-out half done.
            if (KeptSessions.KeyGoes(kept, why)) try { TpmKey.Delete(kept.KeyName); } catch (CryptographicException) { }
        }
        return null;
    }

    /// <summary>A store that refused, for the screen: Windows' error code only, never a message that could hold a path.</summary>
    public static string Why(Exception e) => $"0x{e.HResult:X8}";
}
