using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Voice;

/// <summary>
/// Consent A's words in the app's language, as tafs cloud serves them (<c>GET /v1/me/voice</c>, kiff/tafs docs/voice.md).
/// They're never the app's own: the app checks that the served SHA-256 is the hash of exactly what it draws, hashed as tafs
/// cloud hashes them, and draws them only whole.
/// </summary>
public sealed record VoiceConsentWords(string Lang, string Version, string Title, string Body, string Allow, string NotNow, string Sha256)
{
    /// <summary>Strictly: every part a string, or none.</summary>
    public static VoiceConsentWords? Read(JsonElement? o)
    {
        if (o is not { ValueKind: JsonValueKind.Object } v) return null;
        if (Lenient.Text(v, "lang") is not { } lang || Lenient.Text(v, "version") is not { } version
            || Lenient.Text(v, "title") is not { } title || Lenient.Text(v, "body") is not { } body
            || Lenient.Text(v, "allow") is not { } allow || Lenient.Text(v, "not_now") is not { } notNow
            || Lenient.Text(v, "sha256") is not { } sha) return null;
        return new(lang, version, title, body, allow, notNow, sha);
    }

    /// <summary>Read, and kept only where it can be drawn whole.</summary>
    public static VoiceConsentWords? ReadDrawable(JsonElement? o) => Read(o) is { Drawable: true } w ? w : null;

    /// <summary>The hash of exactly these words, as tafs cloud makes it (<c>voiceConsentWords</c>).</summary>
    public string Hash() =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Title}\n{Body}\n[{Allow}] [{NotNow}]\n"))).ToLowerInvariant();

    /// <summary>Drawn only whole: every part there, and the served hash the hash of exactly these words.</summary>
    public bool Drawable =>
        new[] { Version, Title, Body, Allow, NotNow }.All(s => s is not null && ServedWords.Shows(s)) && Sha256 == Hash();

    /// <summary>The yes: the version and hash of the words on the screen, never others.</summary>
    public string Yes() => JsonSerializer.Serialize(new Dictionary<string, string> { ["version"] = Version, ["sha256"] = Sha256 });
}

/// <summary>What a tap on Talk does.</summary>
public abstract record Tap
{
    /// <summary>Consent A first: Allow sends its yes, then the call starts.</summary>
    public sealed record Consent(VoiceConsentWords Words) : Tap;

    /// <summary>The yes stands: the call starts.</summary>
    public sealed record Start : Tap;

    /// <summary>Nothing can start here now: Talk isn't drawn.</summary>
    public sealed record Nothing : Tap;
}

/// <summary>The account's voice, as <c>GET /v1/me/voice</c> (and a yes's answer) says.</summary>
/// <param name="On">Calls may start for the account.</param>
/// <param name="Consent">The version the person said yes to, while that yes stands.</param>
/// <param name="Words">The words in force, where they can be drawn whole; none otherwise.</param>
public sealed record VoiceAccount(bool On, string? Consent, string VersionInForce, VoiceConsentWords? Words)
{
    /// <summary><c>GET</c> the account's voice.</summary>
    public const string MeVoice = "/v1/me/voice";

    /// <summary><c>POST</c> a yes, <c>DELETE</c> to withdraw it (which ends an open call at once).</summary>
    public const string ConsentPath = "/v1/me/voice/consent";

    /// <summary>Strictly where it decides (<c>on</c>, <c>consent</c> null or its version, <c>version_in_force</c>); the words leniently.</summary>
    public static VoiceAccount? Read(JsonElement o)
    {
        if (o.ValueKind != JsonValueKind.Object) return null;
        if (Lenient.Field(o, "on") is not { ValueKind: JsonValueKind.True or JsonValueKind.False } on) return null;
        string? consent = null;
        switch (Lenient.Field(o, "consent"))
        {
            case null or { ValueKind: JsonValueKind.Null }:
                break;
            case { ValueKind: JsonValueKind.Object } c when Lenient.Text(c, "version") is { } v:
                consent = v;
                break;
            default:
                return null;
        }
        if (Lenient.Text(o, "version_in_force") is not { } inForce) return null;
        return new(on.GetBoolean(), consent, inForce, VoiceConsentWords.ReadDrawable(Lenient.Field(o, "words")));
    }

    /// <summary>The person's yes is to the version in force.</summary>
    public bool Consented => Consent == VersionInForce;

    /// <summary>
    /// What a tap does: start where the yes stands, consent A where it can be drawn whole and is the version in force,
    /// nothing otherwise (calls off, or words that can't be drawn).
    /// </summary>
    public Tap OnTap() =>
        !On ? new Tap.Nothing()
        : Consented ? new Tap.Start()
        : Words is { } w && w.Version == VersionInForce ? new Tap.Consent(w)
        : new Tap.Nothing();

    /// <summary>Talk is drawn where tafs cloud's per-taf flag says available and a tap does something.</summary>
    public static bool Talkable(bool available, VoiceAccount? account) => available && account?.OnTap() is not (null or Tap.Nothing);

    /// <summary>
    /// A yes refused with 409 <c>consent_changed</c>: the words now in force, where its answer carries them drawable, to be
    /// shown again.
    /// </summary>
    public static VoiceConsentWords? ConsentChanged(JsonElement body) =>
        Lenient.Text(body, "code") == "consent_changed" ? VoiceConsentWords.ReadDrawable(Lenient.Field(body, "words")) : null;
}

/// <summary>
/// tafs cloud's per-taf flag beside a chat's messages (<c>voice</c> in <c>GET /v1/tafs/{id}/conversation</c>):
/// <c>{available: true}</c>, or <c>{available: false, why}</c>. Read leniently: missing or unreadable means not available.
/// </summary>
public sealed record TafVoice(bool Available, string? Why)
{
    public static TafVoice? Read(JsonElement conversation) =>
        Lenient.Field(conversation, "voice") is { ValueKind: JsonValueKind.Object } v
        && Lenient.Field(v, "available") is { ValueKind: JsonValueKind.True or JsonValueKind.False } a
            ? new(a.GetBoolean(), a.GetBoolean() ? null : Lenient.Text(v, "why"))
            : null;

    /// <summary>Talk may be drawn only where the flag says available.</summary>
    public static bool TalkDrawn(TafVoice? voice) => voice?.Available == true;
}

/// <summary>
/// A call tafs cloud started (<c>POST /v1/tafs/{id}/voice/session</c>): where the relay is, and the ticket and session the
/// hello sends. Neither the ticket nor the session is ever printed.
/// </summary>
public sealed class VoiceStart
{
    public required string Call { get; init; }
    public required string Url { get; init; }
    public required string Ticket { get; init; }
    public required string VoiceSession { get; init; }
    public required long MaxSeconds { get; init; }
    public long? IncludedSecondsLeft { get; init; }
    public long? CreditsPerMinute { get; init; }

    /// <summary>A call in the app's language may go badly: tafs cloud's sentence saying so, as written.</summary>
    public string? LanguageLine { get; init; }

    /// <summary>A call's start, at tafs cloud's id for the taf.</summary>
    public static string SessionPath(string taf) => $"/v1/tafs/{CloudRead.PathPart(taf)}/voice/session";

    /// <summary>
    /// How long a call's start waits for tafs cloud, as the iPhone's: Talk waits while it's asked, and a start sent over a
    /// line that dropped could otherwise hang for the requests' 70 s before Talk can be tapped again.
    /// </summary>
    public static readonly TimeSpan Within = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The start asked with <paramref name="post"/>, cancelled at <see cref="Within"/>: tafs cloud's status and body, or
    /// (0, "") when it didn't answer in time or wasn't reached, which the chat says as "unavailable".
    /// </summary>
    public static Task<(int Status, string Body)> AskWithinAsync(Func<CancellationToken, Task<(int Status, string Body)>> post) =>
        AskWithinAsync(post, Within);

    internal static Task<(int Status, string Body)> AskWithinAsync(Func<CancellationToken, Task<(int Status, string Body)>> post, TimeSpan within) =>
        AskWithinAsync(post, within, TimeProvider.System);

    /// <summary>The same, by the clock given: the tests' own, so the wait's length is checked with no wall clock.</summary>
    internal static async Task<(int Status, string Body)> AskWithinAsync(Func<CancellationToken, Task<(int Status, string Body)>> post, TimeSpan within, TimeProvider time)
    {
        using var cut = new CancellationTokenSource(within, time);
        Task<(int Status, string Body)> asked;
        try { asked = post(cut.Token); }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException) { return (0, ""); }
        // A post that doesn't heed the token still lets Talk back at the wait's end; what it answers later is dropped.
        var late = Task.Delay(Timeout.InfiniteTimeSpan, cut.Token);
        if (await Task.WhenAny(asked, late) != asked)
        {
            _ = asked.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return (0, "");
        }
        try { return await asked; }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException) { return (0, ""); }
    }

    /// <summary>
    /// The start's body: the app's language, as the call is spoken in it, and this PC's zone where Windows names one as
    /// IANA does, so a "tomorrow at 9" said in the call is this PC's 9.
    /// </summary>
    public static string Body(string lang, string? timeZone)
    {
        var body = new Dictionary<string, string> { ["lang"] = lang };
        if (timeZone is { Length: > 0 }) body["time_zone"] = timeZone;
        return JsonSerializer.Serialize(body);
    }

    /// <summary>Opened only on a <c>wss://</c> address with a ticket and a session.</summary>
    public static VoiceStart? Read(JsonElement o)
    {
        if (Lenient.Text(o, "call") is not { } call || Lenient.Text(o, "url") is not { } url
            || Lenient.Text(o, "ticket") is not { } ticket || Lenient.Text(o, "voice_session") is not { } session
            || Lenient.Long(o, "max_seconds") is not { } max) return null;
        var start = new VoiceStart
        {
            Call = call,
            Url = url,
            Ticket = ticket,
            VoiceSession = session,
            MaxSeconds = max,
            IncludedSecondsLeft = Lenient.Long(o, "included_seconds_left"),
            CreditsPerMinute = Lenient.Long(o, "credits_per_minute"),
            LanguageLine = Lenient.Text(o, "language_line") is { } l && !string.IsNullOrWhiteSpace(l) ? l : null,
        };
        return start.Openable ? start : null;
    }

    bool Openable =>
        Url.StartsWith("wss://", StringComparison.Ordinal) && Url.Length > "wss://".Length
        && !string.IsNullOrWhiteSpace(Ticket) && !string.IsNullOrWhiteSpace(VoiceSession) && MaxSeconds > 0;

    /// <summary>
    /// The minutes line under the line on where the voice goes: the plan's whole minutes left, rounded down, while one is
    /// left, else the credits a minute; none without either. The day's safety cap is never shown as minutes left.
    /// </summary>
    public string? MinutesLine(WordBook w) =>
        IncludedSecondsLeft is >= 60 and var s
            ? w.Get("voice.call.minutes_left", ("minutes", (s / 60).ToString(CultureInfo.InvariantCulture)))
            : CreditsPerMinute is { } c
                ? w.Get("voice.call.uses_credits", ("credits", c.ToString(CultureInfo.InvariantCulture)))
                : null;

    /// <summary>Never the ticket or the session.</summary>
    public override string ToString() => $"VoiceStart {{ Call = {Call}, Url = {Url}, MaxSeconds = {MaxSeconds} }}";
}

/// <summary>A start tafs cloud refused: consent A again, or tafs cloud's own words for it.</summary>
public abstract record Refused
{
    /// <summary>Consent A first (403 <c>consent_a</c>): the words in force, where they can be drawn whole.</summary>
    public sealed record Consent(VoiceConsentWords? Words) : Refused;

    /// <summary>tafs cloud's own sentence (<c>line</c>), as written, else its message; the app keeps no line of its own for any code.</summary>
    public sealed record Said(string Line) : Refused;

    /// <summary>A refused start's answer: <c>consent_a</c> asks again; any other says tafs cloud's words, or the app's "Voice isn't available right now" where it gave none.</summary>
    public static Refused Read(string body, WordBook w)
    {
        JsonElement v = default;
        try { v = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { }
        string? Said(string k) => Lenient.Text(v, k) is { } s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        if (Said("code") == "consent_a") return new Consent(VoiceConsentWords.ReadDrawable(Lenient.Field(v, "words")));
        return new Refused.Said(Said("line") ?? Said("message") ?? w.Get("voice.call.unavailable"));
    }
}

public static class VoiceEnded
{
    /// <summary>Why a call ended, as the relay says, in the app's words.</summary>
    public static string Line(string reason, WordBook w) => w.Get(reason switch
    {
        "credits" => "voice.call.ended_credits",
        "time" => "voice.call.ended_limit",
        "day" => "voice.minutes_out",
        _ => "voice.call.ended",
    });
}
