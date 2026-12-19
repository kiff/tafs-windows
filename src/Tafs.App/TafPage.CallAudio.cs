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

    /// <summary>The call's audio opened: its outputs read and watched, and a lost output handled.</summary>
    void WatchOutputs(VoiceAudio audio)
    {
        audio.OutputLost += OnOutputLost;
        var watcher = DeviceInformation.CreateWatcher(MediaDevice.GetAudioRenderSelector());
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
    }

    void OutputRemoved(DeviceWatcher from, string id)
    {
        if (from != outputWatcher) return;
        outputDevices.Remove(id);
        ReadOutputs();
        // The output picked is gone: back to the default.
        if (callAudio is { } audio && audio.OutputId is { } picked && !CallOutputs.PickStands(outputs, picked)) _ = BackToDefaultAsync(audio);
    }

    /// <summary>The graph lost its output: back to the default.</summary>
    void OnOutputLost() => DispatcherQueue.TryEnqueue(() =>
    {
        if (callAudio is { } audio) _ = BackToDefaultAsync(audio);
    });

    async Task BackToDefaultAsync(VoiceAudio audio)
    {
        await audio.UseOutputAsync(null);
        ShowCallControls();
    }

    /// <summary>The outputs in the system's order, enabled ones only.</summary>
    void ReadOutputs()
    {
        outputs = outputDevices.Values.Where(d => d.IsEnabled).Select(d => new AudioOutput(d.Id, d.Name)).ToList();
        ShowCallControls();
    }

    /// <summary>The output in use: the one picked, else Windows' default for calls.</summary>
    AudioOutput? OutputInUse()
    {
        string? defaultId;
        try { defaultId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Communications); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { defaultId = null; }
        return CallOutputs.Current(outputs, callAudio?.OutputId, defaultId);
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
        var label = CallOutputs.Label(w, OutputInUse());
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
            CallOutputLine.Text = CallOutputs.OnlyOneLine(w, current);
            CallOutputLine.Visibility = Visibility.Visible;
            // A live region is read out only when its peer says it changed: shown alone, Narrator says nothing.
            FrameworkElementAutomationPeer.CreatePeerForElement(CallOutputLine)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            outputLineTimer ??= new DispatcherTimer { Interval = CallOutputs.OnlyOneShown };
            outputLineTimer.Tick -= OnOutputLineTick;
            outputLineTimer.Tick += OnOutputLineTick;
            outputLineTimer.Stop();
            outputLineTimer.Start();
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

    void OnOutputLineTick(object? sender, object e)
    {
        outputLineTimer?.Stop();
        CallOutputLine.Visibility = Visibility.Collapsed;
    }

    /// <summary>An output picked from the list: the call's audio reopened on it. One that can't open leaves the call where it was.</summary>
    async Task PickOutputAsync(string id)
    {
        if (callAudio is not { } audio || !outputDevices.TryGetValue(id, out var device)) return;
        if (OutputInUse()?.Id == id) return;
        await audio.UseOutputAsync(device);
        ShowCallControls();
    }
}
