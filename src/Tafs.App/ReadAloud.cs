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
    // Asked once, off the window's thread when the app starts (Warm), since the first ask starts Windows' speech.
    static readonly Lazy<bool> Voices = new(HasVoice);

    /// <summary>Asks Windows for its voices in the background, so the first result card doesn't wait on it.</summary>
    public static void Warm() => _ = Task.Run(() => Voices.Value);

    /// <summary>Whether this PC can read aloud: Windows has a voice installed. With none, the card shows no ▶.</summary>
    public static bool Available => Voices.Value;

    static bool HasVoice()
    {
        try { return SpeechSynthesizer.AllVoices.Count > 0; }
        catch (Exception) { return false; }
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

    /// <summary>Stops what's being read, and what's still being made: leaving the taf, or opening another, ends it.</summary>
    public static void Stop()
    {
        Interlocked.Increment(ref asked);
        try { player?.Pause(); }
        catch (Exception) { }
    }

    /// <summary>
    /// Reads <paramref name="lines"/> in order, in the app's <paramref name="language"/>, after stopping anything read before.
    /// The first line plays as soon as it's made; the others join the list as each is made.
    /// </summary>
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
                // A newer ▶, or Stop, came while this was being made: only the newest is read.
                if (mine != Volatile.Read(ref asked)) return;
                list.Items.Add(new MediaPlaybackItem(MediaSource.CreateFromStream(stream, stream.ContentType)));
                if (list.Items.Count == 1)
                {
                    player.Source = list;
                    player.Play();
                }
            }
        }
        // No speech on this PC, or a line Windows couldn't read: what's left isn't read, and nothing else changes.
        catch (Exception) { }
    }
}
