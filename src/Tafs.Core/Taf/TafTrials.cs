using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>
/// A taf's open trial, as the iPad's <c>TafsCloud.OpenTrial</c>: the owner chats with version <paramref name="N"/> under a trial
/// Card of its own (KIFF's <paramref name="Draft"/>, trying), while the live version keeps its schedule, Card and budget. One a
/// taf. Its guidance is tafs cloud's words: a badge ("Trial"), a title ("Trying version 2"), what the version changes, the task
/// to try it with, and when it ends unused; an older tafs cloud sends none of them. A trial with no Card of its own
/// (<paramref name="Cardless"/>, a taf that works only from its doors) has no <paramref name="Draft"/>: its calls go under the
/// live Cards, decided and never sent, and <paramref name="Lines"/> are tafs cloud's words for it.
/// </summary>
public sealed record OpenTrial(string Id, int N, string? Draft, string? Session, string? Label = null, string? Title = null,
    string? Changed = null, string? Try = null, DateTimeOffset? Ends = null, bool Cardless = false, IReadOnlyList<string>? Lines = null)
{
    /// <summary>Its chat's name, as the menu names it: "Refunds · v2".</summary>
    public string ChatName(WordBook w, string taf) => w.Get("version.trial.chat_name", ("taf", taf), ("n", N.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Its line under that name: its title (else "Trying version 2"), and "ends 24 Nov if unused".</summary>
    public string Line(WordBook w, TimeZoneInfo zone) =>
        string.Join(" · ", new[]
        {
            Title ?? w.Get("version.trial.trying", ("n", N.ToString(CultureInfo.InvariantCulture))),
            Ends is { } ends ? w.Get("version.trial.ends_if_unused", ("date", Day(w, ends, zone))) : null,
        }.OfType<string>());

    /// <summary>
    /// What the trial is, before its first message, as the iPad's <c>TrialScreen.guide</c>: what's new, the task to try it with
    /// (else "Give it a task that uses the change"), then that the live taf keeps working, when it ends, and Install or Go back.
    /// </summary>
    public IReadOnlyList<string> Guide(WordBook w, string taf, TimeZoneInfo zone) =>
        // With no Card of its own, tafs cloud's lines say what it is: never the app's, which speak of a trial Card.
        Cardless && Lines is { Count: > 0 } lines ? lines : new[]
        {
            Changed is { } changed ? w.Get("version.guide.whats_new", ("changed", changed)) : null,
            Try is { } tryWith ? w.Get("version.guide.try_with", ("try_with", tryWith)) : w.Get("version.guide.give_task", ("name", taf)),
            string.Join(" ", new[]
            {
                w.Get("version.guide.keeps_working", ("name", taf)),
                Ends is { } ends ? w.Get("version.guide.trial_ends", ("date", Day(w, ends, zone))) : null,
                w.Get("version.guide.install_or_back"),
            }.OfType<string>()),
        }.OfType<string>().ToList();

    static string Day(WordBook w, DateTimeOffset at, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("d MMM", Tafs.Core.Words.Locale.Culture(w.Language));
}

/// <summary>
/// The Card a version's trial runs under, read before Start trying: KIFF's <paramref name="Draft"/>; or none of its own
/// (<paramref name="Cardless"/>, tafs cloud's lines for it: nothing to confirm in KIFF); or why not. All empty: signed out.
/// </summary>
public sealed record TrialCard(AgentDraft? Draft, IReadOnlyList<string>? Cardless, string? Why);

/// <summary>
/// What Start trying came to: the trial open, or the Card that changed since it was shown (to read again), or why not.
/// </summary>
public sealed record TrialStart(OpenTrial? Open, AgentDraft? Changed, string? Why);

/// <summary>
/// What Install came to: done, or the trial's Card that isn't the one shown (to read again, nothing signed), or why not. All
/// empty: Windows Hello closed, nothing said.
/// </summary>
public sealed record TrialInstall(bool Done, AgentDraft? Changed = null, string? Why = null);

/// <summary>
/// The calls a trial makes, given by the app: tafs cloud's, KIFF's as the session, the confirm signed by this PC's passkey (one
/// Windows Hello; closed, it throws <see cref="OperationCanceledException"/>), the end of a trial signed by this session's device
/// key (taking authority away, so no Windows Hello), and whether the session it began in is still the one signed in.
/// </summary>
/// <param name="Cloud">tafs cloud, as the session: a method, a path and a body (none for a GET or a DELETE).</param>
/// <param name="KiffGet">KIFF's <c>GET</c> of a path, as the session; its refusal in KIFF's words.</param>
/// <param name="SignConfirm">This PC's passkey over KIFF's confirm: a path and its exact body, to its header.</param>
/// <param name="KiffPost">KIFF's <c>POST</c> of a path and body with that header: its status and body.</param>
/// <param name="KiffEnd">KIFF's <c>DELETE</c> of a path, signed by this session's device key: its status and body.</param>
/// <param name="CloudSigned">tafs cloud's <c>POST</c> of a path and its exact body with the passkey's header (SignConfirm's,
/// over that request): a version or a trial with no Card of its own installed, the install being this PC's signed act.</param>
public sealed record TrialCalls(Func<HttpMethod, string, byte[]?, Task<CloudRead>> Cloud, Func<string, Task<CloudRead>> KiffGet,
    Func<string, byte[], Task<(string Header, string Value)>> SignConfirm, Func<string, byte[], (string Header, string Value), Task<(int Status, string Body)>> KiffPost,
    Func<string, Task<(int Status, string Body)>> KiffEnd, Func<bool> Current, Func<Exception, string> Why,
    Func<string, byte[], (string Header, string Value), Task<CloudRead>> CloudSigned);

/// <summary>
/// Trying a version (the iPad's <c>TrialViews</c>): tafs cloud drafts the version's trial Card, the owner reads
/// it, this PC's passkey confirms it in KIFF as a trial, and the trial opens with a chat of its own; Install confirms that Card
/// live and makes the version live; Go back ends the trial's Card in KIFF and tafs cloud deletes its chat.
/// </summary>
public static class TafTrials
{
    static string Taf(string taf) => "/v1/tafs/" + CloudRead.PathPart(taf);

    /// <summary>
    /// The draft of version n's trial Card, as the iPad's <c>trialDraft</c>: <c>POST /v1/tafs/{id}/versions/{n}/try</c>, saying this
    /// app can try a version with no Card of its own (<c>?can=cardless</c>), so a taf that works only from its doors gets
    /// <c>{draft: null, cardless: true}</c> where it would get 409 <c>no_cards</c>.
    /// </summary>
    public static string TryPath(string taf, int n) => Taf(taf) + "/versions/" + n.ToString(CultureInfo.InvariantCulture) + "/try?can=cardless";

    /// <summary>The taf's open trial: read (<c>GET</c>), opened (<c>PUT</c>, once KIFF has it trying), ended (<c>DELETE</c>).</summary>
    public static string Path(string taf) => Taf(taf) + "/trial";

    /// <summary>One message to the trial, as the iPad's <c>trialMessage</c>.</summary>
    public static string MessagesPath(string taf) => Path(taf) + "/messages";

    /// <summary>The trial's chat, read as a taf's thread is, as the iPad's <c>trialConversation</c>.</summary>
    public static string ConversationPath(string taf) => Path(taf) + "/conversation";

    /// <summary>Install, as the iPad's <c>installTrial</c>: once KIFF confirmed its Card live.</summary>
    public static string InstallPath(string taf) => Path(taf) + "/install";

    /// <summary>KIFF ending a draft's trial, as the iPad's <c>KIFFClient.endTrial(draft:)</c>.</summary>
    public static string EndPath(string draft) => KiffDrafts.Path(draft) + "/trial";

    /// <summary>Opening the trial: <c>{"n": 2, "draft": "d_02"}</c>; with no Card of its own, <c>{"n": 2}</c>.</summary>
    public static byte[] OpenBody(int n, string? draft) =>
        Encoding.UTF8.GetBytes((draft is null ? new JsonObject { ["n"] = n } : new JsonObject { ["n"] = n, ["draft"] = draft }).ToJsonString());

    /// <summary>The body a no-Card install signs and sends, exactly: nothing to carry, so <c>{}</c>.</summary>
    public static byte[] EmptyBody => "{}"u8.ToArray();

    /// <summary>
    /// KIFF's confirm of the draft at the version read, as a trial (<c>"as": "trial"</c>, the iPad's <c>confirmDraftAsTrial</c>)
    /// or live (Install, the iPad's <c>confirmDraft</c>).
    /// </summary>
    public static (string Path, byte[] Body) Confirm(string draft, string version, bool asTrial)
    {
        var body = new JsonObject { ["version"] = version };
        if (asTrial) body["as"] = "trial";
        return (KiffDrafts.Path(draft) + "/confirm", Encoding.UTF8.GetBytes(body.ToJsonString()));
    }

    /// <summary>tafs cloud's <c>{"trial": …}</c>: the open trial, or none (<c>null</c>, or one it can't read).</summary>
    public static OpenTrial? Read(JsonElement a) =>
        a.ValueKind == JsonValueKind.Object && Lenient.Field(a, "trial") is { ValueKind: JsonValueKind.Object } t ? Trial(t) : null;

    /// <summary>One open trial as tafs cloud sends it (its answer's <c>trial</c>, or a Home taf's); none it can't read.</summary>
    public static OpenTrial? Trial(JsonElement t)
    {
        if (t.ValueKind != JsonValueKind.Object) return null;
        if (Lenient.Text(t, "id") is not { } id || Lenient.Int(t, "n") is not { } n) return null;
        var draft = Lenient.Text(t, "draft") is { Length: > 0 } d ? d : null;
        // No Card of its own only when tafs cloud says so; any other trial without one can't be read.
        var cardless = Lenient.Bool(t, "cardless") && draft is null;
        if (draft is null && !cardless) return null;
        return new(id, n, draft, Lenient.Text(t, "session"), Lenient.Text(t, "label"), Lenient.Text(t, "title"),
            Lenient.Text(t, "changed"), Lenient.Text(t, "try"), Lenient.At(t, "ends"), cardless, cardless ? Lines(t) : null);
    }

    /// <summary>tafs cloud's <c>words</c>, its lines as they are; none it can't read.</summary>
    static IReadOnlyList<string>? Lines(JsonElement a) =>
        Lenient.Array(a, "words").Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()!).Where(l => l.Length > 0).ToList()
            is { Count: > 0 } lines ? lines : null;

    /// <summary>The draft's id from tafs cloud's <c>{"draft": "d_02"}</c>.</summary>
    static string? DraftId(JsonElement a) => a.ValueKind == JsonValueKind.Object ? Lenient.Text(a, "draft") is { Length: > 0 } d ? d : null : null;

    /// <summary>
    /// The taf's open trial, as the iPad's <c>loadTrial</c>: none when it has none (one that ended elsewhere leaves here too),
    /// or why it couldn't be read.
    /// </summary>
    public static async Task<(OpenTrial? Open, string? Why)> LoadAsync(WordBook w, string taf, Func<string, Task<CloudRead>> read)
    {
        var answer = await read(Path(taf));
        if (answer.Answer is { } a) return (Read(a), null);
        return (null, w.Get("version.trial.not_read", ("why", answer.Why ?? w.Get("error.offline"))));
    }

    /// <summary>
    /// The Card a trial of version n runs under, as the owner reads it before Windows Hello (the iPad's <c>trialCard</c>):
    /// the draft tafs cloud prepares for it, as KIFF keeps it; or why not, "Version 2's trial Card couldn't be read."
    /// </summary>
    public static async Task<TrialCard> CardAsync(WordBook w, string taf, int n, TrialCalls calls)
    {
        var tried = await calls.Cloud(HttpMethod.Post, TryPath(taf, n), null);
        if (!calls.Current()) return new(null, null, null);
        TrialCard Unread(string why) => new(null, null, w.Get("version.trial.card_not_read", ("n", N(n)), ("why", why)));
        if (tried.Answer is not { } a) return Unread(tried.Why ?? w.Get("error.offline"));
        if (DraftId(a) is not { } id)
        {
            // No Card of its own, as tafs cloud says: its lines are shown, and nothing is read from KIFF.
            if (a.ValueKind == JsonValueKind.Object && Lenient.Bool(a, "cardless")) return new(null, Lines(a) ?? [], null);
            return Unread(w.Get("kiff.kiff_did_not_answer_expected"));
        }
        var read = await calls.KiffGet(KiffDrafts.Path(id));
        if (!calls.Current()) return new(null, null, null);
        var (draft, why) = KiffDrafts.ReadVersions(w, read);
        return draft is not null ? new(draft, null, null) : Unread(why ?? "");
    }

    /// <summary>
    /// Start trying version n with no Card of its own, as tafs cloud answered Try (a taf that works only from its doors):
    /// <c>PUT …/trial {n}</c>, nothing to confirm in KIFF and no Windows Hello, since the trial is given no authority. tafs cloud
    /// works it out again; only a trial it opens with no Card is taken for one.
    /// </summary>
    public static async Task<TrialStart> StartCardlessAsync(WordBook w, string taf, int n, TrialCalls calls)
    {
        var opened = await calls.Cloud(HttpMethod.Put, Path(taf), OpenBody(n, null));
        if (!calls.Current()) return new(null, null, null);
        TrialStart Failed(string why) => new(null, null, w.Get("version.trial.not_started", ("n", N(n)), ("why", why)));
        if (opened.Answer is not { } o) return Failed(opened.Why ?? w.Get("error.offline"));
        return Read(o) is { Cardless: true } open ? new(open, null, null) : Failed(w.Get("kiff.kiff_did_not_answer_expected"));
    }

    /// <summary>
    /// Start trying version n, as the iPad's <c>startTrying</c>: the very draft the owner read (<paramref name="shown"/>), read
    /// again by its id, never drafted again, is the one signed, at the version shown; changed since, it's shown again to read.
    /// One Windows Hello, this PC's passkey, confirms it in KIFF as a trial; only a KIFF that answers "trying" runs one, and only
    /// then does tafs cloud open it. Windows Hello closed sends nothing and says nothing.
    /// </summary>
    public static async Task<TrialStart> StartAsync(WordBook w, string taf, int n, AgentDraft shown, TrialCalls calls)
    {
        var none = new TrialStart(null, null, null);
        TrialStart Failed(string why) => new(null, null, w.Get("version.trial.not_started", ("n", N(n)), ("why", why)));
        var (draft, why) = KiffDrafts.ReadVersions(w, await calls.KiffGet(KiffDrafts.Path(shown.Id)));
        if (!calls.Current()) return none;
        if (draft is null) return new(null, null, w.Get("version.trial.cant_try", ("n", N(n)), ("why", why ?? "")));
        // What the owner read is what's signed: the same draft at the same version, else it's read again.
        if (draft.Id != shown.Id || draft.Version != shown.Version) return new(null, draft, w.Get("version.trial.changed"));

        var (path, body) = Confirm(draft.Id, draft.Version, asTrial: true);
        (string Header, string Value) signature;
        try { signature = await calls.SignConfirm(path, body); }
        catch (OperationCanceledException) { return none; }
        catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
            or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
        {
            return calls.Current() ? Failed(e is PasskeyRefusedException ? e.Message : calls.Why(e)) : none;
        }
        if (!calls.Current()) return none;
        int status;
        string answer;
        try { (status, answer) = await calls.KiffPost(path, body, signature); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return calls.Current() ? Failed(w.Get("error.offline")) : none; }
        if (!calls.Current()) return none;
        if (status is < 200 or > 299) return Failed(KiffErrors.Words(w, status, answer));
        // Only a KIFF that runs trials answers "trying"; anything else is never taken for a trial.
        var confirmed = Status(answer);
        if (confirmed != "trying")
            return new(null, null, confirmed == "confirmed" ? w.Get("version.not_a_trial.confirmed")
                : w.Get("version.not_a_trial.other", ("status", confirmed ?? "")));

        var opened = await calls.Cloud(HttpMethod.Put, Path(taf), OpenBody(n, draft.Id));
        if (!calls.Current()) return none;
        if (opened.Answer is not { } o) return Failed(opened.Why ?? w.Get("error.offline"));
        return Read(o) is { } open ? new(open, null, null) : Failed(w.Get("kiff.kiff_did_not_answer_expected"));
    }

    static string? Status(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Lenient.Text(doc.RootElement, "status") : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The trial's Card as KIFF keeps it, shown before Install asks Windows Hello; or why not.</summary>
    public static async Task<(AgentDraft? Draft, string? Why)> TrialCardAsync(WordBook w, OpenTrial open, TrialCalls calls)
    {
        // No Card of its own: nothing in KIFF to read.
        if (open.Draft is not { } id) return (null, null);
        var (draft, why) = KiffDrafts.ReadVersions(w, await calls.KiffGet(KiffDrafts.Path(id)));
        return draft is not null ? (draft, null) : (null, w.Get("version.trial.card_not_read", ("n", N(open.N)), ("why", why ?? "")));
    }

    /// <summary>
    /// Install, as the iPad's <c>installTrial</c>: the trial's Card confirmed live with one Windows Hello, at exactly the version
    /// the Install question showed (<paramref name="shownVersion"/>); a Card that isn't that one is shown again, nothing signed.
    /// KIFF having it confirmed already grants nothing new: no Windows Hello. Then tafs cloud makes the version live and ends the
    /// trial.
    /// <para>On a PC that approves nothing, <paramref name="ask"/> asks a phone for that same confirm. What came of it is read from KIFF
    /// and never taken from the phone's yes, so nothing is installed before KIFF has the Card confirmed. A trial with no Card of its own
    /// isn't asked for: its install is itself what's signed, and no phone draws that one yet.</para>
    /// </summary>
    public static async Task<TrialInstall> InstallAsync(WordBook w, string taf, OpenTrial open, string? shownVersion, TrialCalls calls,
        Func<AskService, HttpMethod, string, byte[], Task<CloudRead?>>? ask = null, Func<TimeSpan, Task>? wait = null)
    {
        var none = new TrialInstall(false);
        TrialInstall Unfinished(string why) => new(false, Why: w.Get("version.trial.install_unfinished", ("n", N(open.N)), ("why", why)));
        if (open.Draft is not { } id)
            return ask is null ? await InstallCardlessAsync(w, taf, open, calls) : new(false, Why: w.Get("approval.device_can_not_approve_approve"));
        var read = await calls.KiffGet(KiffDrafts.Path(id));
        if (!calls.Current()) return none;
        var (draft, why) = KiffDrafts.ReadVersions(w, read);
        if (draft is null) return Unfinished(why ?? "");
        if (!draft.Confirmed)
        {
            // What the owner read is what's signed: another version, it's read again.
            if (draft.Version != shownVersion) return new(false, draft, w.Get("version.out_of_date_card"));
            var (path, body) = Confirm(draft.Id, draft.Version, asTrial: false);
            if (ask is not null)
            {
                var asked = await ask(AskService.Kiff, HttpMethod.Post, path, body);
                if (!calls.Current()) return none;
                if (asked?.Answer is null) return asked?.Why is { } unasked ? Unfinished(unasked) : none;
                if (!await ConfirmedAsync(w, id, calls, wait)) return calls.Current() ? new(false, Why: w.Get("version.trial.install_unfinished", ("n", N(open.N)), ("why", "")).Trim()) : none;
                return await FinishAsync();
            }
            (string Header, string Value) signature;
            try { signature = await calls.SignConfirm(path, body); }
            catch (OperationCanceledException) { return none; }
            catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
                or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
            {
                return calls.Current() ? Unfinished(e is PasskeyRefusedException ? e.Message : calls.Why(e)) : none;
            }
            if (!calls.Current()) return none;
            try
            {
                var (status, answer) = await calls.KiffPost(path, body, signature);
                if (!calls.Current()) return none;
                if (status is < 200 or > 299) return Unfinished(KiffErrors.Words(w, status, answer));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return calls.Current() ? Unfinished(w.Get("error.offline")) : none; }
        }
        return await FinishAsync();

        async Task<TrialInstall> FinishAsync()
        {
            var installed = await calls.Cloud(HttpMethod.Post, InstallPath(taf), null);
            if (!calls.Current()) return none;
            return installed.Answer is not null ? new(true) : Unfinished(installed.Why ?? w.Get("error.offline"));
        }
    }

    /// <summary>Whether KIFF has the draft confirmed, read after the phone's yes, which counts a moment before KIFF has acted on it.</summary>
    static async Task<bool> ConfirmedAsync(WordBook w, string draft, TrialCalls calls, Func<TimeSpan, Task>? wait)
    {
        for (var looks = 1; ; looks++)
        {
            var (now, _) = KiffDrafts.Read(w, await calls.KiffGet(KiffDrafts.Path(draft)));
            if (!calls.Current()) return false;
            if (now is { Confirmed: true }) return true;
            if (looks == TafSwitch.Looks) return false;
            await (wait ?? Task.Delay)(TafSwitch.LookEvery);
        }
    }

    /// <summary>
    /// Install a trial with no Card of its own, as <c>…/live</c> is for a version with no Card draft: this PC's passkey asserts
    /// over the install request itself (<c>POST …/trial/install</c> and its exact body), with one Windows Hello, and tafs cloud
    /// has KIFF check it. Windows Hello closed sends nothing and says nothing.
    /// </summary>
    static async Task<TrialInstall> InstallCardlessAsync(WordBook w, string taf, OpenTrial open, TrialCalls calls)
    {
        var none = new TrialInstall(false);
        TrialInstall Unfinished(string why) => new(false, Why: w.Get("version.trial.install_unfinished", ("n", N(open.N)), ("why", why)));
        var (path, body) = (InstallPath(taf), EmptyBody);
        (string Header, string Value) signature;
        try { signature = await calls.SignConfirm(path, body); }
        catch (OperationCanceledException) { return none; }
        catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
            or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
        {
            return calls.Current() ? Unfinished(e is PasskeyRefusedException ? e.Message : calls.Why(e)) : none;
        }
        if (!calls.Current()) return none;
        var installed = await calls.CloudSigned(path, body, signature);
        if (!calls.Current()) return none;
        return installed.Answer is not null ? new(true) : Unfinished(installed.Why ?? w.Get("error.offline"));
    }

    /// <summary>
    /// Go back, as the iPad's <c>goBackFromTrial</c>: KIFF ends the trial's Card, signed by this session's device key (it takes
    /// authority away, so no Windows Hello; one KIFF had ended already, 404 or 409, counts as ended); then tafs cloud ends the
    /// trial and deletes its chat. None once done, else why ("The trial didn't end.").
    /// </summary>
    public static async Task<string?> GoBackAsync(WordBook w, string taf, OpenTrial open, TrialCalls calls)
    {
        string NotEnded(string why) => w.Get("version.trial.not_ended", ("why", why));
        // No Card of its own: nothing in KIFF to end, so only tafs cloud's trial.
        if (open.Draft is { } id)
        try
        {
            var (status, answer) = await calls.KiffEnd(EndPath(id));
            if (!calls.Current()) return "";
            if (status is (< 200 or > 299) and not (404 or 409)) return NotEnded(KiffErrors.Words(w, status, answer));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return calls.Current() ? NotEnded(w.Get("error.offline")) : ""; }
        catch (Exception e) when (e is InvalidDataException or System.Runtime.InteropServices.COMException
            or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
        {
            return calls.Current() ? NotEnded(calls.Why(e)) : "";
        }
        var ended = await calls.Cloud(HttpMethod.Delete, Path(taf), null);
        if (!calls.Current()) return "";
        return ended.Answer is not null ? null : NotEnded(ended.Why ?? w.Get("error.offline"));
    }

    static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
}
