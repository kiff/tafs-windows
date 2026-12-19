using Tafs.Core.NeedsYou;
using Tafs.Core.Words;

namespace Tafs.Core.Voice;

/// <summary>
/// One of this computer's sound outputs, as Windows names it: its device id, its system name, and whether it plays in the ears
/// (headphones, a headset or a handset), for Audio's icon.
/// </summary>
public sealed record AudioOutput(string Id, string Name, bool Headphones = false);

/// <summary>What a tap on the call screen's Audio does.</summary>
public enum AudioTap
{
    /// <summary>Before the call's outputs are read: nothing, as Android's before its audio says.</summary>
    Nothing,
    /// <summary>One output only: <c>voice.call.only_output_headphones</c> under the buttons for a moment, read out.</summary>
    OnlyOne,
    /// <summary>More than one: the list of outputs, the one in use marked.</summary>
    List,
}

/// <summary>
/// The call screen's Audio, as the iPhone's <c>VoiceCallScreen</c> draws it, for this computer's outputs: its label is the
/// output in use, by its system name (no direction characters, controls as spaces), or Audio when it has none; one output
/// says it's the only one; more open the list. The output picked that goes away mid-call gives way to the default, and the
/// label follows.
/// </summary>
public static class CallOutputs
{
    /// <summary>How long the only-output line stays under the buttons, as the iPhone's.</summary>
    public static readonly TimeSpan OnlyOneShown = TimeSpan.FromSeconds(4);

    /// <summary>An output's name as drawn: its system name made visible and trimmed; empty when nothing shows.</summary>
    public static string Shown(AudioOutput? output) => output is null ? "" : KiffHeld.Visible(output.Name).Trim();

    /// <summary>
    /// The output in use: the one picked while it's still there, else the default while it's there, else the first; none with
    /// no outputs.
    /// </summary>
    public static AudioOutput? Current(IReadOnlyList<AudioOutput> outputs, string? picked, string? defaultId)
    {
        if (outputs.Count == 0) return null;
        return outputs.FirstOrDefault(o => picked is not null && o.Id == picked)
            ?? outputs.FirstOrDefault(o => defaultId is not null && o.Id == defaultId)
            ?? outputs[0];
    }

    /// <summary>The property Windows keeps an output's form factor in (<c>PKEY_AudioEndpoint_FormFactor</c>), asked of the device watcher.</summary>
    public const string FormFactorKey = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e} 0";

    /// <summary>
    /// Whether an output plays in the ears, by its form factor (<c>EndpointFormFactor</c>): Headphones (3), Headset (5) or
    /// Handset (6). Anything else, or none, is a speaker.
    /// </summary>
    public static bool InEars(object? formFactor) => formFactor is uint f && f is 3 or 5 or 6;

    /// <summary>Audio's icon: headphones (Segoe's Headphone) for an output in the ears, else the speakers' (Volume), as the iPhone draws its route's symbol.</summary>
    public static string Glyph(AudioOutput? current) => current is { Headphones: true } ? "\uE7F6" : "\uE767";

    /// <summary>Whether Mute and Audio show: only while the call lasts, as the iPhone hides them once it's over.</summary>
    public static bool ControlsShown(Call call) => call.Ended is null;

    /// <summary>Whether the pick still stands: false once the output picked is gone, so the call goes back to the default.</summary>
    public static bool PickStands(IReadOnlyList<AudioOutput> outputs, string? picked) =>
        picked is not null && outputs.Any(o => o.Id == picked);

    /// <summary>Audio's label: the output in use by name, else the app's word for Audio.</summary>
    public static string Label(WordBook w, AudioOutput? current) =>
        Shown(current) is { Length: > 0 } name ? name : w.Get("voice.call.audio");

    /// <summary>A tap on Audio: nothing before the outputs are read; one output says so; more open the list.</summary>
    public static AudioTap OnTap(IReadOnlyList<AudioOutput> outputs) => outputs.Count switch
    {
        0 => AudioTap.Nothing,
        1 => AudioTap.OnlyOne,
        _ => AudioTap.List,
    };

    /// <summary>The line a tap with one output shows, naming it as Audio's label does.</summary>
    public static string OnlyOneLine(WordBook w, AudioOutput? current) =>
        w.Get("voice.call.only_output_headphones", ("output", Label(w, current)));

    /// <summary>The list's rows, in the system's order: each output's drawn name (Audio for one with none) and whether it's in use.</summary>
    public static IReadOnlyList<(AudioOutput Output, string Name, bool InUse)> Rows(WordBook w, IReadOnlyList<AudioOutput> outputs, AudioOutput? current) =>
        outputs.Select(o => (o, Label(w, o), current is not null && o.Id == current.Id)).ToList();
}

/// <summary>
/// The call screen's Mute and status, as the iPhone's <c>VoiceCallScreen</c>: muted, the button reads Muted and a screen
/// reader hears Unmute, and the status under the face says the taf can't hear you until the call is over. The call bar
/// keeps its own Muted.
/// </summary>
public static class CallMuteWords
{
    /// <summary>The name under the button: Mute, or Muted once muted.</summary>
    public static string Shown(WordBook w, bool muted) => w.Get(muted ? "voice.call.muted" : "voice.call.mute");

    /// <summary>The button's name to a screen reader: Mute, or Unmute once muted.</summary>
    public static string Named(WordBook w, bool muted) => w.Get(muted ? "voice.call.unmute" : "voice.call.mute");

    /// <summary>The status under the face: why it ended, else the taf can't hear you while muted, else the call's own.</summary>
    public static string Status(WordBook w, Call call) =>
        call.EndedLine(w) ?? (call.Muted ? w.Get("voice.call.muted_cant_hear") : call.Status(w));
}

/// <summary>
/// The call's one way back to the default when its output goes: a loss counts only for the audio it was raised on (a loss
/// queued before a pick finished is the old output's, not the pick's), and only once while the call is going back, so an
/// unplug that both removes the device and loses the graph reopens the audio once.
/// </summary>
public sealed class OutputFallback
{
    int? goingBackFrom;

    /// <summary>
    /// Whether to go back to the default for a loss on the audio opened as <paramref name="lostOn"/> while the audio now is
    /// <paramref name="now"/>: true once, for the audio now; then false until <see cref="Done"/>.
    /// </summary>
    public bool Begin(int lostOn, int now)
    {
        if (lostOn != now || goingBackFrom == now) return false;
        goingBackFrom = now;
        return true;
    }

    /// <summary>The way back has finished, opened or not: a later loss is heard again.</summary>
    public void Done() => goingBackFrom = null;

    /// <summary>
    /// The watcher's word that the output picked went away (removed, or turned off) is read again after this before the call
    /// moves: a Bluetooth reconnect or a profile change can take a headset off the list and put it back, as on the Mac.
    /// </summary>
    public static readonly TimeSpan ReadAgainAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Whether the output <paramref name="picked"/> is still gone, read again: not listed in <paramref name="outputs"/>, and
    /// the audio still the one opened as <paramref name="then"/> (none once the call is over), so a pick or a way back in the
    /// meantime is left alone.
    /// </summary>
    public static bool StillGone(IReadOnlyList<AudioOutput> outputs, string picked, int then, int? now) =>
        now == then && !CallOutputs.PickStands(outputs, picked);

    /// <summary>A way back that didn't open is tried once more after this: Windows may still be settling its new default.</summary>
    public static readonly TimeSpan TryAgainAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// What a try at the default leaves: <paramref name="opened"/> as the audio answered, the loss on
    /// <paramref name="lostOn"/> with the audio now <paramref name="now"/> (none once the call is over). A pick that replaced
    /// the lost audio, or a call over, needs nothing; a first try that failed is tried again; a second says so.
    /// </summary>
    public static WayBack After(bool opened, int lostOn, int? now, bool tried)
    {
        if (opened) return WayBack.Opened;
        if (now is not { } open || open != lostOn) return WayBack.Replaced;
        return tried ? WayBack.Failed : WayBack.TryAgain;
    }
}

/// <summary>How a try at the default ended: see <see cref="OutputFallback.After"/>.</summary>
public enum WayBack
{
    /// <summary>The call plays on the default now.</summary>
    Opened,
    /// <summary>A pick opened since, or the call is over: the loss is no longer this call's.</summary>
    Replaced,
    /// <summary>Not opened, first try: once more after <see cref="OutputFallback.TryAgainAfter"/>.</summary>
    TryAgain,
    /// <summary>Not opened, twice: the call says it, under the buttons, read out (<c>voice.call.unavailable</c>).</summary>
    Failed,
}
