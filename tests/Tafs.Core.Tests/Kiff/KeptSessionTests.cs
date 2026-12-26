using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class KeptSessionTests
{
    static readonly Uri Api = new("https://api.kiff.dev");
    static readonly DateTimeOffset Now = new(2026, 11, 15, 3, 0, 0, TimeSpan.Zero);

    /// <summary>The token goes to KIFF's API and tafs cloud only, exactly: never another subdomain, port, scheme or user.</summary>
    [Theory]
    [InlineData("https://api.kiff.dev/v1/me", true)]
    [InlineData("https://cloud.tafs.kiff.dev/v1/home", true)]
    [InlineData("https://CLOUD.tafs.kiff.dev/v1/home", true)]
    [InlineData("http://cloud.tafs.kiff.dev/v1/home", false)]
    [InlineData("https://cloud.tafs.kiff.dev:8443/v1/home", false)]
    [InlineData("https://someone@cloud.tafs.kiff.dev/v1/home", false)]
    [InlineData("https://tafs.kiff.dev/v1/home", false)]
    [InlineData("https://docs.kiff.dev/v1/home", false)]
    [InlineData("https://kiff.dev/v1/home", false)]
    [InlineData("https://cloud.tafs.kiff.dev.example.com/v1/home", false)]
    // tafs cloud's streaming function, exactly: a message's streamed answer.
    [InlineData("https://ghjfunc5ppretjo22bl5izlnya0zrocm.lambda-url.eu-west-1.on.aws/v1/tafs/t1/messages/stream", true)]
    [InlineData("https://other.lambda-url.eu-west-1.on.aws/v1/tafs/t1/messages/stream", false)]
    [InlineData("http://ghjfunc5ppretjo22bl5izlnya0zrocm.lambda-url.eu-west-1.on.aws/v1/tafs/t1/messages/stream", false)]
    public void The_token_goes_only_to_KIFF_s_API_and_tafs_cloud(string url, bool may) =>
        Assert.Equal(may, KeptSessions.MaySendTo(new Uri(url), Api));

    /// <summary>Started on made-up data, nobody is signed in; a person's own start, and a picture of a page, read what's kept.</summary>
    [Theory]
    [InlineData("Tafs.App.exe", false)]
    [InlineData("Tafs.App.exe --home shared/contracts/home.json --page coach", true)]
    [InlineData("Tafs.App.exe --page needs-you --sample", true)]
    [InlineData("Tafs.App.exe --page account --screenshot account.png --theme dark", false)]
    [InlineData("Tafs.App.exe --page overview-home", false)]
    public void On_made_up_data_nobody_is_signed_in(string started, bool madeUp) =>
        Assert.Equal(madeUp, KeptSessions.MadeUp(started.Split(' ')));

    /// <summary>The store as bytes on disk: a new instance over the same bytes is a relaunch.</summary>
    sealed class FakeStore(byte[]? bytes = null) : ISessionStore
    {
        public byte[]? Bytes = bytes;
        public bool Refuses;
        public void CheckWritable() { if (Refuses) throw new IOException("refused"); }
        public void Save(byte[] data) { if (Refuses) throw new IOException("refused"); Bytes = data; }
        public byte[]? Load() => Bytes;
        public void Delete() => Bytes = null;
    }

    static KeptSession Session(string token, ApprovalMode mode, string key, string host = "api.kiff.dev") =>
        KeptSession.Of(new Uri("https://" + host), token, "t1", "s1", "dev_1", mode, TimeSpan.FromDays(90), Now, key);

    /// <summary>
    /// Sign out, or a session KIFF refused, ends the session, never the device: this PC's device key stays, so the next
    /// sign-in is the same device to KIFF. A pairing's own key always goes (KIFF won't pair it again while its device is
    /// live), and deleting the account clears every key.
    /// </summary>
    [Fact]
    public void Only_the_device_key_stays_and_only_while_the_account_does()
    {
        var signedIn = Session("token", ApprovalMode.View, "tafs device key");
        var paired = Session("token", ApprovalMode.Passkey, "tafs paired device key 0123abcd");

        foreach (var why in new[] { SessionEnd.SignedOut, SessionEnd.Refused })
        {
            Assert.False(KeptSessions.KeyGoes(signedIn, why));
            Assert.True(KeptSessions.KeyGoes(paired, why));
        }
        Assert.True(KeptSessions.KeyGoes(signedIn, SessionEnd.AccountDeleted));
        Assert.True(KeptSessions.KeyGoes(paired, SessionEnd.AccountDeleted));
    }

    [Theory]
    [InlineData("view", ApprovalMode.View)]
    [InlineData("key", ApprovalMode.Key)]
    [InlineData("passkey", ApprovalMode.Passkey)]
    [InlineData("phone", ApprovalMode.Phone)]
    [InlineData("device_key", ApprovalMode.View)]
    [InlineData("anything", ApprovalMode.View)]
    [InlineData(null, ApprovalMode.View)]
    public void An_unknown_approval_mode_counts_as_view(string? word, ApprovalMode mode) => Assert.Equal(mode, KeptSession.ModeOf(word));

    [Fact]
    public void A_kept_session_is_read_again_after_a_relaunch()
    {
        var disk = new FakeStore();
        var signedIn = Session("view-token", ApprovalMode.View, "tafs device key");
        Assert.Null(KeptSessions.Replace(disk, Api, signedIn, Now));

        var relaunched = new FakeStore(disk.Bytes);
        Assert.Equal(signedIn, KeptSessions.Read(relaunched.Load(), Api, Now.AddDays(1)));
    }

    [Fact]
    public void A_new_device_s_session_replaces_the_kept_one_and_signs_it_out()
    {
        var disk = new FakeStore();
        var view = Session("view-token", ApprovalMode.View, "tafs device key");
        KeptSessions.Replace(disk, Api, view, Now);

        var old = KeptSessions.Replace(disk, Api, Session("paired-token", ApprovalMode.Passkey, "tafs paired device key"), Now);
        Assert.Equal(view, old); // to sign out at KIFF, and its key to remove
        Assert.Equal("paired-token", KeptSessions.Read(disk.Load(), Api, Now)!.AccessToken);
        // The same device's session again (same key) isn't signed out.
        Assert.Null(KeptSessions.Replace(disk, Api, Session("new-token", ApprovalMode.Passkey, "tafs paired device key"), Now));
    }

    [Fact]
    public void A_store_that_refuses_keeps_nothing_and_says_so()
    {
        var disk = new FakeStore { Refuses = true };
        Assert.Throws<IOException>(() => disk.CheckWritable());
        Assert.Throws<IOException>(() => KeptSessions.Replace(disk, Api, Session("x", ApprovalMode.Passkey, "k"), Now));
        Assert.Null(disk.Bytes);
    }

    [Fact]
    public void A_session_is_kept_only_for_KIFF_s_exact_host_and_until_it_expires()
    {
        var other = KeptSessions.Write(Session("x", ApprovalMode.Passkey, "k", host: "kiff.dev.example.com"));
        Assert.Null(KeptSessions.Read(other, Api, Now));
        Assert.Null(KeptSessions.Read(KeptSessions.Write(Session("x", ApprovalMode.Passkey, "k", host: "app.kiff.dev")), Api, Now));
        var ours = KeptSessions.Write(Session("x", ApprovalMode.Passkey, "k"));
        Assert.NotNull(KeptSessions.Read(ours, Api, Now.AddDays(89)));
        Assert.Null(KeptSessions.Read(ours, Api, Now.AddDays(90)));
        Assert.Null(KeptSessions.Read("not json"u8.ToArray(), Api, Now));
        Assert.Null(KeptSessions.Read("""{"host":"api.kiff.dev"}"""u8.ToArray(), Api, Now));
        Assert.Null(KeptSessions.Read(null, Api, Now));
    }

    [Fact]
    public void The_token_is_never_printed() =>
        Assert.DoesNotContain("secret-token", Session("secret-token", ApprovalMode.View, "k").ToString());

    /// <summary>A passkey session keeps its passkey's credential id across launches; a session kept before it has none.</summary>
    [Fact]
    public void A_passkey_session_keeps_its_passkey_s_id()
    {
        var kept = Session("t", ApprovalMode.Passkey, "k") with { PasskeyId = "cred-1_x" };
        Assert.Equal("cred-1_x", KeptSessions.Read(KeptSessions.Write(kept), Api, Now)!.PasskeyId);
        Assert.Null(KeptSessions.Read(KeptSessions.Write(Session("t", ApprovalMode.Key, "k")), Api, Now)!.PasskeyId);
        var before = System.Text.Encoding.UTF8.GetBytes("""{"host":"api.kiff.dev","access_token":"t","tenant":"t1","subject":"s1","approval_mode":"passkey","expires":"2027-01-01T00:00:00Z","key_name":"k"}""");
        Assert.Null(KeptSessions.Read(before, Api, Now)!.PasskeyId);
    }

    /// <summary>And its public key, from pairing, for Raise and Decline's check; a session paired before it was kept has none.</summary>
    [Fact]
    public void A_passkey_session_keeps_its_passkey_s_public_key()
    {
        var kept = Session("t", ApprovalMode.Passkey, "k") with { PasskeyId = "cred-1_x", PasskeyKey = "MFkwEw_spki" };
        Assert.Equal("MFkwEw_spki", KeptSessions.Read(KeptSessions.Write(kept), Api, Now)!.PasskeyKey);
        var before = System.Text.Encoding.UTF8.GetBytes("""{"host":"api.kiff.dev","access_token":"t","tenant":"t1","subject":"s1","approval_mode":"passkey","expires":"2027-01-01T00:00:00Z","key_name":"k","passkey_id":"cred-1_x"}""");
        Assert.Null(KeptSessions.Read(before, Api, Now)!.PasskeyKey);
    }
}
