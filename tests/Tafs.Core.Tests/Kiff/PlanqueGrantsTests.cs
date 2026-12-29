using System.Text;
using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

/// <summary>planque's grants and their digests, as the iPad's PlanqueClient.grants, against the iPad's vectors, made with planque's Go code.</summary>
[Part("approvals")]
public class PlanqueGrantsTests
{
    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    const string V2Request = """{"v":"planque.grant.v1","grant":"g_02","tenant":"t_01","server":"https://mcp.qonto.com/mcp","agent":"books","tools":[{"tool":"list_invoices","read_only":true}],"asked_by":"setup-agent","created_at":"2026-11-11T16:00:00Z"}""";
    const string V2Text = "books pourra lire vos factures sur mcp.qonto.com";
    const string V2Digest = "f1ca3ab371ecf97a82d134204e4931ef39ea474b7cd6a3e233b36f97499fbb32";

    static string Grant(string id = "g_01", string digest = JcsTests.Digest, string more = "") =>
        $$$"""{"id":"{{{id}}}","status":"pending",{{{more}}}"text":"refunds may refund payments at mcp.stripe.com","digest":"{{{digest}}}","request":{{{JcsTests.Request}}},"audience":"https://planque.kiff.dev/mcp/t_01/{{{id}}}","vendor":"Stripe","events":[{"at":"2026-10-17T10:00:00.123456789Z","what":"asked by setup-agent"}]}""";

    static string V2Grant(string digest = V2Digest, string? lang = "fr", string text = V2Text, string version = "2") =>
        $$$"""{"id":"g_02","status":"pending","text":"{{{text}}}",{{{(lang is null ? "" : $"\"lang\":\"{lang}\",")}}}"digest_v":{{{version}}},"digest":"{{{digest}}}","request":{{{V2Request}}},"vendor":"Qonto","events":[]}""";

    static IReadOnlyList<PlanqueGrant> Listed(params string[] grants) => PlanqueGrants.Read(Bytes($"{{\"grants\":[{string.Join(',', grants)}]}}"))!;

    /// <summary>Attack: a connection made through the sign-in partner is named by the partner's own id, where a person reads its account.</summary>
    [Fact]
    public void An_account_is_never_the_sign_in_partners_id()
    {
        static string Bare(string more, string request = "") =>
            $$$"""{"id":"g_01","status":"connected",{{{more}}}"text":"t","digest":"d","request":{"server":"https://gmail.mcp","agent":"rae","tools":[]{{{request}}}},"vendor":"Gmail","events":[]}""";
        const string Partner = ",\"connector\":{\"provider\":\"composio\",\"toolkit\":\"gmail\"}";
        Assert.Equal("rae@shop.example", Listed(Bare("\"account\":\"ca_Nk01\",\"account_name\":\"rae@shop.example\",", Partner))[0].Account);
        Assert.Null(Listed(Bare("\"account\":\"ca_Nk01\",", Partner))[0].Account);
        Assert.Equal("acct_01", Listed(Bare("\"account\":\"acct_01\",\"account_name\":\"Other\","))[0].Account);
    }

    /// <summary>A sign-in opens by a tap only on planque's own <c>true</c>: left out, false or anything else, it's signed as ever.</summary>
    [Fact]
    public void A_sign_in_by_a_tap_is_planques_own_true_alone()
    {
        static string Bare(string more = "\"sign_in_tap\":true,", string request = "") =>
            $$$"""{"id":"g_01","status":"pending",{{{more}}}"text":"t","digest":"d","request":{"server":"https://gmail.mcp","agent":"rae","tools":[]{{{request}}}},"vendor":"Gmail","events":[]}""";
        Assert.True(Listed(Bare())[0].SignInTap);
        Assert.False(Listed(Bare(more: ""))[0].SignInTap);
        // It asks for more than the sign-in: a mark set wrongly opens nothing.
        Assert.False(Listed(Grant(more: "\"sign_in_tap\":true,"))[0].SignInTap);
        Assert.False(Listed(Bare(request: ",\"browser\":{}"))[0].SignInTap);
        Assert.False(Listed(Bare(more: "\"sign_in_tap\":true,\"setup_reads_ask\":{},"))[0].SignInTap);
        Assert.False((Listed(Bare())[0] with { Profile = new JcsValue.Text("p") }).SignInTap);
        foreach (var other in new[] { "false", "null", "\"true\"", "1", "{}" })
            Assert.False(Listed(Bare(more: $"\"sign_in_tap\":{other},"))[0].SignInTap);
    }

    [Fact]
    public void A_reask_of_setups_reads_is_read_leniently_and_never_fails_the_grant()
    {
        var g = Listed(Grant(more: "\"setup_reads_ask\":{\"tools\":[\"stripe_get_balance\",\"stripe_lookup\"],\"digest\":\"sha256:ab\",\"extra\":1},"))[0];
        Assert.Equal(["stripe_get_balance", "stripe_lookup"], g.SetupReadsAsk!.Tools);
        Assert.Equal("sha256:ab", g.SetupReadsAsk.Digest);
        foreach (var odd in new[] { "null", "\"sha256:ab\"", """{"tools":["a"]}""", """{"tools":["a"],"digest":" "}""", """{"tools":[],"digest":"sha256:ab"}""",
            """{"tools":["a",2],"digest":"sha256:ab"}""", """{"tools":"a","digest":"sha256:ab"}""", """{"tools":["a"],"digest":3}""" })
        {
            var read = Listed(Grant(more: $"\"setup_reads_ask\":{odd},"));
            Assert.Null(read[0].SetupReadsAsk);
            Assert.Equal("g_01", read[0].Id);
        }
        Assert.Null(Listed(Grant())[0].SetupReadsAsk);
    }

    [Fact]
    public void A_reask_waits_only_on_a_connected_grant_and_is_never_approved_on_this_pc()
    {
        const string ask = "\"setup_reads_ask\":{\"tools\":[\"stripe_get_balance\"],\"digest\":\"sha256:ask1\"},";
        var card = new Tafs.Core.Coach.CoachCard("approval", "c1") { Grant = "grt_1" };
        var connected = Listed(Grant(more: ask).Replace("\"status\":\"pending\"", "\"status\":\"connected\""))[0];
        Assert.Equal("sha256:ask1", Tafs.Core.Coach.ApprovalCard.Reask(card, connected)!.Digest);
        // Its approve takes the approval key, which this PC doesn't hold: no Approve here, whatever the session.
        Assert.False(Tafs.Core.Coach.ApprovalCard.ApprovedHere(card, connected));
        // Where Approve would be, it sends no one to another device, since none people have approves a re-ask yet: it can't
        // be approved here, and can be declined. In every language this PC ships, never the other-device line.
        foreach (var lang in new[] { "en", "de", "es", "fr", "it", "nl", "pl", "pt", "pt-BR" })
        {
            var w = Tafs.Core.Words.WordBook.Load(Tafs.Core.Tests.Strings.SharedFiles.Strings, lang);
            var gate = Tafs.Core.Coach.ApprovalCard.GateLine(w, card, connected);
            Assert.Equal(w.Get("approval.ask_cant_approve_here"), gate);
            Assert.NotEqual(w.Get("approval.device_can_not_approve_approve"), gate);
            Assert.False(string.IsNullOrWhiteSpace(gate));
        }
        // A card approving a taf's Card on the same grant isn't the re-ask, as on the phones: approved here as before.
        var tafCard = card with { Draft = "drf_refunds" };
        Assert.Null(Tafs.Core.Coach.ApprovalCard.Reask(tafCard, connected));
        Assert.True(Tafs.Core.Coach.ApprovalCard.ApprovedHere(tafCard, connected));
        // Every other card keeps the other-device line, since a phone approves those.
        var en = Tafs.Core.Words.WordBook.Load(Tafs.Core.Tests.Strings.SharedFiles.Strings, "en");
        Assert.Equal(en.Get("approval.device_can_not_approve_approve"), Tafs.Core.Coach.ApprovalCard.GateLine(en, tafCard, connected));
        Assert.Equal(en.Get("approval.device_can_not_approve_approve"), Tafs.Core.Coach.ApprovalCard.GateLine(en, card, null));
        // Pending, or connected with no re-ask: approved here as before.
        var pending = Listed(Grant(more: ask))[0];
        Assert.Null(Tafs.Core.Coach.ApprovalCard.Reask(card, pending));
        Assert.True(Tafs.Core.Coach.ApprovalCard.ApprovedHere(card, pending));
        var plain = Listed(Grant().Replace("\"status\":\"pending\"", "\"status\":\"connected\""))[0];
        Assert.True(Tafs.Core.Coach.ApprovalCard.ApprovedHere(card, plain));
        Assert.True(Tafs.Core.Coach.ApprovalCard.ApprovedHere(card, null));
        // A re-ask in a shape this PC can't read draws no kinds, and still fails closed: no Approve here.
        foreach (var bad in new[] { "{\"tools\":[\"\"],\"digest\":\"sha256:ask1\"}", "{\"tools\":[\"stripe_get_balance\"],\"digest\":\" \"}", "\"yes\"" })
        {
            var odd = Listed(Grant(more: $"\"setup_reads_ask\":{bad},").Replace("\"status\":\"pending\"", "\"status\":\"connected\""))[0];
            Assert.Null(Tafs.Core.Coach.ApprovalCard.Reask(card, odd));
            Assert.True(odd.Reasked, bad);
            Assert.False(Tafs.Core.Coach.ApprovalCard.ApprovedHere(card, odd), bad);
        }
        Assert.False(plain.Reasked);
    }

    /// <summary>The iPad's testEveryCallIsSignedAndTheDigestIsChecked: only a grant whose digest is its request's matches.</summary>
    [Fact]
    public void Each_grant_s_digest_is_checked()
    {
        var grants = Listed(Grant(), Grant("g_02", new string('0', 64)));

        Assert.Equal([true, false], grants.Select(g => g.DigestMatches));
        var g = grants[0];
        Assert.Equal(("Stripe", "asked by setup-agent", "refunds"), (g.Vendor, g.Events[0].What, g.Request.Agent));
        Assert.Equal(["refund_payment", "list_payments"], g.Request.Tools.Select(t => t.Action));
        Assert.Equal([null, true], g.Request.Tools.Select(t => t.ReadOnly));
    }

    /// <summary>
    /// The iPad's v2 tests: with digest_v 2 the digest covers the words and their language too; a changed word, another
    /// language, an unknown version or a v1 digest under the v2 marker never matches, and a v1 grant beside it still does.
    /// </summary>
    [Fact]
    public void A_v2_digest_covers_the_words_and_their_language()
    {
        var covered = PlanqueGrants.DigestCovers(Jcs.Parse(Bytes(V2Grant())))!;
        Assert.Equal("""{"lang":"fr","request":{"agent":"books","asked_by":"setup-agent","created_at":"2026-11-11T16:00:00Z","grant":"g_02","server":"https://mcp.qonto.com/mcp","tenant":"t_01","tools":[{"read_only":true,"tool":"list_invoices"}],"v":"planque.grant.v1"},"text":"books pourra lire vos factures sur mcp.qonto.com"}""",
            Encoding.UTF8.GetString(Jcs.Canonical(covered)));
        Assert.Equal(Jcs.Parse(Bytes(JcsTests.Request)), PlanqueGrants.DigestCovers(Jcs.Parse(Bytes($$"""{"id":"g_01","request":{{JcsTests.Request}}}"""))));
        Assert.Null(PlanqueGrants.DigestCovers(Jcs.Parse(Bytes(V2Grant(version: "3")))));
        Assert.Null(PlanqueGrants.DigestCovers(Jcs.Parse(Bytes(V2Grant(lang: null)))));

        Assert.Equal([true, true], Listed(Grant(), V2Grant()).Select(g => g.DigestMatches));
        Assert.Equal([true, false], Listed(Grant(), V2Grant(text: "books pourra lire et payer vos factures sur mcp.qonto.com")).Select(g => g.DigestMatches));
        Assert.Equal([true, false], Listed(Grant(), V2Grant(lang: "en")).Select(g => g.DigestMatches));
        Assert.Equal([true, false], Listed(Grant(), V2Grant(digest: "adcf390e1971e767d02d3ca528a4156047bf6de4648b720f91b75b07bd6050b6")).Select(g => g.DigestMatches));
    }

    /// <summary>
    /// A draft names a connection by its request's digest alone, one for every reader, while the list gives a digest over the
    /// words in the reader's language: listed in either language, or with no words covered, it's the same connection.
    /// </summary>
    [Fact]
    public void A_draft_s_connection_is_the_same_in_every_language_the_grant_is_listed_in()
    {
        const string request = "adcf390e1971e767d02d3ca528a4156047bf6de4648b720f91b75b07bd6050b6";
        static string Digested(string lang, string text)
        {
            var covered = PlanqueGrants.DigestCovers(Jcs.Parse(Bytes(V2Grant(lang: lang, text: text))))!;
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Jcs.Canonical(covered))).ToLowerInvariant();
        }
        const string english = "books will be able to read your invoices on mcp.qonto.com";
        var french = Listed(V2Grant())[0];
        var inEnglish = Listed(V2Grant(Digested("en", english), "en", english))[0];
        var noWords = Listed(V2Grant(request, null).Replace("\"digest_v\":2,", ""))[0];
        Assert.NotEqual(french.Digest, inEnglish.Digest);

        static Tafs.Core.Approvals.AgentDraft Naming(string digest) => Tafs.Core.Approvals.KiffDrafts.Read(System.Text.Json.JsonDocument.Parse(
            $$"""{"id": "d_01", "agent_id": "agt_1", "status": "draft", "version": "v3", "cards": [{"id": "c1", "lines": ["Read invoices"]}], "connections": [{"grant": "g_02", "digest": "{{digest}}", "app": "Qonto"}]}""").RootElement)!;
        foreach (var grant in new[] { french, inEnglish, noWords })
        {
            Assert.True(grant.DigestMatches);
            Assert.Equal(request, grant.RequestDigest);
            Assert.True(Naming(request).Connects(grant));
            Assert.False(Naming(new string('0', 64)).Connects(grant));
        }
        // The words' digest is never the draft's, and another request under the same id is another connection.
        Assert.False(Naming(V2Digest).Connects(french));
        Assert.False(Naming(request).Connects(Listed(V2Grant().Replace("list_invoices", "pay_invoices"))[0]));
        // A request JCS refuses has no digest, so no draft connects it.
        Assert.Null(Listed(V2Grant().Replace("\"v\":", "\"n\":9007199254740993,\"v\":"))[0].RequestDigest);
    }

    /// <summary>
    /// Each grant is checked against its own bytes, by its place in the list: a second entry with the same id, asking for
    /// another request under the first's digest, never reads as matching. A repeated id fails the read.
    /// </summary>
    [Fact]
    public void A_repeated_id_never_lends_its_digest()
    {
        var other = JcsTests.Request.Replace("\"agent\":\"refunds\"", "\"agent\":\"payouts\"");
        var second = Grant().Replace(JcsTests.Request, other);
        Assert.NotEqual(Grant(), second);

        Assert.Null(PlanqueGrants.Read(Bytes($"{{\"grants\":[{Grant()},{second}]}}")));
        Assert.Equal([true, false], Listed(Grant(), Grant("g_02").Replace(JcsTests.Request, other)).Select(g => g.DigestMatches));
    }

    /// <summary>A request JCS refuses (an integer beyond 2^53 - 1) is read, and never matches.</summary>
    [Fact]
    public void A_request_JCS_refuses_never_matches() =>
        Assert.Equal([false], Listed(Grant().Replace("\"v\":", "\"n\":9007199254740993,\"v\":")).Select(g => g.DigestMatches));

    /// <summary>As the iPad's decoder: a grant it can't read fails the read; health and actions are read leniently.</summary>
    [Fact]
    public void A_grant_is_read_as_the_iPad_reads_it()
    {
        var g = Listed(Grant(more: """ "signed_in":true,"held_until":"2026-10-18T17:05:00.123456789Z","terms":["a (b)"],"health":{"state":"working","ok":true,"words":" Works "},"actions":[{"id":"remove","words":"Remove","how":"delete"},7],"profile_ignored":1, """))[0];
        Assert.True(g.SignedIn);
        Assert.Equal("2026-10-18T17:05:00.123456789Z", g.HeldUntil);
        Assert.Equal(["a (b)"], g.Terms!);
        Assert.Equal(new GrantHealth("working", true, "Works"), g.Health);
        Assert.Equal([new GrantAction("remove", "Remove", "delete", null), new GrantAction("", "", "", null)], g.Actions!);
        Assert.Equal(new GrantHealth("", false, ""), Listed(Grant(more: "\"health\":\"x\","))[0].Health);

        Assert.Null(PlanqueGrants.Read(Bytes($$"""{"grants":[{{Grant()}},{"id":"g_02","status":"pending"}]}""")));
        Assert.Null(PlanqueGrants.Read(Bytes($$"""{"grants":[{{Grant(more: "\"actions\":{},")}}]}""")));
        Assert.Null(PlanqueGrants.Read(Bytes($$"""{"grants":[{{Grant(more: "\"signed_in\":\"yes\",")}}]}""")));
        Assert.Null(PlanqueGrants.Read(Bytes("""{"grants":[{"id":"g","status":"s","text":"t","digest":"d","request":{"server":"s","agent":"a","tools":[{"name":"n"}]},"events":[]}]}""")));
        Assert.Null(PlanqueGrants.Read(Bytes("not json")));
        Assert.Empty(PlanqueGrants.Read(Bytes("""{"grants":[]}"""))!);
    }

    /// <summary>How planque signs a connection in again (the iPad's <c>reconnect</c>), and a provider's connection, which it can't in place.</summary>
    [Fact]
    public void Reconnect_fresh_and_a_provider_s_connection_are_read_as_the_iPad_reads_them()
    {
        var fresh = Listed(Grant(more: "\"reconnect\":\"fresh\","))[0];
        Assert.Equal("fresh", fresh.Reconnect);
        Assert.True(fresh.ReconnectsFresh);
        Assert.False(Listed(Grant(more: "\"reconnect\":\"same\","))[0].ReconnectsFresh);
        Assert.False(Listed(Grant())[0].ReconnectsFresh);
        // Not words: the grant isn't read, as any optional field.
        Assert.Null(PlanqueGrants.Read(Bytes($$"""{"grants":[{{Grant(more: "\"reconnect\":1,")}}]}""")));
        var request = new GrantRequest("gmail", "rae", [], "composio", "gmail", HasConnector: true);
        PlanqueGrant With(string status, GrantRequest r) => new("g", status, "t", "d", r, []);
        Assert.True(With("connected", request).SignsInThroughProvider);
        Assert.False(With("needs_reconnect", request).SignsInThroughProvider);
        Assert.False(With("connected", request with { Kind = "api_key" }).SignsInThroughProvider);
        Assert.False(With("connected", request with { HasConnector = false }).SignsInThroughProvider);
    }

    /// <summary>planque's calls go to planque's exact host only, and KIFF's token never goes there.</summary>
    [Theory]
    [InlineData("https://planque.kiff.dev/v1/accounts/t/grants", true)]
    [InlineData("https://PLANQUE.kiff.dev/v1", true)]
    [InlineData("http://planque.kiff.dev/v1", false)]
    [InlineData("https://planque.kiff.dev:8443/v1", false)]
    [InlineData("https://x@planque.kiff.dev/v1", false)]
    [InlineData("https://evil.planque.kiff.dev/v1", false)]
    [InlineData("https://api.kiff.dev/v1", false)]
    public void Planque_s_calls_go_to_planque_only(string url, bool planque)
    {
        Assert.Equal(planque, PlanqueProof.IsPlanque(new Uri(url)));
        Assert.False(KeptSessions.MaySendTo(new Uri("https://planque.kiff.dev/v1"), new Uri("https://api.kiff.dev")));
    }
}
