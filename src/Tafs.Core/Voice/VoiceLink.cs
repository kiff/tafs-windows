using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace Tafs.Core.Voice;

/// <summary>What the call screen hears from the link.</summary>
public abstract record Heard
{
    /// <summary>A message of the relay's, as sent.</summary>
    public sealed record Text(string Message) : Heard;

    /// <summary>How loud the voice or the person is, 0 to 1.</summary>
    public sealed record Level(double Loud) : Heard;
}

/// <summary>
/// A call's socket with the relay (<c>contracts/voice-call-socket.json</c>): the hello first, then the microphone's frames out
/// and the voice's frames in, and the relay's messages handed on as they come. An <c>ended</c>, or a message the contract
/// doesn't name, closes it. The ticket and the session go only in the hello.
/// </summary>
public static class VoiceLink
{
    /// <summary>The longest text message read: anything longer isn't one the contract names.</summary>
    public const int MaxText = 64 * 1024;

    /// <summary>Where a socket's failure is written: the debugger's output, as the phones write theirs to their log.</summary>
    public static Action<string> Log { get; set; } = line => System.Diagnostics.Trace.WriteLine(line, "tafs.voice");

    /// <summary>
    /// Opens the socket to the start's <c>wss://</c> address (nothing else), within <see cref="VoiceSocket.OpenWithin"/>: a
    /// relay waking from zero takes about 24 s. A first dial that fails before it opens is dialled once more,
    /// <see cref="VoiceSocket.RedialAfter"/> later, and never a third time; the call stays on connecting meanwhile. Each
    /// failure leaves its line. <paramref name="cancel"/> (End call, or the screen gone) stops it, and a socket that opens as
    /// it comes is closed before the hello, so the ticket isn't used. Null where it doesn't open.
    /// </summary>
    public static Task<WebSocket?> ConnectAsync(VoiceStart start, CancellationToken cancel = default)
    {
        var dialled = System.Diagnostics.Stopwatch.StartNew();
        return ConnectAsync(start, DialAsync, () => dialled.Elapsed, Task.Delay, cancel);
    }

    /// <summary>One dial, within <paramref name="within"/>: the socket, or the relay's HTTP status (0 where none came).</summary>
    static async Task<(WebSocket? Socket, int Status)> DialAsync(Uri url, CancellationToken within)
    {
        var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        try
        {
            await socket.ConnectAsync(url, within);
            return (socket, 0);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or HttpRequestException)
        {
            var status = (int)socket.HttpStatusCode;
            socket.Dispose();
            return (null, status);
        }
    }

    /// <summary>
    /// The opening with its dial, clock and wait given: <paramref name="dialled"/> is the time since the first dial, and
    /// <paramref name="wait"/> what stands between the two. Each dial has at most <see cref="VoiceSocket.HandshakeWithin"/>, and
    /// never more than the open has left.
    /// </summary>
    internal static async Task<WebSocket?> ConnectAsync(VoiceStart start,
        Func<Uri, CancellationToken, Task<(WebSocket? Socket, int Status)>> dial, Func<TimeSpan> dialled,
        Func<TimeSpan, CancellationToken, Task> wait, CancellationToken cancel)
    {
        if (!Uri.TryCreate(start.Url, UriKind.Absolute, out var url) || url.Scheme != "wss") return null;
        for (var redial = false; ; redial = true)
        {
            if (redial)
            {
                try { await wait(VoiceSocket.RedialAfter, cancel); }
                catch (OperationCanceledException) { return null; }
            }
            if (cancel.IsCancellationRequested) return null;
            var left = VoiceSocket.OpenWithin - dialled();
            if (left <= TimeSpan.Zero) return null;
            using var within = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            within.CancelAfter(left < VoiceSocket.HandshakeWithin ? left : VoiceSocket.HandshakeWithin);
            var (socket, status) = await dial(url, within.Token);
            if (socket is not null)
            {
                if (!cancel.IsCancellationRequested) return socket;
                // Opened as End call came: closed before the hello.
                socket.Dispose();
                return null;
            }
            if (cancel.IsCancellationRequested) return null;
            Log(VoiceSocket.SocketFailedLine(status, false, (long)dialled().TotalMilliseconds));
            if (redial) return null;
        }
    }

    /// <summary>
    /// The call on an open socket until it closes: the hello, then <paramref name="mic"/>'s frames out (whole 16-bit PCM of
    /// at most 16 KB; anything else is dropped), the voice's frames to <paramref name="play"/>, a flush to
    /// <paramref name="flush"/>, and every message and level to <paramref name="heard"/>. <paramref name="hangup"/> (End
    /// call, or the screen gone) flushes the speaker, plays nothing more, sends <c>hangup</c> and closes. Returns why it closed where the relay didn't say:
    /// <c>hangup</c> or <c>error</c>; null after the relay's <c>ended</c>. Every <see cref="VoiceSocket.MicEvery"/> while it's
    /// open, the microphone's counts go too (<c>{type: mic}</c>), <paramref name="processed"/> saying whether it opened for
    /// voice processing. While <paramref name="muted"/> says so, the microphone's frames go as silence of the same length,
    /// and each Mute or Unmute is told to the relay once (<c>{type: mute, on}</c>), before the next frame.
    /// </summary>
    public static Task<string?> RunAsync(WebSocket socket, VoiceStart start, ChannelReader<byte[]> mic, Func<byte[], bool> play,
        Action flush, Action<Heard> heard, CancellationToken hangup, bool processed = false, Func<bool>? muted = null) =>
        RunAsync(socket, start, mic, play, flush, heard, hangup, processed, VoiceSocket.MicEvery, muted);

    /// <summary>A speaker that takes every frame it's given.</summary>
    internal static Task<string?> RunAsync(WebSocket socket, VoiceStart start, ChannelReader<byte[]> mic, Action<byte[]> play,
        Action flush, Action<Heard> heard, CancellationToken hangup, bool processed = false) =>
        RunAsync(socket, start, mic, f => { play(f); return true; }, flush, heard, hangup, processed, VoiceSocket.MicEvery);

    /// <summary>The call with the counts' interval given; <paramref name="play"/> says whether the speaker took the frame.</summary>
    internal static Task<string?> RunAsync(WebSocket socket, VoiceStart start, ChannelReader<byte[]> mic, Action<byte[]> play,
        Action flush, Action<Heard> heard, CancellationToken hangup, bool processed, TimeSpan micEvery, Func<bool>? muted = null) =>
        RunAsync(socket, start, mic, f => { play(f); return true; }, flush, heard, hangup, processed, micEvery, muted);

    internal static async Task<string?> RunAsync(WebSocket socket, VoiceStart start, ChannelReader<byte[]> mic, Func<byte[], bool> play,
        Action flush, Action<Heard> heard, CancellationToken hangup, bool processed, TimeSpan micEvery, Func<bool>? muted = null)
    {
        // Set the moment End call asks (or the screen goes): from then on, nothing from the microphone goes out, not
        // even a frame already queued, and none of the voice plays.
        var hungUp = 0;
        // The voice's frames reach the speaker under this lock, and End call takes it to flush: no frame checked before
        // the tap is queued after its flush.
        var speaking = new object();
        var counts = new MicCounts { Processed = processed };
        void Play(byte[] frame)
        {
            bool took;
            lock (speaking) took = Volatile.Read(ref hungUp) == 0 && play(frame);
            lock (counts)
            {
                if (took) counts.Played++;
                else counts.PlayDropped++;
            }
        }
        using var sending = new SemaphoreSlim(1, 1);
        async Task<bool> Send(ReadOnlyMemory<byte> bytes, WebSocketMessageType type)
        {
            try { await sending.WaitAsync(CancellationToken.None); }
            catch (ObjectDisposedException) { return false; }
            try
            {
                if (type == WebSocketMessageType.Binary && Volatile.Read(ref hungUp) == 1) return false;
                await socket.SendAsync(bytes, type, true, CancellationToken.None);
                return true;
            }
            catch (Exception e) when (e is WebSocketException or ObjectDisposedException or InvalidOperationException) { return false; }
            finally { sending.Release(); }
        }

        if (!await Send(Encoding.UTF8.GetBytes(VoiceSocket.Hello(start)), WebSocketMessageType.Text)) return "error";
        // What the relay was last told of Mute: nothing until the person mutes. A change is told once; one that doesn't go is
        // no reason to end the call, the socket's next read says whether it's still open.
        var told = 0;
        async Task TellMuteAsync()
        {
            if (muted is null) return;
            var now = muted() ? 1 : 0;
            if (Interlocked.Exchange(ref told, now) == now || Volatile.Read(ref hungUp) == 1) return;
            await Send(Encoding.UTF8.GetBytes(VoiceSocket.Mute(now == 1)), WebSocketMessageType.Text);
        }
        bool Muted() => muted?.Invoke() == true;
        // What the microphone heard before the call's socket opened isn't the call's: what goes out starts here.
        while (mic.TryRead(out _)) { }
        using var done = new CancellationTokenSource();
        // End call: hangup sent and the socket closed on this side, while the read goes on to the relay's close. A
        // cancelled read would abort the socket before the hangup went, so the read is only stopped if no close comes.
        using var asked = hangup.Register(() =>
        {
            lock (speaking)
            {
                if (Interlocked.Exchange(ref hungUp, 1) == 1) return;
                // The voice stops at the tap, not at the relay's close: what the speaker holds goes now.
                flush();
            }
            _ = Task.Run(async () =>
            {
                await Send(Encoding.UTF8.GetBytes(VoiceSocket.Hangup), WebSocketMessageType.Text);
                await CloseAsync(socket);
                try { done.CancelAfter(TimeSpan.FromSeconds(1)); }
                catch (ObjectDisposedException) { }
            });
        });
        var outward = SendMicAsync(mic, Send, heard, counts, TellMuteAsync, Muted, done.Token);
        // The counts go on their own clock, so a microphone that gives nothing still reports its zeros; none after End call.
        var reporting = ReportMicAsync(
            bytes => Volatile.Read(ref hungUp) == 1 ? Task.FromResult(false) : Send(bytes, WebSocketMessageType.Text),
            counts, micEvery, TellMuteAsync, done.Token);
        string? why;
        try { why = await ReadAsync(socket, Play, flush, heard, done.Token); }
        catch (OperationCanceledException) { why = "error"; }
        if (Volatile.Read(ref hungUp) == 1 && why is not null) why = "hangup";
        await done.CancelAsync();
        try { await outward; }
        catch (OperationCanceledException) { }
        await reporting;
        await CloseAsync(socket);
        return why;
    }

    /// <summary>
    /// What the microphone heard, frame by frame, with its level, until the call ends or a send fails; each frame counted.
    /// Muted, each frame goes as silence of its length, and a Mute or Unmute is told first.
    /// </summary>
    static async Task SendMicAsync(ChannelReader<byte[]> mic, Func<ReadOnlyMemory<byte>, WebSocketMessageType, Task<bool>> send,
        Action<Heard> heard, MicCounts counts, Func<Task> tellMute, Func<bool> muted, CancellationToken done)
    {
        await foreach (var heardFrame in mic.ReadAllAsync(done))
        {
            await tellMute();
            var frame = muted() ? VoiceSocket.Silence(heardFrame) : heardFrame;
            bool audio;
            lock (counts) audio = counts.Heard(frame);
            if (!audio) continue;
            var sent = await send(frame, WebSocketMessageType.Binary);
            lock (counts)
            {
                if (sent) counts.Sent++;
                else counts.SendFailed++;
            }
            if (!sent) return;
            heard(new Heard.Level(VoiceSocket.Level(frame)));
        }
    }

    /// <summary>
    /// The counts so far, every <paramref name="every"/> until the call ends or a send fails, whether or not a frame came; a
    /// Mute or Unmute not told yet goes first, so a microphone that gives nothing still tells it.
    /// </summary>
    static async Task ReportMicAsync(Func<ReadOnlyMemory<byte>, Task<bool>> send, MicCounts counts, TimeSpan every, Func<Task> tellMute,
        CancellationToken done)
    {
        using var clock = new PeriodicTimer(every);
        try
        {
            while (await clock.WaitForNextTickAsync(done))
            {
                await tellMute();
                string said;
                lock (counts) said = VoiceSocket.Mic(counts);
                if (!await send(Encoding.UTF8.GetBytes(said))) return;
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>The relay's side, message by message, until it ends the call, says something the contract doesn't name, or closes.</summary>
    static async Task<string?> ReadAsync(WebSocket socket, Action<byte[]> play, Action flush, Action<Heard> heard, CancellationToken done)
    {
        var buffer = new byte[16 * 1024];
        var message = new MemoryStream();
        while (true)
        {
            message.SetLength(0);
            WebSocketReceiveResult got;
            var tooLong = false;
            do
            {
                try { got = await socket.ReceiveAsync(buffer, done); }
                catch (WebSocketException) { return "error"; }
                if (got.MessageType == WebSocketMessageType.Close) return "error";
                if (message.Length + got.Count > MaxText) tooLong = true;
                else message.Write(buffer, 0, got.Count);
            }
            while (!got.EndOfMessage);
            if (got.MessageType == WebSocketMessageType.Binary)
            {
                // Anything that isn't whole 16-bit PCM of at most 16 KB is dropped.
                var frame = message.ToArray();
                if (tooLong || !VoiceSocket.AudioOk(frame)) continue;
                heard(new Heard.Level(VoiceSocket.Level(frame)));
                play(frame);
                continue;
            }
            if (tooLong) return "error";
            var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            var read = FromRelay.Read(text);
            // A type the contract doesn't name is left here: not handed on, and not the end of the call.
            if (read is FromRelay.Other) continue;
            if (read is FromRelay.Flush) flush();
            heard(new Heard.Text(text));
            // The relay said why; a message the contract doesn't name ends it here.
            if (read is FromRelay.Ended) return null;
            if (read is null) return "error";
        }
    }

    static async Task CloseAsync(WebSocket socket)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived)) return;
        using var briefly = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, briefly.Token); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
    }
}
