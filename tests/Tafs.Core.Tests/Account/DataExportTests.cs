using System.Text;
using System.Text.Json;
using Tafs.Core.Account;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Account;

/// <summary>
/// "Download my data" (design download-my-data-mockup): tafs cloud's status read strictly where it matters, the tap's body
/// with planque's signatures, the paths signed for, and the row's words.
/// </summary>
[Part("account")]
public class DataExportTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CloudRead Answer(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement.Clone());

    // Save reads a fresh link after the pick: a download no longer kept says the shared line, never nothing; one preparing
    // or failed is left to its row; a read that didn't go says why, or that it's on our side.
    [Fact]
    public void Save_says_a_download_no_longer_kept_is_gone()
    {
        var gone = En.Get("export.download_gone");
        Assert.Contains("no longer kept", gone);
        Assert.Equal(gone, DataExport.SaveRefused(En, DataExport.Read(En, Answer("""{"status": "none"}""")).State, null));
        Assert.Null(DataExport.SaveRefused(En, new DataExportState(DataExportStatus.Preparing), null));
        Assert.Null(DataExport.SaveRefused(En, new DataExportState(DataExportStatus.Failed), null));
        Assert.Equal("No connection", DataExport.SaveRefused(En, null, "No connection"));
        Assert.Equal(En.Get("error.ours"), DataExport.SaveRefused(En, null, null));
        var fr = WordBook.Load(SharedFiles.Strings, "fr");
        Assert.Equal(fr.Get("export.download_gone"), DataExport.SaveRefused(fr, new DataExportState(DataExportStatus.None), null));
        Assert.NotEqual(gone, fr.Get("export.download_gone"));
    }

    [Fact]
    public void Each_status_reads_as_tafs_cloud_says_it()
    {
        Assert.Equal(new DataExportState(DataExportStatus.None), DataExport.Read(En, Answer("""{"status": "none"}""")).State);
        Assert.Equal(new DataExportState(DataExportStatus.Preparing, "2026-12-08T18:00:00.000Z"),
            DataExport.Read(En, Answer("""{"status": "preparing", "at": "2026-12-08T18:00:00.000Z"}""")).State);
        Assert.Equal(DataExportStatus.Failed, DataExport.Read(En, Answer("""{"status": "failed"}""")).State!.Status);
        var ready = DataExport.Read(En, Answer("""
            {"status": "ready", "at": "2026-12-07T21:54:00.000Z", "size": 50331648, "url": "https://files.example/x.zip?sig=1", "expires": "2026-12-07T21:55:00Z"}
            """)).State!;
        Assert.Equal(DataExportStatus.Ready, ready.Status);
        Assert.Equal(50331648, ready.Size);
        Assert.Equal(new Uri("https://files.example/x.zip?sig=1"), ready.Url);
        Assert.Equal("tafs-data-2026-12-07.zip", DataExport.FileName(ready, TimeZoneInfo.Utc));
    }

    private static TimeZoneInfo Zone(string name, double hours) =>
        TimeZoneInfo.CreateCustomTimeZone(name, TimeSpan.FromHours(hours), name, name);

    /// <summary>The zip is named for the day it was asked on this computer's clock, as the Mac and iPhone name it.</summary>
    [Fact]
    public void The_file_is_named_for_the_local_day_it_was_asked()
    {
        var paris = Zone("Paris", 1);
        var la = Zone("Los Angeles", -8);
        // 00:30 in Paris on 12 Dec is still 11 Dec in UTC and in Los Angeles.
        var late = new DataExportState(DataExportStatus.Ready, "2026-12-11T23:30:00.000Z");
        Assert.Equal("tafs-data-2026-12-12.zip", DataExport.FileName(late, paris));
        Assert.Equal("tafs-data-2026-12-11.zip", DataExport.FileName(late, TimeZoneInfo.Utc));
        Assert.Equal("tafs-data-2026-12-11.zip", DataExport.FileName(late, la));
        // 17:00 in Los Angeles on 11 Dec is already 12 Dec in UTC.
        var evening = new DataExportState(DataExportStatus.Ready, "2026-12-12T01:00:00Z");
        Assert.Equal("tafs-data-2026-12-11.zip", DataExport.FileName(evening, la));
        Assert.Equal("tafs-data-2026-12-12.zip", DataExport.FileName(evening, paris));
        // An offset in the answer doesn't decide the day: the computer's zone does.
        var offset = new DataExportState(DataExportStatus.Ready, "2026-12-09T00:30:00+02:00");
        Assert.Equal("tafs-data-2026-12-08.zip", DataExport.FileName(offset, paris));
        Assert.Equal("tafs-data-2026-12-09.zip", DataExport.FileName(offset, Zone("Tokyo", 9)));
    }

    /// <summary>The app's name reads this PC's zone, never UTC.</summary>
    [Fact]
    public void The_app_names_it_by_this_pcs_zone()
    {
        var core = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.Core", "Account", "DataExport.cs"));
        Assert.Contains("FileName(DataExportState state) => FileName(state, TimeZoneInfo.Local);", core);
        Assert.DoesNotContain("UtcDateTime", core);
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs"));
        Assert.Contains("DataExport.FileName(data ?? new DataExportState(DataExportStatus.Ready));", page);
    }

    /// <summary>Ready is only ready with an https link that carries no user; an unknown status is none, to start again.</summary>
    [Theory]
    [InlineData("""{"status": "ready"}""", DataExportStatus.Failed)]
    [InlineData("""{"status": "ready", "url": "http://files.example/x.zip"}""", DataExportStatus.Failed)]
    [InlineData("""{"status": "ready", "url": "https://me:pw@files.example/x.zip"}""", DataExportStatus.Failed)]
    [InlineData("""{"status": "ready", "url": "files/x.zip"}""", DataExportStatus.Failed)]
    // A user hidden behind an encoded @, and a host:port that is really a user and a password in front of another host.
    [InlineData("""{"status": "ready", "url": "https://files.example%40@s.example/x.zip"}""", DataExportStatus.Failed)]
    [InlineData("""{"status": "ready", "url": "https://files.example:443@evil.example/x.zip"}""", DataExportStatus.Failed)]
    [InlineData("""{"status": "ready", "url": 7}""", DataExportStatus.Failed)]
    [InlineData("""{"status": "done"}""", DataExportStatus.None)]
    [InlineData("""{"status": 1}""", DataExportStatus.None)]
    [InlineData("""{}""", DataExportStatus.None)]
    public void A_ready_without_a_safe_link_or_an_unknown_status_is_never_saved(string json, DataExportStatus status)
    {
        var state = DataExport.Read(En, Answer(json)).State!;
        Assert.Equal(status, state.Status);
        Assert.Null(state.Url);
    }

    /// <summary>A size that isn't a whole non-negative number is none, and the line then says Ready alone.</summary>
    [Fact]
    public void A_size_that_isn_t_a_count_of_bytes_is_left_out()
    {
        foreach (var size in new[] { "-1", "\"48 MB\"", "1.5" })
        {
            var state = DataExport.Read(En, Answer($$"""{"status": "ready", "url": "https://f.example/x.zip", "size": {{size}}}""")).State!;
            Assert.Null(state.Size);
            Assert.Equal("Ready", DataExport.Line(En, state));
        }
    }

    /// <summary>A 404 (data_export_off, or a tafs cloud from before it) keeps Export my chats; other refusals say why.</summary>
    [Fact]
    public void Off_keeps_Export_my_chats_and_a_refusal_says_why()
    {
        var off = DataExport.Read(En, CloudRead.Refused(En, 404, """{"error": "data_export_off"}"""));
        Assert.True(off.Off);
        Assert.Null(off.State);

        var refused = DataExport.Read(En, CloudRead.Refused(En, 500, """{"error": "boom"}"""));
        Assert.False(refused.Off);
        Assert.Null(refused.State);
        // tafs cloud's error is English and for the code: never shown.
        Assert.Equal(En.Get("export.download_failed"), refused.Why);
    }

    /// <summary>
    /// A refusal with no words says its status's plain line in the person's language: an expired session's tap is signed out,
    /// never "couldn't be prepared" and never tafs cloud's English error. Its words, when it sends them, come first.
    /// </summary>
    [Fact]
    public void A_refusal_with_no_words_says_its_status_s_plain_line()
    {
        string? Why(int status, string body) => DataExport.Read(En, CloudRead.Refused(En, status, body)).Why;
        Assert.Equal(En.Get("error.youre_signed_out"), Why(401, """{"error": "KIFF did not accept this sign-in"}"""));
        Assert.Equal(En.Get("error.not_allowed"), Why(403, """{"error": "forbidden"}"""));
        Assert.Equal(En.Get("export.download_failed"), Why(410, """{"error": "account being deleted"}"""));
        Assert.Equal(En.Get("export.download_failed"), Why(503, ""));
        Assert.Equal("Sign in again to download your data.", Why(401, """{"error": "x", "words": " Sign in again to download your data. "}"""));
        Assert.Equal(En.Get("error.offline"), DataExport.Read(En, CloudRead.Unreached(En)).Why);
        Assert.NotEqual(En.Get("error.youre_signed_out"), En.Get("export.download_failed"));
    }

    /// <summary>
    /// A read refused while the download is preparing (401: the session ended; 403: not allowed) says why under the row and
    /// stops the 5 s reads: reading again would get the same answer. A read that didn't go for another reason keeps reading.
    /// </summary>
    [Fact]
    public void A_read_refused_while_preparing_is_said_and_stops_the_poll()
    {
        var preparing = new DataExportState(DataExportStatus.Preparing);
        var signedOut = CloudRead.Refused(En, 401, """{"error": "KIFF did not accept this sign-in"}""");
        Assert.True(DataExport.Refused(signedOut));
        Assert.True(DataExport.Refused(CloudRead.Refused(En, 403, """{"error": "forbidden"}""")));
        Assert.Equal(En.Get("error.youre_signed_out"), DataExport.Read(En, signedOut).Why);
        Assert.False(DataExport.KeepsReading(preparing, DataExport.Refused(signedOut)));

        foreach (var other in new[] { CloudRead.Unreached(En), CloudRead.Refused(En, 500, """{"error": "boom"}"""), CloudRead.Refused(En, 503, "") })
        {
            Assert.False(DataExport.Refused(other));
            Assert.True(DataExport.KeepsReading(preparing, DataExport.Refused(other)));
        }
        Assert.False(DataExport.Refused(Answer("""{"status": "preparing"}""")));
        Assert.True(DataExport.KeepsReading(preparing, false));
        Assert.False(DataExport.KeepsReading(new DataExportState(DataExportStatus.Ready), false));
        Assert.False(DataExport.KeepsReading(null, false));

        // The page asks this rule after each read and each tap, and stops the timer when it says no.
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs"));
        Assert.Contains("if (DataExport.KeepsReading(data, DataExport.Refused(read))) StartDataPoll();\n        else StopDataPoll();", page.ReplaceLineEndings("\n"));
        Assert.Contains("if (DataExport.KeepsReading(data, DataExport.Refused(answer))) StartDataPoll();", page);
        Assert.DoesNotContain("data?.Status == DataExportStatus.Preparing) StartDataPoll()", page);
    }

    /// <summary>The tap carries planque's signatures as given; the account's only when there is one; none at all is {}.</summary>
    [Fact]
    public void The_tap_carries_planque_s_signatures_as_given()
    {
        Assert.Equal("""{"planque_signatures":{"mine":"t=1,v1=a,d=dev_1"}}""", Encoding.UTF8.GetString(DataExport.Body("t=1,v1=a,d=dev_1")));
        Assert.Equal("""{"planque_signatures":{"mine":"t=1,v1=a,d=dev_1","account":"t=2,v1=b,d=dev_1"}}""",
            Encoding.UTF8.GetString(DataExport.Body("t=1,v1=a,d=dev_1", "t=2,v1=b,d=dev_1")));
        Assert.Equal("{}", Encoding.UTF8.GetString(DataExport.Body(null)));
        Assert.Equal("{}", Encoding.UTF8.GetString(DataExport.Body("", null)));
        Assert.Equal("""{"planque_signatures":{"mine":"t=1,v1=a,d=dev_1"},"kiff_signature":"t=3,v1=c"}""",
            Encoding.UTF8.GetString(DataExport.Body("t=1,v1=a,d=dev_1", null, "t=3,v1=c")));
        Assert.Equal("""{"kiff_signature":"t=3,v1=c"}""", Encoding.UTF8.GetString(DataExport.Body(null, null, "t=3,v1=c")));
        Assert.Equal("{}", Encoding.UTF8.GetString(DataExport.Body(null, null, "")));
    }

    /// <summary>
    /// An admin's tap carries this PC's own signature over exactly KIFF's <c>GET /v1/me/export</c>, no body, as
    /// <c>t=…,v1=…</c> with no device id; a member's carries none.
    /// </summary>
    [Fact]
    public async Task An_admin_s_tap_signs_KIFF_s_whole_account_export_and_a_member_s_none()
    {
        using var key = new Tafs.Core.Tests.Kiff.TestSigner();
        const string at = "2026-12-14T12:00:00.000Z";
        var header = await DataExport.KiffSignatureAsync("t_01", ["members.manage", "account.export"], key, () => at);
        var m = System.Text.RegularExpressions.Regex.Match(header!, "^t=([^,]+),v1=([^,]+)$");
        Assert.True(m.Success, header);
        Assert.Equal(at, m.Groups[1].Value);
        var message = Tafs.Core.Kiff.KiffSigning.RequestV1("t_01", "GET", "/v1/me/export", [], at);
        Assert.True(Tafs.Core.Tests.Kiff.TestSigner.Verify(key.PublicKeyDer, message, Convert.FromBase64String(m.Groups[2].Value)));
        // Over that message only: another path, method or body doesn't verify.
        Assert.False(Tafs.Core.Tests.Kiff.TestSigner.Verify(key.PublicKeyDer,
            Tafs.Core.Kiff.KiffSigning.RequestV1("t_01", "GET", "/v1/me/export/mine", [], at), Convert.FromBase64String(m.Groups[2].Value)));

        Assert.Null(await DataExport.KiffSignatureAsync("t_01", ["members.manage"], key, () => at));
        Assert.Null(await DataExport.KiffSignatureAsync("t_01", null, key, () => at));
    }

    /// <summary>
    /// The app's tap signs it with the session's own TPM key, inside the key's check, and sends it. A view-only session signs it
    /// too: it approves nothing, and KIFF asks a view-only desktop for it. planque's proofs stay past the view-only check.
    /// </summary>
    [Fact]
    public void The_app_s_tap_signs_and_sends_kiff_signature_with_the_session_s_key()
    {
        var main = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        var tap = main[main.IndexOf("DataExportCalls? DataExportFor()", StringComparison.Ordinal)..];
        tap = tap[..tap.IndexOf("KiffHttp.DownloadToAsync", StringComparison.Ordinal)];
        var signed = tap.IndexOf("kiff = await DataExport.KiffSignatureAsync(session.Tenant, rights.Listed, key, ", StringComparison.Ordinal);
        var keyOpen = tap.IndexOf("using var key = TpmKey.Open(session.KeyName);", StringComparison.Ordinal);
        Assert.True(keyOpen > 0 && signed > keyOpen, "with this session's key");
        // Inside the try that opens the key: its braces are still open where KIFF's part is signed.
        var tryOpen = tap.LastIndexOf('{', keyOpen);
        Assert.Equal("try", tap[..tryOpen].TrimEnd()[^3..]);
        var depth = 0;
        for (var i = tryOpen; i < signed; i++)
        {
            if (tap[i] == '{') depth++;
            else if (tap[i] == '}') depth--;
            Assert.True(depth > 0, "signed inside the key's try");
        }
        // The view-only check holds planque's proofs only: its block closes before KIFF's part is signed.
        var view = tap.IndexOf("if (!session.Mode.IsViewOnly())", StringComparison.Ordinal);
        Assert.True(view > keyOpen, "the view-only check inside the key's try");
        var open = view + "if (!session.Mode.IsViewOnly())".Length;
        Assert.Equal('{', tap[open..].TrimStart()[0]);
        open = tap.IndexOf('{', open);
        var close = open;
        for (var d = 0; ; close++)
        {
            if (tap[close] == '{') d++;
            else if (tap[close] == '}' && --d == 0) break;
        }
        foreach (var proof in new[] { "DataExport.MinePath(session.Tenant)", "DataExport.AccountPath(session.Tenant)" })
        {
            var at = tap.IndexOf(proof, StringComparison.Ordinal);
            Assert.True(at > open && at < close, $"{proof} past the view-only check");
        }
        Assert.True(signed > close, "KIFF's part signed outside the view-only check, so a view-only session signs it");
        // And nothing between that block and KIFF's part checks anything, so no guard of any spelling stands in front of it.
        var between = tap[(close + 1)..signed];
        Assert.DoesNotContain("if (", between);
        Assert.DoesNotContain("session.Mode", between);
        Assert.Equal(1, tap.Split("session.Mode").Length - 1);
        // Nor a view-only check in another spelling (`session is { Mode: ApprovalMode.View }`), before the key or after the signing.
        Assert.Equal(1, tap.Split("IsViewOnly").Length - 1);
        Assert.DoesNotContain("ApprovalMode.", tap);
        // Last, as Android's: after planque's proofs and the device read, so its time is fresh when it goes.
        Assert.True(signed > tap.LastIndexOf("DataExport.AccountPath(session.Tenant)", StringComparison.Ordinal), "after planque's proofs");
        Assert.Contains("DataExport.Body(mine, account, kiff)", tap);
        // The session is checked again after the signing and right before the send: a sign-in while it signed sends nothing.
        var check = tap.IndexOf("if (gen != sessions) return CloudRead.Unreached(w);\n            return await CloudSendAsync(bearer, DataExport.Path, DataExport.Body(mine, account, kiff));", StringComparison.Ordinal);
        Assert.True(check > signed, "the session checked after the signing, right before the send");
        // On its own: a key that can't sign KIFF's part still leaves planque's to be tried, and nothing escapes the tap.
        Assert.Contains("try { kiff = await DataExport.KiffSignatureAsync(", tap);
        Assert.Contains("SigningTime.Next(DateTimeOffset.UtcNow), ends); }\n                catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException", tap);
    }

    /// <summary>planque's paths, the tenant escaped; the account's part only for someone KIFF lets export the account.</summary>
    [Fact]
    public void planque_s_parts_are_the_person_s_own_and_the_account_s_only_for_an_admin()
    {
        Assert.Equal("/v1/accounts/t_01/export/mine", DataExport.MinePath("t_01"));
        Assert.Equal("/v1/accounts/t_01/export", DataExport.AccountPath("t_01"));
        Assert.Equal("/v1/accounts/t%2F1/export/mine", DataExport.MinePath("t/1"));
        Assert.True(DataExport.ExportsAccount(["cards.manage", "account.export"]));
        Assert.False(DataExport.ExportsAccount(["cards.manage", "account.exports"]));
        Assert.False(DataExport.ExportsAccount(null));
    }

    [Fact]
    public void The_row_says_where_it_stands_in_the_shared_words()
    {
        Assert.Null(DataExport.Line(En, null));
        Assert.Null(DataExport.Line(En, new DataExportState(DataExportStatus.None)));
        Assert.Equal(En.Get("export.download_preparing"), DataExport.Line(En, new DataExportState(DataExportStatus.Preparing)));
        Assert.Equal(En.Get("export.download_failed"), DataExport.Line(En, new DataExportState(DataExportStatus.Failed)));
        Assert.Equal("Ready · 48 MB", DataExport.Line(En, new DataExportState(DataExportStatus.Ready, Size: 48L * 1024 * 1024)));
    }

    [Theory]
    [InlineData(0, "1 KB")]
    [InlineData(512, "1 KB")]
    [InlineData(300 * 1024, "300 KB")]
    [InlineData(1024 * 1024, "1.0 MB")]
    [InlineData(5 * 1024 * 1024 + 512 * 1024, "5.5 MB")]
    [InlineData(48L * 1024 * 1024, "48 MB")]
    [InlineData(3L * 1024 * 1024 * 1024, "3.0 GB")]
    public void A_size_reads_as_people_read_it(long bytes, string said) => Assert.Equal(said, DataExport.Size(bytes));

    [Theory]
    [InlineData("fr", 5 * 1024 * 1024 + 512 * 1024, "5,5 MB")]
    [InlineData("de", 3L * 1024 * 1024 * 1024, "3,0 GB")]
    [InlineData("ja", 5 * 1024 * 1024 + 512 * 1024, "5.5 MB")]
    [InlineData("zz", 5 * 1024 * 1024 + 512 * 1024, "5.5 MB")]
    public void A_size_writes_its_number_as_the_language_does(string language, long bytes, string said) =>
        Assert.Equal(said, DataExport.Size(bytes, language));

    [Fact]
    public void How_long_it_is_kept_shows_only_when_ready()
    {
        Assert.Equal(En.Get("export.download_kept"), DataExport.KeptLine(En, new DataExportState(DataExportStatus.Ready, Size: 1)));
        foreach (var status in new[] { DataExportStatus.None, DataExportStatus.Preparing, DataExportStatus.Failed })
            Assert.Null(DataExport.KeptLine(En, new DataExportState(status)));
        Assert.Null(DataExport.KeptLine(En, null));
    }

    [Fact]
    public void The_app_signs_no_planque_proof_view_only_and_stops_a_save_when_the_session_ends()
    {
        // The calls in the app, read from its source: proofs only past the view-only check, and Save's stream on the
        // session's own token, which the session's end cancels.
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        var viewOnly = window.IndexOf("if (!session.Mode.IsViewOnly())", StringComparison.Ordinal);
        var signed = window.IndexOf("\"GET\", DataExport.MinePath(session.Tenant)", StringComparison.Ordinal);
        Assert.True(viewOnly > 0 && signed > viewOnly, $"{viewOnly} {signed}");
        Assert.Contains("(link, to) => gen == sessions ? KiffHttp.DownloadToAsync(link, to, ends) : Task.FromResult(false)", window);
        var forget = window.IndexOf("void ForgetSession()", StringComparison.Ordinal);
        var cancelled = window.IndexOf("ended.Cancel();", StringComparison.Ordinal);
        Assert.True(forget > 0 && cancelled > forget && cancelled - forget < 400, $"{forget} {cancelled}");
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs"));
        Assert.Contains("saved = await calls.Download(link, file);", page);
        Assert.DoesNotContain("KiffHttp.DownloadToAsync", page);
    }

    /// <summary>
    /// "Download my data"'s .zip comes only from the link tafs cloud gave: its client follows no redirect (a 3xx is no
    /// success, so the save reads as failed), takes https only with no user info, and sends no session.
    /// </summary>
    [Fact]
    public void The_download_follows_no_redirect_and_sends_no_session()
    {
        var http = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "KiffHttp.cs"));
        Assert.Contains("static readonly HttpClient Downloads = new(Tafs.Core.Account.AppBuild.Handler(new HttpClientHandler { AllowAutoRedirect = false }))", http);
        Assert.Contains("if (link.Scheme != Uri.UriSchemeHttps || link.UserInfo.Length > 0) return false;", http);
        Assert.Contains("if (!answer.IsSuccessStatusCode) return false;", http);
        var start = http.IndexOf("public static async Task<bool> DownloadToAsync(", StringComparison.Ordinal);
        Assert.True(start > 0);
        var end = http.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start);
        Assert.DoesNotContain("Authorization", http[start..end]);
    }

    /// <summary>
    /// Save writes to the picked file's name with .part added and moves it onto the picked file only once the download
    /// is whole and the session is the one that started it: a download that fails removes only the .part, so a file the
    /// person agreed to replace is never lost with nothing in its place.
    /// </summary>
    [Fact]
    public void A_save_replaces_the_picked_file_only_once_the_download_is_whole()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs"));
        Assert.Contains("var part = path + \".part\";", page);
        Assert.Contains("new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true)", page);
        var downloaded = page.IndexOf("saved = await calls.Download(link, file);", StringComparison.Ordinal);
        var moved = page.IndexOf("if (saved && opening == mine) File.Move(part, path, overwrite: true);", StringComparison.Ordinal);
        Assert.True(downloaded > 0 && moved > downloaded, $"{downloaded} {moved}");
        Assert.Contains("try { File.Delete(part); }", page);
        // The picked path is removed only when it's the dialog's own empty file and nothing was saved.
        var guard = page.IndexOf("if (!saved && placeholder)", StringComparison.Ordinal);
        var removed = page.IndexOf("File.Delete(path)", StringComparison.Ordinal);
        Assert.True(guard > 0 && removed > guard && page.IndexOf("File.Delete(path)", removed + 1, StringComparison.Ordinal) < 0, $"{guard} {removed}");
        Assert.True(page.IndexOf("var asked = DateTime.UtcNow;", StringComparison.Ordinal) < page.IndexOf("await picker.PickSaveFileAsync()", StringComparison.Ordinal));
        Assert.Contains("DataExport.MadeByTheDialog(f.Length, f.CreationTimeUtc, asked)", page);
        Assert.DoesNotContain("new FileStream(path,", page);
    }

    /// <summary>
    /// Windows' save dialog puts an empty file at a new name: a save that doesn't finish removes that one, never a file the
    /// person had before the dialog opened, or one with anything in it.
    /// </summary>
    [Fact]
    public void Only_the_dialogs_own_empty_file_is_removed_when_a_save_fails()
    {
        var asked = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
        Assert.True(DataExport.MadeByTheDialog(0, asked.AddSeconds(3), asked));
        Assert.True(DataExport.MadeByTheDialog(0, asked, asked));
        Assert.False(DataExport.MadeByTheDialog(0, asked.AddDays(-2), asked));
        Assert.False(DataExport.MadeByTheDialog(12, asked.AddSeconds(3), asked));
    }

    [Fact]
    public void A_download_with_no_date_is_named_plainly() =>
        Assert.Equal("tafs-data.zip", DataExport.FileName(new DataExportState(DataExportStatus.Ready, "soon")));

    /// <summary>A first read that didn't go keeps Export my chats; once a state was read, only a refused read is said under the row.</summary>
    [Fact]
    public void Export_my_chats_stays_until_tafs_cloud_says_where_the_download_stands()
    {
        var ready = new DataExportState(DataExportStatus.Ready);
        Assert.True(DataExport.KeepsExport(false, null, null));
        Assert.False(DataExport.KeepsExport(true, null, null));
        Assert.False(DataExport.KeepsExport(false, ready, null));
        Assert.False(DataExport.KeepsExport(false, null, ready));
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs"));
        var read = page[page.IndexOf("async Task ReadDataAsync()", StringComparison.Ordinal)..];
        Assert.True(read.IndexOf("if (DataExport.KeepsExport(off, state, data)) return;", StringComparison.Ordinal)
            < read.IndexOf("(dataOff, dataWhy) = (off, DataExport.PolledWhy(read, why, dataWhy));", StringComparison.Ordinal));
    }

    /// <summary>
    /// A read that only failed while the row shows "Preparing…" says nothing under it, as on the phones and the Mac: what was
    /// said stays, and the poll reads again. A refusal is still said, and a read that goes through clears the line.
    /// </summary>
    [Fact]
    public void A_read_that_only_failed_while_preparing_says_nothing_and_the_poll_goes_on()
    {
        var preparing = new DataExportState(DataExportStatus.Preparing);
        foreach (var failed in new[] { CloudRead.Unreached(En), CloudRead.Refused(En, 503, ""), CloudRead.Refused(En, 500, """{"error": "boom"}""") })
        {
            var why = DataExport.Read(En, failed).Why;
            Assert.NotNull(why);
            Assert.Null(DataExport.PolledWhy(failed, why, null));
            Assert.Equal("Couldn't start it", DataExport.PolledWhy(failed, why, "Couldn't start it"));
            Assert.True(DataExport.KeepsReading(preparing, DataExport.Refused(failed)));
        }
        var signedOut = CloudRead.Refused(En, 401, """{"error": "KIFF did not accept this sign-in"}""");
        Assert.Equal(En.Get("error.youre_signed_out"), DataExport.PolledWhy(signedOut, DataExport.Read(En, signedOut).Why, null));
        var through = Answer("""{"status": "preparing"}""");
        Assert.Null(DataExport.PolledWhy(through, DataExport.Read(En, through).Why, "No connection"));
    }

    /// <summary>
    /// A start that got no answer may still have reached tafs cloud: the state is read once, and offline is said only when that
    /// read gets no answer either.
    /// </summary>
    [Fact]
    public async Task A_start_with_no_answer_reads_the_state_once_before_saying_offline()
    {
        var reads = 0;
        Task<CloudRead> Read(CloudRead r) { reads++; return Task.FromResult(r); }
        var preparing = Answer("""{"status": "preparing", "at": "2026-12-08T18:00:00.000Z"}""");
        // Timed out, then the read finds it preparing: preparing, not offline.
        var r = await DataExport.StartAsync(() => Task.FromResult(CloudRead.Unreached(En)), () => Read(preparing));
        Assert.Equal(DataExportStatus.Preparing, DataExport.Read(En, r).State!.Status);
        Assert.Equal(1, reads);
        // The read gets no answer either: offline.
        r = await DataExport.StartAsync(() => Task.FromResult(CloudRead.Unreached(En)), () => Read(CloudRead.Unreached(En)));
        Assert.Equal(En.Get("error.offline"), DataExport.Read(En, r).Why);
        // The read is refused (signed out meanwhile): that refusal's line.
        r = await DataExport.StartAsync(() => Task.FromResult(CloudRead.Unreached(En)), () => Read(CloudRead.Refused(En, 401, """{"error":"x"}""")));
        Assert.Equal(En.Get("error.youre_signed_out"), DataExport.Read(En, r).Why);
        // A start that was answered, taken or refused, is never read again.
        reads = 0;
        r = await DataExport.StartAsync(() => Task.FromResult(preparing), () => Read(CloudRead.Unreached(En)));
        Assert.Equal(DataExportStatus.Preparing, DataExport.Read(En, r).State!.Status);
        r = await DataExport.StartAsync(() => Task.FromResult(CloudRead.Refused(En, 403, "")), () => Read(preparing));
        Assert.Equal(En.Get("error.not_allowed"), DataExport.Read(En, r).Why);
        Assert.Equal(0, reads);
    }

    /// <summary>
    /// A Save that had its link and didn't finish says the shared line for where it failed, as the phones and the Mac do: a
    /// download that stopped asks to check the connection, a file this PC couldn't write asks for space or another place.
    /// Never "error.ours" (the server answered) and never the system's own message.
    /// </summary>
    [Fact]
    public void A_save_that_fails_says_whether_the_download_stopped_or_the_file_wasnt_written()
    {
        var stopped = DataExport.SaveFailed(En, DataExport.SaveFailure.Stopped);
        Assert.Equal(En.Get("export.download_stopped"), stopped);
        Assert.Contains("connection", stopped);
        var notWritten = DataExport.SaveFailed(En, DataExport.SaveFailure.NotWritten);
        Assert.Equal("Your data wasn't saved: this Windows PC couldn't save the file. Free up some space or choose another place, then try again.", notWritten);
        Assert.DoesNotContain("{device}", notWritten);
        var fr = WordBook.Load(SharedFiles.Strings, "fr");
        Assert.Equal(fr.Get("export.download_not_saved", ("device", fr.Get("device.windows"))), DataExport.SaveFailed(fr, DataExport.SaveFailure.NotWritten));
        Assert.NotEqual(En.Get("error.ours"), stopped);

        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs"));
        var start = page.IndexOf("async Task SaveDataPickedAsync(", StringComparison.Ordinal);
        var end = page.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, $"{start} {end}");
        var save = page[start..end];
        Assert.DoesNotContain("error.ours", save);
        Assert.DoesNotContain("e.Message", save);
        Assert.Contains("failed = DataExport.SaveFailure.NotWritten;", save);
        Assert.Contains("if (!saved) dataWhy = DataExport.SaveFailed(w, failed);", save);

        // The download keeps its own failures (false) apart from a write that fails, which it throws to the page.
        var http = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "KiffHttp.cs"));
        var down = http.IndexOf("public static async Task<bool> DownloadToAsync(", StringComparison.Ordinal);
        var downEnd = http.IndexOf("\n    }\n", down, StringComparison.Ordinal);
        var download = http[down..downEnd];
        Assert.Contains("catch (Exception e) when (e is OperationCanceledException || (!writing && e is HttpRequestException or IOException)) { return false; }", download);
        Assert.True(download.IndexOf("writing = true;", StringComparison.Ordinal) < download.IndexOf("await to.WriteAsync(", StringComparison.Ordinal));
        Assert.DoesNotContain("CopyToAsync", download);
    }

    /// <summary>
    /// A second Save before the first has started its download does nothing, as on the phones and the Mac: Save is busy from
    /// the tap, before the picker and the fresh read, and every way out of it (the picker closed, a read that isn't a link, the
    /// download done or failed) offers Save again. Account shown again for another account starts free, and the earlier
    /// account's Save, when it ends, leaves that one's button alone.
    /// </summary>
    [Fact]
    public void A_second_save_while_the_first_is_under_way_does_nothing()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs")).ReplaceLineEndings("\n");
        var start = page.IndexOf("async Task SaveDataAsync()", StringComparison.Ordinal);
        var save = page[start..page.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Contains("if (opening.Data is not { } calls || dataBusy) return;\n        var mine = opening;\n        dataBusy = true;\n        Show();\n        try { await SaveDataPickedAsync(calls, mine); }", save);
        Assert.Contains("            if (DataExport.SameCalls(opening.Data, calls))\n            {\n                dataBusy = false;\n                Show();\n            }\n        }", save);
        Assert.Single(save.Split("dataBusy = false;")[1..]);
        var shown = page[page.IndexOf("protected override void OnNavigatedTo(", StringComparison.Ordinal)..];
        shown = shown[..shown.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Contains("var was = opening;\n        opening = e.Parameter as AccountOpening ?? opening;", shown);
        Assert.Contains("if (!DataExport.SameCalls(opening.Data, was.Data)) dataBusy = false;", shown);
        // The tap frees it the same way: only for the account it was made on.
        var tap = page[page.IndexOf("async Task StartDataAsync()", StringComparison.Ordinal)..];
        tap = tap[..tap.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Contains("var answer = await DataExport.StartAsync(calls.Start, calls.Read);\n        // A theme tap or the account's read replaces the opening, never the account: busy is freed for the same calls.\n        if (DataExport.SameCalls(opening.Data, calls)) dataBusy = false;\n        if (opening != mine)", tap);
        // Busy is never freed by comparing openings: a theme tap or the account's read replaces the record with `with`.
        Assert.DoesNotContain("opening == mine)\n            {\n                dataBusy", page);
        Assert.Single(tap.Split("dataBusy = false;")[1..]);
        // The picker, the read and the download are all inside it, and set busy nowhere else.
        var picked = page[page.IndexOf("async Task SaveDataPickedAsync(", StringComparison.Ordinal)..];
        picked = picked[..picked.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Contains("PickSaveFileAsync()", picked);
        Assert.DoesNotContain("dataBusy", picked);
        Assert.DoesNotContain("PickSaveFileAsync()", save);
    }

    /// <summary>
    /// A theme tap or the account's read during a tap or a Save replaces Account's opening with <c>with</c>: the account is
    /// the same, so the button frees. Another account's calls never free it.
    /// </summary>
    [Fact]
    public void A_theme_tap_during_a_save_still_frees_the_button()
    {
        var calls = new object();
        var started = new Opening(calls, 0);
        var themed = started with { Theme = 1 };
        Assert.NotEqual(started, themed);
        Assert.True(DataExport.SameCalls(themed.Data, started.Data));
        Assert.True(DataExport.SameCalls((started with { Account = "read" }).Data, calls));
        Assert.False(DataExport.SameCalls(new Opening(new object(), 0).Data, calls));
        Assert.False(DataExport.SameCalls(null, null));
    }

    sealed record Opening(object? Data, int Theme, string? Account = null);

    /// <summary>A Save whose fresh read finds the download preparing again reads every 5 s, as the row's own reads do.</summary>
    [Fact]
    public void A_save_that_finds_it_preparing_again_keeps_reading()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs")).ReplaceLineEndings("\n");
        var picked = page[page.IndexOf("async Task SaveDataPickedAsync(", StringComparison.Ordinal)..];
        picked = picked[..picked.IndexOf("\n    }\n", StringComparison.Ordinal)];
        var refused = picked.IndexOf("DataExport.SaveRefused(w, state, why)", StringComparison.Ordinal);
        var poll = picked.IndexOf("if (DataExport.KeepsReading(data, false)) StartDataPoll();", StringComparison.Ordinal);
        Assert.True(refused > 0 && poll > refused && poll < picked.IndexOf("return;", refused, StringComparison.Ordinal));
    }

    /// <summary>
    /// A late Save downloads only a link read at the tap, after the pick: the row's earlier link has a minute and may have run
    /// out, so it's never fetched (tafs cloud's <c>ready</c>: "a minute's link only this session gets, read again before each
    /// Save"), as Linux's <c>save_reads_its_link_after_the_pick</c>.
    /// </summary>
    [Fact]
    public void A_late_save_downloads_only_the_link_read_after_the_pick()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs")).ReplaceLineEndings("\n");
        var start = page.IndexOf("async Task SaveDataPickedAsync(", StringComparison.Ordinal);
        var picked = page[start..page.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        var pick = picked.IndexOf("await picker.PickSaveFileAsync()", StringComparison.Ordinal);
        var read = picked.IndexOf("DataExport.Read(App.Words, await calls.Read());", StringComparison.Ordinal);
        Assert.True(pick > 0 && read > pick, $"the link is read before the pick: {pick} {read}");
        var after = picked[read..];
        // The link is that read's own, and nothing after it reaches for the row's.
        Assert.Contains("if (state is not { Status: DataExportStatus.Ready, Url: { } link })", after);
        Assert.DoesNotContain("data?.Url", picked);
        Assert.DoesNotContain("data.Url", picked);
        Assert.DoesNotContain("link =", after);
    }
}
