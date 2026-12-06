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
}
