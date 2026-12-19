using Tafs.Core.Tests.Strings;
using Tafs.Core.Voice;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Voice;

/// <summary>The call screen's Audio, to the iPhone's rules: its label, a tap with one output or more, and a pick that goes.</summary>
[Part("record")]
public class CallOutputsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static readonly AudioOutput Speakers = new("dev-speakers", "Speakers (Realtek Audio)");
    static readonly AudioOutput Headset = new("dev-headset", "Headset (Jabra Evolve2)");

    [Fact]
    public void TheLabelIsTheOutputInUseByItsSystemNameElseAudio()
    {
        Assert.Equal("Speakers (Realtek Audio)", CallOutputs.Label(En, Speakers));
        Assert.Equal(En.Get("voice.call.audio"), CallOutputs.Label(En, null));
        Assert.Equal("Audio", CallOutputs.Label(En, null));
        // Nothing that shows: the word.
        Assert.Equal("Audio", CallOutputs.Label(En, new AudioOutput("d", " \u200E\u2067 ")));
    }

    [Fact]
    public void ANameIsDrawnWithNoDirectionCharactersAndNoLineOfItsOwn()
    {
        var named = new AudioOutput("d", "\u202EHeadset\u202C\nPro");
        Assert.Equal("Headset Pro", CallOutputs.Label(En, named));
    }

    [Fact]
    public void NothingBeforeTheOutputsOneOutputSaysItsTheOnlyOneAndMoreOpenTheList()
    {
        Assert.Equal(AudioTap.Nothing, CallOutputs.OnTap([]));
        Assert.Equal(AudioTap.OnlyOne, CallOutputs.OnTap([Speakers]));
        Assert.Equal(AudioTap.List, CallOutputs.OnTap([Speakers, Headset]));
        Assert.Equal(En.Get("voice.call.only_output_headphones", ("output", "Speakers (Realtek Audio)")), CallOutputs.OnlyOneLine(En, Speakers));
        Assert.DoesNotContain("AirPods", CallOutputs.OnlyOneLine(En, Speakers)); // a PC connects headphones, not Apple's
        Assert.StartsWith("Speakers (Realtek Audio) ", CallOutputs.OnlyOneLine(En, Speakers));
        Assert.Equal(TimeSpan.FromSeconds(4), CallOutputs.OnlyOneShown);
    }

    [Fact]
    public void TheOutputInUseIsThePickWhileItsThereElseTheDefaultElseTheFirst()
    {
        AudioOutput[] both = [Speakers, Headset];
        Assert.Equal(Headset, CallOutputs.Current(both, "dev-headset", "dev-speakers"));
        Assert.Equal(Speakers, CallOutputs.Current(both, null, "dev-speakers"));
        Assert.Equal(Speakers, CallOutputs.Current(both, null, null));
        Assert.Null(CallOutputs.Current([], "dev-headset", "dev-speakers"));
    }

    [Fact]
    public void APickThatGoesMidCallGivesWayToTheDefaultAndTheLabelFollows()
    {
        AudioOutput[] after = [Speakers];
        Assert.False(CallOutputs.PickStands(after, "dev-headset"));
        Assert.True(CallOutputs.PickStands([Speakers, Headset], "dev-headset"));
        Assert.False(CallOutputs.PickStands(after, null));
        Assert.Equal("Speakers (Realtek Audio)", CallOutputs.Label(En, CallOutputs.Current(after, "dev-headset", "dev-speakers")));
    }

    [Fact]
    public void TheListMarksTheOutputInUseInTheSystemsOrder()
    {
        var rows = CallOutputs.Rows(En, [Speakers, Headset], Headset);
        Assert.Equal(["Speakers (Realtek Audio)", "Headset (Jabra Evolve2)"], rows.Select(r => r.Name));
        Assert.Equal([false, true], rows.Select(r => r.InUse));
    }

    /// <summary>Muted, the screen's button reads Muted, a screen reader hears Unmute, and the status says the taf can't hear you until it's over.</summary>
    [Fact]
    public void MutedReadsMutedAndTheStatusSaysTheTafCantHearYou()
    {
        Assert.Equal(En.Get("voice.call.mute"), CallMuteWords.Shown(En, false));
        Assert.Equal(En.Get("voice.call.muted"), CallMuteWords.Shown(En, true));
        Assert.Equal(En.Get("voice.call.mute"), CallMuteWords.Named(En, false));
        Assert.Equal(En.Get("voice.call.unmute"), CallMuteWords.Named(En, true));
        var call = new Call();
        Assert.Equal(call.Status(En), CallMuteWords.Status(En, call));
        call.Muted = true;
        Assert.Equal(En.Get("voice.call.muted_cant_hear"), CallMuteWords.Status(En, call));
        Assert.NotEqual(call.Status(En), CallMuteWords.Status(En, call));
    }

    /// <summary>The one-output line is read out: a notification with its words once it shows (a shown line alone says nothing).</summary>
    [Fact]
    public void TheOneOutputLineIsReadOut()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        var shown = page.IndexOf("CallOutputLine.Visibility = Visibility.Visible;", StringComparison.Ordinal);
        var told = page.IndexOf("FrameworkElementAutomationPeer.CreatePeerForElement(CallOutputLine)?.RaiseNotificationEvent(", StringComparison.Ordinal);
        Assert.True(shown > 0 && told > shown);
        Assert.Contains("AutomationNotificationProcessing.ImportantMostRecent, line, activityId);", page);
        Assert.Contains("SayOutputLine(CallOutputs.OnlyOneLine(w, current), \"voice.call.only_output_headphones\", stays: false);", page);
        Assert.Contains("CallMuteWords.Status(w, call)", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.Talk.cs")));
        var xaml = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml"));
        Assert.Contains("x:Name=\"CallOutputLine\"", xaml);
    }

    /// <summary>Audio's icon is the output's: headphones for one in the ears (Headphones, Headset or Handset), else the speakers.</summary>
    [Fact]
    public void TheIconFollowsTheOutput()
    {
        Assert.True(CallOutputs.InEars(3u));
        Assert.True(CallOutputs.InEars(5u));
        Assert.True(CallOutputs.InEars(6u));
        Assert.False(CallOutputs.InEars(1u));
        Assert.False(CallOutputs.InEars(10u));
        Assert.False(CallOutputs.InEars(null));
        Assert.False(CallOutputs.InEars(3));
        Assert.Equal("\uE767", CallOutputs.Glyph(Speakers));
        Assert.Equal("\uE7F6", CallOutputs.Glyph(Headset with { Headphones = true }));
        Assert.Equal("\uE767", CallOutputs.Glyph(null));
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        Assert.Contains("CallAudioIcon.Glyph = CallOutputs.Glyph(inUse);", page);
        Assert.Contains("DeviceInformation.CreateWatcher(MediaDevice.GetAudioRenderSelector(), [CallOutputs.FormFactorKey]);", page);
    }

    /// <summary>Mute and Audio show only while the call lasts, and a pick after it's over does nothing.</summary>
    [Fact]
    public void TheControlsGoOnceTheCallIsOver()
    {
        var call = new Call();
        Assert.True(CallOutputs.ControlsShown(call));
        call.EndHere("hangup");
        Assert.False(CallOutputs.ControlsShown(call));
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        Assert.Contains("CallScreenMute.Visibility = CallScreenMuteLabel.Visibility = CallAudio.Visibility = CallAudioLabel.Visibility = shown;", page);
        Assert.Contains("if (call is null || !CallOutputs.ControlsShown(call) || callAudio is not { } audio", page);
    }

    /// <summary>
    /// One way back to the default: an unplug that both removes the device and loses the graph goes back once; a loss for audio a
    /// pick has replaced does nothing; once back, a later loss is heard again.
    /// </summary>
    [Fact]
    public void ALostOutputGoesBackToTheDefaultOnce()
    {
        var back = new OutputFallback();
        // The removal, then the graph's loss, for the same audio (generation 2): once.
        Assert.True(back.Begin(lostOn: 2, now: 2));
        Assert.False(back.Begin(lostOn: 2, now: 2));
        back.Done();
        // Back on the default (generation 3): the old graph's loss, queued late, does nothing.
        Assert.False(back.Begin(lostOn: 2, now: 3));
        // A pick opened (generation 4) before a loss queued on generation 3 ran: the pick stands.
        Assert.False(back.Begin(lostOn: 3, now: 4));
        // A loss on the audio now is heard again.
        Assert.True(back.Begin(lostOn: 4, now: 4));
        var audio = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "VoiceAudio.cs"));
        // The switch itself refuses a way back once a newer graph opened while it waited.
        Assert.Contains("if (disposed || (onlyFrom is { } from && from != Generation)) return false;", audio);
        // The new graph is the open one before the old one closes.
        var swapped = audio.IndexOf("opened = next;", StringComparison.Ordinal);
        var closed = audio.IndexOf("if (old is not null) Close(old);", StringComparison.Ordinal);
        Assert.True(swapped > 0 && closed > swapped);
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        Assert.Contains("if (!fallback.Begin(lostOn, audio.Generation)) return;", page);
        Assert.Contains("await audio.UseOutputAsync(null, onlyFrom: lostOn);", page);
        Assert.DoesNotContain("BackToDefaultAsync", page);
    }

    /// <summary>
    /// A way back that doesn't open is tried once more, then said: a pick or the call's end in between leaves nothing to say.
    /// </summary>
    [Fact]
    public void AWayBackThatFailsIsTriedAgainThenSaid()
    {
        Assert.Equal(WayBack.Opened, OutputFallback.After(opened: true, lostOn: 2, now: 3, tried: false));
        Assert.Equal(WayBack.TryAgain, OutputFallback.After(opened: false, lostOn: 2, now: 2, tried: false));
        Assert.Equal(WayBack.Failed, OutputFallback.After(opened: false, lostOn: 2, now: 2, tried: true));
        // A pick opened while it waited (generation 3): the pick stands, and nothing is said.
        Assert.Equal(WayBack.Replaced, OutputFallback.After(opened: false, lostOn: 2, now: 3, tried: true));
        // The call is over: nothing either.
        Assert.Equal(WayBack.Replaced, OutputFallback.After(opened: false, lostOn: 2, now: null, tried: false));
        Assert.Equal(TimeSpan.FromSeconds(1.5), OutputFallback.TryAgainAfter);
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        Assert.Contains("if (tried) await Task.Delay(OutputFallback.TryAgainAfter);", page);
        Assert.Contains("way = OutputFallback.After(opened, lostOn, callAudio == audio ? audio.Generation : null, tried);", page);
        Assert.Contains("if (way == WayBack.Failed) SayOutputLine(App.Words.Get(\"voice.call.unavailable\"), \"voice.call.unavailable\", stays: true);", page);
        // A pick that opens, or the way back opening, takes the line away.
        Assert.Contains("if (await audio.UseOutputAsync(device)) HideOutputLine();", page);
        Assert.Contains("if (way == WayBack.Opened) HideOutputLine();", page);
        Assert.True(En.Has("voice.call.unavailable"));
    }

    /// <summary>The output picked turning off falls back as its removal does, without waiting for the graph to lose it.</summary>
    [Fact]
    public void ADisabledPickFallsBackAsARemovalDoes()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        var updated = page[page.IndexOf("void OutputUpdated(", StringComparison.Ordinal)..page.IndexOf("void OutputRemoved(", StringComparison.Ordinal)];
        var removed = page[page.IndexOf("void OutputRemoved(", StringComparison.Ordinal)..page.IndexOf("void FallBackIfPickGone()", StringComparison.Ordinal)];
        Assert.Contains("FallBackIfPickGone();", updated);
        Assert.Contains("FallBackIfPickGone();", removed);
        // Disabled outputs aren't listed, so a pick that turned off doesn't stand.
        Assert.Contains("outputDevices.Values.Where(d => d.IsEnabled)", page);
        // Read again after 1.5 s before the call moves, as on the Mac.
        Assert.Contains("await Task.Delay(OutputFallback.ReadAgainAfter);", page);
        Assert.Contains("if (OutputFallback.StillGone(outputs, picked, then, callAudio == audio ? audio.Generation : null)) BackToDefault(audio, then);", page);
    }

    /// <summary>
    /// A pick reported gone is read again before the call moves: back in the list (a Bluetooth reconnect), or a pick or a way
    /// back in the meantime, and the call stays where it is.
    /// </summary>
    [Fact]
    public void APickReportedGoneIsReadAgainBeforeTheCallMoves()
    {
        Assert.Equal(TimeSpan.FromSeconds(1.5), OutputFallback.ReadAgainAfter);
        // Still gone, same audio: the call goes back to the default.
        Assert.True(OutputFallback.StillGone([Speakers], "dev-headset", then: 2, now: 2));
        // Back in the list after a reconnect: it stays.
        Assert.False(OutputFallback.StillGone([Speakers, Headset], "dev-headset", then: 2, now: 2));
        // A pick or a way back opened in the meantime: left alone.
        Assert.False(OutputFallback.StillGone([Speakers], "dev-headset", then: 2, now: 3));
        // The call is over.
        Assert.False(OutputFallback.StillGone([Speakers], "dev-headset", then: 2, now: null));
    }

    /// <summary>A graph closes only once no quantum is reading it, and none reads after: never a frame from a disposed graph.</summary>
    [Fact]
    public async Task AGraphClosesOnlyOnceItsQuantumIsDone()
    {
        var guard = new QuantumGuard();
        using var inRead = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        var readDone = false;
        var reading = Task.Run(() => guard.Read(() => { inRead.Set(); finish.Wait(); readDone = true; }));
        Assert.True(inRead.Wait(TimeSpan.FromSeconds(5)));
        var closing = Task.Run(guard.Close);
        // The close waits for the read in progress.
        Assert.NotSame(closing, await Task.WhenAny(closing, Task.Delay(200)));
        finish.Set();
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(await reading);
        Assert.True(readDone);
        // Closed: no read runs.
        var ran = false;
        Assert.False(guard.Read(() => ran = true));
        Assert.False(ran);
        var audio = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "VoiceAudio.cs"));
        // Both quanta read through the graph's guard, and closing takes it before the graph is stopped and disposed.
        Assert.Contains("o.Reads.Read(() => ReadHeard(o));", audio);
        Assert.Contains("o.Reads.Read(() => Speak(sender, wanted));", audio);
        var close = audio[audio.IndexOf("void Close(Opened o)", StringComparison.Ordinal)..];
        Assert.True(close.IndexOf("o.Reads.Close();", StringComparison.Ordinal) < close.IndexOf("o.Graph.Dispose();", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("voice.call.muted_cant_hear")]
    [InlineData("voice.call.mute")]
    [InlineData("voice.call.unmute")]
    [InlineData("voice.call.muted")]
    [InlineData("voice.call.audio")]
    [InlineData("voice.call.only_output_headphones")]
    [InlineData("voice.call.end_call")]
    public void TheCallScreensWordsAreTheSharedOnes(string key) => Assert.True(En.Has(key));
}
