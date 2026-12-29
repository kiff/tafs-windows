using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class HeldAskScreenTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 15, 17, 0, 0, TimeSpan.Zero);
    const string Ends = "2026-12-15T17:04:12Z";

    /// <summary>The pinned English, with the ask's lines (kiff/tafs's approval.json).</summary>
    static readonly Lazy<WordBook> En = new(() => WordBook.Load(SharedFiles.Strings, "en"));

    static AskShown Shown(HeldAsk? ask) => HeldAskScreen.Shown(En.Value, ask, Now, HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc);

    static HeldAsk With(AskStatus status, string phone = "Pixel 9") => new(Asked: new Asked("a1", status, Ends, phone));

    [Fact]
    public void No_ask_yet_offers_the_gates_button_that_asks()
    {
        var shown = Shown(null);
        Assert.Equal(new AskShown(null, null, Asks: true, Busy: false, Cancel: false, AskAgain: false), shown);
    }

    /// <summary>While its act is being done nothing can be pressed: it's signed, so there's nothing to cancel, and past KIFF's minute it isn't known, never "no answer".</summary>
    [Fact]
    public void A_signed_ask_is_finishing_until_KIFF_says_what_it_came_to()
    {
        var shown = Shown(With(AskStatus.Acting));
        Assert.Equal(new AskShown("Approved on Pixel 9. Finishing…", null, Asks: false, Busy: true, Cancel: false, AskAgain: false, Approved: true), shown);
        Assert.False(shown.Declinable);
        var end = DateTimeOffset.Parse(Ends, System.Globalization.CultureInfo.InvariantCulture);
        string? At(TimeSpan after) => HeldAskScreen.Shown(En.Value, With(AskStatus.Acting), end + after, HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc).Line;
        Assert.Equal(shown.Line, At(AskLines.Grace + AskLines.ActingFor - TimeSpan.FromSeconds(1)));
        Assert.Equal(Shown(With(AskStatus.Unclear)).Line, At(AskLines.Grace + AskLines.ActingFor));
    }

    /// <summary>
    /// The person's phone is there and signed out: it's named, with what helps, and asked again after. Nobody is sent to add a phone they
    /// have, though KIFF says so beside it for apps that don't read the name.
    /// </summary>
    [Theory]
    [InlineData(GoOn.AddPhone)]
    [InlineData(GoOn.Unsaid)]
    public void A_phone_that_is_signed_out_is_named_and_never_added(GoOn goOn) =>
        Assert.Equal(new AskShown("Your phone “tafs on Pixel 9” is signed out. Sign in there again, then ask again.", null, Asks: false, Busy: false, Cancel: false, AskAgain: true),
            Shown(new HeldAsk(Refused: AskRefused.PhoneSignedOut, RefusedPhone: "tafs on Pixel 9", GoOn: goOn)));

    /// <summary>One button for every card a PC hands to the phone, whatever the card is: no screen has its own words for it.</summary>
    [Fact]
    public void The_button_that_asks_says_approve_as_on_a_PC_that_signs_itself()
    {
        foreach (var ask in new HeldAsk?[] { null, new HeldAsk(Sending: true), With(AskStatus.Cancelled) })
            Assert.Equal("Approve", Shown(ask).ButtonWords(En.Value));
        Assert.Equal("Ask again", Shown(With(AskStatus.Declined)).ButtonWords(En.Value));
        var unread = HeldAskScreen.Shown(En.Value, With(AskStatus.Open) with { LastReadFailed = true }, DateTimeOffset.Parse("2026-12-15T18:00:00Z"), HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc);
        Assert.Equal("Check again", unread.ButtonWords(En.Value));
    }

    /// <summary>A PC no phone paired that asked again too soon says from when it can, at a whole minute KIFF takes it, with its day past midnight.</summary>
    [Fact]
    public void Asked_too_soon_says_when_it_can_be_asked_again()
    {
        HeldAsk Until(string at) => new(Refused: AskRefused.TooSoon, RetryAt: DateTimeOffset.Parse(at));
        var shown = Shown(Until("2026-12-15T17:01:00Z"));
        Assert.Equal(("Your phone was asked a moment ago. You can ask again at 17:01.", true), (shown.Line, shown.AskAgain));
        Assert.Contains("at 17:02.", Shown(Until("2026-12-15T17:01:00.5Z")).Line);
        Assert.Contains("at 02:01.", HeldAskScreen.Shown(En.Value, Until("2026-12-15T17:01:00Z"), Now.AddHours(8), HeldAskScreen.InCoach, TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(9), "t", "t")).Line);
        Assert.Contains("Wed, Dec 16 00:03.", Shown(Until("2026-12-16T00:03:00Z")).Line);
        // With no time to say, it says that it didn't go through, as before.
        Assert.Equal(Shown(new(Refused: AskRefused.Other)).Line, Shown(new(Refused: AskRefused.TooSoon)).Line);
    }

    /// <summary>With no answer in time, a card of Coach's chat still stands in the phone's, and only then is it said.</summary>
    [Fact]
    public void No_answer_in_time_says_the_card_is_still_in_the_phones_chat_only_where_it_is()
    {
        string? Line(HeldAsk ask, bool inChat) => HeldAskScreen.Shown(En.Value, ask, Now, HeldAskScreen.InCoach, TimeZoneInfo.Utc, inChat).Line;
        Assert.Equal("No answer from Pixel 9 yet. The card is still in the chat there, and you can answer it.", Line(With(AskStatus.Expired), true));
        Assert.Equal("No answer from your phone yet. The card is still in the chat there, and you can answer it.", Line(With(AskStatus.Expired, phone: ""), true));
        Assert.Equal("No answer from Pixel 9. Nothing was approved.", Line(With(AskStatus.Expired), false));
        Assert.Equal(Line(With(AskStatus.Declined), false), Line(With(AskStatus.Declined), true));
        // Coach's cards alone: what this PC asks for by itself is in no chat of the phone's.
        string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("cardInChat: true", App("CoachPanel.GrantAsk.cs"));
        foreach (var alone in new[] { "CoachPanel.Tools.cs", "MainWindow.Asks.cs", "NeedsYouPage.xaml.cs" }) Assert.DoesNotContain("cardInChat", App(alone));
    }

    /// <summary>Only a yes from the phone is drawn as approved: not a no, no answer, nor an answer that couldn't be read.</summary>
    [Fact]
    public void Only_the_phones_yes_is_drawn_as_approved()
    {
        Assert.True(Shown(With(AskStatus.Done)).Approved);
        Assert.True(Shown(With(AskStatus.Acting)).Approved);
        foreach (var status in Enum.GetValues<AskStatus>().Where(s => s is not (AskStatus.Done or AskStatus.Acting))) Assert.False(Shown(With(status)).Approved);
        var unread = HeldAskScreen.Shown(En.Value, With(AskStatus.Open) with { LastReadFailed = true }, DateTimeOffset.Parse("2026-12-15T18:00:00Z"), HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc);
        Assert.Equal((false, true, false), (unread.Approved, unread.CheckAgain, unread.AskAgain));
    }

    /// <summary>A card can be declined at any time but three: while the phone is being asked, once it said yes, and where its answer couldn't be read.</summary>
    [Fact]
    public void Every_place_that_asks_a_phone_offers_the_others_once_a_request_ran_out()
    {
        foreach (var (file, drawn) in new[]
        {
            ("CoachPanel.GrantAsk.cs", "p => _ = phoneAsk.SendOnAsync(p, send)"), ("CoachPanel.Tools.cs", "PhonePanel.OtherPhones(now, p => _ = ask!.SendOnAsync(p, GiveAsync)"),
            ("HaltPage.xaml.cs", "p => _ = phone.SendOnAsync(p)"), ("MainWindow.Asks.cs", "p => _ = ask!.SendOnAsync(p, GoAsync)"), ("NeedsYouPage.xaml.cs", "Answering.SendOn is { } on ? p => _ = on(call, p)"),
        })
            Assert.Contains(drawn, File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)));
        // The list opens with its title where the button was, so a second press there picks no phone.
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "PhonePanel.cs"));
        var (title, phones) = (panel.IndexOf("place.Children.Add(title);", StringComparison.Ordinal), panel.IndexOf("place.Children.Add(pick);", StringComparison.Ordinal));
        Assert.True(title >= 0 && title < phones, $"{title}, {phones}");
        Assert.DoesNotContain("pick.Focus(", panel);
    }

    /// <summary>A request that no phone was told of says so, while it stands and once it ran out, and never that it was sent; the phones KIFF lists come with its end alone.</summary>
    [Fact]
    public void One_that_no_phone_was_told_of_says_so()
    {
        const string none = "Your phone got no alert for this request.";
        OtherPhone[] phones = [new("dev_2", "Pixel 9", DateTimeOffset.UnixEpoch, New: true)];
        var open = Shown(new HeldAsk(Asked: With(AskStatus.Open).Asked! with { Told = false }));
        Assert.Equal((none, true), (open.Line, open.Cancel));
        Assert.Empty(open.Others);
        var ranOut = Shown(new HeldAsk(Asked: With(AskStatus.Expired).Asked! with { Told = false, Others = phones }));
        Assert.Equal((none, true, true), (ranOut.Line, ranOut.AskAgain, ranOut.Declinable));
        Assert.Equal(phones, ranOut.Others);
        Assert.NotEqual(none, Shown(new HeldAsk(Asked: With(AskStatus.Expired).Asked! with { Told = true, Others = phones })).Line);
        Assert.NotEqual(none, Shown(With(AskStatus.Expired)).Line);
    }

    [Fact]
    public void A_card_can_still_be_declined_once_its_ask_ended_without_a_yes()
    {
        foreach (var status in Enum.GetValues<AskStatus>())
        {
            var shown = Shown(With(status));
            Assert.Equal(!shown.Cancel && !shown.CheckAgain && status is not (AskStatus.Done or AskStatus.Acting or AskStatus.Unclear), shown.Declinable);
        }
        Assert.False(Shown(With(AskStatus.Open)).Declinable);
        Assert.True(Shown(With(AskStatus.Declined)).Declinable);
        var unread = HeldAskScreen.Shown(En.Value, With(AskStatus.Open) with { LastReadFailed = true }, DateTimeOffset.Parse("2026-12-15T18:00:00Z"), HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc);
        Assert.Equal((true, false), (unread.CheckAgain, unread.Declinable));
        Assert.True(AskShown.NoPhoneYet.Declinable && AskShown.NotYet.Declinable);
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "PhonePanel.cs"));
        // Approve and Decline wrap in a narrow panel, whatever an app's name does to the first one's words.
        Assert.Contains("var row = new WrapRow { Spacing = 12, MinHeight = least };", panel);
        Assert.Contains("ApprovalGate.Wrap(Yes(approve), hello: false, host => Row(host, others, Height), why: hello);", panel);
        Assert.Contains(": shown.Declinable && acts.Decline is { } decline ? Sized(decline) : null;", panel);
    }

    /// <summary>With no phone yet, and while a request is still being read, the same button stands: the first adds a phone, the second waits.</summary>
    [Fact]
    public void The_button_is_the_same_before_there_is_a_phone_and_while_the_card_is_read()
    {
        Assert.Equal(("Approve", true, false), (AskShown.NoPhoneYet.ButtonWords(En.Value), AskShown.NoPhoneYet.AddPhone, AskShown.NoPhoneYet.Busy));
        Assert.Equal(("Approve", false, true), (AskShown.NotYet.ButtonWords(En.Value), AskShown.NotYet.AddPhone, AskShown.NotYet.Busy));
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
        Assert.Equal("Sent to Pixel 9. Open tafs there to answer it.", shown.Line);
        Assert.Equal("Confirm it with your face or fingerprint. 4:12 left.", shown.Wait);
        Assert.True(shown.Cancel);
        Assert.False(shown.Asks);
        Assert.False(shown.AskAgain);
    }

    [Fact]
    public void A_status_this_app_doesnt_know_still_waits_never_shown_as_an_end()
    {
        var shown = Shown(With(AskStatus.NotKnown));
        Assert.Equal("Sent to Pixel 9. Open tafs there to answer it.", shown.Line);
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
    public void A_phone_with_no_name_reads_as_your_phone_in_whole_lines()
    {
        Assert.Equal("Sent to your phone. Open tafs there to answer it.", Shown(With(AskStatus.Open, phone: "")).Line);
        // A name that is only hidden code points and spaces is no name once cleaned, never a "?".
        Assert.Equal("", Asked.Phone("\u200b\u202e "));
        Assert.Equal("", Asked.Phone("   "));
        Assert.Equal("Sent to your phone. Open tafs there to answer it.", Shown(With(AskStatus.Open, phone: Asked.Phone("\u200b\u202e "))).Line);
        Assert.Equal("?", Asked.Phone("?"));
        Assert.Equal("Pixel 9", Asked.Phone("\u200bPixel 9"));
        // Each end that names the phone has its own nameless line; "can't approve" names none.
        Assert.Equal("Approved on your phone.", Shown(With(AskStatus.Done, phone: "")).Line);
        Assert.Equal("Declined on your phone. Nothing was approved.", Shown(With(AskStatus.Declined, phone: "")).Line);
        Assert.Equal("No answer from your phone. Nothing was approved.", Shown(With(AskStatus.Expired, phone: "")).Line);
        Assert.Equal("This device can't approve. Approve on another device signed in to your account.", Shown(With(AskStatus.Ended, phone: "")).Line);
    }

    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var language in WordBook.Shipped(SharedFiles.Strings)) data.Add(language);
        return data;
    }

    /// <summary>In every shipped language, each nameless line is its own, never the named one with "A device" put into it.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void A_nameless_line_never_puts_a_device_into_a_sentence(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var unnamed = w.Get("settings.devices.unnamed");
        foreach (var (ask, key) in new (HeldAsk, string)[]
        {
            (With(AskStatus.Open, phone: ""), "approval.sent_to_device"),
            (With(AskStatus.Done, phone: ""), "approval.ask_approved_on"),
            (With(AskStatus.Acting, phone: ""), "approval.ask_approved_finishing"),
            (With(AskStatus.NotDone, phone: ""), "approval.ask_approved_not_done"),
            (With(AskStatus.Unclear, phone: ""), "approval.ask_approved_unknown"),
            (With(AskStatus.Declined, phone: ""), "approval.ask_declined_on"),
            (With(AskStatus.Expired, phone: ""), "approval.ask_no_answer"),
            (new HeldAsk(Refused: AskRefused.Paused), "approval.ask_paused"),
            (new HeldAsk(Refused: AskRefused.PhoneSignedOut), "approval.phone_signed_out"),
        })
        {
            var line = HeldAskScreen.Shown(w, ask, Now, HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc).Line;
            Assert.Equal(w.Get(key + "_unnamed") + (key == "approval.ask_paused" ? " " + w.Get("approval.ask_paused_how") : ""), line);
            Assert.NotEqual(w.Get(key, ("device", unnamed)), line);
            Assert.DoesNotContain("{device}", line);
        }
    }

    [Theory]
    [InlineData(AskStatus.Done, "Approved on Pixel 9.", false)]
    [InlineData(AskStatus.NotDone, "Approved on Pixel 9. It wasn't done: open it to see why.", true)]
    [InlineData(AskStatus.Unclear, "Approved on Pixel 9. Whether it was done isn't known: look at it before you ask again.", true)]
    [InlineData(AskStatus.Declined, "Declined on Pixel 9. Nothing was approved.", true)]
    [InlineData(AskStatus.Expired, "No answer from Pixel 9. Nothing was approved.", true)]
    [InlineData(AskStatus.Ended, "This device can't approve. Approve on another device signed in to your account.", false)]
    public void An_ended_ask_says_how_and_offers_what_can_be_done_about_it(AskStatus status, string line, bool again)
    {
        var shown = Shown(With(status));
        Assert.Equal(line, shown.Line);
        Assert.Equal(again, shown.AskAgain);
        Assert.Null(shown.Wait);
        Assert.False(shown.Cancel);
        Assert.False(shown.Asks);
        // A line is never all that's left on a card: only a done act, and a PC that can ask nobody, have nothing more to press.
        Assert.Equal(status is not (AskStatus.Done or AskStatus.Ended), shown.Button);
    }

    [Fact]
    public void This_pcs_own_cancel_puts_the_card_back_as_it_was()
    {
        Assert.Equal(Shown(null), Shown(With(AskStatus.Cancelled)));
    }

    [Fact]
    public void A_pause_says_how_it_ends_and_asks_again_for_whoever_lifted_it()
    {
        var shown = Shown(new HeldAsk(Refused: AskRefused.Paused));
        Assert.Equal("This computer can't ask your phone for now. To let it ask again, open Devices in tafs on your phone and choose “Let this computer ask again”.", shown.Line);
        Assert.False(shown.Asks);
        Assert.True(shown.AskAgain && shown.Declinable);
        Assert.Equal(En.Value.Get("approval.ask_again"), shown.ButtonWords(En.Value));
    }

    /// <summary>A taf's doors, their keys and a held reply: KIFF says the phone does them, and the line names the phone's own screen, with nothing to press here.</summary>
    [Theory]
    [InlineData(GoOn.OnPhone, "This is done on your phone, in Tafs.")]
    [InlineData(GoOn.NotYet, "Your phone's tafs app can't show this one yet. Do it on your phone, in Tafs.")]
    public void An_act_on_a_tafs_page_says_where_on_the_phone_its_done(GoOn word, string line)
    {
        var shown = HeldAskScreen.Shown(En.Value, new HeldAsk(Refused: AskRefused.NotAskable, GoOn: word), Now, HeldAskScreen.InHome, TimeZoneInfo.Utc);
        Assert.Equal(line, shown.Line);
        Assert.False(shown.Button || shown.Cancel || shown.AddPhone);
    }

    [Fact]
    public void A_pause_names_the_phone_KIFF_named()
    {
        var shown = Shown(new HeldAsk(Refused: AskRefused.Paused, RefusedPhone: "Pixel 9"));
        Assert.StartsWith("This computer can't ask Pixel 9 for now.", shown.Line);
        Assert.False(shown.Asks);
    }

    [Theory]
    [InlineData(AskRefused.NoPhone, GoOn.AddPhone, true)]
    [InlineData(AskRefused.ViewOnly, GoOn.Unsaid, true)]
    [InlineData(AskRefused.NotAskable, GoOn.AddPhone, true)]
    public void No_phone_to_ask_says_this_device_cant_approve_and_offers_to_add_one(AskRefused refused, GoOn word, bool addPhone)
    {
        var shown = Shown(new HeldAsk(Refused: refused, GoOn: word));
        Assert.Equal("This device can't approve. Approve on another device signed in to your account.", shown.Line);
        Assert.False(shown.Asks);
        Assert.False(shown.AskAgain);
        // An act KIFF never takes as an ask is done on the phone: adding one wouldn't change that.
        Assert.Equal(addPhone, shown.AddPhone);
    }

    /// <summary>An act that's the phone's says so, and where there: by the screen this one is, in the app's own words for it.</summary>
    [Theory]
    [InlineData(GoOn.OnPhone, HeldAskScreen.InNeedsYou, "This is done on your phone, in Needs you.")]
    [InlineData(GoOn.OnPhone, HeldAskScreen.InCoach, "This is done on your phone, in Coach.")]
    [InlineData(GoOn.NotYet, HeldAskScreen.InNeedsYou, "Your phone's tafs app can't show this one yet. Do it on your phone, in Needs you.")]
    [InlineData(GoOn.NotYet, HeldAskScreen.InCoach, "Your phone's tafs app can't show this one yet. Do it on your phone, in Coach.")]
    public void An_act_that_is_the_phones_says_where_it_is_done(GoOn word, string place, string line)
    {
        var shown = HeldAskScreen.Shown(En.Value, new HeldAsk(Refused: AskRefused.NotAskable, GoOn: word), Now, place, TimeZoneInfo.Utc);
        Assert.Equal(line, shown.Line);
        Assert.Equal((false, false, true), (shown.Button, shown.AddPhone, shown.Declinable));
    }

    [Theory]
    [InlineData(AskRefused.AskOpen)]
    [InlineData(AskRefused.NoPhone)]
    [InlineData(AskRefused.NotAskable)]
    [InlineData(AskRefused.Unavailable)]
    [InlineData(AskRefused.Other)]
    public void Any_other_refusal_says_it_didnt_go_through_and_the_button_asks_again(AskRefused refused)
    {
        var shown = Shown(new HeldAsk(Refused: refused));
        Assert.Equal("“Approve” didn't go through.", shown.Line);
        Assert.Equal((true, "Ask again"), (shown.Button, shown.ButtonWords(En.Value)));
        Assert.False(shown.Busy);
        Assert.False(shown.AddPhone);
    }

    [Fact]
    public void An_ask_that_didnt_get_there_says_so_and_the_button_asks_again()
    {
        var shown = Shown(new HeldAsk(Failed: true));
        Assert.Equal("“Approve” didn't go through.", shown.Line);
        Assert.Equal((true, "Ask again"), (shown.Button, shown.ButtonWords(En.Value)));
    }

    /// <summary>
    /// An ask KIFF last said was open (its later reads failed, or it hadn't said) waits until its end and the grace, then says
    /// no answer came, with Ask again, and the countdown stops: never "0:00 left" with Cancel for good.
    /// </summary>
    [Theory]
    [InlineData(AskStatus.Open)]
    [InlineData(AskStatus.NotKnown)]
    public void An_open_ask_past_its_end_and_the_grace_says_no_answer(AskStatus status)
    {
        var ask = With(status);
        var waiting = HeldAskScreen.Shown(En.Value, ask, DateTimeOffset.Parse("2026-12-15T17:04:41Z"), HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc);
        Assert.Equal("Confirm it with your face or fingerprint. 0:00 left.", waiting.Wait);
        Assert.True(waiting.Cancel);
        foreach (var now in new[] { "2026-12-15T17:04:42Z", "2026-12-15T18:00:00Z" })
        {
            var shown = HeldAskScreen.Shown(En.Value, ask, DateTimeOffset.Parse(now), HeldAskScreen.InNeedsYou, TimeZoneInfo.Utc);
            Assert.Equal("No answer from Pixel 9. Nothing was approved.", shown.Line);
            Assert.True(shown.AskAgain);
            Assert.Null(shown.Wait);
            Assert.False(shown.Cancel);
        }
        // An end that isn't a time is never past: it waits on KIFF's word.
        Assert.False(AskLines.PastGrace(new Asked("a1", status, "soon", "Pixel 9"), DateTimeOffset.Parse("2027-01-01T00:00:00Z")));
    }
}
