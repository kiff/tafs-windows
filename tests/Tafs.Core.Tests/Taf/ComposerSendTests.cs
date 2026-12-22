using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>The one round button of a message box, as the iPad's composer: Send, or Stop.</summary>
[Part("record")]
public class ComposerSendTests
{
    static readonly ComposerSend Send = new(Stops: false, On: true), SendOff = new(false, false), Stop = new(true, true);

    [Fact]
    public void It_sends_only_with_something_to_send()
    {
        Assert.Equal(Send, ComposerSend.Of("Hello", files: false, held: false, working: false, mayStop: true));
        Assert.Equal(Send, ComposerSend.Of("", files: true, held: false, working: false, mayStop: true));
        Assert.Equal(SendOff, ComposerSend.Of("", files: false, held: false, working: false, mayStop: true));
        Assert.Equal(SendOff, ComposerSend.Of(" \n ", files: false, held: false, working: false, mayStop: true));
        Assert.Equal(SendOff, ComposerSend.Of("Hello", files: false, held: true, working: false, mayStop: true));
    }

    [Fact]
    public void It_stops_only_with_an_empty_box_for_someone_who_may()
    {
        Assert.Equal(Stop, ComposerSend.Of("", files: false, held: false, working: true, mayStop: true));
        // A held message never hides Stop: the box is empty, and the work goes on.
        Assert.Equal(Stop, ComposerSend.Of("", files: false, held: true, working: true, mayStop: true));
        Assert.Equal(new ComposerSend(true, false), ComposerSend.Of("", files: false, held: false, working: true, mayStop: true, stopping: true));
        Assert.Equal(Send, ComposerSend.Of("Next", files: false, held: false, working: true, mayStop: true));
        Assert.Equal(SendOff, ComposerSend.Of("", files: false, held: false, working: true, mayStop: false));
    }

    /// <summary>Both boxes are the one box: the shared styles, and the button drawn from the one decision as the words change.</summary>
    [Theory]
    [InlineData("CoachPanel.xaml", "CoachPanel.Chats.cs", "CoachDraft", "OnCoachDraftChanged", "CoachSendButton, CoachStopButton")]
    [InlineData("TafPage.xaml", "TafPage.xaml.cs", "Draft", "OnDraftChanged", "SendButton, StopButton")]
    public void Both_message_boxes_are_drawn_from_it(string xaml, string code, string box, string changed, string buttons)
    {
        static string Read(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        var page = Read(xaml);
        Assert.Contains("Style=\"{StaticResource TafsComposer}\"", page);
        Assert.Equal(3, page.Split("Style=\"{StaticResource TafsComposerRound}\"").Length);
        var field = page[page.IndexOf($"<TextBox x:Name=\"{box}\"", StringComparison.Ordinal)..];
        Assert.Contains($"TextChanged=\"{changed}\"", field[..field.IndexOf('>')]);
        Assert.Contains($"ComposerButton.Show({buttons},", Read(code));
    }
}
