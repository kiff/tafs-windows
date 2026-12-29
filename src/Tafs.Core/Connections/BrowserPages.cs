using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Connections;

/// <summary>
/// The browsers' own rows and pages in Connect apps: each paired Chrome with its tafs, and the cloud browser with its sites, each site once.
/// </summary>
public static class BrowserPages
{
    /// <summary>What a paired Chrome's row says: the tafs that use it, each once, in planque's order; with none, what Chrome says it is.</summary>
    public static string ChromeLine(WordBook w, PairedChrome chrome) =>
        Tafs(chrome) is { Count: > 0 } names ? w.Get("connect.apps.used_by", ("tafs", Lists.And(w.Language, names))) : PlanqueChromes.Says(w, chrome) ?? "";

    static List<string> Tafs(PairedChrome chrome) => (chrome.Connections ?? []).Select(u => u.Name).Where(n => n.Length > 0).Distinct().ToList();

    /// <summary>The day it was paired, under its name; else what it says it is.</summary>
    public static string ChromeHead(WordBook w, PairedChrome chrome, TimeZoneInfo zone) => chrome.PairedAt is { } at
        ? w.Get("connect.v2.paired_on", ("date", TimeZoneInfo.ConvertTime(at, zone).ToString("d MMM", Locale.Culture(w.Language))))
        : PlanqueChromes.Says(w, chrome) ?? "";

    /// <summary>
    /// What a paired Chrome's page says of where its tafs go. Each line speaks of each taf, so it's said only where it's so of all of them:
    /// the listed sites alone where every connection lists its own, and what the Card limits where none lists any. With both kinds on one
    /// Chrome, or one that doesn't say, neither.
    /// </summary>
    public static string? ChromeSites(WordBook w, PairedChrome chrome) =>
        chrome.Connections is not { Count: > 0 } uses ? null
        : uses.All(u => u.Sites.Count > 0) ? w.Get("connect.v2.chrome_card_line")
        : uses.All(u => u.ListsNone) ? w.Get("connect.v2.chrome_card_limits_line")
        : null;

    /// <summary>What the cloud browser's row says: a site that needs its person, which stands first, in tafs cloud's words; else how many sites.</summary>
    public static AppLine CloudLine(WordBook w, IReadOnlyList<CloudSite> sites) =>
        sites.FirstOrDefault(s => s.Needs is not null)?.Needs is { } needs ? new(needs.Words, true) : new(w.Count("connect.v2.site_count", sites.Count), false);

    /// <summary>What a site's row says: who needs their person there, else who opens it.</summary>
    public static AppLine SiteLine(WordBook w, CloudSite site) =>
        site.Needs is { } needs ? new(needs.Words, true) : new(w.Get("connect.apps.used_by", ("tafs", site.TafsWords ?? Lists.And(w.Language, site.Tafs.Select(t => t.Name).ToList()))), false);

    /// <summary>The tafs that open the cloud browser, each connection of theirs once, in the sites' order: a taf's browser is one, whatever sites it opens.</summary>
    public static IReadOnlyList<SiteTaf> Browsers(IReadOnlyList<CloudSite> sites) => sites.SelectMany(s => s.Tafs).DistinctBy(t => t.Grant).ToList();

    /// <summary>
    /// The cloud browser's sites. From a tafs cloud that sent none by site, its saved sign-ins, each site once with the tafs that tafs cloud
    /// names there, so what was in reach stays in reach.
    /// </summary>
    public static IReadOnlyList<CloudSite> Sites(ConnectAppsList list) => list.CloudSites.Count > 0 ? list.CloudSites
        : list.SavedSignIns.GroupBy(s => s.Site, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CloudSite(g.Key, g.Select(s => new SiteTaf(s.Grant, string.Join(", ", s.UsedBy), s.Grant, s.Health)).ToList(), null, null)).ToList();

    /// <summary>The cloud browser is theirs once a taf opens a site in it; until then it stands under Add, where this account may use it.</summary>
    public static bool AddsCloud(ConnectAppsList list) => Sites(list).Count == 0 && list.Ways.Any(way => way.Way == "cloud" && way.Available != false);
}
