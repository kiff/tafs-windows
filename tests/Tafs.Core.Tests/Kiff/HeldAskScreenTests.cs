using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class HeldAskScreenTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 15, 17, 0, 0, TimeSpan.Zero);
    const string Ends = "2026-12-15T17:04:12Z";

    /// <summary>
    /// The pinned English, with the ask's lines (kiff/tafs's approval.json) added from a test file of their own until the pin
    /// carries them: once it does, the pinned ones are read and the test file isn't written.
    /// </summary>
    static readonly Lazy<WordBook> En = new(() =>
    {
        var root = Path.Combine(Path.GetTempPath(), "tafs-held-ask-" + Guid.NewGuid().ToString("N"));
        foreach (var file in Directory.GetFiles(SharedFiles.Strings, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(SharedFiles.Strings, file);
            if (rel.Split(Path.DirectorySeparatorChar)[0] is not ("en" or "languages.json")) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, rel))!);
            File.Copy(file, Path.Combine(root, rel));
        }
        if (!File.ReadAllText(Path.Combine(root, "en", "approval.json")).Contains("\"approval.ask_wait_left\""))
            File.WriteAllText(Path.Combine(root, "en", "asktest.json"), """
                {
                  "approval.ask_again": "Ask again",
                  "approval.ask_approved_on": "Approved on {device}.",
                  "approval.ask_declined_on": "Declined on {device}. Nothing was sent.",
                  "approval.ask_no_answer": "No answer from {device}. Nothing was sent.",
                  "approval.ask_paused": "This computer can't ask {device} for now. On the phone, open Devices and let this computer ask again.",
                  "approval.ask_wait_left": "Confirm it with your face or fingerprint. {time} left."
                }
                """);
        return WordBook.Load(root, "en");
    });

    static AskShown Shown(HeldAsk? ask) => HeldAskScreen.Shown(En.Value, ask, Now);

    static HeldAsk With(AskStatus status, string phone = "Pixel 9") => new(Asked: new Asked("a1", status, Ends, phone));

    [Fact]
    public void No_ask_yet_offers_the_gates_button_that_asks()
    {
        var shown = Shown(null);
        Assert.Equal(new AskShown(null, null, Asks: true, Busy: false, Cancel: false, AskAgain: false), shown);
    }

    [Fact]
    public void While_it_is_sent_the_button_stays_but_is_off()
    {
        var shown = Shown(new HeldAsk(Sending: true));
        Assert.True(shown.Asks);
        Assert.True(shown.Busy);
        Assert.False(shown.Cancel);
    }

    [Fact]
    public void An_open_ask_names_the_phone_counts_down_and_offers_cancel_only()
    {
        var shown = Shown(With(AskStatus.Open));
        Assert.Equal("Sent to Pixel 9. Approve it there.", shown.Line);
        Assert.Equal("Confirm it with your face or fingerprint. 4:12 left.", shown.Wait);
        Assert.True(shown.Cancel);
        Assert.False(shown.Asks);
        Assert.False(shown.AskAgain);
    }

    [Fact]
    public void A_status_this_app_doesnt_know_still_waits_never_shown_as_an_end()
    {
        var shown = Shown(With(AskStatus.NotKnown));
        Assert.Equal("Sent to Pixel 9. Approve it there.", shown.Line);
        Assert.True(shown.Cancel);
    }

    [Fact]
    public void An_open_ask_whose_end_isnt_a_time_shows_no_countdown()
    {
        var shown = Shown(new HeldAsk(Asked: new Asked("a1", AskStatus.Open, "soon", "Pixel 9")));
        Assert.Null(shown.Wait);
        Assert.True(shown.Cancel);
    }

    [Fact]
    public void A_phone_with_no_name_reads_as_a_device()
    {
        Assert.Equal("Sent to A device. Approve it there.", Shown(With(AskStatus.Open, phone: "")).Line);
    }

    [Theory]
    [InlineData(AskStatus.Done, "Approved on Pixel 9.", false)]
    [InlineData(AskStatus.Declined, "Declined on Pixel 9. Nothing was sent.", true)]
    [InlineData(AskStatus.Expired, "No answer from Pixel 9. Nothing was sent.", true)]
    [InlineData(AskStatus.Ended, "This device can't approve. Approve on another device signed in to your account.", false)]
    public void An_ended_ask_says_how_with_ask_again_only_after_a_decline_or_no_answer(AskStatus status, string line, bool again)
    {
        var shown = Shown(With(status));
        Assert.Equal(line, shown.Line);
        Assert.Equal(again, shown.AskAgain);
        Assert.Null(shown.Wait);
        Assert.False(shown.Cancel);
        Assert.False(shown.Asks);
    }

    [Fact]
    public void This_pcs_own_cancel_puts_the_card_back_as_it_was()
    {
        Assert.Equal(Shown(null), Shown(With(AskStatus.Cancelled)));
    }

    [Fact]
    public void A_pause_says_so_and_offers_no_way_to_ask_from_here()
    {
        var shown = Shown(new HeldAsk(Refused: AskRefused.Paused));
        Assert.StartsWith("This computer can't ask A device for now.", shown.Line);
        Assert.False(shown.Asks);
        Assert.False(shown.AskAgain);
    }

    [Fact]
    public void A_pause_names_the_phone_KIFF_named()
    {
        var shown = Shown(new HeldAsk(Refused: AskRefused.Paused, RefusedPhone: "Pixel 9"));
        Assert.StartsWith("This computer can't ask Pixel 9 for now.", shown.Line);
        Assert.False(shown.Asks);
    }

    [Theory]
    [InlineData(AskRefused.NoPhone)]
    [InlineData(AskRefused.ViewOnly)]
    [InlineData(AskRefused.NotAskable)]
    public void No_phone_to_ask_says_this_device_cant_approve_and_asks_no_more(AskRefused refused)
    {
        var shown = Shown(new HeldAsk(Refused: refused));
        Assert.Equal("This device can't approve. Approve on another device signed in to your account.", shown.Line);
        Assert.False(shown.Asks);
        Assert.False(shown.AskAgain);
    }

    [Theory]
    [InlineData(AskRefused.AskOpen)]
    [InlineData(AskRefused.Unavailable)]
    [InlineData(AskRefused.Other)]
    public void Any_other_refusal_says_it_didnt_go_through_and_the_button_asks_again(AskRefused refused)
    {
        var shown = Shown(new HeldAsk(Refused: refused));
        Assert.Equal("“Approve on your phone instead” didn't go through.", shown.Line);
        Assert.True(shown.Asks);
        Assert.False(shown.Busy);
    }

    [Fact]
    public void An_ask_that_didnt_get_there_says_so_and_the_button_asks_again()
    {
        var shown = Shown(new HeldAsk(Failed: true));
        Assert.Equal("“Approve on your phone instead” didn't go through.", shown.Line);
        Assert.True(shown.Asks);
    }
}
