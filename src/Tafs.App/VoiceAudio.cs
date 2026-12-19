using System.Runtime.InteropServices;
using System.Threading.Channels;
using Tafs.Core.Voice;
using Windows.Devices.Enumeration;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Media.Render;
using WinRT;

namespace Tafs.App;

/// <summary>The bytes behind an audio frame's buffer, as Windows gives them.</summary>
[ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
unsafe interface IMemoryBufferByteAccess
{
    void GetBuffer(out byte* buffer, out uint capacity);
}

/// <summary>
/// A call's microphone and speaker: one audio graph at the call's rate (24 kHz, mono), for communications, so Windows
/// lowers other sounds and cancels the echo where the device can. The microphone's frames come out 100 ms at a time
/// (<see cref="Mic"/>); the voice's frames are played as they come, and a flush drops what's queued. The call screen's
/// Audio reopens the graph on the output picked (<see cref="UseOutputAsync"/>): what's queued and the microphone's
/// frames carry on across it. An output lost mid-call says so (<see cref="OutputLost"/>), and the call goes back to the
/// default one.
/// </summary>
sealed class VoiceAudio : IDisposable
{
    /// <summary>One opened graph: the microphone's node, the speaker's where there's one, and the output it plays on.</summary>
    sealed class Opened(AudioGraph graph, AudioFrameOutputNode heard, AudioFrameInputNode? voice, string? playsOn)
    {
        public readonly AudioGraph Graph = graph;
        public readonly AudioFrameOutputNode Heard = heard;
        public readonly AudioFrameInputNode? Voice = voice;
        public readonly string? PlaysOn = playsOn;
        /// <summary>Its frame reads and its close: a close waits out a quantum still reading, and none reads after.</summary>
        public readonly QuantumGuard Reads = new();
        public int Generation;
    }

    readonly MicFrames frames = new();
    readonly VoiceQueue queue = new();
    readonly Channel<byte[]> mic = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropOldest });
    // One switch at a time; the swap itself, and Dispose, under the gate, with nothing awaited inside it.
    readonly SemaphoreSlim switching = new(1, 1);
    readonly object gate = new();
    volatile Opened? opened;
    volatile bool disposed;

    VoiceAudio() { }

    /// <summary>The microphone opens for communications, where Windows processes the voice: the relay's <c>processed</c>.</summary>
    public const bool Processed = true;

    /// <summary>The microphone's 100 ms frames, 16-bit PCM.</summary>
    public ChannelReader<byte[]> Mic => mic.Reader;

    /// <summary>The output the graph plays on: the one picked, or none for the default.</summary>
    public string? OutputId { get; private set; }

    /// <summary>
    /// The output the graph opened on: the one picked, else Windows' default for calls when it was built (a default changed
    /// mid-call doesn't move the label or the tick to a device the voice isn't on). None where Windows didn't say.
    /// </summary>
    public string? PlayingOn => opened?.PlaysOn;

    /// <summary>Which graph is open: one more with each switch, so a loss raised on an older one is known for it.</summary>
    public int Generation => opened?.Generation ?? 0;

    /// <summary>The graph lost its output (unplugged, or turned off), with that graph's <see cref="Generation"/>: off the UI thread.</summary>
    public event Action<int>? OutputLost;

    /// <summary>
    /// The graph opened and started: none where Windows refuses the microphone (refused true) or has none; a call without a
    /// speaker still listens.
    /// </summary>
    public static async Task<(VoiceAudio? Audio, bool Refused)> OpenAsync()
    {
        var audio = new VoiceAudio();
        var (made, refused) = await audio.BuildAsync(null);
        if (made is null) return (null, refused);
        audio.opened = made;
        made.Graph.Start();
        return (audio, false);
    }

    /// <summary>
    /// The voice on another output, or the default with none: the graph reopened on it, then the old one closed. False
    /// where it can't open, and the call stays where it was. With <paramref name="onlyFrom"/>, only while that graph is
    /// still the one open: a way back to the default never undoes a pick that opened while it waited.
    /// </summary>
    public async Task<bool> UseOutputAsync(DeviceInformation? output, int? onlyFrom = null)
    {
        await switching.WaitAsync();
        try
        {
            if (disposed || (onlyFrom is { } from && from != Generation)) return false;
            var (next, _) = await BuildAsync(output);
            if (next is null) return false;
            Opened? old;
            lock (gate)
            {
                if (disposed)
                {
                    Close(next);
                    return false;
                }
                old = opened;
                next.Generation = (old?.Generation ?? 0) + 1;
                // The new graph is the open one before the old closes, so no quantum reads a graph being disposed.
                opened = next;
                OutputId = output?.Id;
                next.Graph.Start();
                if (old is not null) Close(old);
            }
            return true;
        }
        finally
        {
            switching.Release();
        }
    }

    async Task<(Opened? Made, bool Refused)> BuildAsync(DeviceInformation? output)
    {
        var settings = new AudioGraphSettings(AudioRenderCategory.Communications);
        var encoding = AudioEncodingProperties.CreatePcm(VoiceSocket.SampleRate, 1, 32);
        encoding.Subtype = MediaEncodingSubtypes.Float;
        settings.EncodingProperties = encoding;
        if (output is not null) settings.PrimaryRenderDevice = output;
        var made = await AudioGraph.CreateAsync(settings);
        if (made.Status != AudioGraphCreationStatus.Success) return (null, false);
        var graph = made.Graph;
        var input = await graph.CreateDeviceInputNodeAsync(MediaCategory.Communications);
        if (input.Status != AudioDeviceNodeCreationStatus.Success)
        {
            graph.Dispose();
            return (null, input.Status == AudioDeviceNodeCreationStatus.AccessDenied);
        }
        var heard = graph.CreateFrameOutputNode(graph.EncodingProperties);
        input.DeviceInputNode.AddOutgoingConnection(heard);
        var speaker = await graph.CreateDeviceOutputNodeAsync();
        AudioFrameInputNode? voice = null;
        if (speaker.Status == AudioDeviceNodeCreationStatus.Success)
        {
            voice = graph.CreateFrameInputNode(graph.EncodingProperties);
            voice.AddOutgoingConnection(speaker.DeviceOutputNode);
        }
        else if (output is not null)
        {
            // The output picked can't play: nothing is switched.
            graph.Dispose();
            return (null, false);
        }
        string? playsOn = output?.Id;
        if (playsOn is null)
        {
            try { playsOn = Windows.Media.Devices.MediaDevice.GetDefaultAudioRenderId(Windows.Media.Devices.AudioDeviceRole.Communications); }
            catch (Exception e) when (e is COMException or UnauthorizedAccessException) { playsOn = null; }
        }
        var built = new Opened(graph, heard, voice, playsOn);
        graph.QuantumStarted += OnQuantum;
        if (voice is not null) voice.QuantumStarted += OnVoiceWanted;
        graph.UnrecoverableErrorOccurred += OnUnrecoverable;
        return (built, false);
    }

    void OnUnrecoverable(AudioGraph sender, AudioGraphUnrecoverableErrorOccurredEventArgs args)
    {
        if (!disposed && opened is { } o && o.Graph == sender && args.Error == AudioGraphUnrecoverableError.AudioDeviceLost) OutputLost?.Invoke(o.Generation);
    }

    void Close(Opened o)
    {
        // A quantum already past its entry check finishes its read first; none starts after, so nothing reads a disposed graph.
        o.Reads.Close();
        o.Graph.QuantumStarted -= OnQuantum;
        if (o.Voice is not null) o.Voice.QuantumStarted -= OnVoiceWanted;
        o.Graph.UnrecoverableErrorOccurred -= OnUnrecoverable;
        try { o.Graph.Stop(); } catch (Exception e) when (e is InvalidOperationException or COMException) { }
        o.Graph.Dispose();
    }

    /// <summary>A voice frame from the relay, queued to play: false where there's no speaker, so nothing will play it.</summary>
    public bool Play(byte[] pcm)
    {
        if (opened?.Voice is null) return false;
        queue.Add(pcm);
        return true;
    }

    /// <summary>The relay's flush: what's queued isn't played.</summary>
    public void Flush() => queue.Flush();

    /// <summary>Each quantum, what the microphone heard, on to the call in 100 ms frames.</summary>
    void OnQuantum(AudioGraph sender, object args)
    {
        if (opened is not { } o || o.Graph != sender) return;
        o.Reads.Read(() => ReadHeard(o));
    }

    unsafe void ReadHeard(Opened o)
    {
        using var frame = o.Heard.GetFrame();
        using var buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
        using var reference = buffer.CreateReference();
        reference.As<IMemoryBufferByteAccess>().GetBuffer(out var bytes, out _);
        frames.Add(new ReadOnlySpan<float>(bytes, (int)(buffer.Length / sizeof(float))), f => mic.Writer.TryWrite(f));
    }

    /// <summary>The speaker asks for samples: the voice as it came, else silence; nothing for a graph closed or closing.</summary>
    void OnVoiceWanted(AudioFrameInputNode sender, FrameInputNodeQuantumStartedEventArgs args)
    {
        var wanted = args.RequiredSamples;
        if (wanted <= 0 || opened is not { } o || o.Voice != sender) return;
        o.Reads.Read(() => Speak(sender, wanted));
    }

    unsafe void Speak(AudioFrameInputNode sender, int wanted)
    {
        var frame = new AudioFrame((uint)(wanted * sizeof(float)));
        using (var buffer = frame.LockBuffer(AudioBufferAccessMode.Write))
        using (var reference = buffer.CreateReference())
        {
            reference.As<IMemoryBufferByteAccess>().GetBuffer(out var bytes, out _);
            queue.Take(new Span<float>(bytes, wanted));
        }
        sender.AddFrame(frame);
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            mic.Writer.TryComplete();
            if (opened is { } o) Close(o);
            opened = null;
        }
    }
}
