using System.Text;
using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>
/// A new sign-in that planque holds after the vendor's page, for its person's yes over the account it landed on (<c>fresh_landed</c>):
/// the account, its mode and what goes back to work on it are drawn, and the yes (<c>connect-landed</c>) signs the hash this PC works
/// out from what it drew. Nothing moves without it, and a hold that names no account moves nothing.
/// </summary>
[Part("connections")]
public class FreshLandedTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static readonly IReadOnlyList<FreshMove> One = [new("grt_a1", "Office pens buyer")];
    static readonly IReadOnlyList<FreshMove> Three = [new("grt_m7", "Invoices"), new("grt_b2", "Office pens buyer"), new("grt_c3", "Second office")];

    static JsonElement Vectors() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "fresh-landed.json"))).RootElement;

    [Fact]
    public void Each_shared_case_hashes_as_planque_and_every_phone_do()
    {
        var cases = Vectors().GetProperty("cases").EnumerateArray().ToList();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            var moves = FreshSignIn.Read(c.GetProperty("moves"))!;
            Assert.Equal(c.GetProperty("list_sha256").GetString(), FreshSignIn.Sha256(moves));
            Assert.Equal(c.GetProperty("sha256").GetString(), FreshLandedOn.Sha256(c.GetProperty("account").GetString()!, c.GetProperty("mode").GetString()!, moves));
        }
    }

    [Fact]
    public void The_hash_is_planque_s_for_the_same_account_mode_and_list()
    {
        // planque's own cases (testdata/fresh-landed.json): the account's id, its mode and the list's hash, never its shown name.
        Assert.Equal("29cf201d55058b4621643d8ed8638656fe88543447ef27eb0bebfeac5bf01602", FreshLandedOn.Sha256("acct_1Synthetic0A", "test", One));
        Assert.Equal("3760855fa9d4409790f9e65cf9bc2e77da94ed52b0364620fab9189cf127ced0", FreshLandedOn.Sha256("acct_1Synthetic0A", "live", Three));
        Assert.Equal("cdcbdde4308d7d8960b756f883cc553ccabfc8d22b2abb366fcd6f66f51c0af7", FreshLandedOn.Sha256("acct_1Synthetic0A", "unread", One));
        // Another account, another hash; another mode, another hash.
        Assert.NotEqual(FreshLandedOn.Sha256("acct_1Synthetic0A", "test", One), FreshLandedOn.Sha256("acct_1Synthetic0B", "test", One));
        Assert.NotEqual(FreshLandedOn.Sha256("acct_1Synthetic0A", "test", One), FreshLandedOn.Sha256("acct_1Synthetic0A", "live", One));
    }

    static FreshLanded? R(string json) => FreshLandedOn.Read(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void It_is_read_whole_or_not_at_all()
    {
        var read = R("""{"account_name":"Kiff sandbox","vendor_account":"acct_1Synthetic0A","mode":"test","list":[{"id":"grt_a1","taf":"Office pens buyer"}],"landed_sha256":"ab","until":"2027-01-02T01:00:00Z"}""")!;
        Assert.Equal(("Kiff sandbox", "acct_1Synthetic0A", "test", "ab"), (read.AccountName, read.VendorAccount, read.Mode, read.LandedSha256));
        Assert.Equal(One, read.List);
        // A mode planque doesn't name, none at all, or a list that can't be read whole: nothing, never a part.
        Assert.Null(R("""{"vendor_account":"a","mode":"sandbox","list":[]}"""));
        Assert.Null(R("""{"vendor_account":"a","list":[]}"""));
        Assert.Null(R("""{"vendor_account":"a","mode":"test","list":[{"taf":"No id"}]}"""));
        Assert.Null(R("""{"vendor_account":"a","mode":"test"}"""));
        Assert.Null(R("""[]"""));
        Assert.Null(FreshLandedOn.Read(null));
        // "unread" and "none" are modes of their own.
        Assert.Equal("unread", R("""{"vendor_account":"a","mode":"unread","list":[]}""")!.Mode);
        Assert.Equal("none", R("""{"vendor_account":"a","mode":"none","list":[]}""")!.Mode);
    }

    [Fact]
    public void A_yes_is_given_only_over_an_account_named_and_the_hash_drawn()
    {
        var hash = FreshLandedOn.Sha256("acct_1Synthetic0A", "test", One);
        Assert.True(new FreshLanded("Kiff sandbox", "acct_1Synthetic0A", "test", One, hash, null).CanBeGiven);
        // No account named: no hash can be worked out, so no yes.
        Assert.False(new FreshLanded("Kiff sandbox", null, "test", One, hash, null).CanBeGiven);
        // No hash served (a list planque couldn't read now), or another hash: no yes.
        Assert.False(new FreshLanded("Kiff sandbox", "acct_1Synthetic0A", "test", One, null, null).CanBeGiven);
        Assert.False(new FreshLanded("Kiff sandbox", "acct_1Synthetic0A", "live", One, hash, null).CanBeGiven);
    }

    [Fact]
    public void A_grant_carries_it_only_where_planque_serves_it()
    {
        static PlanqueGrant? G(string extra) => PlanqueGrants.ReadAlone(Encoding.UTF8.GetBytes(
            """{"id":"grt_1","status":"needs_reconnect","text":"Stripe","digest":"d1","events":[],"request":{"server":"stripe","agent":"rae-k3f9","tools":[]}""" + extra + "}"), "grt_1");
        Assert.False(G("")!.FreshLandedServed);
        Assert.Null(G("")!.FreshLanded);
        var held = G(""","fresh_landed":{"vendor_account":"acct_1Synthetic0A","mode":"test","list":[]}""")!;
        Assert.True(held.FreshLandedServed);
        Assert.Equal("acct_1Synthetic0A", held.FreshLanded!.VendorAccount);
        var broken = G(""","fresh_landed":{"vendor_account":"a","mode":"nope","list":[]}""")!;
        Assert.True(broken.FreshLandedServed);
        Assert.Null(broken.FreshLanded);
    }

    [Fact]
    public void The_hash_goes_on_the_body_only_where_it_is_given()
    {
        Assert.Equal("""{"digest":"d1","landed_sha256":"ab"}""", Encoding.UTF8.GetString(ApprovalWindow.ApproveBody("d1", landedSha256: "ab")));
        Assert.Equal("/v1/accounts/t_1/grants/grt_1/connect-landed", ApprovalWindow.ConnectLandedPath("t_1", "grt_1"));
    }

    static PlanqueGrant Grant(FreshLanded? landed = null, bool served = false, bool matches = true) =>
        new("grt_1", "needs_reconnect", "Stripe: invoices", "d1", new GrantRequest("stripe", "rae-k3f9", []), [])
        { DigestMatches = matches, VendorName = "Stripe", Reconnect = "fresh", FreshMoves = One, FreshMovesServed = true, FreshLanded = landed, FreshLandedServed = served || landed is not null };

    static FreshLanded Landed(string? account = "acct_1Synthetic0A", string mode = "test", string? hash = null) =>
        new("Kiff sandbox", account, mode, One, hash ?? (account is null ? "ab" : FreshLandedOn.Sha256(account, mode, One)), null);

    sealed class Calls
    {
        public List<string> Said { get; } = [];
        /// <summary>What the grant read alone says after the vendor's page; before it, the list's read.</summary>
        public PlanqueGrant? After { get; set; }
        public bool Yes { get; set; } = true;
        public FreshLanded? Asked { get; private set; }
        public bool ConnectedAtTheEnd { get; set; } = true;
        /// <summary>planque's answer to the confirm, and to the yes over the account.</summary>
        public (int, string) Confirm { get; set; } = (200, """{"status": "held"}""");
        public (int, string) LandedAnswer { get; set; } = (200, """{"status": "connected"}""");
        int alone, reads;

        public ConnectCalls Make() => new(
            () => Task.FromResult<IReadOnlyList<PlanqueGrant>?>(reads++ == 0 ? [Grant()] : [Grant() with { Status = ConnectedAtTheEnd ? "connected" : "needs_reconnect" }]),
            () => Task.FromResult<OpenWindow?>(null),
            () => { Said.Add("hello"); return Task.FromResult<(OpenWindow?, string?)>((new OpenWindow("win_abcdefghijklmnopqrstuvwxyz", DateTimeOffset.UtcNow.AddMinutes(5), true, "device", null), null)); },
            (window, path, body) =>
            {
                Said.Add($"tap {path} {Encoding.UTF8.GetString(body)}");
                return Task.FromResult(path.EndsWith("/confirm") ? Confirm : path.EndsWith("/connect-landed") ? LandedAnswer
                    : (200, """{"status": "approved", "sign_in_url": "https://connect.stripe.com/o"}"""));
            },
            (page, grant) => Task.FromResult<string?>("c_42"),
            () => true, e => e.Message)
        {
            GrantAlone = id => { Said.Add($"read alone {id}"); return Task.FromResult<PlanqueGrant?>(alone++ == 0 ? Grant() : After); },
            AskFresh = moves => { Said.Add("asked list"); return Task.FromResult(true); },
            AskLanded = (landed, app) => { Asked = landed; Said.Add($"app {app}"); Said.Add("asked account"); return Task.FromResult(Yes); },
        };
    }

    static Task<ConnectResult> Run(Calls calls) => ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true);

    [Fact]
    public async Task The_person_reads_the_account_and_the_yes_signs_it_after_the_vendor_s_page()
    {
        var landed = Landed();
        var calls = new Calls { After = Grant(landed) };
        Assert.True((await Run(calls)).Connected);
        Assert.Equal(landed, calls.Asked);
        // Asked after the confirm, in the same window, with the hash this PC worked out; and connected only once planque says so.
        Assert.True(calls.Said.FindIndex(s => s.Contains("/confirm", StringComparison.Ordinal)) < calls.Said.IndexOf("asked account"));
        Assert.Contains($$"""tap /v1/accounts/t_1/grants/grt_1/connect-landed {"digest":"d1","landed_sha256":"{{landed.DrawnSha256}}"}""", calls.Said);
        Assert.Single(calls.Said, "hello");
    }

    [Fact]
    public async Task Not_this_account_moves_nothing()
    {
        var calls = new Calls { After = Grant(Landed()), Yes = false, ConnectedAtTheEnd = false };
        Assert.False((await Run(calls)).Connected);
        Assert.Equal("asked account", calls.Said[^1]);
        Assert.DoesNotContain(calls.Said, s => s.Contains("/connect-landed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_hold_that_names_no_account_or_another_hash_asks_nothing_and_says_so()
    {
        foreach (var after in new[] { Grant(Landed(account: null)), Grant(Landed(hash: new string('0', 64))), Grant(null, served: true), Grant(Landed(), matches: false) })
        {
            var calls = new Calls { After = after, ConnectedAtTheEnd = false };
            var result = await Run(calls);
            Assert.False(result.Connected);
            Assert.False(string.IsNullOrEmpty(result.Why));
            Assert.DoesNotContain("asked account", calls.Said);
            Assert.DoesNotContain(calls.Said, s => s.Contains("/connect-landed", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Each_way_it_moves_nothing_is_said_in_its_own_words()
    {
        // Drawn here: an account the app didn't name, or a hash that isn't the one drawn.
        Assert.Equal(En.Get("connect.landed_unnamed", ("app", "Stripe")), (await Run(new Calls { After = Grant(Landed(account: null)), ConnectedAtTheEnd = false })).Why);
        Assert.Equal(En.Get("connect.landed_changed"), (await Run(new Calls { After = Grant(Landed(hash: new string('0', 64))), ConnectedAtTheEnd = false })).Why);
        // Said by planque: at the confirm, an account it can't name; at the yes, one that changed, or a hold that ran out.
        Assert.Equal(En.Get("connect.landed_unnamed", ("app", "Stripe")),
            (await Run(new Calls { After = Grant(), Confirm = (409, """{"code":"fresh_landed_unnamed"}"""), ConnectedAtTheEnd = false })).Why);
        Assert.Equal(En.Get("connect.landed_changed"),
            (await Run(new Calls { After = Grant(Landed()), LandedAnswer = (409, """{"code":"fresh_landed_changed"}"""), ConnectedAtTheEnd = false })).Why);
        Assert.Equal(En.Get("connect.landed_expired"),
            (await Run(new Calls { After = Grant(Landed()), LandedAnswer = (410, """{"code":"fresh_landed_expired"}"""), ConnectedAtTheEnd = false })).Why);
        // Any other refusal of the yes is planque's own, as any refusal is.
        var other = (await Run(new Calls { After = Grant(Landed()), LandedAnswer = (403, """{"code":"not_their_sign_in","error":"not yours"}"""), ConnectedAtTheEnd = false })).Why!;
        Assert.DoesNotContain(En.Get("connect.landed_changed"), other);
    }

    [Fact]
    public async Task With_no_hold_the_confirm_stands_as_before()
    {
        // A planque from before the hold, or its switch off: nothing is asked, and connected is read from planque as before.
        var calls = new Calls { After = Grant() };
        Assert.True((await Run(calls)).Connected);
        Assert.DoesNotContain("asked account", calls.Said);
        Assert.DoesNotContain(calls.Said, s => s.Contains("/connect-landed", StringComparison.Ordinal));
    }
}
