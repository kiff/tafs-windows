using System.Text;
using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>
/// A new sign-in (<c>connect-fresh</c>) that brings back more than the connection tapped: planque lists them on the grant read
/// alone, the person reads that list, and the yes sends its hash, which planque refuses over another list.
/// </summary>
[Part("connections")]
public class FreshSignInTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static JsonElement Vectors() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "fresh-moves.json"))).RootElement;

    [Fact]
    public void Each_shared_case_hashes_as_planque_and_every_phone_do()
    {
        var cases = Vectors().GetProperty("cases").EnumerateArray().ToList();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            var moves = FreshSignIn.Read(c.GetProperty("moves"));
            Assert.NotNull(moves);
            Assert.Equal(c.GetProperty("sha256").GetString(), FreshSignIn.Sha256(moves!));
        }
    }

    [Fact]
    public void A_list_is_read_whole_or_not_at_all()
    {
        static IReadOnlyList<FreshMove>? R(string json) => FreshSignIn.Read(JsonDocument.Parse(json).RootElement);
        Assert.Equal([new FreshMove("grt_a1", "Invoices"), new FreshMove("grt_b2", "")], R("""[{"id":"grt_a1","taf":"Invoices"},{"id":"grt_b2"}]"""));
        Assert.Empty(R("[]")!);
        Assert.Null(FreshSignIn.Read(null));
        Assert.Null(R("null"));
        // One entry that can't be read leaves no list to sign, never the rest of it.
        Assert.Null(R("""[{"id":"grt_a1","taf":"Invoices"},{"taf":"No id"}]"""));
        Assert.Null(R("""[{"id":"grt_a1"},"grt_b2"]"""));
    }

    [Fact]
    public void A_grant_says_whether_its_list_was_served_apart_from_whether_it_was_read()
    {
        static PlanqueGrant? G(string moves) => PlanqueGrants.ReadAlone(Encoding.UTF8.GetBytes(
            """{"id":"grt_1","status":"needs_reconnect","text":"Gmail","digest":"d1","events":[],"request":{"server":"gmail","agent":"rae-k3f9","tools":[]}""" + moves + "}"), "grt_1");
        Assert.False(G("")!.FreshMovesServed);
        Assert.Null(G("")!.FreshMoves);
        Assert.False(G(""","fresh_moves":null""")!.FreshMovesServed);
        var whole = G(""","fresh_moves":[{"id":"grt_1","taf":"Invoices"}]""")!;
        Assert.True(whole.FreshMovesServed);
        Assert.Equal([new FreshMove("grt_1", "Invoices")], whole.FreshMoves);
        // Served and not readable whole: served, with no list.
        var broken = G(""","fresh_moves":[{"taf":"No id"}]""")!;
        Assert.True(broken.FreshMovesServed);
        Assert.Null(broken.FreshMoves);
    }

    [Fact]
    public void The_hash_goes_on_the_body_only_where_it_is_given()
    {
        Assert.Equal("""{"digest":"d1"}""", Encoding.UTF8.GetString(ApprovalWindow.ApproveBody("d1")));
        Assert.Equal("""{"digest":"d1","with_sha256":"ab"}""", Encoding.UTF8.GetString(ApprovalWindow.ApproveBody("d1", withSha256: "ab")));
    }

    static readonly IReadOnlyList<FreshMove> Two = [new("grt_1", "Office pens buyer"), new("grt_9", "")];

    static PlanqueGrant Fresh(IReadOnlyList<FreshMove>? moves = null, bool matches = true, bool? served = null) =>
        new("grt_1", "needs_reconnect", "Gmail: read and send mail", "d1", new GrantRequest("gmail", "rae-k3f9", []), [])
        { DigestMatches = matches, VendorName = "Gmail", Reconnect = "fresh", FreshMoves = moves, FreshMovesServed = served ?? moves is not null };

    sealed class Calls
    {
        public List<string> Said { get; } = [];
        public PlanqueGrant? Alone { get; set; }
        public bool Throws { get; set; }
        public bool Yes { get; set; } = true;
        public IReadOnlyList<FreshMove>? Asked { get; private set; }
        int reads;

        public ConnectCalls Make() => new(
            () => Task.FromResult<IReadOnlyList<PlanqueGrant>?>(reads++ == 0 ? [Fresh()] : [Fresh() with { Status = "connected" }]),
            () => Task.FromResult<OpenWindow?>(null),
            () => { Said.Add("hello"); return Task.FromResult<(OpenWindow?, string?)>((new OpenWindow("win_abcdefghijklmnopqrstuvwxyz", DateTimeOffset.UtcNow.AddMinutes(5), true, "device", null), null)); },
            (window, path, body) =>
            {
                Said.Add($"tap {path} {Encoding.UTF8.GetString(body)}");
                return Task.FromResult(path.EndsWith("/confirm") ? (200, """{"status": "connected"}""") : (200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
            },
            (page, grant) => Task.FromResult<string?>("c_42"),
            () => true, e => e.Message)
        {
            GrantAlone = id =>
            {
                Said.Add($"read alone {id}");
                if (Throws) throw new HttpRequestException("offline");
                return Task.FromResult(Alone);
            },
            AskFresh = moves => { Asked = moves; Said.Add("asked"); return Task.FromResult(Yes); },
        };
    }

    [Fact]
    public async Task The_person_reads_what_it_brings_back_and_the_yes_signs_that_list()
    {
        var calls = new Calls { Alone = Fresh(Two) };
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true)).Connected);
        Assert.Equal(Two, calls.Asked);
        // Read and answered before Windows Hello opens anything.
        Assert.True(calls.Said.IndexOf("asked") < calls.Said.IndexOf("hello"));
        Assert.Contains($$"""tap /v1/accounts/t_1/grants/grt_1/connect-fresh {"digest":"d1","with_sha256":"{{FreshSignIn.Sha256(Two)}}"}""", calls.Said);
        // The confirm carries no hash: planque refuses one on any step but connect-fresh.
        Assert.DoesNotContain(calls.Said, s => s.Contains("/confirm", StringComparison.Ordinal) && s.Contains("with_sha256", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Not_now_sends_nothing()
    {
        var calls = new Calls { Alone = Fresh(Two), Yes = false };
        Assert.False((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true)).Connected);
        Assert.Equal(["read alone grt_1", "asked"], calls.Said);
    }

    [Fact]
    public async Task A_list_that_can_t_be_read_stops_it_and_says_so()
    {
        // An empty list too, since the smallest planque serves holds the connection signed out; and one served that can't be read
        // whole, which is never the same as one not served.
        foreach (var calls in new[] { new Calls { Throws = true }, new Calls { Alone = null }, new Calls { Alone = Fresh(Two, matches: false) }, new Calls { Alone = Fresh([]) }, new Calls { Alone = Fresh(null, served: true) } })
        {
            var result = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true);
            Assert.False(result.Connected);
            Assert.True(result.Untried);
            Assert.False(string.IsNullOrEmpty(result.Why));
            Assert.Equal(["read alone grt_1"], calls.Said);
        }
    }

    [Fact]
    public async Task A_new_sign_in_whose_list_was_never_read_sends_nothing()
    {
        // Every way in comes through here; one with no way to read the list is refused where the yes is sent, never sent unseen.
        var calls = new Calls { Alone = Fresh(Two) };
        var made = calls.Make() with { };
        var noReader = new ConnectCalls(made.Grants, made.ReadWindow, made.OpenWindow, made.Tap, made.SignIn, made.Current, made.Why) { AskFresh = made.AskFresh };
        var result = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, noReader, again: true);
        Assert.False(result.Connected);
        Assert.True(result.Untried);
        Assert.Empty(calls.Said);
    }

    [Fact]
    public async Task Not_served_goes_on_as_before_with_no_hash()
    {
        // A planque from before the list serves none at all.
        var calls = new Calls { Alone = Fresh(null) };
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true)).Connected);
        Assert.DoesNotContain("asked", calls.Said);
        Assert.Contains("""tap /v1/accounts/t_1/grants/grt_1/connect-fresh {"digest":"d1"}""", calls.Said);
    }

    [Fact]
    public async Task A_sign_in_on_the_same_account_reads_no_list()
    {
        var calls = new Calls { Alone = Fresh(Two) };
        var same = new PlanqueGrant("grt_1", "needs_reconnect", "Gmail: read and send mail", "d1", new GrantRequest("gmail", "rae-k3f9", []), []) { DigestMatches = true, VendorName = "Gmail" };
        var made = calls.Make() with { Grants = () => Task.FromResult<IReadOnlyList<PlanqueGrant>?>([same]) };
        await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, made, again: true);
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("read alone", StringComparison.Ordinal));
        Assert.Contains(calls.Said, s => s.Contains("/approve {\"digest\":\"d1\"}", StringComparison.Ordinal));
    }
}
