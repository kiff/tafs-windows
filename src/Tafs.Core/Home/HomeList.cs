using System.Globalization;
using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Home;

/// <summary>
/// One taf as Home lists it: its state (tafs cloud's word), what it's doing now in the app's words, the line that says what
/// went wrong when it needs looking at (<paramref name="Attention"/>), its Cards, how
/// many of its calls wait, and when it last changed.
/// </summary>
/// <summary>
/// When it starts and where its results go, as Home sends them: its next run (in tafs cloud's words when it sends them),
/// whether it works from its chat alone, and tafs' own places it delivers to (none when Home doesn't say).
/// </summary>
public sealed record TafStarts(DateTimeOffset? NextRun, string? NextRunWords, bool Unscheduled, IReadOnlyList<string>? Results);

public sealed record HomeTaf(string Id, string Name, int Colour, string State, string Now, string? Attention,
    IReadOnlyList<TafCard> Cards, int Waiting, DateTimeOffset? LastRun, DateTimeOffset? LastChange, string Job = "", string? Agent = null,
    bool Revoked = false, IReadOnlyList<string>? LabelIds = null, IReadOnlyList<string>? CardIdList = null, TafStarts? Starts = null,
    Tafs.Core.Taf.TafHealth? Health = null, Tafs.Core.Taf.OpenTrial? Trial = null, bool? RelevantNow = null,
    string? TimeZoneWords = null, string? ScheduleTimeZoneWords = null, IReadOnlyList<string>? Draws = null, Tafs.Core.NeedsYou.HeldReply? Reply = null,
    bool Issued = true, bool WorkAttention = false, bool MayAsk = false)
{
    /// <summary>
    /// The actions its live Card draws on (<c>card.tools</c> and each of <c>card.rules</c>' action), as the iPad's
    /// <c>card.rules</c> and <c>tools</c>: what a connection's tools are checked against (<c>AppConnections.AlsoStops</c>).
    /// </summary>
    public IReadOnlyList<string> CardDraws => Draws ?? [];

    /// <summary>What came of its job the last time it ran; none where Home couldn't read it, or doesn't carry it.</summary>
    public LastResult? Result { get; init; }

    /// <summary>What of its row tafs cloud couldn't read: its state, or its doors.</summary>
    public HomeUnread Unread { get; init; } = HomeUnread.None;

    /// <summary>Whether Home says that it waits for its person.</summary>
    public bool Waits => Waiting > 0 || State == "waiting";

    /// <summary>Its Cards' ids in KIFF (<c>card.ids</c>), revoked before it's removed for good; none without.</summary>
    public IReadOnlyList<string> CardIds => CardIdList ?? [];

    /// <summary>Its labels' ids, as Home sends them (<c>labels: [id]</c>); none without.</summary>
    public IReadOnlyList<string> Labels => LabelIds ?? [];

    /// <summary>The state its page's head says: tafs cloud's word, Ready for an idle taf, Stopped for one it doesn't know.</summary>
    public string StateKey => State switch
    {
        "working" or "waiting" or "paused" or "halted" => State,
        "idle" => "ready",
        _ => "stopped",
    };
}

/// <summary>
/// Home's answer: the tafs, its headline ("2 tafs working."), counted by tafs cloud, never here, the account's labels
/// (none when no taf is labelled), the tafs whose setup stopped partway, and the longest message tafs cloud takes
/// (<c>limits.text</c>), none when it doesn't say.
/// </summary>
public sealed record HomeAnswer(IReadOnlyList<HomeTaf> Tafs, string? Headline, HomeLabels? LabelList = null,
    IReadOnlyList<SettingUp>? SettingUpList = null, int? MessageLimit = null)
{
    public HomeLabels Labels => LabelList ?? HomeLabels.None;

    /// <summary>The tafs being set up, listed among the tafs; none from a tafs cloud from before them.</summary>
    public IReadOnlyList<SettingUp> SettingUp => SettingUpList ?? [];
}

/// <summary>"Finish setting up", as the iPad's <c>HomeTaf.Finish</c>: the Coach chat where it stopped, and tafs cloud's words for it.</summary>
public sealed record SetupFinish(string Taf, string Session, string Words);

/// <summary>Discard's words, tafs cloud's, as the iPad's <c>SettingUp.Discard</c>: the button, and its confirmation.</summary>
public sealed record DiscardWords(string Button, string Title, string Text, string Yes, string No);

/// <summary>
/// A taf whose setup stopped partway (<c>setting_up</c>, kiff/tafs <c>docs/tafs.md</c>), as the iPad's <c>SettingUp</c>: the
/// name Coach gave it, its agent and colour; for the person whose Coach chat it was, the chat that finishes it, and Discard
/// with the Cards to revoke first.
/// </summary>
public sealed record SettingUp(string Name, string? Agent, int Colour, SetupFinish? Finish, DiscardWords? Discard, IReadOnlyList<string> Cards)
{
    /// <summary>Its row's line: where its setup stopped, in tafs cloud's words; being set up in someone else's chat, none.</summary>
    public string? Line => Finish?.Words;

    /// <summary>
    /// Whether its row finishes it, as the iPad's <c>canFinishSetup</c>: only Coach's own chat, for someone who may use Coach.
    /// Otherwise the row opens nothing.
    /// </summary>
    public bool Finishes(string? coach, bool mayUseCoach) => mayUseCoach && coach is not null && Finish?.Taf == coach;
}

/// <summary>
/// The app's list of tafs: <c>GET /v1/home</c> on tafs cloud (contracts/home.json), as the iPad's KIFFMapping.taf. It
/// fills the Overview, Your tafs and a taf's head. What can't be read reads as none, never the whole answer.
/// </summary>
public static class HomeList
{
    public static readonly Uri Api = Kiff.KeptSessions.TafsCloud;
    /// <summary>Home, with what this app draws beyond the first apps: the apps that signed a taf out, and the questions that ran out.</summary>
    public const string Path = "/v1/home?can=reconnect,ran_out";

    /// <summary>The tafs in tafs cloud's order; one without an id or a name is left out.</summary>
    public static HomeAnswer Read(WordBook w, JsonElement answer, TimeZoneInfo zone, DateTimeOffset? now = null) => new(
        Lenient.Array(answer, "tafs").Where(t => Lenient.Text(t, "id") is not null && Lenient.Text(t, "name") is not null)
            .Select(t => Taf(w, t, zone, now ?? DateTimeOffset.Now)).ToList(),
        Lenient.Field(answer, "headline") is { } h && Lenient.Text(h, "words") is { Length: > 0 } words ? words : null,
        LabelChips.Read(answer),
        Lenient.Field(answer, "setting_up") is { ValueKind: JsonValueKind.Array } half ? SettingUps(half) : null,
        Lenient.Field(answer, "limits") is { } limits && Lenient.Int(limits, "text") is { } longest and > 0 ? longest : null);

    /// <summary>
    /// The tafs being set up, as the iPad reads them: one with no name is left out; a finish or Discard it can't draw (no
    /// chat or words; no button or yes) is none. Its Cards are plain ids or <c>{id}</c> each.
    /// </summary>
    static List<SettingUp> SettingUps(JsonElement half) =>
        half.EnumerateArray().Select(s =>
        {
            string T(JsonElement o, string n) => Lenient.Text(o, n)?.Trim() ?? "";
            var f = Lenient.Field(s, "finish") ?? default;
            var finish = new SetupFinish(T(f, "taf"), T(f, "session"), T(f, "words"));
            var discard = Lenient.Field(s, "discard") ?? default;
            var d = Lenient.Field(discard, "words") ?? default;
            var words = new DiscardWords(T(d, "button"), T(d, "title"), T(d, "text"), T(d, "yes"), T(d, "no"));
            var cards = Lenient.Array(discard, "cards").Select(c => c.ValueKind == JsonValueKind.String ? c.GetString() : Lenient.Text(c, "id"))
                .OfType<string>().ToList();
            return new SettingUp(T(s, "name"), Lenient.Text(s, "kiff_agent") is { Length: > 0 } agent ? agent : null, Lenient.Int(s, "color") ?? 0,
                finish is { Taf.Length: > 0, Session.Length: > 0, Words.Length: > 0 } ? finish : null,
                words is { Button.Length: > 0, Yes.Length: > 0 } ? words : null, cards);
        }).Where(s => s.Name.Length > 0).ToList();

    /// <summary>
    /// Whether KIFF lists any Card for the taf at all, revoked or ended included (tafs cloud's <c>card.issued</c>): only
    /// <c>false</c> says it never had one. Left out, by a tafs cloud before it, it's issued, as before.
    /// </summary>
    static bool Issued(JsonElement card) => Lenient.Field(card, "issued") is not { ValueKind: JsonValueKind.False };

    static HomeTaf Taf(WordBook w, JsonElement t, TimeZoneInfo zone, DateTimeOffset now)
    {
        var state = Lenient.Text(t, "state") ?? "";
        var health = Lenient.Field(t, "health") ?? default;
        return new(Lenient.Text(t, "id")!, Lenient.Text(t, "name")!, Lenient.Int(t, "color") ?? 0, state, Now(w, t, state, zone, now),
            Attention(t, Lenient.Text(health, "level") is not null and not "healthy" && Lenient.Array(health, "lines").Any()),
            // A taf that never had a Card (card.issued false) has none to draw, as the phone's.
            Lenient.Field(t, "card") is { } card && Issued(card) ? TafCards.Shown(w, card, Lenient.Text(t, "name")!) : [],
            Lenient.Int(t, "waiting") ?? 0, Lenient.At(t, "last_run"), Lenient.At(t, "last_change"),
            // Its job as Coach said it, else as the iPad's: an agent tafs doesn't run is described by its Cards.
            Lenient.Text(t, "job_summary") ?? w.Count("taf.works_under_cards", (Lenient.Field(t, "card") is { } c ? Lenient.Array(c, "ids").Count() : 0)), Lenient.Text(t, "kiff_agent"),
            // Its Card revoked, as the iPad's card.revoked (!card.active): every Card on its page reads Revoked and fades. Only an
            // issued one: a taf that never had a Card isn't revoked.
            Revoked: Lenient.Field(t, "card") is { } held && Issued(held) && Lenient.Field(held, "active") is { ValueKind: JsonValueKind.False },
            // Whether it ever had a Card: one that never did draws on nothing, wherever its rules say it would.
            Issued: Lenient.Field(t, "card") is not { } issued || Issued(issued),
            LabelIds: LabelChips.Ids(t),
            CardIdList: Lenient.Field(t, "card") is { } ids ? Lenient.Array(ids, "ids").Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).ToList() : null,
            Starts: new TafStarts(Lenient.At(t, "next_run"), Lenient.Text(t, "next_run_words"), Lenient.Bool(t, "unscheduled"),
                Lenient.Field(t, "results") is { ValueKind: JsonValueKind.Array } r ? r.EnumerateArray().Select(Tafs.Core.Taf.ResultPlaces.Of).OfType<string>().ToList() : null),
            Health: Tafs.Core.Taf.TafHealth.Read(Lenient.Field(t, "health")),
            // Its open trial, its own entry under it in the sidebar, as the iPad's tafLinks.
            Trial: Lenient.Field(t, "trial") is { } trial ? Tafs.Core.Taf.TafTrials.Trial(trial) : null,
            // Whether it belongs in the sidebar now, on tafs cloud's clock (relevant_now); none from a tafs cloud before it.
            RelevantNow: Lenient.Field(t, "relevant_now") is { ValueKind: JsonValueKind.True or JsonValueKind.False } relevant ? relevant.GetBoolean() : null,
            // Whether this person may send in its chat, tafs cloud's one answer (may_ask, KIFF's use, which a message there is held
            // to): Coach's ask_taf hands into it only then. None, from a tafs cloud before it, hands into none.
            MayAsk: Lenient.Field(t, "may_ask") is { ValueKind: JsonValueKind.True },
            // Whose clock its times are in ("Times in Europe/Paris"), and, only when its schedule runs on another, what to
            // do about it: tafs cloud's words, as the iPad's Card tab draws them.
            TimeZoneWords: Lenient.Text(t, "time_zone_words")?.Trim() is { Length: > 0 } zoneWords ? zoneWords : null,
            ScheduleTimeZoneWords: Lenient.Text(t, "schedule_time_zone_words")?.Trim() is { Length: > 0 } other ? other : null,
            // What its Card draws on, read leniently: its tools, and its rules' actions.
            Draws: Lenient.Field(t, "card") is { } drawn
                ? Lenient.Array(drawn, "tools").Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)
                    .Concat(Lenient.Array(drawn, "rules").Select(r => Lenient.Text(r, "action")).OfType<string>())
                    .Where(a => a.Length > 0).Distinct().ToList()
                : null,
            // The reply it wrote that waits for its person to send it: what Needs you lists it for.
            Reply: Tafs.Core.NeedsYou.HeldReply.Read(t),
            // tafs cloud flags its work line (work.attention, an app it uses signed out): that line is its status, with no
            // state of its own and no next run (kiff/tafs docs/api.md, Home).
            WorkAttention: Flagged(t)) { Result = LastResult.Read(t), Unread = HomeUnread.Read(t) };
    }

    /// <summary>
    /// Whether tafs cloud flags the taf's work line itself (<c>work.attention</c>), with a line to say it, on a taf that would
    /// otherwise read Working or Ready: only those give way to the line, as on the phones and the Mac. A waiting, paused,
    /// halted or stopped taf keeps its own state and its own words.
    /// </summary>
    static bool Flagged(JsonElement t)
    {
        var work = Lenient.Field(t, "work") ?? default;
        return Lenient.Text(t, "state") is "working" or "idle"
            && Lenient.Bool(work, "attention") && Lenient.Text(work, "line")?.Trim() is { Length: > 0 };
    }

    /// <summary>The state a row's face follows: none while tafs cloud flags its work line, so it never reads Working then.</summary>
    static string? FaceState(HomeTaf t) => t.WorkAttention ? null : t.State;

    /// <summary>What it's doing, as the iPad says it: tafs cloud's "Next run Fri 16 Oct 12:30" while it works on a schedule.</summary>
    static string Now(WordBook w, JsonElement t, string state, TimeZoneInfo zone, DateTimeOffset now) => state switch
    {
        "waiting" => w.Get("taf.now.waiting_on_you"),
        "paused" => w.Get("taf.state.paused"),
        "halted" => w.Get("taf.now.halted"),
        "working" when Lenient.Bool(t, "unscheduled") => w.Get("taf.now.works_from_chat"),
        "working" => Lenient.Text(t, "next_run_words")
            ?? (Lenient.At(t, "next_run") is { } next
                ? w.Get("taf.now.next_run", ("time", Coach.ChatTime.Deadline(next, now, zone, w)))
                : w.Get("taf.now.running")),
        "idle" => w.Get("taf.now.acting_under_kiff"),
        _ => w.Get("taf.now.card_not_active"),
    };

    /// <summary>
    /// tafs cloud's work line, when it flags it (<c>work.attention</c>) or an idle taf isn't healthy: what went wrong last,
    /// said where its next run would be. Only on a taf that would otherwise read Working or Ready, as <see cref="Flagged"/>:
    /// a waiting, paused, halted or stopped taf keeps its own words everywhere, the sidebar's row included.
    /// </summary>
    static string? Attention(JsonElement t, bool unhealthy)
    {
        if (Lenient.Text(t, "state") is not ("working" or "idle")) return null;
        var work = Lenient.Field(t, "work") ?? default;
        var line = Lenient.Text(work, "line")?.Trim();
        var flagged = Lenient.Bool(work, "attention") || (Lenient.Text(work, "status") == "idle" && unhealthy);
        return flagged && !string.IsNullOrEmpty(line) ? line : null;
    }

    /// <summary>Its Card on the Overview: the first Card's figure and words ("€800 left today of €1,000"), else "–".</summary>
    public static string CardLine(WordBook w, HomeTaf t) =>
        t.Cards.FirstOrDefault()?.Hero(w) is { } hero ? $"{hero.Figure} {hero.Words}" : "–";

    /// <summary>
    /// The Overview's lines, every taf, each saying tafs cloud's flagged work line (<c>work.attention</c>) in place of what it's
    /// doing, with each one's Last result as Home carries it (<see cref="LastResult"/>).
    /// </summary>
    public static IReadOnlyList<OverviewRow> Rows(WordBook w, HomeAnswer home, TimeZoneInfo zone) =>
        home.Tafs.Select(t => new OverviewRow(t.Id, t.Name, t.Colour, t.WorkAttention ? t.Attention ?? t.Now : t.Now, CardLine(w, t),
            LastResult.Words(w, t.Result, t.LastRun, zone), t.Labels,
            LabelChips.TafChips(LabelChips.Of(t.Labels, home.Labels)), State: FaceState(t))).ToList();

    /// <summary>
    /// Your tafs: those relevant now, as tafs cloud says (<c>relevant_now</c>: a call of its waits, a step it handed over, a
    /// door with knocks, or it ran or changed in the last 24 hours, on tafs cloud's clock), each with what went wrong in place
    /// of what it's doing when there's a line for it, as the iPad's sidebar. Only a tafs cloud from before the flag leaves it
    /// to this PC's own reckoning.
    /// </summary>
    public static IReadOnlyList<OverviewRow> YourTafs(WordBook w, HomeAnswer home, DateTimeOffset now) =>
        home.Tafs.Where(t => t.RelevantNow ?? Sidebar.RelevantNow(t.Waits, false, false, t.LastRun, t.LastChange, now))
            .Select(t => new OverviewRow(t.Id, t.Name, t.Colour, t.Attention ?? t.Now, CardLine(w, t), "–", State: FaceState(t))).ToList();
}
