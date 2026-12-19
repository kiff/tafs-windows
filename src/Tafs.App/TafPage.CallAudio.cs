using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Voice;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace Tafs.App;

/// <summary>
/// The call screen's Mute and Audio, as the iPhone's <c>VoiceCallScreen</c> draws them (kiff/tafs ios/Tafs/Views/VoiceViews.swift):
/// Mute shares its state with the call bar's; Audio is named for the output in use (<see cref="CallOutputs"/>). A tap
/// with one output says so under the buttons for a moment, read out; with more, the list, and a pick reopens the call's
/// audio on it. The output picked going away mid-call takes the call back to the default, and the label follows.
/// </summary>
public sealed partial class TafPage
{
    /// <summary>This computer's outputs as Windows lists them, by id, while a call lasts.</summary>
    readonly Dictionary<string, DeviceInformation> outputDevices = [];
    IReadOnlyList<AudioOutput> outputs = [];
    DeviceWatcher? outputWatcher;
    DispatcherTimer? outputLineTimer;
    /// <summary>One way back to the default at a time, and only for the audio that lost its output.</summary>
    readonly OutputFallback fallback = new();

    /// <summary>The call's audio opened: its outputs read and watched, and a lost output handled.</summary>
    void WatchOutputs(VoiceAudio audio)
    {
        audio.OutputLost += OnOutputLost;
        // Each output's form factor too, so Audio's icon is headphones for an output in the ears.
        var watcher = DeviceInformation.CreateWatcher(MediaDevice.GetAudioRenderSelector(), [CallOutputs.FormFactorKey]);
        watcher.Added += (_, d) => DispatcherQueue.TryEnqueue(() => OutputAdded(watcher, d));
        watcher.Removed += (_, d) => DispatcherQueue.TryEnqueue(() => OutputRemoved(watcher, d.Id));
        watcher.Updated += (_, d) => DispatcherQueue.TryEnqueue(() => OutputUpdated(watcher, d));
        watcher.EnumerationCompleted += (_, _) => DispatcherQueue.TryEnqueue(ShowCallControls);
        outputWatcher = watcher;
        watcher.Start();
    }

    /// <summary>The call over: nothing more is watched.</summary>
    void StopWatchingOutputs(VoiceAudio audio)
    {
        audio.OutputLost -= OnOutputLost;
        if (outputWatcher is { } w && w.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) w.Stop();
        outputWatcher = null;
        outputDevices.Clear();
        outputs = [];
        fallback.Done();
        outputLineTimer?.Stop();
        CallOutputLine.Visibility = Visibility.Collapsed;
    }

    void OutputAdded(DeviceWatcher from, DeviceInformation d)
    {
        if (from != outputWatcher) return;
        outputDevices[d.Id] = d;
        ReadOutputs();
    }

    void OutputUpdated(DeviceWatcher from, DeviceInformationUpdate d)
    {
        if (from != outputWatcher || !outputDevices.TryGetValue(d.Id, out var known)) return;
        known.Update(d);
        ReadOutputs();
        // The output picked turned off (disabled) counts as gone, as a removal does: no wait for the graph to lose it.
        FallBackIfPickGone();
    }

    void OutputRemoved(DeviceWatcher from, string id)
    {
        if (from != outputWatcher) return;
        outputDevices.Remove(id);
        ReadOutputs();
        FallBackIfPickGone();
    }

    /// <summary>
    /// The output picked is no longer listed enabled: read again after <see cref="OutputFallback.ReadAgainAfter"/>, and
    /// still gone, back to the default for the audio open then. A reconnect that puts it back in the meantime keeps the call
    /// where it is. The graph losing its output (<see cref="OnOutputLost"/>) doesn't wait.
    /// </summary>
    void FallBackIfPickGone()
    {
        if (callAudio is not { } audio || audio.OutputId is not { } picked || CallOutputs.PickStands(outputs, picked)) return;
        var then = audio.Generation;
        _ = ReadAgainAsync();

        async Task ReadAgainAsync()
        {
            await Task.Delay(OutputFallback.ReadAgainAfter);
            if (OutputFallback.StillGone(outputs, picked, then, callAudio == audio ? audio.Generation : null)) BackToDefault(audio, then);
        }
    }

    /// <summary>The graph lost its output: back to the default, if that graph is still the one open.</summary>
    void OnOutputLost(int lostOn) => DispatcherQueue.TryEnqueue(() =>
    {
        if (callAudio is { } audio) BackToDefault(audio, lostOn);
    });

    /// <summary>
    /// Back to the default once for a loss on the audio opened as <paramref name="lostOn"/>: a removal and the graph's loss for
    /// the same unplug reopen it once, and a loss for audio a pick has since replaced does nothing. One that doesn't open is
    /// tried again after a moment; failing twice, the call says so under the buttons, read out, rather than staying silent.
    /// </summary>
    void BackToDefault(VoiceAudio audio, int lostOn)
    {
        if (!fallback.Begin(lostOn, audio.Generation)) return;
        _ = GoBackAsync();

        async Task GoBackAsync()
        {
            var way = WayBack.TryAgain;
            try
            {
                for (var tried = false; way == WayBack.TryAgain; tried = true)
                {
                    if (tried) await Task.Delay(OutputFallback.TryAgainAfter);
                    var opened = await audio.UseOutputAsync(null, onlyFrom: lostOn);
                    way = OutputFallback.After(opened, lostOn, callAudio == audio ? audio.Generation : null, tried);
                }
            }
            finally { fallback.Done(); }
            if (way == WayBack.Opened) HideOutputLine();
            if (way == WayBack.Failed) SayOutputLine(App.Words.Get("voice.call.unavailable"), "voice.call.unavailable", stays: true);
            ShowCallControls();
        }
    }

    /// <summary>The outputs in the system's order, enabled ones only.</summary>
    void ReadOutputs()
    {
        outputs = outputDevices.Values.Where(d => d.IsEnabled)
            .Select(d => new AudioOutput(d.Id, d.Name, CallOutputs.InEars(d.Properties.TryGetValue(CallOutputs.FormFactorKey, out var f) ? f : null)))
            .ToList();
        ShowCallControls();
    }

    /// <summary>
    /// The output in use: the one the call's audio opened on (picked, or the default for calls when it was built), else
    /// Windows' default for calls now, when the audio didn't say.
    /// </summary>
    AudioOutput? OutputInUse()
    {
        var playing = callAudio?.PlayingOn;
        string? defaultId = null;
        if (playing is null)
        {
            try { defaultId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Communications); }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { defaultId = null; }
        }
        return CallOutputs.Current(outputs, playing, defaultId);
    }

    /// <summary>The full screen's Mute and Audio as they stand: Mute or Unmute, and Audio's output by name.</summary>
    void ShowCallControls()
    {
        if (call is null) return;
        var w = App.Words;
        AutomationProperties.SetName(CallScreenMute, CallMuteWords.Named(w, call.Muted));
        CallScreenMuteLabel.Text = CallMuteWords.Shown(w, call.Muted);
        CallScreenMuteIcon.Glyph = call.Muted ? "\uEC54" : "\uE720";
        CallScreenMute.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(call.Muted
            ? Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xE9, 0xEC, 0xF3) : Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x2A, 0x2E, 0x3A));
        CallScreenMute.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(call.Muted
            ? Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x11, 0x13, 0x1A) : Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xE9, 0xEC, 0xF3));
        // Mute and Audio only while the call lasts, as the iPhone's.
        var shown = CallOutputs.ControlsShown(call) ? Visibility.Visible : Visibility.Collapsed;
        CallScreenMute.Visibility = CallScreenMuteLabel.Visibility = CallAudio.Visibility = CallAudioLabel.Visibility = shown;
        var inUse = OutputInUse();
        CallAudioIcon.Glyph = CallOutputs.Glyph(inUse);
        var label = CallOutputs.Label(w, inUse);
        CallAudioLabel.Text = label;
        AutomationProperties.SetName(CallAudio, label);
        ToolTipService.SetToolTip(CallAudio, label);
    }

    /// <summary>A tap on Audio: nothing before the outputs are read; one output says so for a moment; more open the list.</summary>
    void OnCallAudio(object sender, RoutedEventArgs e)
    {
        if (call is null) return;
        var w = App.Words;
        var current = OutputInUse();
        var tap = CallOutputs.OnTap(outputs);
        if (tap == AudioTap.Nothing) return;
        if (tap == AudioTap.OnlyOne)
        {
            SayOutputLine(CallOutputs.OnlyOneLine(w, current), "voice.call.only_output_headphones", stays: false);
            return;
        }
        var menu = new MenuFlyout();
        foreach (var (output, name, inUse) in CallOutputs.Rows(w, outputs, current))
        {
            var item = new ToggleMenuFlyoutItem { Text = name, IsChecked = inUse };
            AutomationProperties.SetName(item, name);
            var id = output.Id;
            item.Click += (_, _) => _ = PickOutputAsync(id);
            menu.Items.Add(item);
        }
        menu.ShowAt(CallAudio);
    }

    /// <summary>
    /// A line under the buttons, read out as a notification (a live region shown in the same tick it becomes visible isn't
    /// always heard): for <see cref="CallOutputs.OnlyOneShown"/>, or, where it stays, until the call's audio opens again.
    /// </summary>
    void SayOutputLine(string line, string activityId, bool stays)
    {
        CallOutputLine.Text = line;
        CallOutputLine.Visibility = Visibility.Visible;
        FrameworkElementAutomationPeer.CreatePeerForElement(CallOutputLine)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, line, activityId);
        outputLineTimer?.Stop();
        if (stays) return;
        outputLineTimer ??= new DispatcherTimer { Interval = CallOutputs.OnlyOneShown };
        outputLineTimer.Tick -= OnOutputLineTick;
        outputLineTimer.Tick += OnOutputLineTick;
        outputLineTimer.Start();
    }

    void OnOutputLineTick(object? sender, object e) => HideOutputLine();

    void HideOutputLine()
    {
        outputLineTimer?.Stop();
        CallOutputLine.Visibility = Visibility.Collapsed;
    }

    /// <summary>An output picked from the list: the call's audio reopened on it. One that can't open leaves the call where it was.</summary>
    async Task PickOutputAsync(string id)
    {
        if (call is null || !CallOutputs.ControlsShown(call) || callAudio is not { } audio || !outputDevices.TryGetValue(id, out var device)) return;
        if (OutputInUse()?.Id == id) return;
        // Opened, the call plays again: a line saying it couldn't goes.
        if (await audio.UseOutputAsync(device)) HideOutputLine();
        ShowCallControls();
    }
}
