using System.Globalization;
using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Connections;

/// <summary>For how many tafs an app or a site needs its person to sign in, and tafs cloud's line that says so (<c>needs</c>).</summary>
public sealed record AppNeeds(int Count, string Words);

/// <summary>
/// One connection of an app as tafs cloud draws it (<c>connections</c>): the taf it's for, the account it works in, who keeps its sign-in,
/// where it stands in planque's words, the day it was made, and whether this person has to sign in (<c>needs_you</c>): tafs cloud says who,
/// and an app works it out from nothing.
/// </summary>
public sealed record AppConnection(string Grant, string TafId, string Taf)
{
    public string? Account { get; init; }
    public string? Holder { get; init; }
    public bool Key { get; init; }
    public string? Standing { get; init; }
    public DateOnly? Since { get; init; }
    public bool NeedsYou { get; init; }
    /// <summary>It's connected, by its <c>health.status</c>: its words are said in the colour of what works.</summary>
    public bool Works { get; init; }
}

/// <summary>A request for a connection that nobody finished (<c>unfinished</c>): the taf it was for, and planque's words for where it stands.</summary>
public sealed record UnfinishedRequest(string Grant, string TafId, string Taf, string? Words);

/// <summary>
/// A connection of the app that no taf of the account keeps, as tafs cloud names it (<c>others</c>): Coach's for a taf never made, or what's
/// left of an agent no taf keeps. Who asked for it, by planque's name, and where it stands, in tafs cloud's words.
/// </summary>
public sealed record OtherConnection(string Grant, string? UsedBy, string? Standing);

/// <summary>A taf on an app's page, over its own connections.</summary>
public sealed record AppPageTaf(string Id, string Name, IReadOnlyList<AppConnection> Connections);

/// <summary>
/// All that stands on an app's page: its tafs, what nobody finished, and after them the connections of removed tafs and of any that this PC
/// can't name. Each connection of the app that this PC read stands in one of them, once, so each can be ended.
/// </summary>
public sealed record AppPageRows(IReadOnlyList<AppPageTaf> Tafs, IReadOnlyList<UnfinishedRequest> Unfinished,
    IReadOnlyList<PlanqueGrant> Removed, IReadOnlyList<PlanqueGrant> Others);

/// <summary>An app's one line under its name, in the list and at the head of its page; <paramref name="NeedsYou"/>: somebody has to sign in.</summary>
public sealed record AppLine(string Words, bool NeedsYou);

/// <summary>How a connection is signed in from its row: not at all, at the vendor, by its key, or on the phone, which the row says in a line.</summary>
public enum RowSignIn { None, AtVendor, ByKey, OnThePhone }

/// <summary>
/// What a connection's row offers: signing in again, replacing a key that works, and ending it. <paramref name="Ending"/> is planque's own
/// action when it sent one, whose words name what stops.
/// </summary>
public sealed record RowActs(RowSignIn SignIn, bool ReplaceKey, bool Ends, GrantAction? Ending);

/// <summary>
/// An app's own page (tafs' docs/api.md, <c>GET /v1/connect/apps</c>): its tafs, each over its connections, in tafs cloud's order, which
/// has those that need their person first; and at the end what nobody finished.
/// </summary>
public static class AppPage
{
    /// <summary>
    /// Whether a row opens the app's own page, and not the way to connect it: it's theirs, signed out or not, somebody began it, or this PC
    /// holds a connection of it (a sign-in kept after its card was declined). So one signed out for several tafs opens them all, each with its
    /// own button, and starts none by a guess.
    /// </summary>
    public static bool Has(ConnectApp app, IReadOnlyList<PlanqueGrant> grants) => app.Yours || app.Unfinished.Count > 0 || AppConnections.Of(app, grants).Count > 0;

    /// <summary>
    /// The page's tafs. One that's approved and not signed in stands in both lists, for the apps from before <c>unfinished</c>: here it's
    /// under what isn't finished alone. A taf stands where its first connection does.
    /// </summary>
    public static IReadOnlyList<AppPageTaf> Tafs(ConnectApp app)
    {
        var unfinished = app.Unfinished.Select(u => u.Grant).ToHashSet(StringComparer.Ordinal);
        return (app.Connections ?? []).Where(c => !unfinished.Contains(c.Grant)).GroupBy(c => c.TafId, StringComparer.Ordinal)
            .Select(g => new AppPageTaf(g.Key, g.First().Taf, g.ToList())).ToList();
    }

    /// <summary>
    /// The page's rows: tafs cloud's own where it sent them, else worked out from planque's connections as this PC read them, with
    /// <paramref name="tafOf"/> naming the taf that each was made for. What tafs cloud left out isn't lost: it's among the removed or the others.
    /// </summary>
    public static AppPageRows Rows(ConnectApp app, IReadOnlyList<PlanqueGrant> read, Func<PlanqueGrant, string?> tafOf, IReadOnlyCollection<string> removedAgents)
    {
        var held = AppConnections.Of(app, read);
        if (app.Connections is null)
        {
            var named = held.Select(g => (Grant: g, Taf: tafOf(g))).Where(x => x.Taf is not null).ToList();
            app = app with
            {
                Connections = named.Where(x => !AppConnections.Cancellable(x.Grant)).OrderBy(x => x.Grant.NeedsReconnect ? 0 : 1)
                    .Select(x => ReadHere(app, x.Grant, x.Taf!)).ToList(),
                Unfinished = named.Where(x => AppConnections.Cancellable(x.Grant)).Select(x => new UnfinishedRequest(x.Grant.Id, x.Grant.Request.Agent, x.Taf!, x.Grant.Said)).ToList(),
            };
        }
        var shown = app.Connections!.Select(c => c.Grant).Concat(app.Unfinished.Select(u => u.Grant)).ToHashSet(StringComparer.Ordinal);
        var rest = held.Where(g => !shown.Contains(g.Id)).ToLookup(g => removedAgents.Contains(g.Request.Agent));
        return new(Tafs(app), app.Unfinished, rest[true].ToList(), rest[false].ToList());
    }

    /// <summary>
    /// A connection as this PC read it from planque, where tafs cloud sent none of it: the account, where it stands in planque's words, and
    /// whether it's signed out, so its row offers to sign in again as any other's does.
    /// </summary>
    public static AppConnection ReadHere(ConnectApp app, PlanqueGrant g, string taf) => new(g.Id, g.Request.Agent, taf)
    {
        Account = g.Account ?? g.Title, Holder = AppConnections.Holder(app, g.Id), Key = g.TakesKey,
        Standing = g.Health?.Words ?? g.Said, NeedsYou = g.NeedsReconnect, Works = g.Connected,
    };

    /// <summary>
    /// What the row says: who needs their person, in tafs cloud's words; else who uses it; else, for one that nobody has connected, how it
    /// connects, or tafs cloud's words where it has to be set up first. The row is the one thing to press, so it has no button and no status.
    /// </summary>
    public static AppLine RowLine(WordBook w, ConnectApp app) =>
        app.Needs is { } needs ? new(needs.Words, true)
        : app.NeedsReconnect ? new(w.Get("connect.sign_in_again"), true)
        : app.NeedsSetup ? new(app.SetupWords ?? "", false)
        : app.Yours && app.UsedBy is { Count: > 0 } names ? new(w.Get("connect.apps.used_by", ("tafs", Lists.And(w.Language, names))), false)
        : app.Connected ? new(w.Get("connect.status.connected"), false)
        : new(w.Get(app.TakesKey ? "connect.v2.key" : "connect.how.sign_in"), false);

    /// <summary>What stands under the app's name on its own page: who needs their person, else how many tafs use it, each counted once.</summary>
    public static AppLine Head(WordBook w, ConnectApp app) =>
        app.Needs is { } needs ? new(needs.Words, true) : Tafs(app).Count is > 0 and var n ? new(w.Count("connect.v2.used_by_count", n), false) : RowLine(w, app);

    /// <summary>How its tafs connect, said once at the page's end and not on every row: each way with who keeps it, in the order it's met.</summary>
    public static IReadOnlyList<string> Ways(WordBook w, ConnectApp app) => Tafs(app).SelectMany(t => t.Connections).Where(c => c.Holder is not null)
        .Select(c => w.Get(c.Key ? "connect.v2.key" : "connect.custom.sign_in") + " · " + c.Holder).Distinct().ToList();

    /// <summary>How wide a row is at the least for its buttons to stand at its end; narrower, they go under its words.</summary>
    public const double ButtonsBesideFrom = 560;

    /// <summary>The day a connection was made, as the app writes a short day in its person's language; none when tafs cloud sent none.</summary>
    public static string? Since(WordBook w, AppConnection c) =>
        c.Since is { } day ? w.Get("connect.v2.since", ("date", day.ToString("d MMM", Locale.Culture(w.Language)))) : null;

    /// <summary>
    /// What this person can do on a connection, <paramref name="held"/> being planque's own of the same grant as this PC read it. Signing in is
    /// offered where tafs cloud says that this person is needed, and nowhere else. Ending it is offered on every row, signed out or not:
    /// leaving an app never needs a sign-in. Nothing for somebody who doesn't manage the taf's Card, or on one that this PC didn't read.
    /// </summary>
    public static RowActs Acts(AppConnection c, PlanqueGrant? held, bool manages, bool signsInHere)
    {
        if (!manages || held is null || held.Id != c.Grant) return new(RowSignIn.None, false, false, null);
        var signIn = !c.NeedsYou ? RowSignIn.None : !signsInHere ? RowSignIn.OnThePhone : held.TakesKey ? RowSignIn.ByKey : RowSignIn.AtVendor;
        return new(signIn, held.TakesKey && !c.NeedsYou && signsInHere, true, AppConnections.KnownActions(held).FirstOrDefault(AppConnections.Removes));
    }

    /// <summary>An app's <c>needs</c>, or a site's; none without words: a number alone says nothing to a person.</summary>
    internal static AppNeeds? Needs(JsonElement of) =>
        Lenient.Field(of, "needs") is { ValueKind: JsonValueKind.Object } n && Shown(n, "words") is { } words && Lenient.Int(n, "n") is > 0 and var count
            ? new(count, words) : null;

    /// <summary>
    /// An app's <c>connections</c>, each read by itself: one with no grant or no taf is left out, never the app. None at all when tafs cloud
    /// sent no list, which it does without this PC's signed read: that isn't an app with no connection.
    /// </summary>
    internal static IReadOnlyList<AppConnection>? Connections(JsonElement app)
    {
        if (Lenient.Field(app, "connections") is not { ValueKind: JsonValueKind.Array } list) return null;
        var all = new List<AppConnection>();
        foreach (var c in list.EnumerateArray())
        {
            if (Named(c) is not { } of || all.Any(a => a.Grant == of.Grant)) continue;
            var route = Lenient.Field(c, "route") ?? default;
            all.Add(new(of.Grant, of.TafId, of.Taf)
            {
                Account = Shown(c, "account"), Holder = Shown(route, "holder_words"), Key = Lenient.Text(route, "how") == "key",
                Standing = Shown(Lenient.Field(c, "health") ?? default, "words"), NeedsYou = Lenient.Bool(c, "needs_you"),
                Works = Lenient.Text(Lenient.Field(c, "health") ?? default, "status") == "connected",
                Since = DateOnly.TryParseExact(Lenient.Text(c, "since"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null,
            });
        }
        return all;
    }

    /// <summary>tafs cloud's <c>others</c>, each read on its own and once by its grant: one that doesn't read is left out, never the rest.</summary>
    internal static IReadOnlyList<OtherConnection> Others(JsonElement app)
    {
        var all = new List<OtherConnection>();
        foreach (var o in Lenient.Array(app, "others"))
            if (Lenient.Text(o, "grant") is { Length: > 0 } grant && all.All(a => a.Grant != grant))
                all.Add(new(grant, Shown(o, "used_by"), Lenient.Field(o, "health") is { ValueKind: JsonValueKind.Object } h ? Shown(h, "words") : null));
        return all;
    }

    /// <summary>
    /// A connection no taf keeps, on its row: named by who asked for it and where it stands, as tafs cloud says them where it does
    /// (<see cref="OtherConnection"/>), else as this PC read it from planque, nameless.
    /// </summary>
    public static AppConnection Other(ConnectApp app, PlanqueGrant g) => app.Others.FirstOrDefault(o => o.Grant == g.Id) is { } said
        ? ReadHere(app, g, said.UsedBy ?? "") with { Standing = said.Standing ?? g.Health?.Words ?? g.Said }
        : ReadHere(app, g, "");

    internal static IReadOnlyList<UnfinishedRequest> Unfinished(JsonElement app)
    {
        var all = new List<UnfinishedRequest>();
        foreach (var u in Lenient.Array(app, "unfinished"))
            if (Named(u) is { } of && all.All(a => a.Grant != of.Grant)) all.Add(new(of.Grant, of.TafId, of.Taf, Shown(u, "words")));
        return all;
    }

    static (string Grant, string TafId, string Taf)? Named(JsonElement c)
    {
        var taf = Lenient.Field(c, "taf") ?? default;
        return Lenient.Text(c, "grant") is { Length: > 0 } grant && Lenient.Text(taf, "id") is { Length: > 0 } id && Shown(taf, "name") is { } name
            ? (grant, id, name) : null;
    }

    /// <summary>Served words as they're drawn: no direction characters, and none where they'd draw nothing.</summary>
    static string? Shown(JsonElement o, string name) =>
        Lenient.Field(o, name) is { } v && ServedWords.Text(v) is { } text && ServedWords.Shows(text) ? KiffHeld.Visible(text).Trim() : null;
}
