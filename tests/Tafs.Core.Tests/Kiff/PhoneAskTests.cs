using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class PhoneAskTests
{
    DateTimeOffset now = new(2026, 12, 22, 20, 0, 0, TimeSpan.Zero);
    readonly Queue<Checked> reads = new();
    readonly List<string> cancelled = [];
    bool here = true;
    int sends;

    static Asked An(AskStatus status, string phone = "") => new("ask_1", status, "2026-12-22T20:05:00Z", phone);
    static Checked Now(AskStatus status) => new(CheckedKind.Now, An(status));

    PhoneAsk Of(Sent sent, Checked? cancel = null, Action? duringSend = null) => new(
        new(() => { sends++; duringSend?.Invoke(); return Task.FromResult(sent); },
            _ => Task.FromResult(reads.Count > 0 ? reads.Dequeue() : new(CheckedKind.Failed)),
            a => { cancelled.Add(a.Id); return Task.FromResult(cancel ?? Now(AskStatus.Cancelled)); }),
        () => here, () => { }, () => now, t => { now += t; return Task.CompletedTask; });

    static Sent Asked => new(SentKind.Asked, An(AskStatus.Open, "Pixel"));

    [Fact]
    public async Task An_ask_is_read_until_the_phone_signs_it_and_keeps_the_phones_name()
    {
        reads.Enqueue(Now(AskStatus.Open));
        reads.Enqueue(new(CheckedKind.Failed));
        reads.Enqueue(Now(AskStatus.Done));
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal((AskStatus.Done, "Pixel"), (ask.State!.Asked!.Status, ask.State.Asked.PhoneName));
        Assert.False(ask.Waits);
    }

    [Theory]
    [InlineData(AskStatus.Declined)]
    [InlineData(AskStatus.Expired)]
    [InlineData(AskStatus.Stale)]
    public async Task An_ask_the_phone_didnt_sign_is_never_approved(AskStatus status)
    {
        reads.Enqueue(Now(status));
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Equal(status, ask.State!.Asked!.Status);
    }

    /// <summary>Reads that never answer, or a word this app doesn't know, end the wait at the ask's end, never as approved.</summary>
    [Fact]
    public async Task With_no_word_from_KIFF_the_wait_ends_after_the_asks_end()
    {
        reads.Enqueue(Now(AskStatus.NotKnown));
        var began = now;
        var ask = Of(Asked);
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.InRange(now - began, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(6));
        Assert.False(ask.Waits);
    }

    [Fact]
    public async Task A_second_tap_sends_nothing_while_one_waits()
    {
        PhoneAsk? ask = null;
        Task<PhoneAskEnd>? second = null;
        ask = Of(Asked, duringSend: () => second ??= sends == 1 ? ask!.AskAsync() : null);
        reads.Enqueue(Now(AskStatus.Done));
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal(PhoneAskEnd.Dropped, await second!);
        Assert.Equal(1, sends);
    }

    [Fact]
    public async Task An_ask_whose_screen_went_while_it_was_sent_is_cancelled_at_once()
    {
        var ask = Of(Asked, duringSend: () => here = false);
        Assert.Equal(PhoneAskEnd.Dropped, await ask.AskAsync());
        Assert.Equal(["ask_1"], cancelled);
    }

    [Fact]
    public async Task Cancel_ends_it_only_on_KIFFs_word()
    {
        PhoneAsk? ask = null;
        // Signed on the phone first: the cancel is refused, and the read says so.
        ask = new(new(() => Task.FromResult(Asked), _ => Task.FromResult(Now(AskStatus.Done)), _ => Task.FromResult(new Checked(CheckedKind.Failed))),
            () => true, () => { }, () => now, _ => ask!.CancelAsync());
        Assert.Equal(PhoneAskEnd.Approved, await ask.AskAsync());
        Assert.Equal(AskStatus.Done, ask.State!.Asked!.Status);
    }

    [Fact]
    public async Task What_KIFF_refused_is_kept_for_the_screen_and_a_sign_out_leaves_nothing()
    {
        var refused = Of(new(SentKind.Refused, Refused: AskRefused.NoPhone));
        Assert.Equal(PhoneAskEnd.NotApproved, await refused.AskAsync());
        Assert.Equal(DoorAnswer.AddPhone, SignDoor.After(refused.State!.Refused!.Value));
        var ended = Of(new(SentKind.SignedOut));
        Assert.Equal(PhoneAskEnd.SignedOut, await ended.AskAsync());
        Assert.Null(ended.State);
    }

    [Fact]
    public async Task Cancelled_here_the_screen_is_as_before_the_ask()
    {
        PhoneAsk? ask = null;
        ask = new(new(() => Task.FromResult(Asked), _ => Task.FromResult(Now(AskStatus.Open)), _ => Task.FromResult(Now(AskStatus.Cancelled))),
            () => true, () => { }, () => now, _ => ask!.CancelAsync());
        Assert.Equal(PhoneAskEnd.NotApproved, await ask.AskAsync());
        Assert.Null(ask.State);
    }

    /// <summary>One way to ask the phone: no screen sends, reads or waits on an ask of its own.</summary>
    [Fact]
    public void Every_screen_asks_the_phone_through_the_one_ask()
    {
        var app = Directory.GetFiles(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App"), "*.cs")
            .ToDictionary(f => Path.GetFileName(f), File.ReadAllText);
        foreach (var call in new[] { "AskFlow.AskAsync(", "AskFlow.CheckAsync(", "AskFlow.CancelAsync(" })
        {
            var at = Assert.Single(app, f => f.Value.Contains(call, StringComparison.Ordinal));
            Assert.Equal("MainWindow.Asks.cs", at.Key);
            Assert.Equal(2, at.Value.Split(call).Length);
        }
        Assert.DoesNotContain(app, f => f.Value.Contains("PastGrace(", StringComparison.Ordinal));
    }
}
