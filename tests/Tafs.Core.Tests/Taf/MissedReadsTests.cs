using System.Text.Json;
using Tafs.Core.Taf;
using Xunit;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// A taf opened as the internet drops said "couldn't read" on its tabs until each was tried by hand or the taf was opened again: only its
/// chat came back by itself. What wasn't answered is noted, and all of the page is read again once the internet is back.
/// </summary>
[Part("record")]
public class MissedReadsTests
{
    static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement;

    /// <summary>Not reached: read again, once, and only with the internet here. Answered, a refusal too: never.</summary>
    [Theory]
    [InlineData(0, false, true)]
    [InlineData(503, false, false)]
    [InlineData(403, false, false)]
    [InlineData(200, true, false)]
    public async Task Only_a_read_that_nobody_answered_is_read_again(int status, bool answered, bool again)
    {
        var said = new CloudRead(answered ? Empty : null, Status: status);
        foreach (var proven in new[] { false, true })
        {
            var missed = new MissedReads();
            Assert.False(missed.Again(true));
            Assert.Same(said, proven ? await missed.Noting((_, _) => Task.FromResult(said))("/x", null) : await missed.Noting(_ => Task.FromResult(said))("/x"));
            Assert.False(missed.Again(false));
            Assert.Equal(again, missed.Again(true));
            Assert.False(missed.Again(true));
        }
    }

    /// <summary>
    /// The page: every read a tab opens with is in what a refresh and the internet's return read, the screen opened in it too, and nothing
    /// being typed is drawn over.
    /// </summary>
    [Fact]
    public void All_a_tab_reads_is_read_again()
    {
        var page = Source("TafPage.xaml.cs");
        var reads = page[page.IndexOf("Task ReadTabAsync(", StringComparison.Ordinal)..page.IndexOf("bool refreshing;", StringComparison.Ordinal)]
            + Source("TafPage.Starts.cs").Split("Task ReadSetupScreenAsync(")[1].Split("};")[0];
        foreach (var load in new[] { "Activity", "Work", "Doors", "Sections", "Handling", "Chat", "Setup", "Credits", "Versions", "Knob", "Memory" })
            Assert.Contains($"Load{load}Async(", reads);
        var again = page.Split("void ReadAgain()")[1].Split("void OnTyped(")[0];
        Assert.Contains("ReadTabAsync(each)", again);
        Assert.True(again.IndexOf("typing.LostFocus += OnTyped", StringComparison.Ordinal) < again.IndexOf("missed.Again(Internet.Here)", StringComparison.Ordinal));
        Assert.Contains("typing != Draft && OnThisPage(typing))", again);
        Assert.Contains("Read = missed.Noting(read)", page);
    }

    static string Source(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
}
