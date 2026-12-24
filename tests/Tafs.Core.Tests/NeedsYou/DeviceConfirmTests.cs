using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>Who asks the person before this PC's device key signs by itself: Windows Hello, or the app's own words where there's none.</summary>
[Part("approvals")]
public class DeviceConfirmTests
{
    [Theory]
    // A session that approves here is asked by Windows Hello alone: never less, whatever Hello can do just now.
    [InlineData(true, HelloReadiness.Ready, "hello")]
    [InlineData(true, HelloReadiness.NotSetUp, "hello")]
    [InlineData(true, HelloReadiness.Busy, "hello")]
    [InlineData(true, HelloReadiness.Unsupported, "hello")]
    // One with no passkey: by Hello where this PC has it, busy included; in words where it has none.
    [InlineData(false, HelloReadiness.Ready, "hello")]
    [InlineData(false, HelloReadiness.Busy, "hello")]
    [InlineData(false, HelloReadiness.NotSetUp, "words")]
    [InlineData(false, HelloReadiness.Unsupported, "words")]
    public async Task Asked_by_hello_or_in_the_acts_own_words(bool approvesHere, HelloReadiness hello, string by)
    {
        var asked = new List<string>();
        Func<string, Task<StepConfirmed>> Ask(string who, StepConfirmed answer) => prompt => { asked.Add(who + ": " + prompt); return Task.FromResult(answer); };
        foreach (var answer in Enum.GetValues<StepConfirmed>())
        {
            asked.Clear();
            Assert.Equal(answer, await DeviceConfirm.AskAsync(approvesHere, hello, "Set the time zone", Ask("hello", answer), Ask("words", answer)));
            Assert.Equal([by + ": Set the time zone"], asked);
        }
    }

    /// <summary>The time zone, which a session with no passkey sets by its device key, is asked so.</summary>
    [Fact]
    public void The_time_zone_is_asked_so()
    {
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs")).ReplaceLineEndings("\n");
        Assert.Contains("AccountTimeZone.SetAsync(App.Words, session.Tenant, zone, ConfirmHere(session, ConfirmInWordsAsync),", window);
        Assert.Contains("change, ConfirmHere(session, ConfirmInWordsAsync),", window);
        // Share's and Decline's own sheets are open, and said it: no second question over them.
        Assert.Contains("            ConfirmHere(session, SaidInItsSheet),\n", window);
        Assert.Contains("DeviceSigning.DeclineAsync(act, ConfirmHere(session, SaidInItsSheet),", window);
        Assert.Contains("DeviceConfirm.AskAsync(HeldAnswers.Approves(session.Mode, session.PasskeyId), HelloState.Readiness, prompt, ConfirmStepAsync, inWords)", window);
    }
}
