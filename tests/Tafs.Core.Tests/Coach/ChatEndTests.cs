using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>Coach's chat is drawn again at each read while Coach works. Whoever scrolled up to read a card was sent back to its end within a second.</summary>
[Part("coach")]
public class ChatEndTests
{
    [Fact]
    public void A_chat_that_grows_as_it_opens_still_goes_to_its_end()
    {
        var end = new ChatEnd();
        // Measured: it opens at 0, and its cards come some seconds later.
        foreach (var height in new[] { 0.0, 40, 700, 1400 })
        {
            end.Moved(0, height);
            Assert.True(end.Follows, height.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        end.Moved(1400, 1400);
        // At its end, a card grows under it.
        end.Moved(1400, 1900);
        Assert.True(end.Follows);
    }

    [Fact]
    public void Whoever_moves_up_to_read_is_left_there()
    {
        var end = new ChatEnd();
        end.Moved(1400, 1400);
        end.Moved(420, 1400);
        Assert.False(end.Follows);
        // Read again, longer or shorter: nobody moved.
        end.Moved(420, 1900);
        end.Moved(420, 900);
        Assert.False(end.Follows);
        // Near the end is the end, as in a taf's own chat.
        end.Moved(900 - ChatEnd.Near, 900);
        Assert.True(end.Follows);
        end.Moved(500, 900);
        Assert.False(end.Follows);
        end.Again();
        Assert.True(end.Follows);
    }

    [Fact]
    public void A_sent_message_put_at_the_top_is_no_move_of_its_persons()
    {
        var end = new ChatEnd();
        end.Moved(1400, 1400);
        end.Moved(900, 1800, ours: true);
        Assert.True(end.Follows);
        end.Moved(300, 1800);
        Assert.False(end.Follows);
    }

    [Fact]
    public void Each_read_of_the_chat_asks_it()
    {
        string App(string f) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", f)).ReplaceLineEndings("\n");
        var panel = App("CoachPanel.xaml.cs");
        Assert.Contains("ThreadScroll.ViewChanged += (_, _) => chatEnd.Moved(ThreadScroll.VerticalOffset, ThreadScroll.ScrollableHeight, ours: Pinner.Holding);", panel);
        Assert.Matches(@"chatEnd\.Again\(\);\s+_ = LoadThreadAsync\(opens: true\);", panel);
        var load = panel[panel.IndexOf("async Task LoadThreadAsync(", StringComparison.Ordinal)..];
        load = load[..load.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Contains("ShowConversation(toEnd: chatEnd.Follows);", load);
        Assert.DoesNotContain("ShowConversation();", load);
        var chats = App("CoachPanel.Chats.cs");
        Assert.Matches(@"void ShowConversation\(bool toEnd = true\)\s+\{\s+if \(toEnd\) chatEnd\.Again\(\);", chats);
        Assert.Matches(@"folds\.Clear\(\);\s+chatEnd\.Again\(\);", chats);
    }
}
