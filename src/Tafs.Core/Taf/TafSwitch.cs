using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>A switch to version <paramref name="N"/> under way: nothing of the taf runs until it ends; its Card draft, if it brings one.</summary>
public sealed record VersionSwitch(int N, string? Draft);

/// <summary>
/// What beginning a switch came to: the switch, or why not; <paramref name="Blocked"/> when a run of the taf is in the way, which
/// "Stop it and install" clears.
/// </summary>
public sealed record SwitchBegun(VersionSwitch? Switch, string? Why, bool Blocked = false)
{
    /// <summary>
    /// The tasks the switch stopped because they waited on the owner's answer (tafs cloud's <c>stopped</c>, with
    /// <c>stop_blocking</c>): their held calls withdrawn, their messages never carried out. Empty when nothing waiting was stopped.
    /// </summary>
    public IReadOnlyList<StoppedRun> Stopped { get; init; } = [];

    /// <summary>tafs cloud's words for what it stopped, in the person's language; none when nothing waiting was stopped.</summary>
    public string? StoppedWords { get; init; }
}

/// <summary>A run a switch stopped while it waited on the owner's answer, and the chat session it was in.</summary>
public sealed record StoppedRun(string Run, string Session);

/// <summary>
/// What Install came to: live, or the Card that changed since it was shown (to read again), or a Card KIFF says moved on since it
/// was drafted (<paramref name="Stale"/>: "Draft its Card again"), or why not. All empty: Windows Hello closed, nothing said.
/// </summary>
public sealed record SwitchResult(bool Live, AgentDraft? Changed = null, bool Stale = false, string? Why = null);

/// <summary>
/// The calls a version switch makes: a trial's (tafs cloud, KIFF's draft, the passkey's confirm, and tafs cloud's signed
/// <c>…/live</c> when a version changes no Card).
/// </summary>
public sealed record SwitchCalls(TrialCalls Calls);

/// <summary>
/// Install this version, forward or back (the iPad's <c>prepareSwitch</c> and <c>useVersion</c>): tafs
/// cloud begins the switch and prepares the Card draft it waits for; the owner reads that Card; one Windows Hello confirms it
/// in KIFF (this PC's passkey) or, with no Card to change, is the owner's presence; then the version goes live. Make it live
/// on the dial's change is this same switch to its next version.
/// </summary>
public static class TafSwitch
{
    static string Version(string taf, int n) => "/v1/tafs/" + CloudRead.PathPart(taf) + "/versions/" + n.ToString(CultureInfo.InvariantCulture);

    /// <summary><c>POST</c>: begins the switch to version n, with <see cref="Body"/>.</summary>
    public static string Path(string taf, int n) => Version(taf, n) + "/switch";

    /// <summary><c>DELETE</c>: drops the switch under way while its Card isn't confirmed; once it is, tafs cloud ends it.</summary>
    public static string SwitchingPath(string taf) => "/v1/tafs/" + CloudRead.PathPart(taf) + "/switching";

    /// <summary><c>POST</c>: version n live; refused while its Card isn't confirmed.</summary>
    public static string LivePath(string taf, int n) => Version(taf, n) + "/live";

    /// <summary><c>{"redraft": false, "stop_blocking": false}</c>: its Cards drafted again; what's in the way stopped first.</summary>
    public static byte[] Body(bool redraft, bool stopBlocking) =>
        Encoding.UTF8.GetBytes(new JsonObject { ["redraft"] = redraft, ["stop_blocking"] = stopBlocking }.ToJsonString());

    /// <summary>The answer's <c>stopped: [{run, session}]</c>, read leniently: an entry without both is left out.</summary>
    public static IReadOnlyList<StoppedRun> ReadStopped(JsonElement a) =>
        Lenient.Array(a, "stopped").Where(x => x.ValueKind == JsonValueKind.Object)
            .Select(x => (Lenient.Text(x, "run"), Lenient.Text(x, "session")))
            .Where(x => x.Item1 is { Length: > 0 } && x.Item2 is { Length: > 0 })
            .Select(x => new StoppedRun(x.Item1!, x.Item2!)).ToList();

    /// <summary>tafs cloud's words for it, only alongside what it stopped: a switch that stopped nothing waiting says nothing.</summary>
    public static string? StoppedWordsOf(JsonElement a) =>
        ReadStopped(a).Count > 0 && Lenient.Text(a, "words")?.Trim() is { Length: > 0 } words ? words : null;

    /// <summary>
    /// The message Retry sends again: the owner's last message in a session the switch stopped, as loaded in the thread; none
    /// when none of them is loaded (then only the words show, so a message that already ran is never sent twice).
    /// </summary>
    public static string? RetryText(IReadOnlyList<Coach.ChatMessage> messages, IReadOnlyList<StoppedRun> stopped)
    {
        var sessions = stopped.Select(s => s.Session).ToHashSet();
        return messages.LastOrDefault(m => m.From == Coach.ChatFrom.Owner && sessions.Contains(m.Session) && m.Text.Trim().Length > 0)?.Text;
    }

    /// <summary>tafs cloud's <c>{"switching": {"n", "draft", "at"}}</c>; none it can't read.</summary>
    public static VersionSwitch? Read(JsonElement a) =>
        a.ValueKind == JsonValueKind.Object && Lenient.Field(a, "switching") is { ValueKind: JsonValueKind.Object } s && Lenient.Int(s, "n") is { } n
            ? new VersionSwitch(n, Lenient.Text(s, "draft") is { Length: > 0 } d ? d : null) : null;

    /// <summary>
    /// The install as a PC that approves nothing asks it of the phone: the switch, with the body this PC would send. The phone signs
    /// that one request, and tafs cloud goes on to live on it where no Card has to be confirmed.
    /// </summary>
    public static (HttpMethod Method, string Path, byte[] Body) Asked(string taf, int n) => (HttpMethod.Post, Path(taf, n), Body(redraft: false, stopBlocking: false));

    /// <summary>
    /// Install from a PC that asks a phone: the switch asked for, then the versions read, since what came of it is never taken from the
    /// phone's yes. A version that changes what the taf may do stops there for its Card: that switch is answered, to show the Card and
    /// ask for it (<see cref="AskCardAsync"/>). One that waits for its Card already isn't asked for again: Finish goes on to the Card.
    /// <para>The yes is counted before tafs cloud has installed anything, so the versions are read until this one is live or waits for its
    /// Card. One that's neither, with no switch under way, was refused after the yes: it's said that it isn't live.</para>
    /// </summary>
    public static async Task<(VersionSwitch? Waits, string? Why)> AskAsync(WordBook w, string taf, int n,
        Func<AskService, HttpMethod, string, byte[], Task<CloudRead?>> ask, TrialCalls calls, Func<TimeSpan, Task>? wait = null)
    {
        var now = await LookAsync(taf, calls);
        if (!calls.Current()) return (null, null);
        if (WaitsForCard(now.Switch, n)) return (now.Switch, null);
        // Live by now, after a yes that took longer than it was waited for: nobody is asked for it again.
        if (IsLive(now.Versions, n)) return (null, null);
        var (method, path, body) = Asked(taf, n);
        var asked = await ask(AskService.Tafs, method, path, body);
        if (asked?.Answer is null || !calls.Current()) return (null, asked?.Why);
        return await AfterYesAsync(w, taf, n, untilItsCard: true, calls, wait);
    }

    static async Task<(VersionSwitch? Switch, TafVersions? Versions)> LookAsync(string taf, TrialCalls calls) =>
        (await calls.Cloud(HttpMethod.Get, TafVersions.Path(taf), null)).Answer is { } a ? (Read(a), TafVersions.Read(a)) : (null, null);

    static bool WaitsForCard(VersionSwitch? sw, int n) => sw is { Draft: not null } && sw.N == n;

    static bool IsLive(TafVersions? versions, int n) => versions?.Versions.Any(v => v.N == n && v.Live) == true;

    /// <summary>
    /// The versions read after a yes until this one is live, or, after the first yes, waits for its Card. Why, only where they were read
    /// and nothing is under way any more: it isn't live.
    /// </summary>
    static async Task<(VersionSwitch? Waits, string? Why)> AfterYesAsync(WordBook w, string taf, int n, bool untilItsCard, TrialCalls calls, Func<TimeSpan, Task>? wait)
    {
        for (var looks = 1; ; looks++)
        {
            var now = await LookAsync(taf, calls);
            if (!calls.Current()) return (null, null);
            if (untilItsCard && WaitsForCard(now.Switch, n)) return (now.Switch, null);
            if (IsLive(now.Versions, n)) return (null, null);
            if (looks == Looks)
                return (null, now is { Versions: not null, Switch: null } ? w.Get("version.not_live", ("n", N(n)), ("why", "")).Trim() : null);
            await (wait ?? Task.Delay)(LookEvery);
        }
    }

    /// <summary>How often, and how many times, what came of the phone's yes is read.</summary>
    internal static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);
    internal const int Looks = 9;

    /// <summary>
    /// The version's Card, as it was read here, asked of the phone: KIFF's confirm of that draft at that version. Its yes ends the switch at
    /// tafs cloud, at a read of the versions, so they're read until it's live. A Card confirmed already isn't asked for again. Anything else
    /// drops the switch, so the taf runs as it was; where the phone had said yes all the same, tafs cloud goes live in place of dropping it.
    /// </summary>
    public static async Task<SwitchResult> AskCardAsync(WordBook w, string taf, int n, AgentDraft shown,
        Func<AskService, HttpMethod, string, byte[], Task<CloudRead?>> ask, TrialCalls calls, Func<TimeSpan, Task>? wait = null)
    {
        var (path, body) = TafTrials.Confirm(shown.Id, shown.Version, asTrial: false);
        var asked = shown.Signed ? null : await ask(AskService.Kiff, HttpMethod.Post, path, body);
        if (!calls.Current()) return new(false);
        if (shown.Signed || asked?.Answer is not null) return new(false, Why: (await AfterYesAsync(w, taf, n, untilItsCard: false, calls, wait)).Why);
        var why = await CancelAsync(w, taf, calls);
        return new(false, Why: asked?.Why ?? why);
    }

    /// <summary><c>POST</c>, with nothing in it: version n's Card made ready to be read before anybody is asked for a yes to it.</summary>
    public static string ReadyPath(string taf, int n) => Version(taf, n) + "/ready";

    /// <summary>
    /// Why a version's Card, as read on its sheet, takes no yes here; none where it may. A draft that connects an app is one yes for
    /// the whole job, as Coach's card has it (<see cref="ApprovalCard.PhoneCardAsk"/>): only while the lines drawn name every app it
    /// connects, and only on the phone, never with this PC's own key. So the sheet says so, and its Install this version rests.
    /// </summary>
    /// <param name="asksPhone">This PC asks a phone for its yes (<c>TafInstalling.AskPhone</c>), rather than signing with its own key.</param>
    public static string? NoYesOnSheet(WordBook w, AgentDraft draft, bool asksPhone) =>
        !draft.WholeJob ? null
        : !draft.NamesItsApps ? w.Get("version.card_unreadable")
        : asksPhone ? null
        : w.Get("approval.device_can_not_approve_phone");

    /// <summary>
    /// What a version's yes would be for, read before it's asked for: the draft tafs cloud made ready, as KIFF keeps it; none where the
    /// version brings no Card to confirm. No switch begins by it, so the taf goes on as it is, and there's nothing to drop at a Not now.
    /// Why, where it can't be: then nothing may be asked for either.
    /// </summary>
    public static async Task<(bool Ready, AgentDraft? Draft, string? Why)> ReadyAsync(WordBook w, string taf, int n, TrialCalls calls)
    {
        // Nothing goes with it: what a draft says comes from tafs cloud's record and KIFF, and never from a computer.
        var made = await calls.Cloud(HttpMethod.Post, ReadyPath(taf, n), "{}"u8.ToArray());
        if (!calls.Current()) return (false, null, null);
        if (made.Answer is not { ValueKind: JsonValueKind.Object } a)
            return (false, null, made.Words is { Length: > 0 } words ? words
                : w.Get("version.cant_go_live", ("n", N(n)), ("why", made.Why ?? w.Get("error.offline"))));
        if (Lenient.Text(a, "draft") is not { Length: > 0 } draft) return (true, null, null);
        var (read, why) = await CardAsync(w, draft, calls);
        return calls.Current() ? (read is not null, read, why) : (false, null, null);
    }

    /// <summary>
    /// Install, once its Card was read here (<paramref name="shown"/>; none where it brings none): the switch asked of the phone. A phone
    /// that takes the version and its Card on one yes ends there. Where it waits for its Card still, that very draft is asked for next,
    /// with no second sheet, and only while the page that asked is <paramref name="open"/>: once it's left nothing more is asked, and the
    /// version waits for Finish. Another draft than the one read, or another version of it, is shown first and never asked for.
    /// </summary>
    public static async Task<SwitchResult> InstallByPhoneAsync(WordBook w, string taf, int n, AgentDraft? shown, Func<bool> open,
        Func<AskService, HttpMethod, string, byte[], Task<CloudRead?>> ask, TrialCalls calls, Func<TimeSpan, Task>? wait = null)
    {
        var (waits, why) = await AskAsync(w, taf, n, ask, calls, wait);
        if (!calls.Current()) return new(false);
        if (waits?.Draft is not { } id) return new(false, Why: why);
        var (draft, unread) = await CardAsync(w, id, calls);
        if (!calls.Current()) return new(false);
        if (draft is null) return new(false, Why: unread);
        if (shown is null || draft.Id != shown.Id || draft.Version != shown.Version) return new(false, Changed: draft, Why: w.Get("version.out_of_date_card"));
        if (!open()) return new(false);
        return await AskCardAsync(w, taf, n, draft, ask, calls, wait);
    }

    static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Begins the switch, as the iPad's <c>prepareSwitch</c>: from here nothing of the taf runs. Refused while a run of it is
    /// going or waiting (409): tafs cloud's words, and Stop it and install.
    /// </summary>
    public static async Task<SwitchBegun> BeginAsync(WordBook w, string taf, int n, bool redraft, bool stopBlocking, TrialCalls calls)
    {
        var begun = await calls.Cloud(HttpMethod.Post, Path(taf, n), Body(redraft, stopBlocking));
        if (!calls.Current()) return new(null, null);
        if (begun.Answer is { } a)
            return Read(a) is { } sw ? new SwitchBegun(sw, null) { Stopped = ReadStopped(a), StoppedWords = StoppedWordsOf(a) }
                : new(null, w.Get("version.cant_go_live", ("n", N(n)), ("why", w.Get("kiff.kiff_did_not_answer_expected"))));
        if (begun.Status == 409 && begun.Words is { Length: > 0 } words) return new(null, words, Blocked: true);
        return new(null, w.Get("version.cant_go_live", ("n", N(n)), ("why", begun.Why ?? w.Get("error.offline"))), Blocked: begun.Status == 409);
    }

    /// <summary>The Card the switch waits for, as KIFF keeps it, read before Windows Hello; or why not.</summary>
    public static async Task<(AgentDraft? Draft, string? Why)> CardAsync(WordBook w, string draft, TrialCalls calls)
    {
        var (read, why) = KiffDrafts.ReadVersions(w, await calls.KiffGet(KiffDrafts.Path(draft)));
        return read is not null ? (read, null) : (null, w.Get("version.card_not_read", ("why", why ?? "")));
    }

    /// <summary>Not now, as the iPad's <c>cancelSwitch</c>: the switch dropped, the taf runs as it was. None, else why.</summary>
    public static async Task<string?> CancelAsync(WordBook w, string taf, TrialCalls calls)
    {
        var dropped = await calls.Cloud(HttpMethod.Delete, SwitchingPath(taf), null);
        return dropped.Answer is not null ? null : w.Get("version.switch_not_cancelled", ("why", dropped.Why ?? w.Get("error.offline")));
    }

    /// <summary>
    /// Install, as the iPad's <c>useVersion</c>: the switch begun again (the same one when it's under way), then:
    /// <list type="bullet">
    /// <item>With a Card: the draft read is the one shown (<paramref name="shown"/>, the same id and version), else it's shown
    /// again and the switch dropped; one Windows Hello, this PC's passkey, confirms it in KIFF unless KIFF has it already; KIFF saying a Card moved on
    /// since it was drafted is "Draft its Card again".</item>
    /// <item>Without: the install is this PC's signed act (docs/api.md, <c>…/live</c>), as a removal is: one Windows Hello, the
    /// passkey asserting over this <c>POST …/live</c> and its exact body, and tafs cloud has KIFF check it.</item>
    /// </list>
    /// Then the version goes live. Windows Hello closed drops the switch, and the taf runs as it was.
    /// </summary>
    public static async Task<SwitchResult> InstallAsync(WordBook w, string taf, string name, int n, AgentDraft? shown, SwitchCalls switching)
    {
        var calls = switching.Calls;
        var none = new SwitchResult(false);
        var begun = await BeginAsync(w, taf, n, redraft: false, stopBlocking: false, calls);
        if (begun.Switch is not { } sw) return begun.Why is null ? none : new(false, Why: begun.Why);
        async Task<SwitchResult> Dropped(SwitchResult result)
        {
            if (calls.Current()) await CancelAsync(w, taf, calls);
            return result;
        }

        if (sw.Draft is { } id)
        {
            // Nothing shown, nothing signed.
            if (shown is null) return none;
            var (draft, why) = await CardAsync(w, id, calls);
            if (!calls.Current()) return none;
            if (draft is null) return new(false, Why: why);
            // A claimed draft is later than confirmed, its Cards issued all the same.
            var issued = draft.Signed;
            // What the owner read is what's signed: the same draft at the same version.
            if ((draft.Id != shown.Id || draft.Version != shown.Version) && !issued)
                return await Dropped(new(false, Changed: draft, Why: w.Get("version.out_of_date_card")));
            if (!issued)
            {
                var (path, body) = TafTrials.Confirm(draft.Id, draft.Version, asTrial: false);
                (string Header, string Value) signature;
                try { signature = await calls.SignConfirm(path, body); }
                catch (OperationCanceledException) { return await Dropped(none); }
                catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
                    or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
                {
                    return calls.Current() ? await Dropped(new(false, Why: w.Get("version.install_unconfirmed", ("n", N(n)),
                        ("why", e is PasskeyRefusedException ? e.Message : calls.Why(e))))) : none;
                }
                if (!calls.Current()) return none;
                int status;
                string answer;
                try { (status, answer) = await calls.KiffPost(path, body, signature); }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    return calls.Current() ? new(false, Why: w.Get("version.install_unconfirmed", ("n", N(n)), ("why", w.Get("error.offline")))) : none;
                }
                if (!calls.Current()) return none;
                if (status == 409 && Code(answer) == "card_revised") return new(false, Stale: true, Why: w.Get("version.card_out_of_date", ("n", N(n))));
                if (status is < 200 or > 299)
                    return new(false, Why: w.Get("version.install_unconfirmed", ("n", N(n)), ("why", KiffErrors.Words(w, status, answer))));
            }
        }
        CloudRead live;
        if (sw.Draft is null)
        {
            // No Card changes: the install is signed over the request itself, never a presence alone.
            var (path, body) = (LivePath(taf, n), TafTrials.EmptyBody);
            (string Header, string Value) signature;
            try { signature = await calls.SignConfirm(path, body); }
            catch (OperationCanceledException) { return await Dropped(none); }
            catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
                or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
            {
                return calls.Current() ? await Dropped(new(false, Why: w.Get("version.not_live", ("n", N(n)),
                    ("why", e is PasskeyRefusedException ? e.Message : calls.Why(e))))) : none;
            }
            if (!calls.Current()) return none;
            live = await calls.CloudSigned(path, body, signature);
        }
        else live = await calls.Cloud(HttpMethod.Post, LivePath(taf, n), null);
        if (!calls.Current()) return none;
        if (live.Answer is not null) return new(true);
        var notLive = live.Why ?? w.Get("error.offline");
        return new(false, Why: sw.Draft is null ? w.Get("version.not_live", ("n", N(n)), ("why", notLive))
            : w.Get("version.install_unfinished", ("n", N(n)), ("why", notLive)));
    }

    static string? Code(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Lenient.Text(doc.RootElement, "code") : null;
        }
        catch (JsonException) { return null; }
    }
}
