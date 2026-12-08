namespace Tafs.Core.Voice;

/// <summary>
/// The microphone's samples (floats, -1 to 1, as Windows' audio graph gives them at the call's rate) as the relay takes
/// them: 16-bit PCM, 100 ms a frame.
/// </summary>
public sealed class MicFrames
{
    /// <summary>100 ms at the call's rate.</summary>
    public const int Samples = VoiceSocket.SampleRate / 10;

    readonly byte[] frame = new byte[Samples * 2];
    int filled;

    /// <summary>Adds what the microphone heard; each frame it fills goes to <paramref name="whole"/>.</summary>
    public void Add(ReadOnlySpan<float> samples, Action<byte[]> whole)
    {
        foreach (var s in samples)
        {
            var v = (short)Math.Round(Math.Clamp(float.IsFinite(s) ? s : 0f, -1f, 1f) * short.MaxValue);
            frame[filled * 2] = (byte)v;
            frame[filled * 2 + 1] = (byte)(v >> 8);
            if (++filled < Samples) continue;
            whole((byte[])frame.Clone());
            filled = 0;
        }
    }
}

/// <summary>
/// The voice's frames (16-bit PCM from the relay) queued for the speaker, taken as floats as the audio graph asks; silence
/// where none has come. A flush drops what's queued. Safe across the socket's thread and the graph's.
/// </summary>
public sealed class VoiceQueue
{
    /// <summary>At most this much is queued (10 s); older voice is dropped first.</summary>
    public const int MaxSamples = VoiceSocket.SampleRate * 10;

    readonly Queue<short> samples = new();

    public void Add(ReadOnlySpan<byte> pcm)
    {
        lock (samples)
        {
            for (var i = 0; i + 1 < pcm.Length; i += 2) samples.Enqueue((short)(pcm[i] | (pcm[i + 1] << 8)));
            while (samples.Count > MaxSamples) samples.Dequeue();
        }
    }

    /// <summary>Fills <paramref name="into"/> with what's queued, then silence. Returns how many were voice.</summary>
    public int Take(Span<float> into)
    {
        var took = 0;
        lock (samples)
            while (took < into.Length && samples.TryDequeue(out var s)) into[took++] = s / 32768f;
        into[took..].Clear();
        return took;
    }

    public void Flush()
    {
        lock (samples) samples.Clear();
    }

    public int Queued
    {
        get { lock (samples) return samples.Count; }
    }
}
