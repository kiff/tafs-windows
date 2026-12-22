using Tafs.Core.Ci;

namespace Tafs.Core.Tests.Ci;

/// <summary>A version's notes and a change to .github/ never share a pull request: its commit couldn't be released.</summary>
[Part("ci")]
public class ReleaseCommitTests
{
    [Fact]
    public void Notes_and_a_workflow_in_one_change_are_refused_and_both_are_named()
    {
        var why = ReleaseCommit.Refusal(["docs/ci.md", "release-notes/v1.2.29.md", ".github/workflows/ci.yml"]);
        Assert.NotNull(why);
        Assert.Contains("release-notes/v1.2.29.md", why);
        Assert.Contains(".github/workflows/ci.yml", why);
    }

    [Theory]
    [InlineData("release-notes/v1.2.29.md", "docs/install.md")]
    [InlineData(".github/workflows/ci.yml", "docs/ci.md")]
    [InlineData("docs/release-notes/a.md", ".github/workflows/ci.yml")]
    [InlineData("", "")]
    public void Either_alone_goes_through(params string[] files) => Assert.Null(ReleaseCommit.Refusal(files));

    /// <summary>The check is on the path a pull request's own run takes: <c>Tafs.Ci parts --base</c>, before it picks the parts.</summary>
    [Fact]
    public void A_pull_request_s_run_asks_it()
    {
        var tool = RepoFiles.Read("tools/Tafs.Ci/Program.cs");
        var asks = tool.IndexOf("ReleaseCommit.Refusal(changed)", StringComparison.Ordinal);
        Assert.True(asks > 0 && asks < tool.IndexOf("PartSelector.Select(config, changed)", StringComparison.Ordinal));
    }
}
