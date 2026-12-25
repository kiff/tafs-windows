using Tafs.Core.Pairing;
using Tafs.Core.Tests.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Pairing;

[Part("pairing")]
public class PairingScreenTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 14, 22, 0, 0, TimeSpan.Zero);
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    static PairingOffer Offer(bool hello = true)
    {
        using var device = new TestSigner();
        using var approval = new TestSigner();
        return PairingOffer.Create(device.PublicKeyDer, hello ? approval.PublicKeyDer : null, "tafs on this Windows PC", Now);
    }

    [Fact]
    public void While_waiting_it_shows_the_QR_the_phone_s_menu_and_the_check_code()
    {
        var offer = Offer();
        var lines = PairingScreen.Lines(En, PairingStep.Waiting, offer);

        Assert.True(lines.ShowsQr);
        Assert.Equal("Add this Windows PC with your phone", lines.Title);
        // The phone's own menu, by the shared words, so a renamed menu item never leaves this test behind.
        Assert.Equal(En.Get("pair.steps", ("account", En.Get("settings.title")), ("devices", En.Get("settings.devices.title")),
            ("pair", En.Get("settings.devices.pair"))), lines.Steps);
        Assert.StartsWith("On your phone, open tafs, then ", lines.Steps);
        Assert.Equal("Your phone asks if your Windows PC shows this code:", lines.CheckLead);
        Assert.Equal(offer.CheckCode(), lines.CheckCode);
        Assert.Equal("Waiting for your phone…", lines.Status);
        Assert.Null(lines.NewCode);
    }

    [Fact]
    public void An_expired_code_hides_the_QR_and_offers_a_new_one()
    {
        var lines = PairingScreen.Lines(En, PairingStep.Expired, Offer());
        Assert.False(lines.ShowsQr);
        Assert.Null(lines.CheckCode);
        Assert.Equal("This code expired.", lines.Status);
        Assert.Equal("Show a new code", lines.NewCode);
    }

    [Fact]
    public void A_failure_says_why_with_KIFF_s_status_only()
    {
        var why = PairingScreen.Why(En, PairingClaim.Read(403, """{"error":"invalid_proof"}"""));
        var lines = PairingScreen.Lines(En, PairingStep.Failed, Offer(), why);
        Assert.Equal("This Windows PC wasn't added: KIFF answered 403. Show a new code and try again.", lines.Status);
        Assert.Equal("Show a new code", lines.NewCode);
    }

    [Fact]
    public void An_unreadable_answer_never_shows_its_body()
    {
        var result = PairingClaim.Read(200, """{"access_token":"secret-token"}""");
        Assert.Equal(PairingStep.Failed, PairingScreen.After(result.Status));
        Assert.Equal("KIFF answered 200", PairingScreen.Why(En, result));
    }

    [Theory]
    [InlineData(ClaimStatus.Pending, PairingStep.Waiting)]
    [InlineData(ClaimStatus.SlowDown, PairingStep.Waiting)]
    [InlineData(ClaimStatus.Expired, PairingStep.Expired)]
    [InlineData(ClaimStatus.Paired, PairingStep.Added)]
    [InlineData(ClaimStatus.InvalidProof, PairingStep.Failed)]
    [InlineData(ClaimStatus.Failed, PairingStep.Failed)]
    public void Each_answer_moves_the_screen(ClaimStatus status, PairingStep step) =>
        Assert.Equal(step, PairingScreen.After(status));

    [Fact]
    public void Added_says_whether_this_computer_approves_itself()
    {
        Assert.Equal("This Windows PC is added.", PairingScreen.Lines(En, PairingStep.Added, Offer(hello: true)).Status);
        Assert.StartsWith("This Windows PC can't sign approvals itself.",
            PairingScreen.Lines(En, PairingStep.Added, Offer(hello: false)).Status);
        // With its own Windows Hello passkey, it approves itself.
        using var device = new TestSigner();
        using var passkey = new TestSigner();
        var own = PairingOffer.Create(device.PublicKeyDer, null, "tafs", Now, credential: new Tafs.Core.Approvals.NewPasskey([1], passkey.PublicKeyDer));
        Assert.Equal("This Windows PC is added.", PairingScreen.Lines(En, PairingStep.Added, own).Status);
    }

    [Fact]
    public void Pair_relaunch_and_pair_again_opens_on_Added_never_a_new_QR_with_the_same_key()
    {
        var api = new Uri("https://api.kiff.dev");
        byte[]? disk = null;
        Assert.Equal(PairingStep.Waiting, PairingScreen.Opening(Tafs.Core.Kiff.KeptSessions.Read(disk, api, Now)));
        var paired = Tafs.Core.Kiff.KeptSession.Of(api, "paired-token", "t1", "s1", "dev_1", Tafs.Core.Kiff.ApprovalMode.Passkey,
            TimeSpan.FromDays(90), Now, "tafs paired device key") with { PasskeyId = "AQ" };
        disk = Tafs.Core.Kiff.KeptSessions.Write(paired); // kept before Added, then the app closes
        var relaunch = Tafs.Core.Kiff.KeptSessions.Read(disk, api, Now.AddDays(1));
        Assert.Equal(PairingStep.Added, PairingScreen.Opening(relaunch));
        Assert.Equal("This Windows PC is added.", PairingScreen.Lines(En, PairingScreen.Opening(relaunch), offer: null).Status);
        // Signed in through the browser: KIFF calls it a passkey session, and this PC holds no passkey. It isn't added: it said "All set"
        // to somebody whose phone had never been added.
        Assert.Equal(PairingStep.Waiting, PairingScreen.Opening(paired with { PasskeyId = null }));
        Assert.True(PairingScreen.AsksWhyFirst(paired with { PasskeyId = null }, helloAvailable: true, offline: false));
        // A view-only session still pairs.
        Assert.Equal(PairingStep.Waiting, PairingScreen.Opening(paired with { Mode = Tafs.Core.Kiff.ApprovalMode.View }));
        // Added with a phone: view-only here, so the notice's Add this device opens the screen to add it, never "added".
        Assert.Equal(PairingStep.Waiting, PairingScreen.Opening(paired with { Mode = Tafs.Core.Kiff.ApprovalMode.Phone }));
    }

    [Fact]
    public void Offline_says_so_and_offers_a_new_code_with_or_without_an_offer()
    {
        var lines = PairingScreen.Lines(En, PairingStep.Offline, offer: null);
        Assert.Equal("It didn't reach the server. Try again once you're online.", lines.Status);
        Assert.Equal("Show a new code", lines.NewCode);
        Assert.False(lines.ShowsQr);
        Assert.Contains("TPM", PairingScreen.Lines(En, PairingStep.Failed, offer: null, "TPM refused").Status);
        Assert.Throws<ArgumentNullException>(() => PairingScreen.Lines(En, PairingStep.Waiting, offer: null));
    }

    [Fact]
    public void The_view_only_notice_names_this_computer()
    {
        var lines = PairingScreen.ViewOnly(En);
        Assert.Equal("View only", lines.Title);
        Assert.Equal("Add this Windows PC", lines.Add);
        // True of a PC its phone added and of one signed in through the browser: both ask the phone.
        Assert.Equal("This Windows PC can't sign approvals itself. Approve on your phone.", lines.Lead);
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_line_is_filled_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var offer = Offer();
        var all = Enum.GetValues<PairingStep>()
            .Select(step => PairingScreen.Lines(w, step, offer, "x"))
            .SelectMany(l => new[] { l.Title, l.Steps, l.CheckLead, l.Status, l.NewCode })
            .Concat(new[] { PairingScreen.ViewOnly(w).Lead, PairingScreen.ViewOnly(w).Add })
            .OfType<string>();
        Assert.All(all, line => Assert.DoesNotContain("{", line));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void The_name_fits_KIFF_s_limit_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        using var device = new TestSigner();
        foreach (var computer in new[] { "Reception", "", new string('x', 200), new string('x', 40) + string.Concat(Enumerable.Repeat("\U0001F5A5", 40)), "a\u0007b", "\u202Eab\u2069" })
        {
            var name = PairingScreen.DeviceName(w, computer);
            Assert.InRange(name.Length, 1, PairingScreen.NameLimit);
            Assert.False(char.IsHighSurrogate(name[^1]), name);
            Assert.Equal(Locale.WithoutDirection(name), name); // nothing in it that nobody sees
            // The line around it stays whole, wherever the language puts the name.
            var around = w.Get("pair.device_name_of", ("name", "\n")).Split('\n');
            Assert.StartsWith(around[0], name);
            Assert.EndsWith(around[1], name);
            PairingOffer.Create(device.PublicKeyDer, null, name, Now); // KIFF's checks, as the QR is made
        }
    }

    /// <summary>It's read on the phone, where "this PC" would point at nothing.</summary>
    [Fact]
    public void The_name_says_which_PC_and_never_this_one()
    {
        Assert.Equal("tafs on Reception", PairingScreen.DeviceName(En, "Reception"));
        Assert.Equal("tafs on Windows PC", PairingScreen.DeviceName(En, " \t"));
        Assert.Equal("tafs on ab", PairingScreen.DeviceName(En, "a\u0007b "));
        Assert.False(string.IsNullOrWhiteSpace(PairingScreen.ThisComputer()));
        foreach (var file in new[] { "AppSignInFlow.cs", "PairingRun.cs" })
            Assert.Contains("PairingScreen.DeviceName(App.Words, PairingScreen.ThisComputer())",
                File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)));
    }

    [Fact]
    public void The_screen_s_key_is_a_real_P256_point_and_new_each_time()
    {
        var keys = Enumerable.Range(0, 20).Select(_ => PairingScreen.KeyWithNoPrivateHalf()).ToList();
        Assert.All(keys, key =>
        {
            using var ec = System.Security.Cryptography.ECDsa.Create();
            ec.ImportSubjectPublicKeyInfo(key, out var read); // refuses a point that isn't on the curve
            Assert.Equal(key.Length, read);
            Assert.Equal(key, ec.ExportSubjectPublicKeyInfo());
        });
        Assert.Equal(keys.Count, keys.Select(Convert.ToBase64String).Distinct().Count());
        PairingOffer.Create(keys[0], null, "tafs on this Windows PC", Now);
    }

    /// <summary>
    /// Before Windows Hello's prompt, a card says why, in tafs's own words (<c>pair.passkey_why_*</c>), in every
    /// shipped language, no placeholder left.
    /// </summary>
    [Theory]
    [MemberData(nameof(Shipped))]
    public void The_passkey_card_says_why_in_every_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var (title, body, go) = PairingScreen.PasskeyWhy(w);
        Assert.All(new[] { title, body, go }, line => Assert.False(string.IsNullOrWhiteSpace(line) || line.Contains('{'), line));
        if (language == "en")
            Assert.Equal(("Make a passkey for this Windows PC", "Make the passkey"), (title, go));
        if (language == "en") Assert.StartsWith("It stays on this Windows PC, behind Windows Hello.", body);
    }

    /// <summary>
    /// The card says the passkey is optional and what happens without it, with the button that skips it, only when both lines
    /// are in tafs's words: never a way out it doesn't explain.
    /// </summary>
    [Fact]
    public void The_passkey_card_offers_the_phone_only_with_the_line_that_explains_it()
    {
        static WordBook Book(string pair)
        {
            var root = Path.Combine(Path.GetTempPath(), "tafs-words-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "en"));
            File.WriteAllText(Path.Combine(root, "en", "w.json"), "{\"device.windows\":\"Windows PC\"," + pair + "}");
            return WordBook.Load(root, "en");
        }
        var both = Book("\"pair.passkey_why_optional\":\"It's optional. Without it, this {device} still shows your tafs, and you approve on your phone.\",\"approval.security_key.use_phone\":\"Use my phone\"");
        Assert.Equal(("It's optional. Without it, this Windows PC still shows your tafs, and you approve on your phone.", "Use my phone"),
            PairingScreen.PasskeyOptional(both));
        Assert.Null(PairingScreen.PasskeyOptional(Book("\"approval.security_key.use_phone\":\"Use my phone\"")));
        Assert.Null(PairingScreen.PasskeyOptional(Book("\"pair.passkey_why_optional\":\"It's optional.\"")));
    }

    /// <summary>The card comes first only where Windows Hello will make a passkey for a code to show.</summary>
    [Fact]
    public void The_card_comes_first_only_before_a_passkey_is_made()
    {
        var api = new Uri("https://api.kiff.dev");
        var paired = Tafs.Core.Kiff.KeptSession.Of(api, "token", "t1", "s1", "dev_1", Tafs.Core.Kiff.ApprovalMode.Passkey,
            TimeSpan.FromDays(90), Now, "key") with { PasskeyId = "AQ" };
        Assert.True(PairingScreen.AsksWhyFirst(null, helloAvailable: true, offline: false));
        Assert.True(PairingScreen.AsksWhyFirst(paired with { Mode = Tafs.Core.Kiff.ApprovalMode.View }, true, false));
        Assert.False(PairingScreen.AsksWhyFirst(null, helloAvailable: false, offline: false));
        Assert.False(PairingScreen.AsksWhyFirst(null, true, offline: true));
        Assert.False(PairingScreen.AsksWhyFirst(paired, true, false));
    }

    /// <summary>
    /// English with the shared <c>pair.refused_*</c> words: the pinned ones once they're shared, else these, as
    /// they will be shared.
    /// </summary>
    static WordBook WithRefusedWords()
    {
        if (En.Has("pair.refused_title")) return En;
        var root = Path.Combine(Path.GetTempPath(), "tafs-refused-" + Guid.NewGuid().ToString("N"));
        var en = Directory.CreateDirectory(Path.Combine(root, "en")).FullName;
        foreach (var f in Directory.EnumerateFiles(Path.Combine(SharedFiles.Strings, "en"), "*.json")) File.Copy(f, Path.Combine(en, Path.GetFileName(f)));
        File.WriteAllText(Path.Combine(en, "zz-refused.json"), """
            {
              "pair.refused_key_registered": "Your phone says this {device} is already paired with your account. Show a new code and scan it again.",
              "pair.refused_other": "Your phone couldn't add this {device}. Show a new code and scan it again.",
              "pair.refused_title": "Your phone didn't add this {device}"
            }
            """);
        return WordBook.Load(root, "en");
    }

    [Fact]
    public void A_refused_pairing_is_read_with_KIFF_s_reason_never_its_message()
    {
        var refused = PairingClaim.Read(403, """{"error":"pairing_refused","reason":"key_registered","message":"This device is already registered."}""");
        Assert.Equal(new ClaimResult(ClaimStatus.Refused, Reason: "key_registered"), refused);
        Assert.Equal(PairingStep.Refused, PairingScreen.After(refused.Status));
        // No reason, or an odd one: refused all the same.
        Assert.Equal(new ClaimResult(ClaimStatus.Refused), PairingClaim.Read(403, """{"error":"pairing_refused"}"""));
        Assert.Equal(new ClaimResult(ClaimStatus.Refused), PairingClaim.Read(403, """{"error":"pairing_refused","reason":7}"""));
    }

    [Fact]
    public void A_refused_pairing_says_why_in_tafs_s_words_with_a_new_code()
    {
        var w = WithRefusedWords();
        var registered = PairingScreen.Lines(w, PairingStep.Refused, Offer(), "key_registered");
        Assert.Equal("Your phone didn't add this Windows PC", registered.Title);
        Assert.Equal("Your phone says this Windows PC is already paired with your account. Show a new code and scan it again.", registered.Status);
        Assert.Equal(w.Get("pair.new_code"), registered.NewCode);
        Assert.False(registered.ShowsQr);
        Assert.Null(registered.CheckCode);
        Assert.Equal("Your phone couldn't add this Windows PC. Show a new code and scan it again.",
            PairingScreen.Lines(w, PairingStep.Refused, Offer(), "something_new").Status);
        Assert.Equal("Your phone couldn't add this Windows PC. Show a new code and scan it again.",
            PairingScreen.Lines(w, PairingStep.Refused, Offer(), null).Status);
    }

    /// <summary>
    /// KIFF's 409 <c>already_paired</c> (b-tc-repair-already-paired): the phone scanned a code whose device key is already this
    /// account's device, which happens when the phone approved an earlier code from this page but its claim never landed.
    /// It's a refusal, so the page drops that key and the next code is a new key's, which pairs; never a failure that keeps
    /// the key and meets the same answer on every code after it.
    /// </summary>
    [Fact]
    public void An_already_paired_key_is_refused_so_the_next_code_is_a_new_key_s()
    {
        var already = PairingClaim.Read(409, """{"error":"already_paired","message":"this computer is already paired with this account: keep using it as it is"}""");
        Assert.Equal(new ClaimResult(ClaimStatus.Refused, Reason: "already_paired"), already);
        Assert.Equal(PairingStep.Refused, PairingScreen.After(already.Status));
        // Its message is KIFF's, never shown: the words are tafs's.
        var w = WithRefusedWords();
        var lines = PairingScreen.Lines(w, PairingStep.Refused, Offer(), already.Reason);
        Assert.Equal("Your phone didn't add this Windows PC", lines.Title);
        Assert.Equal("Your phone says this Windows PC is already paired with your account. Show a new code and scan it again.", lines.Status);
        Assert.Equal(w.Get("pair.new_code"), lines.NewCode);
        Assert.DoesNotContain("keep using it", lines.Status);
        // Another 409 is still a failure with its status.
        Assert.Equal(ClaimStatus.Failed, PairingClaim.Read(409, """{"error":"something_new"}""").Status);
    }

    [Fact]
    public void Before_the_refused_words_are_shared_a_refusal_reads_as_KIFF_s_403()
    {
        if (En.Has("pair.refused_title")) return;
        var lines = PairingScreen.Lines(En, PairingStep.Refused, Offer(), "key_registered");
        Assert.Equal(En.Get("pair.failed", ("device", "Windows PC"), ("why", En.Get("error.kiff_answered", ("status", "403")))), lines.Status);
        Assert.Equal(En.Get("pair.new_code"), lines.NewCode);
    }
}
