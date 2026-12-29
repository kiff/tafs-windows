using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Coach's dial card (K4), as the iPad's <c>KnobDraftCard</c>: the dial version Coach drafted for a taf, drawn from tafs cloud's
/// words for it (<c>GET …/knob</c>'s draft), never Coach's. Live already, it says so; turned down or replaced since, it says which. For
/// whoever manages the taf, the yes for the version it names stands on it (<see cref="ChangeOnCard"/>) with its no
/// (<see cref="ChangeDecline"/>), beside the way to its Versions and Change, which goes back to Coach's box.
/// </summary>
public sealed partial class CoachPanel
{
    /// <summary>Each dial card's read, by the taf: the dial, or none while it's read or when it couldn't be.</summary>
    readonly Dictionary<string, TafKnob?> knobCards = [];

    /// <summary>The install of a version of the taf (tafs cloud's id), for whoever manages it, on a PC that approves or asks a phone; else none.</summary>
    public Func<string, TafInstalling?>? Installing { get; set; }

    /// <summary>A version went live by its card's yes: Coach's own held install of it, if one waits, is answered with it.</summary>
    public event Action<string, int>? ChangeLive;

    /// <summary>The change whose yes is on its way: one at a time, and its buttons rest.</summary>
    (string Taf, int N)? changing;
    readonly Dictionary<(string Taf, int N), string> changeWhy = [];
    readonly HashSet<(string Taf, int N)> knobAsked = [];
    readonly HashSet<string> knobReading = [];
    readonly Dictionary<string, string> knobFailed = [];

    /// <summary>
    /// The versions of a taf with a card here that neither waits nor is live, read once for all of them: which were turned down, and which
    /// only replaced. None while they're read; why, where they couldn't be.
    /// </summary>
    readonly Dictionary<string, (TafVersions? Read, string? Why)> knobEnded = [];

    /// <summary>Changes turned down here, with tafs cloud's word for it: the card says so from that answer, whatever a read after it does.</summary>
    readonly Dictionary<(string Taf, int N), string> declinedHere = [];

    Border KnobCard(CoachCard c)
    {
        var w = App.Words;
        var lines = new StackPanel { Spacing = 10 };
        var taf = c.TafId is { } id ? Tafs?.Invoke().FirstOrDefault(t => t.Id == id) : null;
        if (taf is not null) lines.Children.Add(new TextBlock { Text = taf.Name + w.Get("coach.will_work_like"), Style = (Style)Application.Current.Resources["TafsEyebrow"] });
        // Read once for each version a card names: a change made after the last reading isn't in it, and isn't "replaced" for that.
        if (c.TafId is { } tafId && (!knobCards.TryGetValue(tafId, out var had) || had is not null && c.Version is { } v && !had.Knows(v) && knobAsked.Add((tafId, v))) && knobReading.Add(tafId))
            _ = ReadKnobCardAsync(tafId);
        var knob = c.TafId is { } k && !knobReading.Contains(k) && knobCards.TryGetValue(k, out var read) ? read : null;
        if (c.TafId is { } saidTo && c.Version is { } saidOf && declinedHere.TryGetValue((saidTo, saidOf), out var noted))
            lines.Children.Add(Words(noted, 14, "TafsSoftText"));
        else if (knob is null && c.TafId is { } failedTaf && knobFailed.TryGetValue(failedTaf, out var why))
        {
            lines.Children.Add(Words(w.Get("common.could_not_read_why", ("what", w.Get("setup.starts_when")), ("why", why)), 13, "TafsNoText"));
            lines.Children.Add(KnobAgain(failedTaf));
        }
        else if (knob is null)
            lines.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left });
        else if (knob.IsLive(c.Version))
            lines.Children.Add(Words(w.Get("knob.live"), 14, "TafsOkText"));
        else if (knob.ShowsDraft(c.Version))
        {
            foreach (var line in knob.DraftWords) lines.Children.Add(Words(line, 15, "TafsInkText"));
            // What it changes couldn't be compared with what runs: it says so, and has no yes.
            if (knob.Unchecked && c.TafId is { } unread)
            {
                var say = w.Get("knob.change_unchecked");
                if (!knob.DraftWords.Contains(say)) lines.Children.Add(Words(say, 13, "TafsNoText"));
                lines.Children.Add(KnobAgain(unread));
            }
            // Only for whoever manages the taf, on a PC that installs a version: anyone else gets no button.
            else if (taf is not null && c.TafId is { } open && Installing?.Invoke(open) is { } install && c.Version is { } named)
            {
                var busy = changing == (open, named);
                // Its lines changed while it was shown: its yes rests a moment, and the card says why, as an approval's.
                var moved = draftChanges.Holds(open);
                if (moved) lines.Children.Add(Words(w.Get("version.out_of_date_card"), 13, "TafsNoText"));
                Button Act(string text, string style, string id)
                {
                    var b = new Button { Content = text, Style = (Style)Application.Current.Resources[style], Padding = new Thickness(18, 8, 18, 8), IsEnabled = changing is null && !(moved && id == "knob.confirm") };
                    AutomationProperties.SetAutomationId(b, id);
                    return b;
                }
                FrameworkElement yes;
                if (install.AskPhone is not null)
                {
                    // The one button every card has for a phone's yes; the window it opens says how the ask goes.
                    AskShown Now() => AskShown.NotYet with { Busy = changing is not null };
                    yes = PhonePanel.Draw(Now(), new(Now, moved ? null : () => _ = InstallChangeAsync(open, named, install), null, null, null, ActualTheme));
                }
                else
                {
                    var confirm = Act(busy ? w.Get("approval.approving") : w.Get("knob.confirm_with", ("biometry", CoachScreen.Biometry)),
                        changing is null && !moved ? "TafsPrimary" : "TafsPrimaryOff", "knob.confirm");
                    confirm.Click += (_, _) => _ = InstallChangeAsync(open, named, install);
                    yes = PhonePanel.Buttons(confirm, null, hello: true);
                }
                var see = Act(w.Get("coach.result.see_version", ("version", named.ToString(System.Globalization.CultureInfo.InvariantCulture))), "TafsOutlineButton", "knob.see-version");
                see.Click += (_, _) => SeeVersions(open);
                var change = Act(w.Get("knob.change"), "TafsOutlineButton", "knob.change");
                change.Click += (_, _) => CoachDraft.Focus(FocusState.Programmatic);
                var no = DeclineButton(open, named, install);
                lines.Children.Add(yes);
                lines.Children.Add(new WrapRow { Children = { no, see, change } });
                if (changeWhy.GetValueOrDefault((open, named)) is { } whyNot) lines.Children.Add(Words(whyNot, 13, "TafsNoText"));
            }
        }
        else if (c.TafId is { } ended && c.Version is { } over)
        {
            if (!knobEnded.TryGetValue(ended, out var versions))
            {
                knobEnded[ended] = default;
                _ = ReadKnobEndedAsync(ended);
            }
            if (versions.Read is { } list) lines.Children.Add(list.DeclinedOf(w, over) is { } said ? Words(said, 14, "TafsSoftText") : Words(w.Get("knob.replaced"), 14, "TafsDimText"));
            else if (versions.Why is { } unreadWhy) lines.Children.Add(Words(unreadWhy, 13, "TafsNoText"));
            else lines.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left });
        }
        else lines.Children.Add(Words(w.Get("knob.replaced"), 14, "TafsDimText"));
        return new Border { Child = lines, Padding = new Thickness(14), CornerRadius = new CornerRadius(14), Background = Brush("TafsRaised") };
    }

    /// <summary>What a card is drawn from wasn't read, or not whole: read again at its person's press.</summary>
    Button KnobAgain(string taf)
    {
        var again = new Button { Content = App.Words.Get("common.try_again"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] };
        AutomationProperties.SetAutomationId(again, "knob.read-again");
        again.Click += (_, _) => { knobCards.Remove(taf); Redraw(); };
        return again;
    }

    /// <summary>A change's no, the same on each card that has one.</summary>
    Button DeclineButton(string taf, int n, TafInstalling install) => ChangeNo.Button(n, changing is null, () => DeclineChangeAsync(taf, n, install));

    /// <summary>The versions of a taf whose change is on a card here, read once for each version a card names; none while they're read, or where they couldn't be.</summary>
    TafVersions? ListedVersions(string taf, int n)
    {
        var known = knobEnded.TryGetValue(taf, out var had);
        if (!known || had.Read is { } list && list.Versions.All(v => v.N != n) && knobAsked.Add((taf, n)))
        {
            if (!known) knobEnded[taf] = default;
            _ = ReadKnobEndedAsync(taf);
        }
        return had.Read;
    }

    void SeeVersions(string taf)
    {
        // Read again the next time the card draws, so an install made in Versions shows as live.
        knobCards.Remove(taf);
        knobEnded.Remove(taf);
        VersionsChosen?.Invoke(taf);
    }

    async Task InstallChangeAsync(string taf, int n, TafInstalling install)
    {
        if (changing is not null) return;
        var gen = generation;
        changing = (taf, n);
        changeWhy.Remove((taf, n));
        Redraw();
        ChangeInstalled came;
        try
        {
            // Read again just before: a change that moved since it was drawn is drawn anew, and nobody is asked for it.
            var drawn = knobCards.GetValueOrDefault(taf);
            var now = await FreshKnobAsync(taf);
            if (gen != generation) return;
            if (drawn is null || now is null || !now.StillShows(drawn, n))
            {
                if (now is null) changeWhy[(taf, n)] = App.Words.Get("knob.change_unchecked");
                else
                {
                    if (draftChanges.Took(taf, n, drawn, now)) _ = LetGoAsync(gen);
                    knobCards[taf] = now;
                }
                return;
            }
            came = await ChangeOnCard.InstallAsync(n, install.AskPhone, install.Begin, (v, card) => install.Install(v, card, () => gen == generation), async v => await FreshKnobAsync(taf) is { } fresh && fresh.IsLive(v));
        }
        finally
        {
            changing = null;
            if (gen == generation) Redraw();
        }
        if (came.Live) ChangeLive?.Invoke(taf, n);
        if (gen != generation) return;
        if (came.Why is { } why) changeWhy[(taf, n)] = why;
        if (came.ReadItsCard) SeeVersions(taf);
        else if (await FreshKnobAsync(taf) is { } since) knobCards[taf] = since;
        Redraw();
    }

    /// <summary>
    /// Decline: tafs cloud ends the version, on every device. Kept or not, the dial is read again, since a yes may have been given on the
    /// phone meanwhile, and the card then says what's so.
    /// </summary>
    async Task DeclineChangeAsync(string taf, int n, TafInstalling install)
    {
        if (changing is not null) return;
        var gen = generation;
        changing = (taf, n);
        changeWhy.Remove((taf, n));
        Redraw();
        try
        {
            var said = await install.Decline(n);
            if (gen != generation) return;
            if (said.Why is { } why) changeWhy[(taf, n)] = why;
            if (said.Words is { } words) declinedHere[(taf, n)] = words;
            var since = await FreshKnobAsync(taf);
            if (gen != generation) return;
            if (since is not null) knobCards[taf] = since;
            else if (said.Words is not null) knobCards.Remove(taf);
            knobEnded.Remove(taf);
        }
        finally
        {
            changing = null;
            if (gen == generation) Redraw();
        }
    }

    async Task ReadKnobEndedAsync(string taf)
    {
        if (Read is not { } read) return;
        var gen = generation;
        var answer = await read(TafVersions.Path(taf));
        if (gen != generation) return;
        var list = answer.Answer is { } a ? TafVersions.Read(a) : null;
        knobEnded[taf] = (list, list is null ? answer.Why ?? App.Words.Get("error.ours") : null);
        Redraw();
    }

    async Task<TafKnob?> FreshKnobAsync(string taf) =>
        Read is { } read && (await read(TafKnob.Path(taf))).Answer is { } a ? TafKnob.Read(a) : null;

    /// <summary>
    /// Home was read: a change that still waits on a card here is read again, since its yes may have been given on a phone or in
    /// Versions. One that can't be read keeps what the card says.
    /// </summary>
    public async Task ReadWaitingChangesAsync()
    {
        var gen = generation;
        if (changing is not null || thread is not { } shown) return;
        var waiting = shown.Shown.Select(s => s.Card).Where(c => c.Kind == "knob" && c.TafId is { } id && knobCards.GetValueOrDefault(id)?.Waits(c.Version) == true)
            .Select(c => c.TafId!).Distinct().ToList();
        var moved = false;
        foreach (var taf in waiting)
        {
            var fresh = await FreshKnobAsync(taf);
            if (gen != generation) return;
            // What's kept is what's drawn: a yes is held against it. So one that reads otherwise is kept and drawn, or neither.
            if (fresh is null || changing is not null || knobCards.GetValueOrDefault(taf) is { } had && had.DraftVersion is { } n && fresh.StillShows(had, n)) continue;
            if (draftChanges.Took(taf, fresh.DraftVersion, knobCards.GetValueOrDefault(taf), fresh)) _ = LetGoAsync(gen);
            knobCards[taf] = fresh;
            knobEnded.Remove(taf);
            moved = true;
        }
        // The same for a "New version" card, which goes by the taf's versions: its no or its install may have been given elsewhere.
        foreach (var taf in shown.Shown.Where(s => s.Card is { Kind: "result", Taf.Improves: not null })
            .Select(s => (Taf: Improved(s.Card)?.Id ?? "", N: shown.Improvement(s.Ref).Version))
            .Where(v => knobEnded.GetValueOrDefault(v.Taf).Read?.Waits(v.N) == true).Select(v => v.Taf).Distinct().ToList())
        {
            var since = Read is { } read && (await read(TafVersions.Path(taf))).Answer is { } a ? TafVersions.Read(a) : null;
            if (gen != generation) return;
            if (since is null || changing is not null || knobEnded.GetValueOrDefault(taf).Read?.EndedIn(since) != true) continue;
            knobEnded[taf] = (since, null);
            moved = true;
        }
        if (moved) Redraw();
    }

    /// <summary>The taf a result improves, as the iPad's <c>improvedTaf</c>: by its tafs cloud id, else as an agent, else the card's agent.</summary>
    Tafs.Core.Home.HomeTaf? Improved(CoachCard c)
    {
        if (c.Taf is not { Improves: { } improves } made || Tafs?.Invoke() is not { } tafs) return null;
        return tafs.FirstOrDefault(t => t.Id == improves) ?? tafs.FirstOrDefault(t => t.Agent == improves) ?? tafs.FirstOrDefault(t => t.Agent == made.Agent);
    }

    async Task ReadKnobCardAsync(string taf)
    {
        if (Read is not { } read) return;
        var gen = generation;
        knobFailed.Remove(taf);
        var answer = await read(TafKnob.Path(taf));
        // Signed out meanwhile: another account's cards aren't given this one's.
        if (gen != generation) return;
        knobReading.Remove(taf);
        knobEnded.Remove(taf);
        knobCards[taf] = answer.Answer is { } a ? TafKnob.Read(a) : null;
        if (knobCards[taf] is null) knobFailed[taf] = answer.Why ?? App.Words.Get("error.ours");
        Redraw();
    }
}
