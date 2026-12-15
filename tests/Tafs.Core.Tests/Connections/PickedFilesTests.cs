using System.Text;
using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>
/// An app that reaches only the files the owner picks (Google Sheets with <c>drive.file</c>), as planque's docs/connections.md
/// "Picked files" and the iPhone's <c>PlanqueClient</c> and <c>AppModel.confirmSignIn</c>/<c>changePicked</c> have it: a grant's
/// <c>picked</c> and <c>picking</c>, the confirm that signs exactly the files picked for its sign-in, and a change of files.
/// </summary>
[Part("connections")]
public class PickedFilesTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    static string Grant(string more) =>
        $$$"""{"id":"g_01","status":"connected",{{{more}}}"text":"refunds may refund payments at mcp.stripe.com","digest":"{{{Tafs.Core.Tests.Kiff.JcsTests.Digest}}}","request":{{{Tafs.Core.Tests.Kiff.JcsTests.Request}}},"vendor":"Google Sheets","events":[]}""";

    static PlanqueGrant Read(string more) => PlanqueGrants.Read(Bytes($"{{\"grants\":[{Grant(more)}]}}"))![0];

    [Fact]
    public void The_files_a_grant_reaches_and_a_pick_waiting_are_read_leniently()
    {
        var g = Read("""
            "picked":[{"id":"f1","title":"Budget 2026"},{"id":"","title":"no id"},{"title":"none"},3,{"id":"f2"}],
            "picking":{"files":[{"id":"f3","title":"Q1"},{"id":"f4","title":"Q2"}],"by":"2026-12-15T14:30:00Z"},
            """);
        Assert.Equal([new PickedFile("f1", "Budget 2026"), new PickedFile("f2", "")], g.Picked);
        Assert.True(g.PicksFiles);
        Assert.Equal(["f3", "f4"], g.PickedForSignIn!.Select(f => f.Id));
        Assert.Null(g.PickedForChange);

        var change = Read("""
            "picked":[{"id":"f1","title":"Budget"}],"picking":{"files":[{"id":"f5","title":"Q3"}],"by":"x","change":true},
            """);
        Assert.Null(change.PickedForSignIn);
        Assert.Equal(["f5"], change.PickedForChange!.Select(f => f.Id));

        // Anything else is none, and never fails the grant's read.
        foreach (var odd in new[] { "\"picked\":\"f1\",", "\"picked\":null,", "\"picked\":{\"id\":\"f1\"},", "\"picking\":[],", "\"picking\":{\"files\":\"f1\"},",
            "\"picking\":{\"files\":[]},", "\"picking\":{\"files\":[{\"id\":\"f1\"}],\"change\":\"yes\"}," })
        {
            var o = Read(odd);
            Assert.Equal("g_01", o.Id);
            Assert.False(o.PicksFiles);
            Assert.Null(o.PickedForChange);
            Assert.Null(o.PickedForSignIn);
            Assert.Null(o.Picking);
        }
        // A grant with neither reaches what it always did.
        var plain = Read("");
        Assert.Null(plain.Picked);
        Assert.Null(plain.Picking);
        Assert.False(plain.PicksFiles);
        Assert.Null(plain.PickedForSignIn);
    }

    [Fact]
    public void A_title_is_drawn_without_direction_marks_and_the_id_stands_in_for_none()
    {
        Assert.Equal("Budget 2026", new PickedFile("f1", "\u202EBudget\u200F 2026 ").ShownTitle);
        Assert.Equal("f1", new PickedFile("f1", "\u202E\u2066 ").ShownTitle);
        Assert.Equal("f1", new PickedFile("f1", "").ShownTitle);
        Assert.Equal("Q1, f2, Q3", PlanqueGrant.ShownTitles([new("f1", "Q1"), new("f2", ""), new("f3", "Q3")]));
    }

    [Fact]
    public void The_confirm_carries_exactly_the_files_picked_and_none_when_there_are_none()
    {
        Assert.Equal("""{"confirm":"c_42","picked":["f3","f4"]}""", Encoding.UTF8.GetString(ApprovalWindow.ConfirmBody("c_42", ["f3", "f4"])));
        Assert.Equal("""{"confirm":"c_42"}""", Encoding.UTF8.GetString(ApprovalWindow.ConfirmBody("c_42", [])));
        Assert.Equal("""{"confirm":"c_42"}""", Encoding.UTF8.GetString(ApprovalWindow.ConfirmBody("c_42")));
    }

    [Fact]
    public void A_change_asks_for_planque_s_picker_then_signs_the_files_picked()
    {
        Assert.Equal("/v1/accounts/t_1/grants/g_1/picking", ApprovalWindow.PickingPath("t_1", "g_1"));
        Assert.Equal("{}", Encoding.UTF8.GetString(ApprovalWindow.PickingBody));
        Assert.Equal("/v1/accounts/t_1/grants/g_1/picked", ApprovalWindow.PickedPath("t_1", "g_1"));
        Assert.Equal("""{"picked":["f5","f6"]}""", Encoding.UTF8.GetString(ApprovalWindow.PickedBody(["f5", "f6"])));
        Assert.Equal("/v1/accounts/t_1/grants/g%2F1/picked", ApprovalWindow.PickedPath("t_1", "g/1"));
    }

    [Fact]
    public void Only_planque_s_own_picker_page_is_opened()
    {
        Uri? Link(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return ApprovalWindow.PickLink(doc.RootElement);
        }
        Assert.Equal("https://planque.kiff.dev/oauth/pick#k=abc", Link("""{"pick_url":"https://planque.kiff.dev/oauth/pick#k=abc","pick_by":"x"}""")!.ToString());
        foreach (var url in new[] {
            "https://planque.kiff.dev/oauth/pick?k=abc", "http://planque.kiff.dev/oauth/pick#k", "http://planque.kiff.dev:443/oauth/pick#k", "https://planque.kiff.dev:8443/oauth/pick#k",
            "https://evil.example/oauth/pick#k", "https://planque.kiff.dev.evil.example/oauth/pick#k", "https://planque.kiff.dev/oauth/pick/x#k",
            "https://planque.kiff.dev/oauth/picks#k", "https://user@planque.kiff.dev/oauth/pick#k", "tafs:pick", "/oauth/pick#k", "" })
            Assert.Null(Link($$"""{"pick_url":"{{url}}"}"""));
        Assert.Null(Link("""{"pick_url":3}"""));
        Assert.Null(Link("""{}"""));
        Assert.Null(Link("""[]"""));
    }

    // The flows, with the calls faked as ConnectFlowTests does.
    const string Win = "win_abcdefghijklmnopqrstuvwxyz";

    static PlanqueGrant G(string status = "pending", Picking? picking = null, IReadOnlyList<PickedFile>? picked = null) =>
        new("grt_1", status, "Google Sheets: read and write the sheets you pick", "d1", new GrantRequest("sheets", "rae-k3f9", []), [])
        { DigestMatches = true, VendorName = "Google Sheets", Picking = picking, Picked = picked };

    static readonly Picking ForSignIn = new([new("f3", "Q1 \u202Ebudget"), new("f4", "")], false);
    static readonly Picking ForChange = new([new("f5", "Q3")], true);

    sealed class Calls
    {
        public List<string> Said { get; } = [];
        public Queue<List<PlanqueGrant>> Reads { get; } = new();
        public Queue<(int, string)> Taps { get; } = new();
        public bool Signs { get; set; } = true;
        public bool WithSign { get; set; } = true;
        public bool Picked { get; set; } = true;

        public ConnectCalls Make() => new(
            () => Task.FromResult<IReadOnlyList<PlanqueGrant>?>(Reads.Count > 1 ? Reads.Dequeue() : Reads.Peek()),
            () => Task.FromResult<OpenWindow?>(null),
            () => { Said.Add("hello"); return Task.FromResult<(OpenWindow?, string?)>((new OpenWindow(Win, DateTimeOffset.UtcNow.AddMinutes(5), true, "device", null), null)); },
            (window, path, body) => { Said.Add($"tap {path} {Encoding.UTF8.GetString(body)}"); return Task.FromResult(Taps.Dequeue()); },
            (page, grant) => { Said.Add($"open {page}"); return Task.FromResult<string?>(Picked ? "c_42" : null); },
            () => true, e => e.Message)
        {
            SignPicked = WithSign ? words => { Said.Add($"sign: {words}"); return Task.FromResult(Signs); } : null,
        };
    }

    [Fact]
    public async Task A_sign_in_with_files_picked_signs_exactly_those_named_then_confirms_with_them()
    {
        var calls = new Calls();
        calls.Reads.Enqueue([G()]);
        calls.Reads.Enqueue([G(picking: ForSignIn)]);
        calls.Reads.Enqueue([G("connected", picked: ForSignIn.Files)]);
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
        Assert.Equal([
            "hello",
            """tap /v1/accounts/t_1/grants/grt_1/approve {"digest":"d1"}""",
            "open https://accounts.google.com/o",
            "sign: Let Google Sheets reach only: Q1 budget, f4",
            """tap /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_42","picked":["f3","f4"]}""",
        ], calls.Said);
    }

    [Fact]
    public async Task A_sign_of_the_files_refused_or_not_asked_confirms_nothing()
    {
        foreach (var (signs, withSign) in new[] { (false, true), (true, false) })
        {
            var calls = new Calls { Signs = signs, WithSign = withSign };
            calls.Reads.Enqueue([G()]);
            calls.Reads.Enqueue([G(picking: ForSignIn)]);
            calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
            Assert.Equal(new ConnectResult(false), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
            Assert.DoesNotContain(calls.Said, s => s.Contains("/confirm"));
        }
    }

    [Fact]
    public async Task Any_other_app_confirms_as_it_always_did_with_no_sign()
    {
        var calls = new Calls();
        calls.Reads.Enqueue([G()]);
        calls.Reads.Enqueue([G()]);
        calls.Reads.Enqueue([G("connected")]);
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        Assert.Equal(new ConnectResult(true), await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, calls.Make()));
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("sign:"));
        Assert.Contains("""tap /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_42"}""", calls.Said);
        // A change waiting on a grant isn't this sign-in's: nothing is signed with the confirm.
        var change = new Calls();
        change.Reads.Enqueue([G()]);
        change.Reads.Enqueue([G(picking: ForChange)]);
        change.Reads.Enqueue([G("connected")]);
        change.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        change.Taps.Enqueue((200, """{"status": "connected"}"""));
        await ConnectFlow.ApproveAsync(En, "t_1", "grt_1", "d1", null, change.Make());
        Assert.Contains("""tap /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_42"}""", change.Said);
    }

    static Tafs.Core.Coach.ApprovalPlanque Planque()
    {
        using var doc = JsonDocument.Parse("""{"digest":"d1"}""");
        return new("grt_1", "d1", doc.RootElement.Clone());
    }

    [Fact]
    public async Task Coach_s_connect_step_signs_the_files_picked_too()
    {
        var calls = new Calls();
        calls.Reads.Enqueue([G(picking: ForSignIn)]);
        calls.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        calls.Taps.Enqueue((200, """{"status": "connected"}"""));
        var came = await ConnectFlow.AskedAsync(En, "t_1", Planque(), Bytes("""{"digest":"d1"}"""), calls.Make());
        Assert.Equal("connected", came.Result);
        Assert.Contains("sign: Let Google Sheets reach only: Q1 budget, f4", calls.Said);
        Assert.Contains("""tap /v1/accounts/t_1/grants/grt_1/confirm {"confirm":"c_42","picked":["f3","f4"]}""", calls.Said);
        var refused = new Calls { Signs = false };
        refused.Reads.Enqueue([G(picking: ForSignIn)]);
        refused.Taps.Enqueue((200, """{"status": "approved", "sign_in_url": "https://accounts.google.com/o"}"""));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ConnectFlow.AskedAsync(En, "t_1", Planque(), Bytes("""{"digest":"d1"}"""), refused.Make()));
        Assert.DoesNotContain(refused.Said, s => s.Contains("/confirm"));
    }

    [Fact]
    public async Task A_change_opens_planque_s_picker_then_signs_exactly_the_files_picked()
    {
        var calls = new Calls();
        calls.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")])]);
        calls.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")], picking: ForChange)]);
        calls.Taps.Enqueue((200, """{"pick_url":"https://planque.kiff.dev/oauth/pick#k=abc","pick_by":"x"}"""));
        calls.Taps.Enqueue((200, """{"id":"grt_1","status":"connected"}"""));
        var picked = new List<string>();
        Assert.Null(await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", calls.Make(), link => { picked.Add(link.ToString()); return Task.FromResult(true); }));
        Assert.Equal(["https://planque.kiff.dev/oauth/pick#k=abc"], picked);
        Assert.Equal([
            "hello",
            """tap /v1/accounts/t_1/grants/grt_1/picking {}""",
            "sign: Let Google Sheets reach only: Q3",
            """tap /v1/accounts/t_1/grants/grt_1/picked {"picked":["f5"]}""",
        ], calls.Said);
    }

    [Fact]
    public async Task A_change_with_nothing_picked_or_a_link_elsewhere_changes_nothing()
    {
        // Nothing picked: the old files stay, and nothing is signed.
        var none = new Calls();
        none.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")])]);
        none.Taps.Enqueue((200, """{"pick_url":"https://planque.kiff.dev/oauth/pick#k=abc"}"""));
        Assert.Equal(En.Get("connect.picked.nothing_picked"), await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", none.Make(), _ => Task.FromResult(true)));
        Assert.DoesNotContain(none.Said, s => s.StartsWith("sign:") || s.Contains("/picked"));
        // A link anywhere but planque's own picker is never opened.
        var elsewhere = new Calls();
        elsewhere.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")])]);
        elsewhere.Taps.Enqueue((200, """{"pick_url":"https://evil.example/oauth/pick#k=abc"}"""));
        var opened = false;
        Assert.Equal(En.Get("connect.picked.not_opened"), await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", elsewhere.Make(), _ => { opened = true; return Task.FromResult(true); }));
        Assert.False(opened);
        // The page left without coming back, or the sign refused: nothing is signed or sent.
        var left = new Calls();
        left.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")], picking: ForChange)]);
        left.Taps.Enqueue((200, """{"pick_url":"https://planque.kiff.dev/oauth/pick#k=abc"}"""));
        Assert.Null(await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", left.Make(), _ => Task.FromResult(false)));
        Assert.DoesNotContain(left.Said, s => s.StartsWith("sign:") || s.Contains("/picked"));
        var refused = new Calls { Signs = false };
        refused.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")], picking: ForChange)]);
        refused.Taps.Enqueue((200, """{"pick_url":"https://planque.kiff.dev/oauth/pick#k=abc"}"""));
        Assert.Null(await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", refused.Make(), _ => Task.FromResult(true)));
        Assert.DoesNotContain(refused.Said, s => s.Contains("/picked"));
        // A grant that reaches no picked files has nothing to change.
        var plain = new Calls();
        plain.Reads.Enqueue([G("connected")]);
        Assert.Null(await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", plain.Make(), _ => Task.FromResult(true)));
        Assert.Empty(plain.Said);
        // Nor one not connected: no window, no tap.
        var pending = new Calls();
        pending.Reads.Enqueue([G("pending", picked: [new("f1", "Budget")])]);
        Assert.Null(await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", pending.Make(), _ => Task.FromResult(true)));
        Assert.Empty(pending.Said);
    }

    /// <summary>
    /// After the pick, only a pick made as a change is signed and sent: one still waiting for a sign-in (<c>picking</c> without
    /// <c>change</c>) says nothing was picked, and nothing is signed or sent.
    /// </summary>
    [Fact]
    public async Task A_pick_waiting_for_a_sign_in_is_never_sent_as_a_change()
    {
        var calls = new Calls();
        calls.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")])]);
        calls.Reads.Enqueue([G("connected", picked: [new("f1", "Budget")], picking: ForSignIn)]);
        calls.Taps.Enqueue((200, """{"pick_url":"https://planque.kiff.dev/oauth/pick#k=abc"}"""));
        Assert.Equal(En.Get("connect.picked.nothing_picked"), await ConnectFlow.ChangePickedAsync(En, "t_1", "grt_1", calls.Make(), _ => Task.FromResult(true)));
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("sign:") || s.Contains("/picked"));
        Assert.Equal(["hello", """tap /v1/accounts/t_1/grants/grt_1/picking {}"""], calls.Said);
    }

    static string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Replace("\r\n", "\n");

    static string Body(string code, string signature)
    {
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
    }

    /// <summary>
    /// The app: the files signed under a Windows Hello whose prompt is the words naming them (its own consent prompt, as Needs
    /// you's steps); Choose which files it reaches on a connected one's row and page, for whoever manages Cards; planque's page
    /// opened in the browser, Done once picked here, and its link never written anywhere.
    /// </summary>
    [Fact]
    public void The_app_names_the_files_in_windows_hello_and_offers_the_change_on_the_row()
    {
        var connect = App("MainWindow.Connect.cs");
        Assert.Contains("SignPicked = async words => await ConfirmStepAsync(words) == Tafs.Core.NeedsYou.StepConfirmed.Yes,", connect);
        Assert.Contains("(grantId, pick) => ConnectFlow.ChangePickedAsync(w, session.Tenant, grantId, calls, pick)", connect);
        var main = App("MainWindow.xaml.cs");
        Assert.Contains("UserConsentVerifierInterop.RequestVerificationForWindowAsync(App.WindowHandle, prompt)", Body(main, "static async Task<StepConfirmed> ConfirmStepAsync(string prompt)"));

        var page = App("AppConnectionsPage.xaml.cs");
        Assert.Contains("AddPicked(lines, g, 13);", Body(page, "UIElement Row(PlanqueGrant g, string? taf)"));
        Assert.Contains("AddPicked(lines, g, 14);", Body(page, "void ShowDetail(PlanqueGrant g)"));
        var added = Body(page, "void AddPicked(StackPanel lines, PlanqueGrant g, double size)");
        Assert.StartsWith("void AddPicked(StackPanel lines, PlanqueGrant g, double size)\n    {\n        if (!g.PicksFiles) return;", added);
        Assert.Contains("w.Get(\"connect.picked.reaches\", (\"files\", PlanqueGrant.ShownTitles(g.Picked!)))", added);
        var offered = added.IndexOf("if (!opening!.Calls.Manages || !g.Connected || opening.Connecting?.ChangePicked is null) return;", StringComparison.Ordinal);
        Assert.True(offered > added.IndexOf("lines.Children.Add(reaches);", StringComparison.Ordinal) && offered < added.IndexOf("new Button", StringComparison.Ordinal));
        Assert.Contains("change.Click += (_, _) => _ = ChangePickedAsync(g);", added);

        var change = Body(page, "async Task ChangePickedAsync(PlanqueGrant g)");
        Assert.Contains("if (!await Windows.System.Launcher.LaunchUriAsync(link)) return false;", change);
        Assert.Contains("return await picking.ShowAsync() == ContentDialogResult.Primary;", change);
        Assert.Contains("await AfterAsync(why, isError: why is not null);", change);
        // The link carries a one-use key: it's opened and nothing else.
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(change, "\\blink\\b").Count);
        foreach (var said in new[] { "Debug.", "Trace.", "Console.", "Log(", "note = " })
            Assert.DoesNotContain(said, change[change.IndexOf("async link =>", StringComparison.Ordinal)..]);
    }
}
