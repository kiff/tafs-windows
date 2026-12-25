using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class AskLinesTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 15, 17, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("2026-12-15T17:05:00Z", "5:00")]
    [InlineData("2026-12-15T17:04:12Z", "4:12")]
    [InlineData("2026-12-15T17:00:09.900Z", "0:09")]
    [InlineData("2026-12-15T18:04:12+01:00", "4:12")]
    [InlineData("2026-12-15T17:00:00Z", "0:00")]
    [InlineData("2026-12-15T16:59:00Z", "0:00")]
    public void The_time_left_is_minutes_and_seconds_to_the_asks_end_never_below_zero(string expires, string left) =>
        Assert.Equal(left, AskLines.Left(new Asked("a1", AskStatus.Open, expires), Now));

    [Theory]
    [InlineData("2026-12-15")]
    [InlineData("soon")]
    [InlineData("")]
    public void An_end_that_isnt_a_time_shows_no_countdown(string expires) =>
        Assert.Null(AskLines.Left(new Asked("a1", AskStatus.Open, expires), Now));

    [Fact]
    public void A_far_end_is_capped_at_the_asks_five_minutes()
    {
        // KIFF's ask lasts 5 minutes: an end past that (a clock off, or a wrong answer) never shows a longer wait.
        Assert.Equal("5:00", AskLines.Left(new Asked("a1", AskStatus.Open, "2026-12-15T19:00:00Z"), Now));
    }

    [Theory]
    [InlineData(AskStatus.Done, "approval.ask_approved_on")]
    [InlineData(AskStatus.NotDone, "approval.ask_approved_not_done")]
    [InlineData(AskStatus.Unclear, "approval.ask_approved_unknown")]
    [InlineData(AskStatus.Declined, "approval.ask_declined_on")]
    [InlineData(AskStatus.Expired, "approval.ask_no_answer")]
    [InlineData(AskStatus.Ended, "approval.device_can_not_approve_approve")]
    [InlineData(AskStatus.Stale, "approval.ask_stale")]
    public void Each_end_says_what_the_phone_did_in_one_line(AskStatus status, string key) =>
        Assert.Equal(key, AskLines.EndKey(status));

    [Theory]
    [InlineData(AskStatus.Open)]
    [InlineData(AskStatus.NotKnown)]
    [InlineData(AskStatus.Cancelled)]
    public void An_ask_open_cancelled_here_or_in_a_word_this_app_doesnt_know_says_no_end(AskStatus status) =>
        Assert.Null(AskLines.EndKey(status));

    [Theory]
    [InlineData(AskStatus.Declined, true)]
    [InlineData(AskStatus.Expired, true)]
    [InlineData(AskStatus.Stale, true)]
    [InlineData(AskStatus.Done, false)]
    [InlineData(AskStatus.Acting, false)]
    [InlineData(AskStatus.NotDone, true)]
    [InlineData(AskStatus.Unclear, true)]
    [InlineData(AskStatus.Ended, false)]
    [InlineData(AskStatus.Cancelled, false)]
    [InlineData(AskStatus.Open, false)]
    [InlineData(AskStatus.NotKnown, false)]
    public void Ask_again_follows_every_end_but_a_done_act_and_a_device_gone(AskStatus status, bool again) =>
        Assert.Equal(again, AskLines.OffersAgain(status));

    [Theory]
    [InlineData(AskRefused.Paused, "approval.ask_paused")]
    [InlineData(AskRefused.PhoneSignedOut, "approval.phone_signed_out")]
    [InlineData(AskRefused.NoPhone, null)]
    [InlineData(AskRefused.AskOpen, null)]
    [InlineData(AskRefused.ViewOnly, null)]
    [InlineData(AskRefused.NotAskable, null)]
    [InlineData(AskRefused.StaleCapped, null)]
    [InlineData(AskRefused.Unavailable, null)]
    [InlineData(AskRefused.Other, null)]
    public void A_pause_has_its_own_line(AskRefused refused, string? key) =>
        Assert.Equal(key, AskLines.RefusedKey(refused));
}
