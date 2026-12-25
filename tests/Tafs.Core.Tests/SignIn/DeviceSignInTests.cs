using System.Text.Json;
using Tafs.Core.SignIn;
using Tafs.Core.Tests.Kiff;

namespace Tafs.Core.Tests.SignIn;

[Part("pairing")]
public class DeviceSignInTests
{
    [Fact]
    public void The_start_sends_both_keys_in_standard_base64_as_a_windows_computer()
    {
        using var device = new TestSigner();
        using var approval = new TestSigner();
        using var body = JsonDocument.Parse(DeviceSignIn.StartBody(device.PublicKeyDer, approval.PublicKeyDer, "tafs on this Windows PC"));
        var r = body.RootElement;

        Assert.Equal(new[] { "public_key", "approval_public_key", "device_name", "platform", "kind" },
            r.EnumerateObject().Select(p => p.Name));
        Assert.Equal(device.PublicKeyDer, Convert.FromBase64String(r.GetProperty("public_key").GetString()!));
        Assert.Equal(approval.PublicKeyDer, Convert.FromBase64String(r.GetProperty("approval_public_key").GetString()!));
        Assert.Equal("windows", r.GetProperty("platform").GetString());
        Assert.Equal("other", r.GetProperty("kind").GetString());
    }

    [Fact]
    public void With_no_approval_key_it_asks_for_a_passkey_only_session()
    {
        using var device = new TestSigner();
        using var body = JsonDocument.Parse(DeviceSignIn.StartBody(device.PublicKeyDer, null, "tafs on this Windows PC", deviceKeyInSoftware: true));
        var r = body.RootElement;
        Assert.Equal("passkey", r.GetProperty("approval").GetString());
        Assert.Equal("software", r.GetProperty("key_store").GetString());
        Assert.False(r.TryGetProperty("approval_public_key", out _));
    }

    [Fact]
    public void The_start_keeps_KIFF_s_key_rules()
    {
        using var device = new TestSigner();
        Assert.Throws<ArgumentException>(() => DeviceSignIn.StartBody(device.PublicKeyDer, device.PublicKeyDer, "x"));
        Assert.Throws<ArgumentException>(() => DeviceSignIn.StartBody(device.PublicKeyDer, null, new string('a', 65)));
    }

    [Theory]
    [InlineData(400, """{"error":"invalid_grant"}""")]
    [InlineData(403, """{"error":"access_denied"}""")]
    public void A_refused_answer_is_no_session(int status, string body)
    {
        var read = DeviceSignIn.ReadToken(status, body);
        Assert.Equal(SignInStatus.Failed, read.Status);
        Assert.Null(read.Session);
    }

    [Fact]
    public void The_session_is_handed_over_and_its_token_never_printed()
    {
        var result = DeviceSignIn.ReadToken(200,
            """{"access_token":"tok-secret","token_type":"Bearer","expires_in":3600,"tenant":"t1","subject":"s1"}""");
        Assert.Equal(SignInStatus.SignedIn, result.Status);
        Assert.Equal("tok-secret", result.Session!.AccessToken);
        Assert.Equal(Tafs.Core.Kiff.ApprovalMode.View, result.Session.Mode);
        Assert.DoesNotContain("tok-secret", result.Session.ToString());
        Assert.DoesNotContain("tok-secret", result.ToString());
    }

    [Fact]
    public void An_unreadable_200_is_never_echoed()
    {
        var result = DeviceSignIn.ReadToken(200, """{"access_token":"tok-secret"}""");
        Assert.Equal(SignInStatus.Failed, result.Status);
        Assert.DoesNotContain("tok-secret", result.Detail);
    }

    [Theory]
    [InlineData(false, "2026-12-13", true)]
    [InlineData(false, null, false)]
    [InlineData(false, " ", false)]
    [InlineData(true, null, true)]
    public void A_first_sign_in_makes_no_claim_without_the_terms_version(bool replaces, string? terms, bool may) =>
        Assert.Equal(may, Tafs.Core.Pairing.PairingClaim.MayClaim(replaces, terms));

    /// <summary>The phone's code asks the rule before it makes a key or a code.</summary>
    [Fact]
    public void A_code_starts_only_where_a_claim_may_be_made()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "Tafs.App"))) root = Path.GetDirectoryName(root)!;
        var page = File.ReadAllText(Path.Combine(root, "src", "Tafs.App", "PairingRun.cs"));
        var asked = page.IndexOf("if (!PairingClaim.MayClaim(App.Sessions.Kept() is not null, terms))", StringComparison.Ordinal);
        Assert.True(asked > 0);
        Assert.True(asked < page.IndexOf("PairingAttempt.OfferAsync(", StringComparison.Ordinal));
        Assert.True(asked < page.IndexOf("PairingClaim.PollAsync(", StringComparison.Ordinal));
    }

    /// <summary>
    /// Added with the phone while signed in: once that session ended, or another took its place, the pairing is a first sign-in
    /// nobody ticked the terms for. The window stops it as it forgets the session, and it's read again as the new one lands.
    /// </summary>
    [Fact]
    public void Adding_this_PC_ends_with_the_session_it_was_started_on()
    {
        Assert.True(Tafs.Core.Pairing.PairingClaim.Stands(null, null));
        Assert.True(Tafs.Core.Pairing.PairingClaim.Stands("a", "a"));
        Assert.False(Tafs.Core.Pairing.PairingClaim.Stands("a", null));
        Assert.False(Tafs.Core.Pairing.PairingClaim.Stands("a", "b"));
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "Tafs.App"))) root = Path.GetDirectoryName(root)!;
        string Line(string file) => string.Join(' ', File.ReadAllText(Path.Combine(root, "src", "Tafs.App", file)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var window = Line("MainWindow.xaml.cs");
        var forgets = window[window.IndexOf("void ForgetSession() {", StringComparison.Ordinal)..];
        Assert.Contains("(Pages.Content as PairingPage)?.StopClaim(); phoneGuide?.Leave(); haltAgain = null; readyList = null;", forgets);
        var page = Line("PairingRun.cs");
        Assert.Contains("|| (!kept && !PairingClaim.Stands(replaces, App.Sessions.Kept()?.AccessToken))", page);
        // The version is the one this pairing was opened with, never one a later tick set.
        Assert.DoesNotContain("static string? TermsVersion", page);
        Assert.Contains("readonly string? terms;", page);
        Assert.Contains("run = new PairingRun(Show, offline, (e.Parameter as Ticked)?.TermsVersion);", Line("PairingPage.xaml.cs"));
    }

    /// <summary>
    /// Every way to sign in leads to the signed-out window: Account's Sign in, in the sample or out of it, pairing asked for
    /// with no session kept, and the phone's code refused for want of the tick. None opens a page that stops without a word.
    /// </summary>
    [Fact]
    public void Every_way_to_sign_in_opens_the_signed_out_window()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "Tafs.App"))) root = Path.GetDirectoryName(root)!;
        var app = Path.Combine(root, "src", "Tafs.App");
        var window = string.Join(' ', File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("AccountPage.SignInChosen += SignIn;", window);
        Assert.Contains("PairingRun.SignInNeeded += SignIn;", window);
        Assert.Contains("void SignIn() { if (sample) LeaveSample(); else ShowGate(typeof(SignedOutPage)); }", window);
        Assert.Contains("void OpenPairing() { if (screenshot is null && App.Sessions.Kept() is null) SignIn(); else OpenBeside(typeof(PairingPage)", window);
        // The pairing page opens from there, and from the signed-out window's own half, and nowhere else but a screenshot's.
        var opens = Directory.EnumerateFiles(app, "*.cs").SelectMany(File.ReadLines).Where(l => l.Contains("typeof(PairingPage)")).ToList();
        Assert.Equal(3, opens.Count);
        Assert.Contains("terms)) { SignInNeeded?.Invoke(); return; }", File.ReadAllText(Path.Combine(app, "PairingRun.cs")));
    }

    /// <summary>
    /// A session is minted only by the two ways that carry the terms version the person ticked: the app token
    /// (<see cref="AppSignIn"/>) and the pairing claim. KIFF's device-code routes record no consent, so nothing in the app
    /// names them.
    /// </summary>
    [Fact]
    public void No_way_in_goes_round_the_terms_tick()
    {
        // Its sign-out (/v1/auth/device/logout) ends a session, and stays.
        string[] routes = ["/v1/auth/device/" + "start", "/v1/auth/device/" + "token"];
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "Tafs.App"))) root = Path.GetDirectoryName(root)!;
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(d => d is "obj" or "bin")).ToList();
        Assert.True(files.Count > 100, $"both projects' files were read: {files.Count}");
        Assert.All(files, f => { var code = File.ReadAllText(f); Assert.All(routes, r => Assert.DoesNotContain(r, code)); });
    }
}
