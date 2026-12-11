using System.Runtime.InteropServices;
using System.Threading.Channels;
using Tafs.Core.Voice;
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
/// (<see cref="Mic"/>); the voice's frames are played as they come, and a flush drops what's queued.
/// </summary>
sealed class VoiceAudio : IDisposable
{
    readonly AudioGraph graph;
    readonly AudioFrameOutputNode heard;
    readonly AudioFrameInputNode? voice;
    readonly MicFrames frames = new();
    readonly VoiceQueue queue = new();
    readonly Channel<byte[]> mic = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropOldest });

    VoiceAudio(AudioGraph graph, AudioFrameOutputNode heard, AudioFrameInputNode? voice)
    {
        this.graph = graph;
        this.heard = heard;
        this.voice = voice;
    }

    /// <summary>The microphone opens for communications, where Windows processes the voice: the relay's <c>processed</c>.</summary>
    public const bool Processed = true;

    /// <summary>The microphone's 100 ms frames, 16-bit PCM.</summary>
    public ChannelReader<byte[]> Mic => mic.Reader;

    /// <summary>
    /// The graph opened and started: none where Windows refuses the microphone (refused true) or has none; a call without a
    /// speaker still listens.
    /// </summary>
    public static async Task<(VoiceAudio? Audio, bool Refused)> OpenAsync()
    {
        var settings = new AudioGraphSettings(AudioRenderCategory.Communications);
        var encoding = AudioEncodingProperties.CreatePcm(VoiceSocket.SampleRate, 1, 32);
        encoding.Subtype = MediaEncodingSubtypes.Float;
        settings.EncodingProperties = encoding;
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
        var output = await graph.CreateDeviceOutputNodeAsync();
        AudioFrameInputNode? voice = null;
        if (output.Status == AudioDeviceNodeCreationStatus.Success)
        {
            voice = graph.CreateFrameInputNode(graph.EncodingProperties);
            voice.AddOutgoingConnection(output.DeviceOutputNode);
        }
        var audio = new VoiceAudio(graph, heard, voice);
        graph.QuantumStarted += audio.OnQuantum;
        if (voice is not null) voice.QuantumStarted += audio.OnVoiceWanted;
        graph.Start();
        return (audio, false);
    }

    /// <summary>A voice frame from the relay, queued to play: false where there's no speaker, so nothing will play it.</summary>
    public bool Play(byte[] pcm)
    {
        if (voice is null) return false;
        queue.Add(pcm);
        return true;
    }

    /// <summary>The relay's flush: what's queued isn't played.</summary>
    public void Flush() => queue.Flush();

    /// <summary>Each quantum, what the microphone heard, on to the call in 100 ms frames.</summary>
    unsafe void OnQuantum(AudioGraph sender, object args)
    {
        using var frame = heard.GetFrame();
        using var buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
        using var reference = buffer.CreateReference();
        reference.As<IMemoryBufferByteAccess>().GetBuffer(out var bytes, out _);
        frames.Add(new ReadOnlySpan<float>(bytes, (int)(buffer.Length / sizeof(float))), f => mic.Writer.TryWrite(f));
    }

    /// <summary>The speaker asks for samples: the voice as it came, else silence.</summary>
    unsafe void OnVoiceWanted(AudioFrameInputNode sender, FrameInputNodeQuantumStartedEventArgs args)
    {
        var wanted = args.RequiredSamples;
        if (wanted <= 0) return;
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
        mic.Writer.TryComplete();
        graph.QuantumStarted -= OnQuantum;
        if (voice is not null) voice.QuantumStarted -= OnVoiceWanted;
        graph.Stop();
        graph.Dispose();
    }
}
