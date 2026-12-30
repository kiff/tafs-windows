using System.Text;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>Approving a connection on this PC (P9): only as shown, in KIFF's approval window, then the vendor's sign-in and planque's confirm.</summary>
[Part("connections")]
public class ConnectFlowTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    const string Win = "win_abcdefghijklmnopqrstuvwxyz";
    const string Win2 = "win_bbcdefghijklmnopqrstuvwxyz";

    static PlanqueGrant Grant(string status = "pending", bool matches = true, string digest = "d1") =>
        new("grt_1", status, "Gmail: read and send mail", digest, new GrantRequest("gmail", "rae-k3f9", []), []) { DigestMatches = matches, VendorName = "Gmail" };

    sealed class Calls
    {
        public List<string> Said { get; } = [];
        public List<PlanqueGrant> Now { get; set; } = [Grant()];
        public List<PlanqueGrant> After { get; set; } = [Grant("connected")];
        public OpenWindow? Read { get; set; }
        public bool HelloClosed { get; set; }
        public string? Refused { get; set; }
        public Queue<(int, string)> Taps { get; } = new();
        public string? Code { get; set; } = "c_42";
        int reads;

        public ConnectCalls Make() => new(
            () => Task.FromResult<IReadOnlyList<PlanqueGrant>?>(reads++ == 0 ? Now : After),
            () => { Said.Add("read window"); return Task.FromResult(Read); },
            () =>
            {
                Said.Add("hello");
                if (HelloClosed) throw new OperationCanceledException();
                if (Refused is { } why) return Task.FromResult<(OpenWindow?, string?)>((null, why));
                var id = Read is null ? Win : Win2;
                return Task.FromResult<(OpenWindow?, string?)>((new OpenWindow(id, DateTimeOffset.UtcNow.AddMinutes(5), true, "device", null), null));
            },
            (window, path, body) => { Said.Add($"tap {window[..5]}{window[^1]} {path} {Encoding.UTF8.GetString(body)}"); return Task.FromResult(Taps.Dequeue()); },
            (page, grant) => { Said.Add($"sign in {page.Host} {grant}"); return Task.FromResult(Code); },
            () => true, e => e.Message,
            (window, path, body, key) => { Said.Add($"key {window[..5]}{window[^1]} {path} {Encoding.UTF8.GetString(body)} {key}"); return Task.FromResult(Taps.Dequeue()); })
        {
            SessionTap = (path, body) => { Said.Add($"session {path} {Encoding.UTF8.GetString(body)}"); return Task.FromResult(Taps.Dequeue()); },
            // Read alone with no list served, as a planque from before it: a new sign-in goes on with no hash (FreshSignInTests).
            GrantAlone = id => Task.FromResult<PlanqueGrant?>(Now.FirstOrDefault(g => g.Id == id)),
            TapDelete = (window, path) => { Said.Add($"delete {window[..5]}{window[^1]} {path}"); return Task.FromResult(Taps.Dequeue()); },
        };
    }

    [Fact]
    public async Task Approved_in_the_window_then_signed_in_then_confirmed()
    {
        var calls = new Calls();
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o?x=1"}"""));
        calls.Taps.Enqueue((200, """{"id": "grt_1", "status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
        Assert.Equal([
            "read window", "hello",
            """tap win_az /v1/accounts/t_1/grants/grt_1/approve {"digest":"d1"}""",
            "sign in accounts.google.com grt_1",
            """tap win_az /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_42"}""",
        ], calls.Said);
    }

    static PlanqueGrant ByTap(string status = "pending") => Grant(status) with { SignInTap = true };
    const string Asked = """{"error": "this one is approved with a signature", "code": "signature_required"}""";

    /// <summary>Where planque says so, the person's session opens the sign-in and finishes it: no window, no Windows Hello.</summary>
    [Fact]
    public async Task A_sign_in_that_gives_nothing_yet_opens_by_a_tap()
    {
        var calls = new Calls { Now = [ByTap()], After = [Grant("listed")] };
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o?x=1"}"""));
        calls.Taps.Enqueue((200, """{"id": "grt_1", "status": "listed"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
        Assert.Equal([
            """session /v1/accounts/t_1/grants/grt_1/sign-in/open {"digest":"d1"}""",
            "sign in accounts.google.com grt_1",
            """session /v1/accounts/t_1/grants/grt_1/sign-in/confirm {"confirm":"c_42"}""",
        ], calls.Said);
    }

    /// <summary>Any grant planque doesn't say it of is signed as ever, and the session's token goes nowhere.</summary>
    [Fact]
    public async Task Without_planques_word_it_is_signed()
    {
        var calls = new Calls();
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make())).Connected);
        Assert.Contains("hello", calls.Said);
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("session", StringComparison.Ordinal));
    }

    /// <summary>planque asks for the signature after all, at either step: today's way from its beginning, and it connects.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Asked_for_a_signature_it_is_signed_from_the_beginning(bool atConfirm)
    {
        var calls = new Calls { Now = [ByTap()] };
        if (atConfirm) calls.Taps.Enqueue((200, """{"status": "signed_in", "confirm": "c_1"}"""));
        calls.Taps.Enqueue((409, Asked));
        calls.Taps.Enqueue((200, """{"status": "signed_in", "confirm": "c_2"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make())).Connected);
        Assert.Equal(["read window", "hello",
            """tap win_az /v1/accounts/t_1/grants/grt_1/approve {"digest":"d1"}""",
            """tap win_az /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_2"}"""], calls.Said.SkipWhile(s => s.StartsWith("session", StringComparison.Ordinal)));
    }

    /// <summary>The same on a PC that can't sign: it says where it's approved, and nothing was tried at the vendor's.</summary>
    [Fact]
    public async Task Asked_for_a_signature_a_PC_that_cannot_sign_says_where()
    {
        var calls = new Calls { Now = [ByTap()], Refused = "This device can't approve." };
        calls.Taps.Enqueue((409, Asked));
        Assert.Equal(new ConnectResult(false, Why: "This device can't approve.", Untried: true),
            await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("tap", StringComparison.Ordinal) || s.StartsWith("sign in", StringComparison.Ordinal));
    }

    /// <summary>
    /// A PC set up with planque only once it signs there: a sign-in by a tap needs none; one signed after all does, before Windows
    /// Hello, and where it can't be, nothing is signed.
    /// </summary>
    [Fact]
    public async Task It_is_set_up_with_planque_only_before_it_signs()
    {
        var tapped = new Calls { Now = [ByTap()] };
        tapped.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null,
            tapped.Make() with { Ready = () => { tapped.Said.Add("ready"); return Task.FromResult<string?>(null); } })).Connected);
        Assert.DoesNotContain("ready", tapped.Said);

        var signed = new Calls { Now = [ByTap()] };
        signed.Taps.Enqueue((409, Asked));
        signed.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null,
            signed.Make() with { Ready = () => { signed.Said.Add("ready"); return Task.FromResult<string?>(null); } })).Connected);
        Assert.Equal(["ready", "read window", "hello"], signed.Said.Skip(1).Take(3));

        var not = new Calls { Now = [ByTap()] };
        not.Taps.Enqueue((409, Asked));
        Assert.Equal(new ConnectResult(false, Why: "not set up", Untried: true),
            await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, not.Make() with { Ready = () => Task.FromResult<string?>("not set up") }));
        Assert.DoesNotContain("hello", not.Said);
    }

    static Tafs.Core.Coach.ApprovalPlanque Planque() => new("grt_1", "d1", System.Text.Json.JsonDocument.Parse("""{"digest":"d1"}""").RootElement);

    /// <summary>From Coach's approval card, the same two steps by the person's session: no window, no Windows Hello.</summary>
    [Fact]
    public async Task The_approval_cards_sign_in_opens_by_a_tap()
    {
        var calls = new Calls();
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o?x=1"}"""));
        calls.Taps.Enqueue((200, """{"id": "grt_1", "status": "listed"}"""));
        Assert.Equal(new Tafs.Core.Coach.ConnectCame("connected"),
            await ConnectFlow.AskedByTapAsync(En, "t_1", Planque(), Encoding.UTF8.GetBytes("""{"digest":"d1"}"""), calls.Make()));
        Assert.Equal([
            """session /v1/accounts/t_1/grants/grt_1/sign-in/open {"digest":"d1"}""",
            "sign in accounts.google.com grt_1",
            """session /v1/accounts/t_1/grants/grt_1/sign-in/confirm {"confirm":"c_42"}""",
        ], calls.Said);
    }

    /// <summary>planque asks it for a signature, at either step, or this session can't send it: none, and nothing was signed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_approval_cards_sign_in_that_takes_a_signature_comes_to_nothing(bool atConfirm)
    {
        var calls = new Calls();
        if (atConfirm) calls.Taps.Enqueue((200, """{"status": "signed_in", "confirm": "c_1"}"""));
        calls.Taps.Enqueue((409, Asked));
        Assert.Null(await ConnectFlow.AskedByTapAsync(En, "t_1", Planque(), Encoding.UTF8.GetBytes("""{"digest":"d1"}"""), calls.Make()));
        Assert.All(calls.Said, s => Assert.StartsWith("session ", s));
        Assert.Null(await ConnectFlow.AskedByTapAsync(En, "t_1", Planque(), [], new Calls().Make() with { SessionTap = null }));
    }

    /// <summary>Any other refusal is said, and never signed round; nor is a grant that changed since it was shown opened by a tap.</summary>
    [Fact]
    public async Task A_tap_refused_is_said_and_only_what_was_shown_is_opened()
    {
        foreach (var (status, body) in new[] { (403, """{"error": "only a person who connects this account's tools"}"""), (409, """{"error": "already", "code": "in_use"}""") })
        {
            var calls = new Calls { Now = [ByTap()] };
            calls.Taps.Enqueue((status, body));
            var came = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make());
            Assert.False(came.Connected);
            Assert.NotNull(came.Why);
            Assert.Single(calls.Said);
        }
        var changed = new Calls { Now = [ByTap() with { Digest = "d2" }] };
        Assert.Equal("d2", (await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, changed.Make())).Changed!.Digest);
        Assert.Empty(changed.Said);
    }

    /// <summary>Files picked are signed by name whatever opened the sign-in: with no yes to them, a tap's confirm doesn't go.</summary>
    [Fact]
    public async Task Files_picked_are_signed_by_name_after_a_tap_too()
    {
        foreach (var yes in new[] { true, false })
        {
            var calls = new Calls { Now = [ByTap()], After = [Grant("listed") with { Picking = new Picking([new PickedFile("f_1", "Budget")], false) }] };
            calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
            calls.Taps.Enqueue((200, """{"status": "listed"}"""));
            var made = calls.Make() with { SignPicked = words => { calls.Said.Add("hello: " + words); return Task.FromResult(yes); } };
            Assert.Equal(yes, (await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, made)).Connected);
            Assert.Contains(calls.Said, s => s.StartsWith("hello: ", StringComparison.Ordinal) && s.Contains("Budget", StringComparison.Ordinal));
            Assert.Equal(yes, calls.Said.Contains("""session /v1/accounts/t_1/grants/grt_1/sign-in/confirm {"confirm":"c_42","picked":["f_1"]}"""));
        }
    }

    /// <summary>The session's token goes to planque for these two steps and for nothing else there, and to no other address.</summary>
    [Theory]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/sign-in/open", true)]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/sign-in/confirm", true)]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/approve", false)]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/confirm", false)]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/sign-in/cancel", false)]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/sign-in/open?to=x", false)]
    [InlineData("https://planque.kiff.dev/v1/accounts/t_1/grants", false)]
    [InlineData("http://planque.kiff.dev/v1/accounts/t_1/grants/grt_1/sign-in/open", false)]
    [InlineData("https://planque.kiff.dev:8443/v1/accounts/t_1/grants/grt_1/sign-in/open", false)]
    [InlineData("https://planque.kiff.dev.example.com/v1/accounts/t_1/grants/grt_1/sign-in/open", false)]
    public void The_token_goes_to_the_two_steps_alone(string url, bool goes)
    {
        Assert.Equal(goes, PlanqueProof.IsSignInTap(new Uri(url)));
        Assert.True(PlanqueProof.IsSignInTap(new Uri(PlanqueProof.Api, ApprovalWindow.SignInOpenPath("t_1", "grt_1"))));
        Assert.True(PlanqueProof.IsSignInTap(new Uri(PlanqueProof.Api, ApprovalWindow.SignInConfirmPath("t_1", "grt_1"))));
    }

    [Fact]
    public async Task Sign_in_again_takes_a_connected_grant_in_place_and_connecting_does_not()
    {
        // Sign in again (again): a connected grant is approved again, and planque keeps its sign-in until the new one's confirmed.
        var again = new Calls { Now = [Grant("connected")] };
        again.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        again.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, again.Make(), again: true));
        Assert.Contains("""tap win_az /v1/accounts/t_1/grants/grt_1/approve {"digest":"d1"}""", again.Said);
        // Connecting, not signing in again: a connected grant isn't approved again, and nothing is asked.
        var connecting = new Calls { Now = [Grant("connected")] };
        var result = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, connecting.Make());
        Assert.True(result.NotApprovable);
        Assert.DoesNotContain("hello", connecting.Said);
        // A failed one isn't signed in again either.
        var failed = new Calls { Now = [Grant("failed")] };
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, failed.Make(), again: true)).NotApprovable);
        Assert.Empty(failed.Said);
    }

    [Fact]
    public async Task A_grant_planque_signs_in_again_fresh_goes_to_connect_fresh()
    {
        var calls = new Calls { Now = [Grant("needs_reconnect") with { Reconnect = "fresh" }] };
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true)).Connected);
        Assert.Contains("""tap win_az /v1/accounts/t_1/grants/grt_1/connect-fresh {"digest":"d1"}""", calls.Said);
        Assert.DoesNotContain(calls.Said, x => x.Contains("/approve", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_taf_s_Connect_again_tafs_cloud_says_is_fresh_goes_to_connect_fresh()
    {
        // planque says nothing of it, tafs cloud's connect_again does: a new sign-in, as the iPad's fresh || reconnectsFresh.
        var calls = new Calls { Now = [Grant("needs_reconnect")] };
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make(), again: true, fresh: true)).Connected);
        Assert.Contains("""tap win_az /v1/accounts/t_1/grants/grt_1/connect-fresh {"digest":"d1"}""", calls.Said);
        // Fresh means signing in again: a first connection is approved as ever.
        var first = new Calls { Now = [Grant("pending")] };
        first.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        first.Taps.Enqueue((200, """{"status": "connected"}"""));
        await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, first.Make(), fresh: true);
        Assert.Contains("""tap win_az /v1/accounts/t_1/grants/grt_1/approve {"digest":"d1"}""", first.Said);
    }

    [Fact]
    public async Task An_open_window_is_used_with_no_Windows_Hello_and_one_that_ended_is_opened_again_once()
    {
        var calls = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null) };
        calls.Taps.Enqueue((403, """{"error": "window_required"}"""));
        calls.Taps.Enqueue((200, """{"status": "signed_in", "confirm": "c_7"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make())).Connected);
        Assert.Equal(1, calls.Said.Count(s => s == "hello"));
        Assert.Contains("""tap win_bz /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_7"}""", calls.Said);
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("sign in", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Only_what_was_shown_is_approved()
    {
        var changed = new Calls { Now = [Grant(digest: "d2")] };
        var result = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, changed.Make());
        Assert.Equal("d2", result.Changed!.Digest);
        Assert.Empty(changed.Said);

        var mismatch = new Calls { Now = [Grant(matches: false)] };
        Assert.Equal("This request doesn't match what it asks for. Nothing was approved.",
            (await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, mismatch.Make())).Why);

        var withProfile = new Calls { Now = [Grant() with { Profile = new JcsValue.Text("p") }] };
        Assert.Equal("KIFF's words for this connection aren't read yet. Nothing was approved.",
            (await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, withProfile.Make())).Why);
        Assert.Empty(withProfile.Said);

        var failed = new Calls { Now = [Grant("failed") with { StatusWords = "Nicht verbunden" }] };
        var no = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, failed.Make());
        Assert.True(no.NotApprovable);
        Assert.Equal("Nicht verbunden", no.Why);
        Assert.Equal("This connection is failed.", (await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, new Calls { Now = [Grant("failed") with { StatusWords = " " }] }.Make())).Why);
    }

    [Fact]
    public async Task Windows_Hello_closed_or_the_sign_in_left_is_nothing_said()
    {
        var closed = new Calls { HelloClosed = true };
        Assert.Equal(new ConnectResult(false), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, closed.Make()));
        Assert.DoesNotContain(closed.Said, s => s.StartsWith("tap", StringComparison.Ordinal));

        var left = new Calls { Code = null };
        left.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        Assert.Equal(new ConnectResult(false), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, left.Make()));
        Assert.DoesNotContain(left.Said, s => s.Contains("/confirm", StringComparison.Ordinal));
    }

    /// <summary>planque already holds the sign-in: its approve connects it, and Coach's card says so, never that it failed.</summary>
    [Fact]
    public async Task An_approve_that_connects_by_itself_is_connected()
    {
        foreach (var status in new[] { "connected", "listed" })
        {
            var calls = new Calls();
            calls.Taps.Enqueue((200, $$"""{"status": "{{status}}"}"""));
            Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
            Assert.DoesNotContain(calls.Said, s => s.StartsWith("sign in", StringComparison.Ordinal) || s.Contains("/confirm", StringComparison.Ordinal));
        }
    }

    /// <summary>What stops it before anything is approved is told apart from a sign-in that failed at the vendor's.</summary>
    [Fact]
    public async Task What_stops_it_before_the_approve_is_untried()
    {
        var late = new Calls { Refused = "Too late" };
        var stopped = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, late.Make());
        Assert.Equal(("Too late", true), (stopped.Why, stopped.Untried));
        Assert.DoesNotContain(late.Said, s => s.StartsWith("tap", StringComparison.Ordinal));
        var unread = new Calls().Make() with { Grants = () => Task.FromResult<IReadOnlyList<PlanqueGrant>?>(null) };
        Assert.True((await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, unread)).Untried);
        var refused = new Calls();
        refused.Taps.Enqueue((500, "{}"));
        var tried = await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, refused.Make());
        Assert.NotNull(tried.Why);
        Assert.False(tried.Untried);
    }

    [Fact]
    public async Task Connected_only_once_planque_says_so()
    {
        var calls = new Calls { After = [Grant("approved")] };
        calls.Taps.Enqueue((200, """{"status": "signed_in", "confirm": "c_7"}"""));
        calls.Taps.Enqueue((200, """{"status": "approved"}"""));
        Assert.Equal("The sign-in at Gmail didn't finish, so nothing was connected. Try signing in again.",
            (await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make())).Why);
    }

    [Fact]
    public void KIFF_s_words_are_shown_only_for_exactly_the_profile()
    {
        var profile = Jcs.Parse("""{"server":"gmail","ops":["send"]}"""u8.ToArray());
        var words = """{"v":"kiff.words.v2","lines":[{"op":"send","kind":"write","text":"It can send mail as you."}]}""";
        var wordsSha = ProfileWords.Digest(Jcs.Parse(Encoding.UTF8.GetBytes(words)));
        var answer = Encoding.UTF8.GetBytes($$"""{"profile_sha256":"{{ProfileWords.Digest(profile)}}","words_sha256":"{{wordsSha}}","words":{{words}}}""");
        var (read, why) = ProfileWords.Checked(En, answer, profile);
        Assert.Null(why);
        Assert.Equal("It can send mail as you.", read!.Lines.Single().Text);
        Assert.True(read.For(profile));
        var other = Jcs.Parse("""{"server":"gmail","ops":["read"]}"""u8.ToArray());
        Assert.Equal("These words are for another connection than the one shown. Nothing can be approved.", ProfileWords.Checked(En, answer, other).Why);
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(answer).Replace("as you", "as anyone"));
        Assert.Equal("KIFF's words don't match their check. Nothing can be approved.", ProfileWords.Checked(En, tampered, profile).Why);
    }

    /// <summary>The words asked for are the ones without KIFF's own bookkeeping, and only those are drawn: the older version is no words here.</summary>
    [Fact]
    public void Only_KIFF_s_second_version_of_its_words_is_drawn()
    {
        var profile = Jcs.Parse("""{"server":"gmail","ops":["send"]}"""u8.ToArray());
        (ProfileWords? Words, string? Why) Read(string v)
        {
            var words = $$"""{"v":"{{v}}","lines":[{"op":"send","kind":"does","text":"It can send mail as you."}]}""";
            var sha = ProfileWords.Digest(Jcs.Parse(Encoding.UTF8.GetBytes(words)));
            return ProfileWords.Checked(En, Encoding.UTF8.GetBytes($$"""{"profile_sha256":"{{ProfileWords.Digest(profile)}}","words_sha256":"{{sha}}","words":{{words}}}"""), profile);
        }
        Assert.NotNull(Read("kiff.words.v2").Words);
        Assert.Equal((null, En.Get("connect.kiff_words_connection_could_not")), Read("kiff.words.v1"));
    }

    /// <summary>KIFF's English answer for <c>{"server":"gmail","ops":["send"]}</c>, as the test above, made French: KIFF's words
    /// carry <c>lang</c> and a French line, and their digest is recomputed over them, lang included.</summary>
    static (JcsValue Profile, byte[] Answer, string WordsSha) FrenchAnswer(string langJson = "\"fr\"")
    {
        var profile = Jcs.Parse("""{"server":"gmail","ops":["send"]}"""u8.ToArray());
        var words = $$"""{"v":"kiff.words.v2","lang":{{langJson}},"lines":[{"op":"send","kind":"write","text":"Il peut envoyer des e-mails en votre nom."}]}""";
        var wordsSha = ProfileWords.Digest(Jcs.Parse(Encoding.UTF8.GetBytes(words)));
        return (profile, Encoding.UTF8.GetBytes($$"""{"profile_sha256":"{{ProfileWords.Digest(profile)}}","words_sha256":"{{wordsSha}}","words":{{words}}}"""), wordsSha);
    }

    [Fact]
    public async Task French_words_are_drawn_and_their_language_signed()
    {
        var (profile, answer, wordsSha) = FrenchAnswer();
        var (read, why) = ProfileWords.Checked(En, answer, profile);
        Assert.Null(why);
        Assert.Equal(("fr", "Il peut envoyer des e-mails en votre nom."), (read!.Lang, read.Lines.Single().Text));
        Assert.Equal(wordsSha, read.WordsSha256);
        // The lang is inside what the digest covers: another language is words that don't match.
        var swapped = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(answer).Replace("\"lang\":\"fr\"", "\"lang\":\"de\""));
        Assert.Equal("KIFF's words don't match their check. Nothing can be approved.", ProfileWords.Checked(En, swapped, profile).Why);
        // A lang that isn't text isn't words.
        var (p2, notText, _) = FrenchAnswer("1");
        Assert.Equal(En.Get("connect.kiff_words_connection_could_not"), ProfileWords.Checked(En, notText, p2).Why);

        var calls = new Calls { Now = [Grant() with { Profile = profile }] };
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o?x=1"}"""));
        calls.Taps.Enqueue((200, """{"id": "grt_1", "status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", read, calls.Make()));
        Assert.Contains($$$"""tap win_az /v1/accounts/t_1/grants/grt_1/approve {"digest":"d1","kiff_profile":{"profile_sha256":"{{{read.ProfileSha256}}}","words_sha256":"{{{wordsSha}}}","words_lang":"fr"}}""", calls.Said);

        var keyed = new Calls { Now = [Grant() with { Profile = profile }] };
        keyed.Taps.Enqueue((200, """{"id": "grt_1", "status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.GiveKeyAsync(En, "t_1", "grt_1", "d1", read, "sk_x", keyed.Make()));
        Assert.Contains(keyed.Said, s => s.Contains($$$""","words_sha256":"{{{wordsSha}}}","words_lang":"fr"}}""", StringComparison.Ordinal));
    }

    [Fact]
    public async Task English_words_sign_no_language()
    {
        var profile = Jcs.Parse("""{"server":"gmail","ops":["send"]}"""u8.ToArray());
        var words = """{"v":"kiff.words.v2","lines":[{"op":"send","kind":"write","text":"It can send mail as you."}]}""";
        var wordsSha = ProfileWords.Digest(Jcs.Parse(Encoding.UTF8.GetBytes(words)));
        var answer = Encoding.UTF8.GetBytes($$"""{"profile_sha256":"{{ProfileWords.Digest(profile)}}","words_sha256":"{{wordsSha}}","words":{{words}}}""");
        var read = ProfileWords.Checked(En, answer, profile).Words!;
        Assert.Null(read.Lang);
        var calls = new Calls { Now = [Grant() with { Profile = profile }] };
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o?x=1"}"""));
        calls.Taps.Enqueue((200, """{"id": "grt_1", "status": "connected"}"""));
        await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", read, calls.Make());
        var approve = calls.Said.Single(s => s.Contains("/approve", StringComparison.Ordinal));
        Assert.EndsWith($$$"""{"digest":"d1","kiff_profile":{"profile_sha256":"{{{read.ProfileSha256}}}","words_sha256":"{{{wordsSha}}}"}}""", approve);
        Assert.DoesNotContain("words_lang", approve);
    }

    [Theory]
    [InlineData("fr", "fr", "/v1/profiles/words?v=2&lang=fr")]
    [InlineData("en", null, "/v1/profiles/words?v=2")]
    [InlineData("pt-BR", "pt-BR", "/v1/profiles/words?v=2&lang=pt-BR")]
    [InlineData("zh-Hant", "zh-Hant", "/v1/profiles/words?v=2&lang=zh-Hant")]
    [InlineData("sr-Latn", "sr-Latn", "/v1/profiles/words?v=2&lang=sr-Latn")]
    [InlineData("pt", "pt", "/v1/profiles/words?v=2&lang=pt")]
    [InlineData("xx", null, "/v1/profiles/words?v=2")]
    [InlineData(null, null, "/v1/profiles/words?v=2")]
    public void Words_are_asked_in_the_app_s_language_when_KIFF_writes_it(string? app, string? lang, string path)
    {
        Assert.Equal(lang, ProfileWords.AskedLang(app));
        Assert.Equal(path, ProfileWords.PathFor(ProfileWords.AskedLang(app)));
    }

    [Fact]
    public void Every_shipped_word_folder_but_English_is_a_language_KIFF_writes()
    {
        var folders = Directory.GetDirectories(SharedFiles.Strings).Select(Path.GetFileName).Where(f => f != "en").ToList();
        Assert.NotEmpty(folders);
        Assert.All(folders, f => Assert.Contains(f!, ProfileWords.KiffLanguages));
        Assert.DoesNotContain("en", ProfileWords.KiffLanguages);
    }

    [Fact]
    public void A_400_to_a_language_is_asked_again_in_English_and_nothing_else_is()
    {
        Assert.True(ProfileWords.AskAgainInEnglish(400, "fr"));
        Assert.False(ProfileWords.AskAgainInEnglish(400, null));
        Assert.False(ProfileWords.AskAgainInEnglish(200, "fr"));
        Assert.False(ProfileWords.AskAgainInEnglish(500, "fr"));
        Assert.False(ProfileWords.AskAgainInEnglish(401, "fr"));
        Assert.Equal("/v1/profiles/words?v=2", ProfileWords.PathFor(null));
    }

    [Fact]
    public void Which_taf_lists_the_tafs_that_need_it_and_the_start_names_its_grant()
    {
        IReadOnlyList<(string, string)> mine = [("t1", "Rae"), ("t2", "Ana"), ("t3", "Bo")];
        var list = ConnectAppsScreen.Read("""
            {"apps": [{"entry": "gmail", "title": "Gmail", "needed_by": [{"taf": "t2", "name": "Ana"}, {"taf": "t9", "name": "Gone"}, {"name": "no id"}]},
                      {"entry": "slack", "title": "Slack"}]}
            """);
        Assert.Equal([("t2", "Ana")], ConnectAppsScreen.ConnectableTafs(mine, list.Apps[0]));
        Assert.Equal(mine, ConnectAppsScreen.ConnectableTafs(mine, list.Apps[1]));
        // No taf of theirs needs it: none is offered, and Coach is asked.
        Assert.Empty(ConnectAppsScreen.ConnectableTafs([], list.Apps[0]));
        Assert.Equal("/v1/connect/apps/connector%3Acomposio%3Agmail", ConnectAppsScreen.StartPath("connector:composio:gmail").Replace(":", "%3A"));
        Assert.Equal("""{"taf":"t2"}""", Encoding.UTF8.GetString(ConnectAppsScreen.StartBody("t2")));
        // With the person's login at the vendor, only where the route says that its key goes with one.
        Assert.Equal("""{"taf":"t2","login":"ana@example.com"}""", Encoding.UTF8.GetString(ConnectAppsScreen.StartBody("t2", "ana@example.com")));
        Assert.Equal(("grt_1", false), ConnectAppsScreen.Started(System.Text.Json.JsonDocument.Parse("""{"grant": "grt_1"}""").RootElement));
        Assert.Equal(("grt_2", true), ConnectAppsScreen.Started(System.Text.Json.JsonDocument.Parse("""{"grant": {"id": "grt_2"}, "needs_key": true}""").RootElement));
        Assert.Null(ConnectAppsScreen.Started(System.Text.Json.JsonDocument.Parse("""{"grant": ""}""").RootElement));
    }

    [Fact]
    public async Task A_key_is_given_in_the_window_its_hash_signed_never_the_key()
    {
        var calls = new Calls();
        calls.Taps.Enqueue((200, """{"id": "grt_1", "status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.GiveKeyAsync(En, "t_1", "grt_1", "d1", null, "  sk_test_0123456789abcdef " + (char)10, calls.Make()));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("sk_test_0123456789abcdef"u8.ToArray())).ToLowerInvariant();
        Assert.Equal(["read window", "hello", $$"""key win_az /v1/accounts/t_1/grants/grt_1/key {"digest":"d1","key_sha256":"{{hash}}"} sk_test_0123456789abcdef"""], calls.Said);

        // Only as shown, and nothing without a key.
        var changed = new Calls { Now = [Grant(digest: "d2")] };
        Assert.Equal("d2", (await ConnectFlow.GiveKeyAsync(En, "t_1", "grt_1", "d1", null, "sk_x", changed.Make())).Changed!.Digest);
        Assert.Empty(changed.Said);
        var empty = new Calls();
        Assert.Equal(new ConnectResult(false), await ConnectFlow.GiveKeyAsync(En, "t_1", "grt_1", "d1", null, "  ", empty.Make()));
        Assert.Empty(empty.Said);
    }

    [Fact]
    public void A_key_sheet_reads_tafs_cloud_s_words_and_fills_only_the_last_4()
    {
        var sheet = KeySheet.Read(System.Text.Json.JsonDocument.Parse("""
            {"vendor": {"name": "Qonto", "host": "thirdparty.qonto.com"}, "title": "Connect Qonto with a key",
             "lines": [{"kind": "reads_only", "text": "It only reads."}, {"kind": "sealed", "text": "The key is sealed."}],
             "paste": {"button": "Paste the key", "what": "Your Qonto key", "pasted": "Key …{last4} pasted", "cleared": "Clipboard cleared", "next": "Tap Connect"},
             "details": {"title": "Details", "lines": [{"label": "Server", "value": "thirdparty.qonto.com"}]},
             "legal": {"text": "By connecting you accept {terms} and {privacy}.", "terms": {"words": "Qonto's terms", "url": "https://qonto.com/terms"}},
             "button": "Connect", "receipt": {"text": "{vendor} connected with …{last4}", "disconnect": "Disconnect"}}
            """).RootElement)!;
        Assert.Equal(("Qonto", "Connect", "Paste the key"), (sheet.Vendor, sheet.Button, sheet.PasteButton));
        Assert.Equal("Key …cdef pasted", sheet.Filled(sheet.Pasted, KeySheet.Last4("sk_test_0123456789abcdef")));
        Assert.Equal("Qonto connected with …cdef", sheet.Filled(sheet.Receipt!, "cdef"));
        Assert.Equal("", KeySheet.Last4("short_key"));
        Assert.Equal("By connecting you accept Qonto's terms and .", sheet.LegalWords);
        // "It only reads." only when every tool of the grant read is a read.
        var reads = Grant() with { Request = new GrantRequest("qonto", "a", [new GrantTool("list", ReadOnly: true)]) };
        var writes = Grant() with { Request = new GrantRequest("qonto", "a", [new GrantTool("list", ReadOnly: true), new GrantTool("pay")]) };
        Assert.True(sheet.SaysTrue(reads));
        Assert.False(sheet.SaysTrue(writes));
        Assert.False(sheet.SaysTrue(Grant()));
        Assert.Null(KeySheet.Read(System.Text.Json.JsonDocument.Parse("""{"vendor": {"name": "Q"}, "title": "t", "button": "b"}""").RootElement));
        Assert.Equal("/v1/connect/grants/grt_1/sheet", KeySheet.Path("grt_1"));
    }
    const string Enrol = "/v1/accounts/t_1/enrolment";

    [Fact]
    public async Task A_routine_call_is_signed_in_the_open_window_with_no_hello()
    {
        var calls = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null) };
        calls.Taps.Enqueue((200, """{"ok": true}"""));
        Assert.Equal((200, """{"ok": true}"""), await ConnectFlow.WindowedAsync(calls.Make(), Enrol, "{}"u8.ToArray()));
        Assert.Equal(["read window", "tap win_az /v1/accounts/t_1/enrolment {}"], calls.Said);
    }

    [Fact]
    public async Task With_no_window_open_one_hello_opens_it_then_the_call_is_signed_in_it()
    {
        var calls = new Calls();
        calls.Taps.Enqueue((200, "{}"));
        Assert.Equal(200, (await ConnectFlow.WindowedAsync(calls.Make(), Enrol, "{}"u8.ToArray())).Status);
        Assert.Equal(["read window", "hello", "tap win_az /v1/accounts/t_1/enrolment {}"], calls.Said);
        // A window ending in seconds, or one another key signs in, isn't used: Hello opens a fresh one.
        var ending = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddSeconds(5), true, "device", null) };
        ending.Taps.Enqueue((200, "{}"));
        await ConnectFlow.WindowedAsync(ending.Make(), Enrol, "{}"u8.ToArray());
        Assert.Contains("hello", ending.Said);
    }

    [Fact]
    public async Task A_window_that_ended_meanwhile_is_opened_again_once()
    {
        var calls = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null) };
        calls.Taps.Enqueue((403, """{"error": "window_required"}"""));
        calls.Taps.Enqueue((200, "{}"));
        Assert.Equal(200, (await ConnectFlow.WindowedAsync(calls.Make(), Enrol, "{}"u8.ToArray())).Status);
        Assert.Equal(["read window", "tap win_az /v1/accounts/t_1/enrolment {}", "hello", "tap win_bz /v1/accounts/t_1/enrolment {}"], calls.Said);
        // Ended twice: planque's answer is given back, not a third Hello.
        var twice = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null) };
        twice.Taps.Enqueue((403, """{"error": "window_required"}"""));
        twice.Taps.Enqueue((403, """{"error": "window_required"}"""));
        Assert.Equal(403, (await ConnectFlow.WindowedAsync(twice.Make(), Enrol, "{}"u8.ToArray())).Status);
        Assert.Single(twice.Said, "hello");
    }

    [Fact]
    public async Task Hello_closed_or_the_window_refused_sends_nothing()
    {
        var closed = new Calls { HelloClosed = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => ConnectFlow.WindowedAsync(closed.Make(), Enrol, "{}"u8.ToArray()));
        Assert.DoesNotContain(closed.Said, s => s.StartsWith("tap"));
        var refused = new Calls { Refused = "A security key approves each request on this PC" };
        var (status, body) = await ConnectFlow.WindowedAsync(refused.Make(), Enrol, "{}"u8.ToArray());
        Assert.Equal(403, status);
        Assert.Equal("A security key approves each request on this PC", Tafs.Core.Taf.CloudRead.Refused(En, status, body).Why);
        Assert.DoesNotContain(refused.Said, s => s.StartsWith("tap"));
    }

    const string Erase = "/v1/accounts/t_1";

    [Fact]
    public async Task The_account_erase_is_a_delete_signed_in_the_window()
    {
        var open = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null) };
        open.Taps.Enqueue((204, ""));
        Assert.Equal(204, (await ConnectFlow.WindowedDeleteAsync(open.Make(), Erase)).Status);
        Assert.Equal(["read window", "delete win_az /v1/accounts/t_1"], open.Said);
        // No window open: one Hello opens it.
        var none = new Calls();
        none.Taps.Enqueue((204, ""));
        Assert.Equal(204, (await ConnectFlow.WindowedDeleteAsync(none.Make(), Erase)).Status);
        Assert.Equal(["read window", "hello", "delete win_az /v1/accounts/t_1"], none.Said);
        // One that ended meanwhile is opened again, once.
        var ended = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null) };
        ended.Taps.Enqueue((403, """{"error": "window_required"}"""));
        ended.Taps.Enqueue((204, ""));
        Assert.Equal(204, (await ConnectFlow.WindowedDeleteAsync(ended.Make(), Erase)).Status);
        Assert.Equal(["read window", "delete win_az /v1/accounts/t_1", "hello", "delete win_bz /v1/accounts/t_1"], ended.Said);
        // Opened first, the erase sent later in it: nothing is deleted until Send.
        var later = new Calls();
        later.Taps.Enqueue((204, ""));
        var (send, refused) = await ConnectFlow.OpenDeleteAsync(later.Make(), Erase);
        Assert.Null(refused);
        Assert.Equal(["read window", "hello"], later.Said);
        Assert.Equal(204, (await send!()).Status);
        Assert.Equal(["read window", "hello", "delete win_az /v1/accounts/t_1"], later.Said);
    }

    [Fact]
    public async Task The_erase_with_Hello_closed_a_refused_window_or_no_windowed_delete_sends_nothing()
    {
        var closed = new Calls { HelloClosed = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => ConnectFlow.WindowedDeleteAsync(closed.Make(), Erase));
        Assert.DoesNotContain(closed.Said, s => s.StartsWith("delete"));
        var refused = new Calls { Refused = "A security key approves each request on this PC" };
        Assert.Equal(403, (await ConnectFlow.WindowedDeleteAsync(refused.Make(), Erase)).Status);
        Assert.DoesNotContain(refused.Said, s => s.StartsWith("delete"));
        // Opened first, sent later: Hello closed on the window sends nothing, and a refused one has no Send.
        var early = new Calls { HelloClosed = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => ConnectFlow.OpenDeleteAsync(early.Make(), Erase));
        Assert.DoesNotContain(early.Said, s => s.StartsWith("delete"));
        var shut = new Calls { Refused = "A security key approves each request on this PC" };
        Assert.Equal((null, "A security key approves each request on this PC"), await ConnectFlow.OpenDeleteAsync(shut.Make(), Erase));
        Assert.DoesNotContain(shut.Said, s => s.StartsWith("delete"));
        // The window ended before the erase, and KIFF refused to open it again: its words come back as Refused, nothing deleted.
        var again = new Calls { Read = new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(4), true, "device", null), Refused = "A security key approves each request on this PC" };
        again.Taps.Enqueue((403, """{"error": "window_required"}"""));
        var (resend, open) = await ConnectFlow.OpenDeleteAsync(again.Make(), Erase);
        Assert.Null(open);
        Assert.Equal((403, "", "A security key approves each request on this PC"), await resend!());
        Assert.Equal(["read window", "delete win_az /v1/accounts/t_1", "hello"], again.Said);
        // No windowed delete given: never an erase outside a window.
        var none = new Calls();
        await Assert.ThrowsAsync<OperationCanceledException>(() => ConnectFlow.WindowedDeleteAsync(none.Make() with { TapDelete = null }, Erase));
        Assert.Empty(none.Said);
    }
}
