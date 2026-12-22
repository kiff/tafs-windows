namespace Tafs.Core.Ci;

/// <summary>
/// GitHub refuses a run's token a release at a commit that changes <c>.github/</c>, so a version's notes and a change there
/// never go in one pull request: squashed, they'd be one commit, the one the release is made from. Read when the pull
/// request is open, not first met by the release run (docs/install.md, Releasing).
/// </summary>
public static class ReleaseCommit
{
    /// <summary>Why no release could be made from a change to these files, or null when one can.</summary>
    public static string? Refusal(IEnumerable<string> changed)
    {
        var files = changed.Select(f => f.Trim()).ToList();
        var notes = files.FirstOrDefault(f => f.StartsWith("release-notes/", StringComparison.Ordinal));
        var github = files.FirstOrDefault(f => f.StartsWith(".github/", StringComparison.Ordinal));
        return notes is null || github is null ? null
            : $"{notes} and {github} change together, and GitHub won't let a run release a commit that changes .github/: "
              + "put the .github/ change in a pull request of its own, merged before the notes";
    }
}
