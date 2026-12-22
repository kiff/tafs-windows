using System.Globalization;
using System.Text;
using System.Text.Json;
using Tafs.Core.Account;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Account;

/// <summary>
/// Settings → Buying's own check, against tafs's pinned <c>vectors/buying-profile.json</c>: each profile kept or refused with
/// tafs cloud's code, the hidden code points the same set, and every code a line in English.
/// </summary>
[Part("account")]
public class BuyingProfileTests
{
    static readonly JsonElement Vectors =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "buying-profile.json"))).RootElement;

    static readonly IReadOnlySet<string> Tafs = Vectors.GetProperty("tafs").EnumerateArray().Select(t => t.GetString()!).ToHashSet();

    public static IEnumerable<object[]> Profiles() =>
        Vectors.GetProperty("profiles").EnumerateArray().Select(p => new object[] { p.GetProperty("name").GetString()! });

    static JsonElement Case(string name) =>
        Vectors.GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("name").GetString() == name);

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Each_profile_is_kept_or_refused_with_tafs_cloud_s_code(string name)
    {
        var c = Case(name);
        var want = c.TryGetProperty("code", out var code) ? code.GetString() : null;
        Assert.Equal(want, BuyingProfile.Check(c.GetProperty("body"), c.GetProperty("company").GetBoolean(), Tafs));
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void A_kept_profile_reads_back_and_is_sent_as_it_was(string name)
    {
        var c = Case(name);
        if (c.TryGetProperty("code", out _)) return;
        var body = c.GetProperty("body");
        var profile = BuyingProfile.Whole(body)!;
        Assert.Null(profile.Check(c.GetProperty("company").GetBoolean(), Tafs));
        var sent = JsonDocument.Parse(profile.Body(7)).RootElement;
        Assert.Equal(7, sent.GetProperty("version").GetInt64());
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(body.GetRawText()), System.Text.Json.Nodes.JsonNode.Parse(sent.GetProperty("profile").GetRawText())), name);
    }

    [Fact]
    public void The_hidden_code_points_are_the_pinned_set()
    {
        var pinned = Vectors.GetProperty("hidden").EnumerateArray()
            .Select(r => (int.Parse(r[0].GetString()!, NumberStyles.HexNumber), int.Parse(r[1].GetString()!, NumberStyles.HexNumber)));
        Assert.Equal(pinned, BuyingProfile.Hidden);
        foreach (var (from, to) in BuyingProfile.Hidden)
        {
            Assert.True(BuyingProfile.HasHidden("a" + char.ConvertFromUtf32(from) + "b"));
            Assert.True(BuyingProfile.HasHidden(char.ConvertFromUtf32(to)));
        }
        Assert.False(BuyingProfile.HasHidden("Ana‍Lind‌"));
        Assert.False(BuyingProfile.HasHidden("😀 café"));
        Assert.False(BuyingProfile.HasHidden("\uD800"));
    }

    [Fact]
    public void The_kept_answer_and_the_stale_answer_read_the_same()
    {
        var none = KeptBuying.Of(JsonDocument.Parse("""{"buying":{"version":0}}""").RootElement)!;
        Assert.Null(none.Profile);
        Assert.False(none.NeedsNewer);
        Assert.Equal(0, none.Version);
        var c = Case(Vectors.GetProperty("profiles")[0].GetProperty("name").GetString()!);
        var stale = JsonDocument.Parse("""{"error":"changed","code":"stale","buying":{"profile":""" + c.GetProperty("body").GetRawText() + ""","version":3,"by":"u1","at":"2026-12-04T00:00:00Z"}}""").RootElement;
        Assert.Equal("stale", KeptBuying.Code(stale));
        var kept = KeptBuying.Of(stale)!;
        Assert.Equal(3, kept.Version);
        Assert.Equal("Ana Lind", kept.Profile!.BuyerName);
        Assert.Null(KeptBuying.Of(JsonDocument.Parse("""{"buying":{"version":-1}}""").RootElement));
    }

    /// <summary>A Save sends the whole profile, so one this app reads in part is never taken for the form, nor for an empty one.</summary>
    [Theory]
    [InlineData("an address with no postal code")]
    [InlineData("an invoice address with no postal code")]
    [InlineData("a documents place this app doesn't know")]
    [InlineData("a field this app doesn't know")]
    [InlineData("no buyer")]
    public void A_profile_not_read_whole_is_never_saved_over(string what)
    {
        const string address = """{"line1": "1 High St", "postal_code": "D01", "city": "Dublin", "country": "IE"}""";
        const string whole = $$$"""
            {"buyer": {"name": "Ana Lind", "email": "ana@example.com"}, "deliver_to": [{{{address}}}],
             "invoice": {"name": "Lind", "address": {{{address}}}}, "documents_to": {"kind": "files"}}
            """;
        static KeptBuying Kept(string profile) => KeptBuying.Of(JsonDocument.Parse($$$"""{"buying": {"profile": {{{profile}}}, "version": 3}}""").RootElement)!;
        Assert.False(Kept(whole).NeedsNewer);
        Assert.NotNull(Kept(whole).Profile);
        var bare = address.Replace("\"postal_code\": \"D01\", ", "");
        var other = Kept(what switch
        {
            "an address with no postal code" => whole.Replace($"[{address}]", $"[{address}, {bare}]"),
            "an invoice address with no postal code" => whole.Replace("\"address\": " + address, "\"address\": " + bare),
            "a documents place this app doesn't know" => whole.Replace("\"files\"", "\"post\""),
            "a field this app doesn't know" => whole.Replace("\"deliver_to\"", "\"leave_with\": \"a neighbour\", \"deliver_to\""),
            _ => """{"deliver_to": []}""",
        });
        Assert.True(other.NeedsNewer);
        Assert.Null(other.Profile);
    }

    [Fact]
    public void Each_code_has_its_line_once_the_words_are_pinned()
    {
        var w = WordBook.Load(SharedFiles.Strings, "en");
        if (!w.Has("buying.title")) return;
        var codes = Vectors.GetProperty("profiles").EnumerateArray()
            .Where(p => p.TryGetProperty("code", out _)).Select(p => p.GetProperty("code").GetString()!).Distinct();
        foreach (var code in codes.Append("hidden")) Assert.True(w.Has("buying.error." + code), code);
    }

    [Fact]
    public void The_places_contract_reads_whole_and_a_name_draws_without_hidden_code_points()
    {
        var places = BuyingPlaces.Of(global::Tafs.Core.Contracts.ContractFile.Answer(SharedFiles.Contract("buying-places.json")))!;
        Assert.Equal("/v1/me/buying/places", BuyingPlaces.Path);
        Assert.True(places.Company);
        Assert.Equal([("invoices", "Invoices"), ("orders", "Orders")], places.Tafs);
        Assert.Equal([("g_drive1", "Example Drive", "invoices"), ("g_books1", "books.example", "invoices")], places.Connections!);
        Assert.True(places.TafIds.SetEquals(["invoices", "orders"]));

        // Connections absent: tafs cloud couldn't read them, never an account with none; [] is none.
        var absent = BuyingPlaces.Of(JsonDocument.Parse("""{"places":{"company":false,"tafs":[]}}""").RootElement)!;
        Assert.Null(absent.Connections);
        Assert.False(absent.Company);
        var none = BuyingPlaces.Of(JsonDocument.Parse("""{"places":{"company":false,"tafs":[],"connections":[]}}""").RootElement)!;
        Assert.Empty(none.Connections!);
        Assert.Null(BuyingPlaces.Of(JsonDocument.Parse("""{"places":{"tafs":[]}}""").RootElement));

        // A name with a bidi override or a zero-width space draws without them.
        Assert.Equal("Drive", BuyingPlaces.Shown("Dr\u202Eive\u200B"));
        Assert.Equal("?", BuyingPlaces.Shown("\u200B"));
        Assert.Equal("caf\u00E9 \uD83D\uDE00", BuyingPlaces.Shown("caf\u00E9 \uD83D\uDE00"));
        // An entry without its grant, name or taf, or a second of the same grant, is left out.
        var odd = BuyingPlaces.Of(JsonDocument.Parse("""{"places":{"company":true,"tafs":[{"id":"a","name":"A"}],"connections":[{"grant":"g","name":"N","taf":"a"},{"grant":"g","name":"M","taf":"a"},{"name":"X","taf":"a"},{"grant":"h","taf":"a"}]}}""").RootElement)!;
        Assert.Equal([("g", "N", "a")], odd.Connections!);
    }

    /// <summary>
    /// A drive or accounting place sends the grant chosen; with the connections unread, the kept one, so a change elsewhere
    /// still saves; with them read, only one on the list.
    /// </summary>
    [Fact]
    public void A_kept_grant_is_sent_while_the_connections_are_unread()
    {
        var unread = new BuyingPlaces(true, [("a", "A")], null);
        var read = new BuyingPlaces(true, [("a", "A")], [("g_new", "Drive", "a")]);
        var none = new BuyingPlaces(true, [("a", "A")], []);
        var drive = new DocumentsPlace("drive", "g_kept", "Invoices");
        var books = new DocumentsPlace("accounting", "g_books");
        // The same kind, the list unread: the kept grant.
        Assert.Equal("g_kept", unread.GrantToSend("drive", null, drive));
        Assert.Equal("g_kept", unread.GrantToSend("drive", "", drive));
        Assert.Equal("g_books", unread.GrantToSend("accounting", null, books));
        // Another kind: none, never the accounting app's grant as a drive's.
        Assert.Equal("", unread.GrantToSend("drive", null, books));
        Assert.Equal("", unread.GrantToSend("accounting", null, drive));
        Assert.Equal("", unread.GrantToSend("drive", null, new DocumentsPlace("files")));
        Assert.Equal("", unread.GrantToSend("drive", null, null));
        // The list read: only what's chosen from it.
        Assert.Equal("g_new", read.GrantToSend("drive", "g_new", drive));
        Assert.Equal("", read.GrantToSend("drive", null, drive));
        Assert.Equal("", none.GrantToSend("drive", null, drive));
    }
}
