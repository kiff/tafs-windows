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
        Assert.Equal(En.Get("voice.call.only_output", ("output", "Speakers (Realtek Audio)")), CallOutputs.OnlyOneLine(En, Speakers));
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

    /// <summary>The one-output line is read out: its live region says it changed once it shows (a shown line alone says nothing).</summary>
    [Fact]
    public void TheOneOutputLineIsReadOut()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.CallAudio.cs"));
        var shown = page.IndexOf("CallOutputLine.Visibility = Visibility.Visible;", StringComparison.Ordinal);
        var told = page.IndexOf("FrameworkElementAutomationPeer.CreatePeerForElement(CallOutputLine)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);", StringComparison.Ordinal);
        Assert.True(shown > 0 && told > shown);
        Assert.Contains("CallMuteWords.Status(w, call)", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.Talk.cs")));
        var xaml = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml"));
        Assert.Contains("x:Name=\"CallOutputLine\"", xaml);
    }

    [Theory]
    [InlineData("voice.call.muted_cant_hear")]
    [InlineData("voice.call.mute")]
    [InlineData("voice.call.unmute")]
    [InlineData("voice.call.muted")]
    [InlineData("voice.call.audio")]
    [InlineData("voice.call.only_output")]
    [InlineData("voice.call.end_call")]
    public void TheCallScreensWordsAreTheSharedOnes(string key) => Assert.True(En.Has(key));
}
