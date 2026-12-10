using Xunit;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// The public text check queues only what's needed: a push, an open or a reopen cancels the run of the head it replaced,
/// and an edit's or a review's run is never cancelled, since a cancelled run at the current head reads as not green.
/// </summary>
[Part("ci")]
public class QueueTests
{
    static (string Group, string Cancel) ConcurrencyOf(string workflow)
    {
        string group = "", cancel = "";
        var lines = RepoFiles.Read(workflow).Replace("\r\n", "\n").Split('\n');
        var i = Array.IndexOf(lines, "concurrency:");
        Assert.True(i >= 0, $"{workflow} has no top-level concurrency");
        foreach (var line in lines.Skip(i + 1).TakeWhile(l => l.StartsWith("  ")))
        {
            var at = line.IndexOf(':');
            var (k, v) = (line[..at].Trim(), line[(at + 1)..].Trim());
            if (k == "group") group = v;
            else if (k == "cancel-in-progress") cancel = v;
        }
        return (group, cancel);
    }

    [Fact]
    public void Public_text_cancels_only_a_replaced_heads_run_never_an_edits_or_a_reviews()
    {
        var (group, cancel) = ConcurrencyOf(".github/workflows/public-text-pr.yml");
        Assert.Equal("${{ github.event_name == 'pull_request' && github.event.action != 'edited' }}", cancel);
        foreach (var part in new[] { "github.event_name == 'pull_request' && github.event.action != 'edited'", "github.event.pull_request.number", "github.run_id" })
            Assert.Contains(part, group);
    }
}
