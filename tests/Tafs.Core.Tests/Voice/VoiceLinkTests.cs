using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Voice;

namespace Tafs.Core.Tests.Voice;

[Part("record")]
public class VoiceLinkTests
{
    /// <summary>Long enough for any call here to end; a link that never ends fails, not hangs.</summary>
    static readonly TimeSpan Within = TimeSpan.FromSeconds(10);

    static VoiceStart ContractStart() =>
        VoiceStart.Read(ContractFile.Answer(SharedFiles.Contract("voice-call.json")).GetProperty("start").GetProperty("answer"))!;

    static List<string> RelayMessages() =>
        JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("voice-call-socket.json")).GetRawText())!["from_relay"]!.AsArray()
            .Select(m => m!.ToJsonString()).ToList();

    /// <summary>The app's socket and the relay's, joined over loopback, with no handshake: the frames are the test.</summary>
    static async Task<(WebSocket App, WebSocket Relay, IDisposable Sockets)> PairAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient();
        var accepting = listener.AcceptTcpClientAsync();
        await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var server = await accepting;
        var app = WebSocket.CreateFromStream(client.GetStream(), new WebSocketCreationOptions { IsServer = false });
        var relay = WebSocket.CreateFromStream(server.GetStream(), new WebSocketCreationOptions { IsServer = true });
        return (app, relay, new Both(client, server));
    }

    sealed class Both(TcpClient a, TcpClient b) : IDisposable
    {
        public void Dispose() { a.Dispose(); b.Dispose(); }
    }

    static async Task<(WebSocketMessageType Type, byte[] Bytes)> ReceiveAsync(WebSocket ws)
    {
        var buffer = new byte[64 * 1024];
        var all = new MemoryStream();
        WebSocketReceiveResult got;
        do
        {
            got = await ws.ReceiveAsync(buffer, new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);
            all.Write(buffer, 0, got.Count);
        }
        while (!got.EndOfMessage);
        return (got.MessageType, all.ToArray());
    }

    static Task SendText(WebSocket ws, string text) => ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    sealed class Heard
    {
        public readonly List<string> Texts = [];
        public int Levels;
        public readonly List<byte[]> Played = [];
        public int Flushes;
        /// <summary>What the speaker was given, in order: <c>play N</c> (a frame of byte N) or <c>flush</c>.</summary>
        public readonly List<string> Speaker = [];
        public void Take(Tafs.Core.Voice.Heard h)
        {
            lock (this)
            {
                if (h is Tafs.Core.Voice.Heard.Text t) Texts.Add(t.Message);
                else Levels++;
            }
        }
    }

    static Task<string?> Run(WebSocket app, ChannelReader<byte[]> mic, Heard heard, CancellationToken hangup = default) =>
        VoiceLink.RunAsync(app, ContractStart(), mic,
            f => { lock (heard) { heard.Played.Add(f); heard.Speaker.Add($"play {f[0]}"); } },
            () => { lock (heard) { heard.Flushes++; heard.Speaker.Add("flush"); } },
            heard.Take, hangup);

    [Fact]
    public async Task TheHelloGoesFirstThenTheContractsCallPlaysThroughToItsEnd()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var call = Run(app, mic.Reader, heard);
        var (type, hello) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        var said = JsonNode.Parse(hello)!;
        Assert.Equal("hello", (string?)said["type"]);
        Assert.Equal(ContractStart().Ticket, (string?)said["ticket"]);
        Assert.Equal(ContractStart().VoiceSession, (string?)said["voice_session"]);
        foreach (var m in RelayMessages()) await SendText(relay, m);
        // The relay's ended: closed with no why of the app's; every message handed on, in order.
        Assert.Null(await call.WaitAsync(Within));
        Assert.Equal(RelayMessages(), heard.Texts);
    }

    [Fact]
    public async Task OnlyWholeFramesOfAtMost16KbGoOutAndArePlayed()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var call = Run(app, mic.Reader, heard);
        await ReceiveAsync(relay);
        // Out: an odd frame, an empty one and one too long are dropped; a whole one goes, with its level.
        await mic.Writer.WriteAsync(new byte[3]);
        await mic.Writer.WriteAsync([]);
        await mic.Writer.WriteAsync(new byte[VoiceSocket.MaxFrame + 2]);
        await mic.Writer.WriteAsync([0x00, 0x40, 0x00, 0xC0]);
        var (type, frame) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Binary, type);
        Assert.Equal(new byte[] { 0x00, 0x40, 0x00, 0xC0 }, frame);
        // In: an odd frame is dropped; a whole one is played.
        await relay.SendAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary, true, CancellationToken.None);
        await relay.SendAsync(new byte[] { 0, 0x20 }, WebSocketMessageType.Binary, true, CancellationToken.None);
        await SendText(relay, """{"type":"flush"}""");
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
        Assert.Equal([new byte[] { 0, 0x20 }], heard.Played);
        Assert.Equal(1, heard.Flushes);
        Assert.Equal(2, heard.Levels);
    }

    [Fact]
    public async Task ANamedMessageNotAsTheContractSaysEndsTheCall()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, heard);
        await ReceiveAsync(relay);
        await SendText(relay, """{"type":"state","state":"listening"}""");
        await SendText(relay, """{"type":"held","id":"c-1"}""");
        Assert.Equal("error", await call.WaitAsync(Within));
        Assert.Equal(2, heard.Texts.Count);
    }

    /// <summary>A type the contract doesn't name is left: not handed on, and the call goes on until the relay ends it.</summary>
    [Fact]
    public async Task ATypeTheContractDoesntNameKeepsTheCall()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, heard);
        await ReceiveAsync(relay);
        await SendText(relay, """{"type":"state","state":"listening"}""");
        await SendText(relay, """{"type":"minutes","included_seconds_left":120}""");
        await SendText(relay, """{"type":"surprise"}""");
        await SendText(relay, """{"type":"state","state":"speaking"}""");
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
        Assert.Equal(["""{"type":"state","state":"listening"}""", """{"type":"state","state":"speaking"}""", """{"type":"ended","reason":"hangup"}"""], heard.Texts);
    }

    /// <summary>
    /// A text message longer than 64 KB isn't one the contract names: it ends the call, and isn't handed on. A frame that
    /// long is only dropped, and the call goes on.
    /// </summary>
    [Fact]
    public async Task ATextOver64KbEndsTheCallAndIsntHandedOn()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, heard);
        await ReceiveAsync(relay);
        await relay.SendAsync(new byte[VoiceLink.MaxText + 2], WebSocketMessageType.Binary, true, CancellationToken.None);
        await SendText(relay, """{"type":"state","state":"listening"}""");
        var head = """{"type":"state","state":"listening","pad":" """;
        var tail = "\"}";
        await SendText(relay, head + new string('a', VoiceLink.MaxText + 1 - head.Length - tail.Length) + tail);
        Assert.Equal("error", await call.WaitAsync(Within));
        Assert.Empty(heard.Played);
        Assert.Equal(["""{"type":"state","state":"listening"}"""], heard.Texts);
    }

    [Fact]
    public async Task TheRelayClosingIsAnError()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, new Heard());
        await ReceiveAsync(relay);
        await relay.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        Assert.Equal("error", await call.WaitAsync(Within));
    }

    [Fact]
    public async Task EndCallSendsHangupThenCloses()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        using var hangup = new CancellationTokenSource();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, new Heard(), hangup.Token);
        await ReceiveAsync(relay);
        await hangup.CancelAsync();
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(said)));
        var (closing, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Close, closing);
        await relay.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        Assert.Equal("hangup", await call.WaitAsync(Within));
    }

    [Fact]
    public async Task EndCallEndsItEvenWhenTheRelayNeverCloses()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        using var hangup = new CancellationTokenSource();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, new Heard(), hangup.Token);
        await ReceiveAsync(relay);
        await hangup.CancelAsync();
        Assert.Equal("hangup", await call.WaitAsync(Within));
    }

    /// <summary>
    /// The page left while the relay's socket was still opening (the chat no longer on screen, as leaving the app): the
    /// call it opens is hung up at once, the hello then the hangup, and never listens.
    /// </summary>
    [Fact]
    public async Task ACallLeftBeforeItsSocketOpenedHangsUpAtOnce()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        using var hangup = new CancellationTokenSource();
        await hangup.CancelAsync();
        var heard = new Heard();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, heard, hangup.Token);
        var (_, hello) = await ReceiveAsync(relay);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hello(ContractStart())), JsonNode.Parse(hello)));
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(said)));
        Assert.Equal("hangup", await call.WaitAsync(Within));
        Assert.Empty(heard.Texts);
    }

    /// <summary>A whole 100 ms frame (16-bit PCM at 24 kHz), every byte <paramref name="b"/>, so the relay can tell which went out.</summary>
    static byte[] Frame(byte b) => Enumerable.Repeat(b, 4800).ToArray();

    /// <summary>
    /// The page left while the socket was still opening, with the microphone's frames waiting: the relay gets the hello and
    /// the hangup, then the close, and no audio at all.
    /// </summary>
    [Fact]
    public async Task ACallLeftBeforeItsSocketOpenedSendsNoneOfTheMicrophonesFrames()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var mic = Channel.CreateUnbounded<byte[]>();
        for (var i = 0; i < 5; i++) mic.Writer.TryWrite(Frame(1));
        using var hangup = new CancellationTokenSource();
        await hangup.CancelAsync();
        var call = Run(app, mic.Reader, new Heard(), hangup.Token);
        var (first, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, first);
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(said)));
        var (closing, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Close, closing);
        Assert.Equal("hangup", await call.WaitAsync(Within));
    }

    /// <summary>What the microphone heard before the socket opened isn't sent: the first audio out is the call's own.</summary>
    [Fact]
    public async Task FramesHeardBeforeTheSocketOpenedAreDropped()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var mic = Channel.CreateUnbounded<byte[]>();
        for (var i = 0; i < 5; i++) mic.Writer.TryWrite(Frame(1));
        using var hangup = new CancellationTokenSource();
        var call = Run(app, mic.Reader, new Heard(), hangup.Token);
        await ReceiveAsync(relay);
        mic.Writer.TryWrite(Frame(2));
        var (type, audio) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Binary, type);
        Assert.Equal(Frame(2), audio);
        await hangup.CancelAsync();
        Assert.Equal("hangup", await call.WaitAsync(Within));
    }

    /// <summary>Once End call has asked, nothing more from the microphone goes out: the hangup, then the close.</summary>
    [Fact]
    public async Task NoAudioGoesOutAfterEndCall()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var mic = Channel.CreateUnbounded<byte[]>();
        using var hangup = new CancellationTokenSource();
        var call = Run(app, mic.Reader, new Heard(), hangup.Token);
        await ReceiveAsync(relay);
        await hangup.CancelAsync();
        for (var i = 0; i < 5; i++) mic.Writer.TryWrite(Frame(3));
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(said)));
        var (closing, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Close, closing);
        Assert.Equal("hangup", await call.WaitAsync(Within));
    }

    /// <summary>
    /// End call while the voice plays: the speaker is flushed at the tap, and the voice the relay still sends until its
    /// close never reaches it.
    /// </summary>
    [Fact]
    public async Task TheVoiceStopsAtEndCallNotAtTheRelaysClose()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        using var hangup = new CancellationTokenSource();
        var call = Run(app, Channel.CreateUnbounded<byte[]>().Reader, heard, hangup.Token);
        await ReceiveAsync(relay);
        await relay.SendAsync(Frame(5), WebSocketMessageType.Binary, true, CancellationToken.None);
        var until = DateTime.UtcNow + Within;
        while (true)
        {
            lock (heard) if (heard.Speaker.Count > 0) break;
            Assert.True(DateTime.UtcNow < until, "the voice before End call never played");
            await Task.Delay(5);
        }
        await hangup.CancelAsync();
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(said)));
        // The relay hasn't read the hangup yet: its voice keeps coming until its close.
        for (var i = 0; i < 3; i++) await relay.SendAsync(Frame(6), WebSocketMessageType.Binary, true, CancellationToken.None);
        var (closing, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Close, closing);
        await relay.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        Assert.Equal("hangup", await call.WaitAsync(Within));
        lock (heard) Assert.Equal(["play 5", "flush"], heard.Speaker);
    }

    /// <summary>
    /// End call tapped while the microphone's frames wait to go: the frame already sent stays sent, and none of the waiting
    /// ones follows it, only the hangup and the close.
    /// </summary>
    [Fact]
    public async Task FramesWaitingAtEndCallNeverGoOut()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var mic = Channel.CreateUnbounded<byte[]>();
        using var hangup = new CancellationTokenSource();
        var tapped = 0;
        // The first frame's level is told once it has gone: right then, more frames wait and End call is tapped, on the
        // sending side's own turn, so nothing can go between the two.
        void Take(Tafs.Core.Voice.Heard h)
        {
            if (h is not Tafs.Core.Voice.Heard.Level || Interlocked.Exchange(ref tapped, 1) == 1) return;
            for (var i = 0; i < 5; i++) mic.Writer.TryWrite(Frame(7));
            hangup.Cancel();
        }
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, _ => { }, () => { }, Take, hangup.Token);
        await ReceiveAsync(relay);
        // Frames heard before the hello's drain are dropped; keep the microphone going until one is sent.
        using var feeding = new CancellationTokenSource();
        var feed = Task.Run(async () =>
        {
            while (Volatile.Read(ref tapped) == 0 && !feeding.IsCancellationRequested)
            {
                mic.Writer.TryWrite(Frame(1));
                await Task.Delay(20);
            }
        });
        var sent = new List<(WebSocketMessageType Type, byte[] Bytes)>();
        while (true)
        {
            var m = await ReceiveAsync(relay);
            sent.Add(m);
            if (m.Type == WebSocketMessageType.Close) break;
        }
        await feeding.CancelAsync();
        await feed;
        await relay.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        Assert.Equal("hangup", await call.WaitAsync(Within));
        var kinds = sent.Select(m => m.Type == WebSocketMessageType.Binary ? $"audio {m.Bytes[0]}" : m.Type.ToString()).ToList();
        Assert.Equal(["audio 1", "Text", "Close"], kinds);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(sent[1].Bytes)));
    }

    /// <summary>
    /// A <c>ws://</c> address of a listener that is really there: it's refused before anything is dialled, so the listener
    /// never sees a connection.
    /// </summary>
    [Fact]
    public async Task AWsAddressIsNeverDialled()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var s = ContractStart();
        foreach (var url in new[] { $"ws://127.0.0.1:{port}/v1/call", $"http://127.0.0.1:{port}/v1/call" })
        {
            var start = new VoiceStart { Call = s.Call, Url = url, Ticket = s.Ticket, VoiceSession = s.VoiceSession, MaxSeconds = s.MaxSeconds };
            Assert.Null(await VoiceLink.ConnectAsync(start));
        }
        await Task.Delay(200);
        Assert.False(listener.Pending(), "an address that isn't wss:// was dialled");
    }

    /// <summary>
    /// Opens with a fake relay's answers, in order: each dial's start (time since the first) and how long its window was, and
    /// the log's lines. <paramref name="clock"/> is the time since the first dial as it begins. The clock is the test's own: it
    /// moves by the wait between the dials and by what a dial took, so a busy machine never uses up the open's 30 s.
    /// </summary>
    static async Task<(WebSocket? Got, List<(TimeSpan At, TimeSpan Window)> Dials, List<string> Lines)> DialsAsync(
        Queue<Func<CancellationToken, Task<(WebSocket?, int)>>> answers, TimeSpan clock = default,
        CancellationToken cancel = default)
    {
        var dials = new List<(TimeSpan, TimeSpan)>();
        var lines = new List<string>();
        var log = VoiceLink.Log;
        VoiceLink.Log = line => { lock (lines) lines.Add(line); };
        var now = clock;
        try
        {
            var got = await VoiceLink.ConnectAsync(ContractStart(), async (url, within) =>
            {
                Assert.Equal("wss", url.Scheme);
                var at = now - clock;
                var answer = answers.Count > 0 ? answers.Dequeue() : throw new Xunit.Sdk.XunitException("dialled more than it was answered");
                var took = System.Diagnostics.Stopwatch.StartNew();
                var r = await answer(within);
                now += took.Elapsed;
                dials.Add((at, took.Elapsed));
                return r;
            }, () => now, (time, stop) =>
            {
                if (stop.IsCancellationRequested) return Task.FromCanceled(stop);
                now += time;
                return Task.CompletedTask;
            }, cancel).WaitAsync(Within + VoiceSocket.OpenWithin);
            return (got, dials, lines);
        }
        finally { VoiceLink.Log = log; }
    }

    static Func<CancellationToken, Task<(WebSocket?, int)>> Fails(int status) => _ => Task.FromResult<(WebSocket?, int)>((null, status));

    static Func<CancellationToken, Task<(WebSocket?, int)>> Opens(WebSocket socket) => _ => Task.FromResult<(WebSocket?, int)>((socket, 0));

    /// <summary>A dial that never answers: it fails only when its window closes.</summary>
    static Func<CancellationToken, Task<(WebSocket?, int)>> Stalls() => async within =>
    {
        try { await Task.Delay(Timeout.Infinite, within); } catch (OperationCanceledException) { }
        return (null, 0);
    };

    /// <summary>
    /// A relay waking from zero refuses the first socket: the second, a second later, opens, and the failure's line is
    /// numbers only.
    /// </summary>
    [Fact]
    public async Task ASocketThatFailsBeforeItOpensIsDialledOnceMore()
    {
        var (app, _, sockets) = await PairAsync();
        using var _s = sockets;
        var (got, dials, lines) = await DialsAsync(new([Fails(503), Opens(app)]));
        Assert.Same(app, got);
        Assert.Equal(2, dials.Count);
        Assert.True(dials[1].At >= VoiceSocket.RedialAfter, $"redialled after {dials[1].At}");
        var line = Assert.Single(lines);
        Assert.Matches(@"^voice_socket_failed status=503 opened=false after_ms=\d+$", line);
        Assert.True(long.Parse(line[(line.LastIndexOf('=') + 1)..]) < 1000, line);
    }

    /// <summary>Two failures end it: never a third dial, and each leaves its line.</summary>
    [Fact]
    public async Task OnlyOneRedial()
    {
        var (got, dials, lines) = await DialsAsync(new([Fails(0), Fails(502)]));
        Assert.Null(got);
        Assert.Equal(2, dials.Count);
        Assert.Equal(2, lines.Count);
        Assert.StartsWith("voice_socket_failed status=502 opened=false after_ms=", lines[1]);
    }

    /// <summary>
    /// The first dial isn't cut at the hello's 5 s: a relay that takes longer still opens. Both dials together have the
    /// open's 30 s, so the second gets only what's left, and none once it's gone.
    /// </summary>
    [Fact]
    public async Task BothDialsShareTheOpensWindow()
    {
        Assert.True(VoiceSocket.OpenWithin >= TimeSpan.FromSeconds(30) && VoiceSocket.HandshakeWithin < VoiceSocket.OpenWithin);
        Assert.True(VoiceSocket.HelloWithin < VoiceSocket.HandshakeWithin);
        // A relay that stalls past the hello's 5 s: the dial waits on, to the open's end, and no second dial follows.
        var (_, dials, lines) = await DialsAsync(new([Stalls()]), VoiceSocket.OpenWithin - TimeSpan.FromSeconds(6));
        var only = Assert.Single(dials);
        Assert.InRange(only.Window, TimeSpan.FromSeconds(5.5), TimeSpan.FromSeconds(7));
        Assert.Single(lines);
        // A first dial refused at once: the second, a second later, gets only what's left.
        (_, dials, lines) = await DialsAsync(new([Fails(0), Stalls()]), VoiceSocket.OpenWithin - TimeSpan.FromSeconds(2.5));
        Assert.Equal(2, dials.Count);
        Assert.InRange(dials[1].Window, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        Assert.Equal(2, lines.Count);
        (_, dials, lines) = await DialsAsync(new(), VoiceSocket.OpenWithin);
        Assert.Empty(dials);
        Assert.Empty(lines);
    }

    /// <summary>
    /// End call while the first dial fails: no second dial. End call as a socket opens: it's closed before the hello, so the
    /// ticket isn't used.
    /// </summary>
    [Fact]
    public async Task EndCallWhileOpeningStopsTheDials()
    {
        using var ended = new CancellationTokenSource();
        var (got, dials, _) = await DialsAsync(new([_ => { ended.Cancel(); return Task.FromResult<(WebSocket?, int)>((null, 0)); }]),
            cancel: ended.Token);
        Assert.Null(got);
        Assert.Single(dials);

        var (app, _, sockets) = await PairAsync();
        using var _s = sockets;
        using var endedAsItOpens = new CancellationTokenSource();
        (got, dials, _) = await DialsAsync(new([_ => { endedAsItOpens.Cancel(); return Task.FromResult<(WebSocket?, int)>((app, 0)); }]),
            cancel: endedAsItOpens.Token);
        Assert.Null(got);
        Assert.Single(dials);
        Assert.NotEqual(WebSocketState.Open, app.State);
    }

    [Theory]
    [InlineData("https://voice.example.test")]
    [InlineData("ws://voice.example.test")]
    [InlineData("not a url")]
    public async Task OnlyAWssAddressIsOpened(string url)
    {
        var s = ContractStart();
        var start = new VoiceStart { Call = s.Call, Url = url, Ticket = s.Ticket, VoiceSession = s.VoiceSession, MaxSeconds = s.MaxSeconds };
        Assert.Null(await VoiceLink.ConnectAsync(start));
    }
    static byte[] Loudest(short sample)
    {
        var f = new byte[4800];
        f[0] = (byte)sample;
        f[1] = (byte)(sample >> 8);
        return f;
    }

    /// <summary>
    /// While the call is open the microphone's counts go to the relay as <c>mic</c> on their own clock: each frame heard,
    /// those that were audio and their bytes, those that weren't, the sends, and the loudest sample so far, kept when a
    /// quieter frame follows it.
    /// </summary>
    [Fact]
    public async Task TheCountsGoToTheRelayAsMicWhileTheCallIsOpen()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, _ => { }, () => { }, heard.Take, default, processed: true, TimeSpan.FromMilliseconds(700));
        await ReceiveAsync(relay);
        await mic.Writer.WriteAsync(Loudest(12345));
        await mic.Writer.WriteAsync([1, 2, 3]);
        await mic.Writer.WriteAsync(Loudest(200));
        for (var i = 0; i < 2; i++) Assert.Equal(WebSocketMessageType.Binary, (await ReceiveAsync(relay)).Type);
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        var counts = JsonNode.Parse(said)!;
        Assert.Equal("mic", (string?)counts["type"]);
        Assert.Equal([3, 2, 1, 9600, 1, 24_000, 2, 0, 1, 12345, 0, 0],
            new[] { "buffers", "converted", "failed", "bytes", "channels", "rate", "sent", "send_failed", "processed", "peak", "played", "play_dropped" }
                .Select(k => counts[k]!.GetValue<int>()));
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
    }

    /// <summary>
    /// The taf's voice is counted as the speaker answers: a frame it took is <c>played</c>, one it couldn't take (no speaker)
    /// is <c>play_dropped</c>, and so is one that comes after End call; a frame that isn't audio is neither.
    /// </summary>
    [Fact]
    public async Task TheVoiceTheSpeakerTookAndDroppedGoInTheCounts()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var given = 0;
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, f => Interlocked.Increment(ref given) <= 2, () => { }, heard.Take, default,
            processed: true, TimeSpan.FromMilliseconds(500));
        await ReceiveAsync(relay);
        for (var i = 0; i < 3; i++) await relay.SendAsync(new byte[480], WebSocketMessageType.Binary, true, CancellationToken.None);
        await relay.SendAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary, true, CancellationToken.None);
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        var counts = JsonNode.Parse(said)!;
        Assert.Equal("mic", (string?)counts["type"]);
        Assert.Equal(2, counts["played"]!.GetValue<int>());
        Assert.Equal(1, counts["play_dropped"]!.GetValue<int>());
        Assert.Equal(3, Volatile.Read(ref given));
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
    }

    /// <summary>After End call, the voice that still comes isn't given to the speaker.</summary>
    [Fact]
    public async Task VoiceAfterEndCallIsntGivenToTheSpeaker()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var given = 0;
        using var hangup = new CancellationTokenSource();
        var call = VoiceLink.RunAsync(app, ContractStart(), Channel.CreateUnbounded<byte[]>().Reader, f => { Interlocked.Increment(ref given); return true; },
            () => { }, new Heard().Take, hangup.Token, processed: true, TimeSpan.FromHours(1));
        await ReceiveAsync(relay);
        await relay.SendAsync(new byte[480], WebSocketMessageType.Binary, true, CancellationToken.None);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref given) < 1 && waited.Elapsed < Within) await Task.Delay(10);
        await hangup.CancelAsync();
        await relay.SendAsync(new byte[480], WebSocketMessageType.Binary, true, CancellationToken.None);
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(VoiceSocket.Hangup), JsonNode.Parse(said)));
        var (closing, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Close, closing);
        await relay.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        Assert.Equal("hangup", await call.WaitAsync(Within));
        Assert.Equal(1, Volatile.Read(ref given));
    }

    /// <summary>A microphone that gives nothing still reports: zeros, with the call's rate and channels.</summary>
    [Fact]
    public async Task AnEmptyMicrophoneStillReportsItsZeros()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, _ => { }, () => { }, heard.Take, default, processed: true, TimeSpan.FromMilliseconds(200));
        await ReceiveAsync(relay);
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        var counts = JsonNode.Parse(said)!;
        Assert.Equal("mic", (string?)counts["type"]);
        Assert.Equal([0, 0, 0, 0, 1, 24_000, 0, 0, 1, 0, 0, 0],
            new[] { "buffers", "converted", "failed", "bytes", "channels", "rate", "sent", "send_failed", "processed", "peak", "played", "play_dropped" }
                .Select(k => counts[k]!.GetValue<int>()));
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
    }

    /// <summary>Before its interval, no counts go: only the frames.</summary>
    [Fact]
    public async Task NoMicGoesBeforeItsInterval()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, _ => { }, () => { }, heard.Take, default, processed: true, TimeSpan.FromHours(1));
        await ReceiveAsync(relay);
        for (var i = 0; i < 3; i++) await mic.Writer.WriteAsync(new byte[480]);
        mic.Writer.Complete();
        for (var i = 0; i < 3; i++) Assert.Equal(WebSocketMessageType.Binary, (await ReceiveAsync(relay)).Type);
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        // The relay's next message would be the app's close: no text came between.
        Assert.Null(await call.WaitAsync(Within));
        var (next, _) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Close, next);
    }

    /// <summary>
    /// Mute in the call bar: the relay is told once each way (<c>{type: mute, on}</c>), before the next frame, and a frame
    /// heard while muted goes as silence of its length, never not at all. A call never muted sends no mute message.
    /// </summary>
    [Fact]
    public async Task MuteAndUnmuteAreToldOnceEachAndMutedFramesGoAsSilence()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var muted = true;
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, _ => { }, () => { }, heard.Take, default, false,
            TimeSpan.FromHours(1), () => Volatile.Read(ref muted));
        await ReceiveAsync(relay);
        await mic.Writer.WriteAsync(Loudest(12345));
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Text, type);
        Assert.Equal("""{"type":"mute","on":true}""", Encoding.UTF8.GetString(said));
        (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Binary, type);
        Assert.Equal(Loudest(12345).Length, said.Length);
        Assert.All(said, b => Assert.Equal(0, b));
        // A second frame still muted: no second message.
        await mic.Writer.WriteAsync(Loudest(500));
        (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Binary, type);
        Assert.All(said, b => Assert.Equal(0, b));
        Volatile.Write(ref muted, false);
        await mic.Writer.WriteAsync(Loudest(200));
        (type, said) = await ReceiveAsync(relay);
        Assert.Equal("""{"type":"mute","on":false}""", Encoding.UTF8.GetString(said));
        (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Binary, type);
        Assert.Equal(Loudest(200), said);
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
    }

    /// <summary>Never muted: the frames go as heard, and no mute message goes, with or without a Mute to ask.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACallNeverMutedSendsNoMuteMessage(bool hasMute)
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var mic = Channel.CreateUnbounded<byte[]>();
        var call = VoiceLink.RunAsync(app, ContractStart(), mic.Reader, _ => { }, () => { }, heard.Take, default, false,
            TimeSpan.FromMilliseconds(300), hasMute ? () => false : null);
        await ReceiveAsync(relay);
        await mic.Writer.WriteAsync(Loudest(300));
        var (type, said) = await ReceiveAsync(relay);
        Assert.Equal(WebSocketMessageType.Binary, type);
        Assert.Equal(Loudest(300), said);
        // The counts' tick comes next, never a mute.
        (type, said) = await ReceiveAsync(relay);
        Assert.Equal("mic", (string?)JsonNode.Parse(said)!["type"]);
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
    }

    /// <summary>Muted with no frame coming (a microphone that gives nothing): the counts' tick tells the relay all the same.</summary>
    [Fact]
    public async Task AMuteIsToldOnTheCountsTickWhenNoFrameComes()
    {
        var (app, relay, sockets) = await PairAsync();
        using var _ = sockets;
        var heard = new Heard();
        var call = VoiceLink.RunAsync(app, ContractStart(), Channel.CreateUnbounded<byte[]>().Reader, _ => { }, () => { }, heard.Take,
            default, false, TimeSpan.FromMilliseconds(300), () => true);
        await ReceiveAsync(relay);
        var said = (await ReceiveAsync(relay)).Bytes;
        Assert.Equal("""{"type":"mute","on":true}""", Encoding.UTF8.GetString(said));
        said = (await ReceiveAsync(relay)).Bytes;
        Assert.Equal("mic", (string?)JsonNode.Parse(said)!["type"]);
        await SendText(relay, """{"type":"ended","reason":"hangup"}""");
        Assert.Null(await call.WaitAsync(Within));
    }
}
