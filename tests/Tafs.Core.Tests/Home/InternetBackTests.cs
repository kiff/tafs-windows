namespace Tafs.Core.Tests.Home;

/// <summary>
/// The internet is back: what couldn't be read is read again by itself. Home had stopped trying after a few minutes and waited for F5, and
/// every page that reads for itself said "couldn't read" until it was opened again. (Read in the app's source, which only a Windows build runs.)
/// </summary>
[Part("home")]
public class InternetBackTests
{
    static readonly string App = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");

    static string Source(string file) => File.ReadAllText(Path.Combine(App, file)).ReplaceLineEndings("\n");

    /// <summary>Attack: a page that reads for itself is added, and nobody tells it that the internet is back.</summary>
    [Fact]
    public void Every_page_that_reads_for_itself_hears_that_the_internet_is_back()
    {
        // Drawn from what the window reads (Home), or heard by a way of its own.
        string[] others = ["AlertsPage", "AppConnectionsPage", "BriefPage", "ComingPage", "GalleryPage", "NeedsYouPage", "OverviewPage", "PairingPage", "SignedOutPage", "TafPage"];
        var pages = Directory.GetFiles(App, "*Page.xaml.cs").Select(f => Path.GetFileName(f)!.Split('.')[0]).ToList();
        Assert.Equal(pages.Except(others).Order(),
            pages.Where(p => Directory.GetFiles(App, p + "*.cs").Any(f => File.ReadAllText(f).Contains("void IReadsAgain.InternetBack()", StringComparison.Ordinal))).Order());
        Assert.Contains("(Pages.Content as IReadsAgain)?.InternetBack();", Source("MainWindow.Waiting.cs"));
    }

    [Fact]
    public void Home_begins_to_try_again() =>
        Assert.Contains("if (unreachable is not null && (cloudRead ?? homeAskedBy) is { } again)\n        {\n            retries = 0;\n            _ = ReadHomeAsync(again);", Source("MainWindow.Waiting.cs"));

    /// <summary>Who this is couldn't be read, which isn't an account that lists no rights: Buying says so, and never that only people who manage billing may see it and nothing more.</summary>
    [Fact]
    public void Buying_never_takes_an_unread_right_for_no()
    {
        var load = Source("BuyingPage.xaml.cs").Split("async Task LoadAsync(")[1];
        var unread = load.IndexOf("CoachAccess.IsAccount(said))\n        {\n            NotRead(w, who);\n            return;", StringComparison.Ordinal);
        Assert.InRange(unread, 0, load.IndexOf("Capabilities(said)?.Contains(\"billing.manage\") != true)", StringComparison.Ordinal));
    }
}
