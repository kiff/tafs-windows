using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace Tafs.App;

/// <summary>
/// Reading a result card aloud (▶), with Windows' own speech: each line synthesized as plain text, never as SSML, so nothing in
/// it is markup, then played in order. A voice in the app's language when Windows has one, else Windows' default voice. A new
/// ▶ stops what was being read. Nothing read is acted on.
/// </summary>
static class ReadAloud
{
    static MediaPlayer? player;
    static int asked;
    static bool? available;

    /// <summary>Whether this PC can read aloud: Windows has a voice installed. Asked once; with none, the card shows no ▶.</summary>
    public static bool Available => available ??= HasVoice();

    static bool HasVoice()
    {
        try { return SpeechSynthesizer.AllVoices.Count > 0; }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The installed voice for <paramref name="language"/> (<c>pt-BR</c>, else any <c>pt</c>), or none.</summary>
    static VoiceInformation? VoiceFor(string language)
    {
        var voices = SpeechSynthesizer.AllVoices;
        var exact = voices.FirstOrDefault(v => string.Equals(v.Language, language, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var base_ = language.Split('-')[0];
        return voices.FirstOrDefault(v => v.Language.Split('-')[0].Equals(base_, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Reads <paramref name="lines"/> in order, in the app's <paramref name="language"/>, after stopping anything read before.</summary>
    public static async Task SayAsync(IReadOnlyList<string> lines, string language)
    {
        var mine = Interlocked.Increment(ref asked);
        try
        {
            player ??= new MediaPlayer();
            player.Pause();
            using var synth = new SpeechSynthesizer();
            if (VoiceFor(language) is { } voice) synth.Voice = voice;
            var list = new MediaPlaybackList();
            foreach (var line in lines.Where(l => l.Length > 0))
            {
                var stream = await synth.SynthesizeTextToStreamAsync(line);
                list.Items.Add(new MediaPlaybackItem(MediaSource.CreateFromStream(stream, stream.ContentType)));
            }
            // A newer ▶ came while this was being made: only the newest is read.
            if (mine != asked || list.Items.Count == 0) return;
            player.Source = list;
            player.Play();
        }
        // No speech on this PC (no voice installed, or the service off): nothing is read, and nothing else changes.
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException) { }
    }
}
