using System.Text.RegularExpressions;
using Tafs.Core.Coach;
using Xunit;

namespace Tafs.Core.Tests.Coach;

[Part("coach")]
public class OpenFoldsTests
{
    /// <summary>What somebody opened stands open, each fold by itself, until they close it or another chat shows.</summary>
    [Fact]
    public void What_somebody_opened_stays_open()
    {
        var folds = new OpenFolds();
        Assert.False(folds.IsOpen("may-do d1"));
        folds.Set("may-do d1", true);
        folds.Set("may-do d1", true);
        Assert.True(folds.IsOpen("may-do d1"));
        Assert.False(folds.IsOpen("coach-tools d1"));
        folds.Set("may-do d1", false);
        Assert.False(folds.IsOpen("may-do d1"));
        folds.Set("work a", true);
        folds.Clear();
        Assert.False(folds.IsOpen("work a"));
    }

    /// <summary>
    /// Attack: somebody opens Details on a card to read it before their yes, the chat is read again, and the card is drawn anew with
    /// Details closed under their eyes. Every fold of a chat stands as it was left: made by the one way that keeps it.
    /// </summary>
    [Fact]
    public void Every_fold_of_a_chat_is_made_by_the_one_that_remembers()
    {
        string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        foreach (var chat in new[] { "CoachPanel.xaml.cs", "CoachPanel.WithJob.cs", "TafPage.xaml.cs" }) Assert.DoesNotContain("new Expander", App(chat));
        var views = App("ChatViews.cs");
        Assert.Single(Regex.Matches(views, "new Expander"));
        Assert.Matches(@"IsExpanded = folds\.IsOpen\(fold\)", views);
        Assert.Matches(@"view\.Expanding \+= [^;]*folds\.Set\(fold, true\)", views);
        Assert.Matches(@"view\.Collapsed \+= [^;]*folds\.Set\(fold, false\)", views);
        Assert.Matches(@"Stand\(folds\.IsOpen\(fold\)\);\s+toggle\.Click", views);
        // Another chat, and signing out: nothing of the last one's stands open.
        Assert.Matches(@"void ShowOther\([^}]*folds\.Clear\(\);", App("CoachPanel.Chats.cs"));
        Assert.Matches(@"public void Forget\(\)[^}]*folds\.Clear\(\);", App("CoachPanel.xaml.cs"));
    }
}
