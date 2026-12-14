using Tafs.Core.Ci;

namespace Tafs.Core.Tests.Ci;

[Part("ci")]
public class PinDriftTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 14, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_pin_at_main_is_fine_however_old_main_is() =>
        Assert.True(PinDrift.Evaluate(Now.AddDays(-90), Now, 0).Ok);

    [Fact]
    public void Twenty_commits_and_seven_days_are_still_within_limits() =>
        Assert.True(PinDrift.Evaluate(Now.AddDays(-7), Now, 20).Ok);

    [Fact]
    public void Twenty_one_commits_behind_fails()
    {
        var r = PinDrift.Evaluate(Now.AddHours(-1), Now, 21);
        Assert.False(r.Ok);
        Assert.Contains("21 commits", r.Message);
    }

    [Fact]
    public void Eight_whole_days_without_mains_first_change_fails()
    {
        var r = PinDrift.Evaluate(Now.AddDays(-8), Now, 3);
        Assert.False(r.Ok);
        Assert.Contains("days behind", r.Message);
    }

    [Fact]
    public void Seven_days_and_hours_are_still_seven_whole_days() =>
        // Whole days, as the other desktop apps count them (floor, then more than 7).
        Assert.True(PinDrift.Evaluate(Now.AddDays(-8).AddMinutes(1), Now, 3).Ok);

    [Fact]
    public void An_old_pin_with_one_commit_landing_on_main_now_is_fine()
    {
        // The pin's own age doesn't count: only how long main's first change past it has waited.
        var r = PinDrift.Evaluate(Now.AddMinutes(-1), Now, 1);
        Assert.True(r.Ok, r.Message);
        Assert.Equal(TimeSpan.FromMinutes(1), r.Behind);
    }

    [Fact]
    public void Main_ahead_with_no_commits_listed_counts_no_days() =>
        Assert.True(PinDrift.Evaluate(null, Now, 5).Ok);

    [Fact]
    public void Both_reasons_are_reported()
    {
        var r = PinDrift.Evaluate(Now.AddDays(-30), Now, 100);
        Assert.Contains("commits behind", r.Message);
        Assert.Contains("days behind", r.Message);
    }

    /// <summary>A pin on a pull request's head or a branch is on no main: it fails however close main is, even with
    /// main at the same commits past it, and says why.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 4)]
    [InlineData(2, 1)]
    public void A_pin_on_no_main_fails_however_close(int ahead, int notOnMain)
    {
        var r = PinDrift.Evaluate(ahead == 0 ? null : Now.AddMinutes(-1), Now, ahead, notOnMain);
        Assert.False(r.Ok);
        Assert.StartsWith("pin is on no main", r.Message);
    }

    /// <summary>The drift job judges GitHub's compare answer itself, through <see cref="PinDrift.FromCompare"/>.</summary>
    [Fact]
    public void The_drift_job_reads_what_the_pin_has_that_main_doesn_t()
    {
        var program = File.ReadAllText(Path.Combine(RepoFiles.Root, "tools", "Tafs.Ci", "Program.cs"));
        Assert.Contains("var result = PinDrift.FromCompare(compare, DateTimeOffset.UtcNow);", program);
        Assert.DoesNotContain("PinDrift.Evaluate(", program);
    }

    static System.Text.Json.JsonElement Compare(int ahead, int behind, params string[] dates) =>
        System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new
        {
            ahead_by = ahead,
            behind_by = behind,
            commits = dates.Select(d => new { commit = new { committer = new { date = d } } }),
        })).RootElement;

    /// <summary>
    /// A saved compare answer is read as GitHub's: <c>behind_by</c> fails a pin on no main, <c>ahead_by</c> counts main's
    /// commits past the pin, and the first commit's date counts the days.
    /// </summary>
    [Fact]
    public void A_compare_answer_is_read_behind_by_included()
    {
        var off = PinDrift.FromCompare(Compare(3, 1, "2026-01-01T00:00:00Z"), Now);
        Assert.False(off.Ok);
        Assert.Equal("pin is on no main: it has 1 commit main doesn't. Pin a commit on main.", off.Message);
        Assert.Equal("pin is on no main: it has 2 commits main doesn't. Pin a commit on main.", PinDrift.FromCompare(Compare(0, 2), Now).Message);
        var on = PinDrift.FromCompare(Compare(3, 0, Now.AddDays(-2).ToString("O")), Now);
        Assert.True(on.Ok);
        Assert.Equal(3, on.CommitsBehind);
        Assert.Equal(2, on.Behind.Days);
        Assert.False(PinDrift.FromCompare(Compare(3, 0, Now.AddDays(-9).ToString("O")), Now).Ok);
        Assert.Equal("pin is at main", PinDrift.FromCompare(Compare(0, 0), Now).Message);
    }
}
