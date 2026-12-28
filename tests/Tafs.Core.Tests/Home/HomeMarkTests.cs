using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.Home;

/// <summary>What was done on the phone shows on the PC by itself: Home read again where tafs cloud's mark moved, and only there.</summary>
[Part("home")]
public class HomeMarkTests
{
    static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    static HomeMark Holding(string home)
    {
        var mark = new HomeMark();
        mark.Took(Json(home));
        return mark;
    }

    [Fact]
    public void Home_is_read_again_once_for_another_mark_and_never_for_the_same_one()
    {
        var mark = Holding("""{"tafs": [], "changed": "none.none"}""");
        Assert.True(mark.Asks);
        Assert.False(mark.Moved(mark.Now, Json("""{"changed": "none.none"}""")));
        Assert.True(mark.Moved(mark.Now, Json("""{"changed": "8a2bf6d5fc818e14.none"}""")));
        // The Home read on it brings its own, and the next minute's look finds nothing new.
        mark.Took(Json("""{"tafs": [], "changed": "8a2bf6d5fc818e14.none"}"""));
        Assert.False(mark.Moved(mark.Now, Json("""{"changed": "8a2bf6d5fc818e14.none"}""")));
    }

    /// <summary>tafs cloud's own answers, in the order one PC meets them: <c>contracts/home-changed.json</c>, copied byte for byte from tafs main at
    /// aad147b into tests/fixtures/home-changed/, because this app's pin doesn't hold it yet.</summary>
    [Fact]
    public void tafs_clouds_own_answers_read_Home_again_once()
    {
        var sent = Json(RepoFiles.Read("tests/fixtures/home-changed/home-changed.json")).GetProperty("answer");
        var mark = Holding(sent.GetProperty("home").GetRawText());
        Assert.True(mark.Asks);
        Assert.False(mark.Moved(mark.Now, sent.GetProperty("same")));
        Assert.False(mark.Moved(mark.Now, sent.GetProperty("unread")));
        Assert.True(mark.Moved(mark.Now, sent.GetProperty("moved")));
        mark.Took(sent.GetProperty("next"));
        Assert.False(mark.Moved(mark.Now, sent.GetProperty("moved")));
    }

    /// <summary>A change that came in while Home was being read: Home's mark is from before, so the next look still finds it.</summary>
    [Fact]
    public void A_change_between_Homes_reads_shows_at_the_next_look()
    {
        var mark = Holding("""{"tafs": [], "changed": "a.none"}""");
        Assert.True(mark.Moved(mark.Now, Json("""{"changed": "b.none"}""")));
    }

    /// <summary>One that couldn't be read says neither that something changed nor that nothing did: the mark stays, and is asked for again.</summary>
    [Fact]
    public void A_mark_that_wasnt_read_is_neither_the_same_nor_another()
    {
        var mark = Holding("""{"tafs": [], "changed": "a.none"}""");
        Assert.False(mark.Moved(mark.Now, null));
        Assert.False(mark.Moved(mark.Now, Json("""{"error": "whether something changed can't be read now", "code": "changed_unread"}""")));
        Assert.False(mark.Moved(mark.Now, Json("""{"changed": null}""")));
        Assert.True(mark.Asks);
        Assert.True(mark.Moved(mark.Now, Json("""{"changed": "b.none"}""")));
    }

    /// <summary>An older tafs cloud, or one that couldn't read the mark for Home: there's nothing to compare, and the window reads Home as before.</summary>
    [Fact]
    public void A_Home_with_no_mark_asks_for_none()
    {
        Assert.False(new HomeMark().Asks);
        var mark = Holding("""{"tafs": [], "changed": "a.none"}""");
        mark.Took(Json("""{"tafs": []}"""));
        Assert.False(mark.Asks);
        Assert.False(mark.Moved(mark.Now, Json("""{"changed": "b.none"}""")));
    }

    /// <summary>An answer asked for before a newer Home was read, or by the account before: it's older than what the window holds.</summary>
    [Fact]
    public void An_answer_from_before_the_Home_that_is_held_says_nothing()
    {
        var mark = Holding("""{"tafs": [], "changed": "a.none"}""");
        var then = mark.Now;
        mark.Took(Json("""{"tafs": [], "changed": "b.none"}"""));
        Assert.False(mark.Moved(then, Json("""{"changed": "a.none"}""")));
        mark.Forget();
        Assert.False(mark.Asks);
        Assert.False(mark.Moved(then, Json("""{"changed": "c.none"}""")));
    }

    /// <summary>In the window, which no test here opens: asked each minute only in front, and never beside a Home on its way. Coming back, Home first: KIFF's and planque's own changes don't move the mark, and a Home that failed is tried again.</summary>
    [Fact]
    public void The_window_asks_in_front_alone_and_reads_Home_as_it_comes_back()
    {
        static string Window(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        var (window, changed) = (Window("MainWindow.xaml.cs"), Window("MainWindow.Changed.cs"));
        Assert.Contains("            if (inFront && homeMark.Asks) _ = ReadChangedAsync();\n", window);
        Assert.Contains("        homeMark.Forget();\n", window);
        var took = window.IndexOf("        homeMark.Took(answer);\n", StringComparison.Ordinal);
        Assert.InRange(took, window.IndexOf("if (homeRead.Answer is not { } answer)", StringComparison.Ordinal), window.Length);
        Assert.Contains("HeldWatch.ReadsHome(homeAskedAt, DateTimeOffset.UtcNow)) _ = ReadHomeAsync(read);\n        else if (homeMark.Asks) _ = ReadChangedAsync();\n", changed);
        Assert.Contains("if (cloudRead is not { } read || markAsked || homesAsked > 0) return;", changed);
        Assert.Contains("if (!homeMark.Moved(then, answer.Answer) || homesAsked > 0) return;", changed);
        Assert.True(changed.IndexOf("if (reading != sessions) return;", StringComparison.Ordinal) < changed.IndexOf("answer.Status == 401", StringComparison.Ordinal));
    }
}
