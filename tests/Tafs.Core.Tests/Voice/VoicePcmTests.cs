using Tafs.Core.Voice;

namespace Tafs.Core.Tests.Voice;

[Part("record")]
public class VoicePcmTests
{
    [Fact]
    public void TheMicrophoneGoesOutIn100MsFramesOf16BitPcm()
    {
        var mic = new MicFrames();
        var frames = new List<byte[]>();
        // 250 ms: two whole frames; the half left waits for more.
        var heard = Enumerable.Range(0, MicFrames.Samples * 5 / 2).Select(i => i % 2 == 0 ? 0.5f : -1f).ToArray();
        mic.Add(heard, frames.Add);
        Assert.Equal(2, frames.Count);
        Assert.All(frames, f => Assert.True(VoiceSocket.AudioOk(f)));
        Assert.Equal(MicFrames.Samples * 2, frames[0].Length);
        Assert.Equal((short)16384, BitConverter.ToInt16(frames[0], 0));
        Assert.Equal((short)-32767, BitConverter.ToInt16(frames[0], 2));
        mic.Add(new float[MicFrames.Samples / 2], frames.Add);
        Assert.Equal(3, frames.Count);
    }

    [Fact]
    public void ASampleOutOfRangeOrNotANumberIsClampedOrSilent()
    {
        var mic = new MicFrames();
        byte[]? frame = null;
        var heard = new float[MicFrames.Samples];
        heard[0] = 3f;
        heard[1] = -3f;
        heard[2] = float.NaN;
        mic.Add(heard, f => frame = f);
        Assert.Equal(short.MaxValue, BitConverter.ToInt16(frame!, 0));
        Assert.Equal((short)-short.MaxValue, BitConverter.ToInt16(frame!, 2));
        Assert.Equal((short)0, BitConverter.ToInt16(frame!, 4));
    }

    [Fact]
    public void TheVoiceIsPlayedAsItCameThenSilence()
    {
        var voice = new VoiceQueue();
        voice.Add([0x00, 0x40, 0x00, 0xC0]);
        var into = new float[4];
        into.AsSpan().Fill(9f);
        Assert.Equal(2, voice.Take(into));
        Assert.Equal([0.5f, -0.5f, 0f, 0f], into);
        Assert.Equal(0, voice.Take(into));
        Assert.Equal(new float[4], into);
    }

    [Fact]
    public void AFlushDropsWhatsQueued()
    {
        var voice = new VoiceQueue();
        voice.Add(new byte[4800]);
        voice.Flush();
        Assert.Equal(0, voice.Queued);
        Assert.Equal(0, voice.Take(new float[10]));
    }

    [Fact]
    public void AtMostTenSecondsWaitAndTheOldestGoFirst()
    {
        var voice = new VoiceQueue();
        voice.Add([0x01, 0x00]);
        voice.Add(new byte[VoiceQueue.MaxSamples * 2]);
        Assert.Equal(VoiceQueue.MaxSamples, voice.Queued);
        var first = new float[1];
        voice.Take(first);
        Assert.Equal(0f, first[0]);
    }
}
