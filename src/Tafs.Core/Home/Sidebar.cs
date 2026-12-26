using System.Globalization;
using Tafs.Core.Words;

namespace Tafs.Core.Home;

/// <summary>The app's screens beside the sidebar, apart from a taf.</summary>
public enum Screen { Overview, NeedsYou, Record, Calendar, Usage, ConnectApps, Coach, Account }

/// <summary>One of the app's screens as a sidebar item: its words and its Segoe Fluent icon.</summary>
public sealed record SidebarItem(Screen Screen, string Title, string Glyph);

/// <summary>
/// The iPad's sidebar for the whole app (HomeSplitView): the mascot and "tafs" on top, which open the
/// Overview, so there's no Overview item beside them; the app's screens; Your tafs; Coach and Account at
/// the foot, always in sight.
/// </summary>
public static class Sidebar
{
    /// <summary>The mascot and the app's name: the way to the Overview, and what opens first.</summary>
    public const Screen BrandOpens = Screen.Overview;

    /// <summary>The screens' items, in the iPad's order. Calendar is one of them, so the Overview draws no calendar button.</summary>
    public static IReadOnlyList<SidebarItem> Screens(WordBook w) =>
    [
        new(Screen.NeedsYou, w.Get("needs_you.title"), ""),   // a bell
        new(Screen.Record, w.Get("record.title"), ""),        // a bulleted list
        new(Screen.Calendar, w.Get("calendar.heading"), ""),
        new(Screen.Usage, w.Get("usage.title"), ""),          // bars, as the iPad's chart.bar
        new(Screen.ConnectApps, w.Get("connect.apps.title"), ""), // two linked devices, Windows' Connect, for the iPad's linked app boxes
    ];

    /// <summary>
    /// Needs you's count at its row's end, as the iPad's sidebar list draws a row's badge: a plain number, none at
    /// zero. The row is then named with it, as the iPad's tab is: "Needs you, 2". A row that shows another title, "Your brief", is named by
    /// the title it shows, with what the number counts: "Your brief. 2 need you".
    /// </summary>
    public static (string? Count, string Name) NeedsYouCount(WordBook w, int waiting, string title) =>
        waiting > 0
            ? (waiting.ToString(Tafs.Core.Words.Locale.Culture(w.Language)), title != w.Get("needs_you.title") ? $"{title}. {w.Count("needs_you.count", waiting)}" : w.Get("needs_you.tab_label", ("n", waiting.ToString(Tafs.Core.Words.Locale.Culture(w.Language)))))
            : (null, title);

    /// <summary>A section's label, as the iPad's Eyebrow: in capitals, by the language's own rules.</summary>
    public static string Eyebrow(WordBook w, string key) => w.Get(key).ToUpper(Tafs.Core.Words.Locale.Culture(w.Language));

    /// <summary>
    /// Whether a taf belongs in the sidebar's Your tafs, as the iPad's relevantNow (one sidebar for the whole app shows only
    /// the tafs relevant now; all of them are on the Overview): a call of its waits, a step or a knock is open, or it ran or
    /// changed in the last 24 hours.
    /// </summary>
    public static bool RelevantNow(bool held, bool step, bool knock, DateTimeOffset? lastRun, DateTimeOffset? lastChange, DateTimeOffset now) =>
        held || step || knock || new[] { lastRun, lastChange }.Any(at => at is { } t && now - t < TimeSpan.FromHours(24));

    /// <summary>The sample's Your tafs, as overview.png: its tafs relevant now, the two a call waits on, each with what it's doing.</summary>
    public static IReadOnlyList<OverviewRow> SampleYourTafs(WordBook w, DateTimeOffset now)
    {
        var held = NeedsYou.NeedsYouScreen.Sample(w, now).Select(h => h.Taf).ToHashSet();
        return OverviewScreen.SampleRows(w, now).Where(r => RelevantNow(held.Contains(r.Taf), false, false, null, null, now)).ToList();
    }

    /// <summary>
    /// What stands in the list's place while nobody knows which tafs there are, as the iPad's: it's being read, or it couldn't
    /// be. None once it's read, and only then may a screen say there are no tafs.
    /// </summary>
    public static string? ListLine(WordBook w, TafsList list) => list switch
    {
        TafsList.Reading => w.Get("home.loading"),
        TafsList.NotRead => w.Get("home.not_loaded"),
        _ => null,
    };

    /// <summary>
    /// Under Your tafs while there are none: tafs cloud's line when it sends one, otherwise the app's own:
    /// connect an app for someone who may use Coach, or where shared tafs will show.
    /// </summary>
    public static string NoTafs(WordBook w, string? cloudWords = null, bool mayUseCoach = true) =>
        cloudWords ?? w.Get(mayUseCoach ? "home.connect_tool_set_up_your" : "home.tafs_shared_you_show");

    /// <summary>Coach and Account at the sidebar's foot, with the account's name under Account once it's known.</summary>
    public static (string Coach, string Account, string AccountLabel) Foot(WordBook w, string? account = null) =>
        (w.Get("coach.title"), w.Get("settings.title"),
         account is null ? w.Get("settings.title") : w.Get("settings.account_named", ("account", account)));
}

/// <summary>Where the list of tafs stands: being read for the first time, not read (no answer), or read.</summary>
public enum TafsList { Reading, NotRead, Read }

/// <summary>The Overview's words: today across the tafs, one line each, each line opening its taf.</summary>
public sealed record OverviewLines(string Title, string Subtitle, IReadOnlyList<string> Columns, string Empty, string Footnote);

/// <summary>
/// One line of the Overview's table: its taf (key, name, colour), what it's doing now, its Card, and its last result; its
/// label ids, which the chips filter by, and the chips under its name; for whoever manages it, who uses it; and its state
/// as tafs cloud names it (<paramref name="State"/>), which the mascot at the row's start shows (<see cref="Face"/>).
/// </summary>
public sealed record OverviewRow(string Key, string Taf, int Colour, string Now, string Card, string LastResult,
    IReadOnlyList<string>? LabelIds = null, IReadOnlyList<string>? Chips = null, string? UsedBy = null, string? State = null)
{
    /// <summary>
    /// The mascot's still at the row's start, as the voice design's "Home, ten tafs" draws a taf in a list: Working while it
    /// runs, Needs you while it waits, else Idle. The same mapping as Talk's face and the phones' rows; a row never moves.
    /// </summary>
    public Voice.MascotState Face => Voice.MascotMotion.TalkFace(State);
}

public static class OverviewScreen
{
    /// <summary>
    /// The sample's table, as overview.png: each sample taf, what it's doing now (waiting for you on its held call, else its
    /// newest line of the Record), its Card's figure and words, and "–" for its last result, since tafs cloud doesn't run it.
    /// </summary>
    public static IReadOnlyList<OverviewRow> SampleRows(WordBook w, DateTimeOffset now)
    {
        var held = NeedsYou.NeedsYouScreen.Sample(w, now);
        var record = Record.RecordScreen.Sample(w, now);
        return Taf.SampleTafs.All(w).Select(t =>
        {
            var doing = held.FirstOrDefault(h => h.Taf == t.Name) is { } h
                ? w.Get("taf.now.waiting_on", ("summary", h.Summary))
                : record.Where(e => e.Taf == t.Name).OrderByDescending(e => e.At).FirstOrDefault()?.Title ?? "";
            var card = t.Card.Hero(w) is { } hero ? $"{hero.Figure} {hero.Words}" : "–";
            // As the iPad's lastResult for a taf tafs cloud doesn't run; waiting on its held call, its face is Needs you.
            return new OverviewRow(t.Key, t.Name, t.Colour, doing, card, "–", State: held.Any(h => h.Taf == t.Name) ? "waiting" : "idle");
        }).ToList();
    }

    /// <summary>
    /// The iPad's Overview beside the whole app's sidebar. It has no calendar button: the sidebar already has
    /// Calendar (the iPad's fix of 14 Nov: two ways to it side by side was one too many).
    /// </summary>
    public const bool ShowsCalendar = false;

    public static OverviewLines Lines(WordBook w) => new(
        w.Get("home.overview.title"),
        w.Get("home.overview.subtitle"),
        [w.Get("home.overview.column_taf"), w.Get("home.overview.column_now"),
         w.Get("home.overview.column_card"), w.Get("home.overview.column_last_result")],
        w.Get("home.no_tafs"),
        w.Get("home.overview.each_line_opens"));
}
