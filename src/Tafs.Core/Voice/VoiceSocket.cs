using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Voice;

/// <summary>
/// A voice call's socket with the relay (kiff/tafs <c>contracts/voice-call-socket.json</c>): the hello first, then 16-bit
/// PCM at 24 kHz mono both ways, and the relay's messages, read strictly. A text the contract doesn't name ends the call;
/// audio that isn't whole 16-bit PCM of at most 16 KB is dropped. The app decides nothing, masks nothing and holds no key:
/// it shows what the relay says.
/// </summary>
public static class VoiceSocket
{
    /// <summary>24 kHz, mono, 16-bit little-endian, both ways.</summary>
    public const int SampleRate = 24_000;

    /// <summary>The largest audio frame either side sends.</summary>
    public const int MaxFrame = 16 * 1024;

    /// <summary>The hello goes first, within this, or the relay ends the call.</summary>
    public static readonly TimeSpan HelloWithin = TimeSpan.FromSeconds(5);

    /// <summary>How long the socket has to open, both dials together: a relay waking from zero takes about 24 s.</summary>
    public static readonly TimeSpan OpenWithin = TimeSpan.FromSeconds(30);

    /// <summary>How long one dial's TLS and WebSocket handshake may take.</summary>
    public static readonly TimeSpan HandshakeWithin = TimeSpan.FromSeconds(25);

    /// <summary>A first socket that fails before it opens is dialled once more, this long after.</summary>
    public static readonly TimeSpan RedialAfter = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The line a socket's failure leaves in the log, as the phones write it: numbers only, never the address, the ticket or
    /// the session.
    /// </summary>
    public static string SocketFailedLine(int status, bool opened, long afterMs) =>
        $"voice_socket_failed status={status} opened={(opened ? "true" : "false")} after_ms={Math.Max(afterMs, 0)}";

    /// <summary>The first message: the start's ticket and session, never printed.</summary>
    public static string Hello(VoiceStart start) => JsonSerializer.Serialize(new Dictionary<string, string>
    {
        ["type"] = "hello",
        ["ticket"] = start.Ticket,
        ["voice_session"] = start.VoiceSession,
    });

    /// <summary>The tap during a call: cancels the send in its window, or stops the run.</summary>
    public const string Stop = """{"type":"stop"}""";

    public const string Hangup = """{"type":"hangup"}""";

    /// <summary>
    /// Mute or Unmute (<c>{type: mute, on}</c>): the relay is told, so a muted call isn't ended for being quiet. The frames go
    /// on, as silence of the same length, never none.
    /// </summary>
    public static string Mute(bool on) => on ? """{"type":"mute","on":true}""" : """{"type":"mute","on":false}""";

    /// <summary>A frame of silence as long as <paramref name="frame"/>: what goes while the call is muted.</summary>
    public static byte[] Silence(ReadOnlySpan<byte> frame) => new byte[frame.Length];

    /// <summary>How long the call has lasted, as the call bar shows it: 0:42, 12:05, 1:02:03.</summary>
    public static string CallTime(TimeSpan lasted)
    {
        var s = Math.Max(0, (long)lasted.TotalSeconds);
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    /// <summary>The microphone's counts go to the relay this often while the call is open, as the phones send theirs.</summary>
    public static readonly TimeSpan MicEvery = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The microphone's counts so far, as <c>{type: mic}</c> with the relay's keys: whole numbers from 0 to 2^31−1, each
    /// count held there once it gets that far.
    /// </summary>
    public static string Mic(MicCounts c)
    {
        static long Whole(long n) => Math.Clamp(n, 0, int.MaxValue);
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "mic",
            ["buffers"] = Whole(c.Buffers),
            ["converted"] = Whole(c.Converted),
            ["failed"] = Whole(c.Failed),
            ["bytes"] = Whole(c.Bytes),
            ["channels"] = 1,
            ["rate"] = SampleRate,
            ["sent"] = Whole(c.Sent),
            ["send_failed"] = Whole(c.SendFailed),
            ["processed"] = c.Processed ? 1 : 0,
            ["peak"] = Whole(c.Peak),
            ["played"] = Whole(c.Played),
            ["play_dropped"] = Whole(c.PlayDropped),
        });
    }

    /// <summary>A frame's loudest sample, 0 to 32768 (the most negative sample counts as 32768); 0 for one that isn't audio.</summary>
    public static int Peak(ReadOnlySpan<byte> frame)
    {
        if (!AudioOk(frame)) return 0;
        var most = 0;
        for (var i = 0; i < frame.Length; i += 2)
            most = Math.Max(most, Math.Abs((int)(short)(frame[i] | (frame[i + 1] << 8))));
        return most;
    }

    /// <summary>An audio frame either way: whole 16-bit samples, not empty, at most 16 KB.</summary>
    public static bool AudioOk(ReadOnlySpan<byte> frame) => frame.Length > 0 && frame.Length % 2 == 0 && frame.Length <= MaxFrame;

    /// <summary>How loud a frame is, 0 to 1 (its RMS against full scale, doubled and capped): the call's rings follow it.</summary>
    public static double Level(ReadOnlySpan<byte> frame)
    {
        if (!AudioOk(frame)) return 0;
        double sum = 0;
        for (var i = 0; i < frame.Length; i += 2)
        {
            var x = (short)(frame[i] | (frame[i + 1] << 8)) / 32768.0;
            sum += x * x;
        }
        return Math.Min(Math.Sqrt(sum / (frame.Length / 2)) * 2, 1);
    }
}

/// <summary>
/// What the microphone did since the call's socket opened: each frame it gave (<see cref="Buffers"/>), those that were whole
/// 16-bit PCM (<see cref="Converted"/>, with their <see cref="Bytes"/>) or not (<see cref="Failed"/>), the sends of those
/// to the relay (<see cref="Sent"/>, <see cref="SendFailed"/>), whether the microphone opened for voice processing, and the
/// loudest sample so far.
/// </summary>
public sealed class MicCounts
{
    public long Buffers, Converted, Failed, Bytes, Sent, SendFailed, Peak;
    public bool Processed;

    /// <summary>
    /// The taf's voice: frames the speaker took (<c>played</c>), and frames it didn't (<c>play_dropped</c>: no speaker, or
    /// End call already tapped), so the relay's end says whether the taf was heard or none came.
    /// </summary>
    public long Played, PlayDropped;

    /// <summary>One frame from the microphone, counted: true where it's audio to send.</summary>
    public bool Heard(ReadOnlySpan<byte> frame)
    {
        Buffers++;
        if (!VoiceSocket.AudioOk(frame))
        {
            Failed++;
            return false;
        }
        Converted++;
        Bytes += frame.Length;
        Peak = Math.Max(Peak, VoiceSocket.Peak(frame));
        return true;
    }
}

/// <summary>What the relay says doing.</summary>
public enum Doing { Listening, Heard, Holding, Sending, Working, Speaking }

/// <summary>A message from the relay, read strictly.</summary>
public abstract record FromRelay
{
    /// <param name="WindowMs">For Sending: the request goes to the taf after this window, unless the tap cancels it.</param>
    public sealed record State(Doing Doing, long WindowMs = 0) : FromRelay;

    /// <summary>Stop playing now.</summary>
    public sealed record Flush : FromRelay;

    /// <summary>The person's words as heard.</summary>
    public sealed record Words(string Turn, string Text) : FromRelay;

    /// <summary>The voice's own note: shown labelled, never sent.</summary>
    public sealed record Note(string Text) : FromRelay;

    /// <summary>What went to the taf, as a message in its chat.</summary>
    public sealed record Sent(string Message, string Text) : FromRelay;

    public sealed record Cancelled : FromRelay;

    /// <summary>A call held for the person: its card's id.</summary>
    public sealed record Held(string Card) : FromRelay;

    public sealed record Ended(string Reason) : FromRelay;

    /// <summary>
    /// A message whose type the contract doesn't name: read and left, never shown and never a hang-up, so a type the relay
    /// adds later can't end a call on an app built before it.
    /// </summary>
    public sealed record Other(string Type) : FromRelay;

    /// <summary>The types the contract names. Any other type is <see cref="Other"/>.</summary>
    static readonly HashSet<string> Named = ["state", "flush", "words", "note", "sent", "cancelled", "held", "ended"];

    /// <summary>
    /// None for what isn't a message (not JSON, or no type) or a named type that isn't as the contract says: the call
    /// ends. A type the contract doesn't name is <see cref="Other"/>.
    /// </summary>
    public static FromRelay? Read(string text)
    {
        JsonElement v;
        try { v = JsonDocument.Parse(text).RootElement.Clone(); }
        catch (JsonException) { return null; }
        string? S(string k) => Lenient.Text(v, k);
        if (S("type") is { } type && !Named.Contains(type)) return new Other(type);
        return S("type") switch
        {
            "state" => S("state") switch
            {
                "listening" => new State(Doing.Listening),
                "heard" => new State(Doing.Heard),
                "holding" => new State(Doing.Holding),
                "sending" when Lenient.Long(v, "window_ms") is >= 0 and var ms => new State(Doing.Sending, ms),
                "working" => new State(Doing.Working),
                "speaking" => new State(Doing.Speaking),
                _ => null,
            },
            "flush" => new Flush(),
            "words" when S("turn") is { } turn && S("text") is { } t => new Words(turn, t),
            "note" when S("text") is { } t => new Note(t),
            "sent" when S("message") is { } m && S("text") is { } t => new Sent(m, t),
            "cancelled" => new Cancelled(),
            "held" when S("card") is { } c => new Held(c),
            "ended" when S("reason") is { } r => new Ended(r),
            _ => null,
        };
    }
}

/// <summary>What the app does with a message, besides showing it.</summary>
public enum Then
{
    Show,

    /// <summary>Stop playing at once, then show.</summary>
    StopPlaying,

    /// <summary>Close the socket, the microphone and the speaker.</summary>
    End,
}

/// <summary>After the call: nothing, consent A again at the next tap, or signed out.</summary>
public enum After { Nothing, AskConsent, SignOut }

/// <summary>What the call screen shows, as the relay's messages come.</summary>
public sealed class Call
{
    public FromRelay.State? Doing { get; private set; }

    /// <summary>The latest words as heard, with no "You:" before them.</summary>
    public string? Words { get; private set; }

    public string? Note { get; private set; }

    /// <summary>
    /// The person turned their microphone off (Mute in the call bar): the status says Muted, never Listening, until Unmute.
    /// </summary>
    public bool Muted { get; set; }

    /// <summary>
    /// A turn ended between two states: the call went from the person's side (Listening) to the voice's, or back. The chat is
    /// read then, so a call's turns show in it as they're said.
    /// </summary>
    public static bool TurnEnded(FromRelay.State? before, FromRelay.State? now) =>
        before is not null && now is not null && (before.Doing == Voice.Doing.Listening) != (now.Doing == Voice.Doing.Listening);

    /// <summary>Why it ended, once the relay says, or the app ends it.</summary>
    public string? Ended { get; private set; }

    /// <summary>What went to the taf, by message id.</summary>
    public List<string> Sent { get; } = [];

    public List<string> Held { get; } = [];

    /// <summary>
    /// A message's text from the relay. One that isn't a message, or a named type not as the contract says, ends the call
    /// (<c>error</c>); a type the contract doesn't name changes nothing.
    /// </summary>
    public Then TakeText(string text)
    {
        if (FromRelay.Read(text) is { } m) return Take(m);
        Ended ??= "error";
        return Then.End;
    }

    public Then Take(FromRelay m)
    {
        if (Ended is not null) return Then.End;
        switch (m)
        {
            case FromRelay.State s:
                Doing = s;
                break;
            case FromRelay.Flush:
                return Then.StopPlaying;
            case FromRelay.Words { Text: var t } when !string.IsNullOrWhiteSpace(t):
                Words = t.Trim();
                Note = null;
                break;
            case FromRelay.Note { Text: var n }:
                Note = string.IsNullOrWhiteSpace(n) ? null : n;
                break;
            case FromRelay.Sent s:
                Sent.Add(s.Message);
                break;
            case FromRelay.Held h:
                Held.Add(h.Card);
                break;
            case FromRelay.Ended e:
                Ended = e.Reason;
                return Then.End;
            case FromRelay.Other:
                return Then.Show;
        }
        return Then.Show;
    }

    /// <summary>The app ends the call itself (End call, or the socket lost): why, unless the relay said first.</summary>
    public void EndHere(string reason) => Ended ??= reason;

    /// <summary>
    /// The status under the mascot: Connecting… until the relay says, then Listening…, Thinking… (heard, holding, sending,
    /// working) or Speaking…, or Muted while the person's microphone is off.
    /// </summary>
    public string Status(WordBook w) => w.Get(Doing?.Doing switch
    {
        null => "voice.call.connecting",
        _ when Muted => "voice.call.muted",
        Voice.Doing.Listening => "voice.call.listening",
        Voice.Doing.Speaking => "voice.call.speaking",
        _ => "voice.call.thinking",
    });

    /// <summary>Why it ended, in the app's words.</summary>
    public string? EndedLine(WordBook w) => Ended is { } r ? VoiceEnded.Line(r, w) : null;

    /// <summary>What the app does once the call has ended, besides saying why.</summary>
    public After After => Ended switch
    {
        // Consent A was withdrawn or changed: the next tap asks it again.
        "consent" => Voice.After.AskConsent,
        "signed_out" => Voice.After.SignOut,
        _ => Voice.After.Nothing,
    };
}
