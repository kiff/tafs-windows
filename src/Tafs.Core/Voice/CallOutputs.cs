using Tafs.Core.NeedsYou;
using Tafs.Core.Words;

namespace Tafs.Core.Voice;

/// <summary>One of this computer's sound outputs, as Windows names it: its device id and its system name.</summary>
public sealed record AudioOutput(string Id, string Name);

/// <summary>What a tap on the call screen's Audio does.</summary>
public enum AudioTap
{
    /// <summary>Before the call's outputs are read: nothing, as Android's before its audio says.</summary>
    Nothing,
    /// <summary>One output only: <c>voice.call.only_output</c> under the buttons for a moment, read out.</summary>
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
        w.Get("voice.call.only_output", ("output", Label(w, current)));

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
