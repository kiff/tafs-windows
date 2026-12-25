using System.Text.Json;
using Tafs.Core.SignIn;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The guide that adds a phone, held to the shared flow (contracts/flows/welcome.json, pages.guide).</summary>
[Part("pairing")]
public class PhoneGuideTests
{
    static JsonElement Flow() => JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract(Path.Combine("flows", "welcome.json")))).RootElement.GetProperty("pages").GetProperty("guide");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Theory]
    [InlineData(PhoneGuide.Device.PhoneSigns, "phone_signs")]
    [InlineData(PhoneGuide.Device.Here, "here")]
    public void Each_device_shows_the_files_steps_in_its_order(PhoneGuide.Device device, string name)
    {
        var said = Flow().GetProperty("device").GetProperty(name).EnumerateArray().Select(s => s.GetString()!).ToList();
        Assert.Equal(said, PhoneGuide.Steps(device, yesReadJustNow: false).Select(s => s.Id));
        // From the page about the yes, the step that says the same again is left out, and no other.
        var leftOut = Flow().GetProperty("read_just_now").GetProperty("leaves_out").GetString();
        Assert.Equal(said.Where(s => s != leftOut), PhoneGuide.Steps(device, yesReadJustNow: true).Select(s => s.Id));
    }

    [Fact]
    public void It_opens_where_the_first_pages_say_it_does() => Assert.Equal("cant_sign.none", PhoneGuide.OpenedBy);

    [Fact]
    public void Later_is_on_every_step_but_the_last_and_approves_nothing()
    {
        foreach (var device in Enum.GetValues<PhoneGuide.Device>())
        {
            var steps = PhoneGuide.Steps(device, yesReadJustNow: false);
            Assert.All(steps.SkipLast(1), s => Assert.Equal(new PhoneGuide.Way("guide.later", PhoneGuide.Back), s.Leave));
            // One way on from each: its button, or what it waits for. Only the last goes on to what they were approving.
            Assert.All(steps.SkipLast(1), s => Assert.Equal(PhoneGuide.Next, (s.Go ?? s.Waits)!.To));
            Assert.Null(steps[^1].Leave);
            Assert.Equal(PhoneGuide.Approve, steps[^1].Go!.To);
            Assert.NotNull(steps[^1].Waited);
        }
    }

    [Fact]
    public void Only_where_a_phone_signs_does_the_end_speak_of_one()
    {
        var done = PhoneGuide.All.Single(s => s.Id == "done");
        Assert.Contains("guide.done_body", done.Lines(PhoneGuide.Device.PhoneSigns));
        Assert.DoesNotContain("guide.done_body", done.Lines(PhoneGuide.Device.Here));
    }

    static string App(string file) => string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A PC with Windows Hello can approve by itself once it's added, so it isn't told that it can't: it gets the page that makes its passkey.</summary>
    [Fact]
    public void The_guide_opens_only_on_a_PC_without_Windows_Hello()
    {
        var adds = App("MainWindow.xaml.cs");
        adds = adds[adds.IndexOf("async Task AddPhoneAsync(", StringComparison.Ordinal)..];
        var hello = adds.IndexOf("if (HelloHere.IsAvailable() ||", StringComparison.Ordinal);
        var page = adds.IndexOf("OpenPairing(); return; }", StringComparison.Ordinal);
        Assert.InRange(hello, 1, page);
        Assert.True(page < adds.IndexOf("PhoneGuideView.Open(", StringComparison.Ordinal));
        // What waited opens for the same person alone, and only once a phone was added.
        Assert.Contains("guide.PhoneAdded += () => { RenewPage(); if (waited is null || !waited.GoesOnIn(App.Sessions.Kept())) return; if (waited.Card is { } goesOn) CoachMode.GoOnWith(waited.Conversation, goesOn, guide.WentOn);", adds);
        var view = App("PhoneGuideView.cs");
        Assert.Contains("if (step == PairingStep.Added) { Next(); PhoneAdded?.Invoke(); return; }", view);
        Assert.Equal(1, view.Split("PhoneAdded?.Invoke()").Length - 1);
        // Asked once, only as the card's own button would: read whole, askable, and not asked already.
        var ask = App("CoachPanel.GrantAsk.cs");
        var goes = ask.IndexOf("if (send is not null && asked is null && global::Tafs.Core.SignIn.WaitedYes.GoesOnNow(goesOn, thread.CardRef(c.Id), DateTimeOffset.UtcNow)) {", StringComparison.Ordinal);
        Assert.InRange(ask.IndexOf("ReadOf(c, grant) != CardRead.Read) return", StringComparison.Ordinal), 1, goes);
        Assert.InRange(ask.IndexOf("goesOn = null; var (asks, gen, mine) = (send, generation, conversationGen);", goes, StringComparison.Ordinal), goes, ask.Length);
        // Attack: they went to another conversation meanwhile, or signed out, and coming back to this one asks their phone out of nowhere.
        Assert.Contains("OpenOn(conversation); goesOn = (card, DateTimeOffset.UtcNow); wentOn = (card, told);", ask);
        var chats = App("CoachPanel.Chats.cs");
        Assert.Contains("goesOn = null;", chats[chats.IndexOf("void ShowOther(", StringComparison.Ordinal)..chats.IndexOf("void ForgetChats()", StringComparison.Ordinal)]);
        var panel = App("CoachPanel.xaml.cs");
        Assert.Contains("grantAsks.Clear(); goesOn = null; wentOn = null;", panel);
        // Attack: Coach closed before the card could be read, and opened an hour later just to look.
        Assert.Contains("public void Close() { goesOn = null; wentOn = null;", panel);
        Assert.Contains("if (gen != generation || mine != conversationGen || !IsOpen) return; goingOn = true;", ask);
    }

    /// <summary>
    /// Attack: they said what an unknown tool does and pressed Approve, the phone was added, and it's asked for the Card without what they
    /// said. And the page of their first Card, read before the guide, covers the guide's end.
    /// </summary>
    [Fact]
    public void What_goes_on_is_the_card_as_they_left_it()
    {
        var ask = App("CoachPanel.GrantAsk.cs");
        Assert.Contains("kindPicks.For(draft).Count > 0 ? null : from.CardRef(card);", ask);
        Assert.Contains("() => add(GoesOnAs(thread, c.Id), session)", ask);
        var panel = App("CoachPanel.xaml.cs");
        Assert.Contains("if (!(goingOn && cardPageRead == page) && FirstCard is { } first", panel);
        Assert.Contains("if (left != FirstPagesView.Left.Approve) return; cardPageRead = page;", panel);
    }

    /// <summary>
    /// Attack: the page under the guide was made for the session that the phone's yes ended, so its Resume asks for a phone again, and its
    /// Halt goes out signed out.
    /// </summary>
    [Fact]
    public void The_page_under_the_guide_is_the_new_sessions()
    {
        var window = App("MainWindow.xaml.cs");
        Assert.Contains("if (Pages.Content is HaltPage) haltAgain = haltOpen; else if (Pages.Content is not (OverviewPage or NeedsYouPage)) Nav.SelectedItem = BrandItem;", window);
        // Once the list is read, which says how a taf resumes; and never a taf of the account before.
        Assert.Contains("ShowHaltAll(); OpenHaltAgain();", window);
        Assert.Contains("if (halt.Taf is null || home?.Tafs.Any(t => t.Id == halt.Taf) == true) OpenHalt(halt.Taf, halt.Name); else Nav.SelectedItem = BrandItem;", window);
    }

    /// <summary>
    /// Attack: a new taf takes three minutes to be made, and every read of its chat folds the Details they opened and scrolls to the end.
    /// It's drawn again just when something changed, which what the taf came to does (<c>ChatFollow.Signature</c>).
    /// </summary>
    [Fact]
    public void While_a_taf_is_made_its_chat_is_drawn_again_only_when_it_changed()
    {
        var chats = App("CoachPanel.Chats.cs");
        Assert.Contains("_ = AtWork ? LoadThreadAsync() : LookAgainAsync();", chats);
        Assert.Contains("bool AtWork => thread?.Working is not null || coachSent.Count > 0;", chats);
        Assert.Contains("bool Moving => AtWork || thread?.AwaitsResult(DateTimeOffset.UtcNow) == true;", chats);
    }

    /// <summary>
    /// Attack: Later or Back pressed in the second the phone said yes. What waited went to a phone they had backed out of asking, or the
    /// guide closed with a phone added and nobody told.
    /// </summary>
    [Fact]
    public void Once_the_phone_said_yes_no_way_out_undoes_half_of_it()
    {
        var view = App("PhoneGuideView.cs");
        Assert.Contains("public void Leave() { if (run?.Landed != true) End(); }", view);
        Assert.Contains("leave.Click += (_, _) => Leave();", view);
        Assert.Contains("view.column, view.Leave);", view);
        Assert.Contains("back.Click += (_, _) => { if (run?.Landed != true && at.Back is { } to)", view);
        // Attack: the PC couldn't keep the session, and the ways out stay shut for good.
        var pairing = App("PairingRun.cs");
        Assert.Contains("keyKept = Landed = true;", pairing);
        Assert.Contains("if (step != PairingStep.Added) Landed = false;", pairing);
        Assert.Contains("if (!stays) { Landed = false; return; }", pairing);
    }

    /// <summary>
    /// The page about the yes comes first, as <c>cant_sign.none</c> says, and the guide leaves out the step that says it again. Attack: "is
    /// on your phone now" is read while nothing was sent, or of a card that couldn't be asked.
    /// </summary>
    [Fact]
    public void The_end_says_what_went_on_only_once_the_phone_was_asked()
    {
        var adds = App("MainWindow.xaml.cs");
        adds = adds[adds.IndexOf("async Task AddPhoneAsync(", StringComparison.Ordinal)..];
        Assert.InRange(adds.IndexOf("await BeforeYesAsync(", StringComparison.Ordinal), 1, adds.IndexOf("PhoneGuideView.Open(root, frame.ActualTheme, yesReadJustNow: yesShownIn == sessions)", StringComparison.Ordinal));
        // Read here a moment ago, or before a refusal that brought them here: the guide doesn't say it again.
        Assert.Contains("yesReadIn = yesShownIn = reading;", App("MainWindow.FirstYes.cs"));
        // Approve with no phone to ask opens it by itself, in the conversation it was pressed in alone.
        Assert.Contains("if (Here() && mine == conversationGen && !HelloHere.IsAvailable()", App("CoachPanel.GrantAsk.cs"));
        Assert.Contains("cardInChat: true).AddPhone) AddPhone?.Invoke(GoesOnAs(from, card), session);", App("CoachPanel.GrantAsk.cs"));
        Assert.Contains("on.Card == thread.CardRef(c.Id) && now.Cancel) { wentOn = null;", App("CoachPanel.GrantAsk.cs"));
        Assert.Contains("if (step.Waited is { } on && wentOn is not null)", App("PhoneGuideView.cs"));
    }

    /// <summary>Attack: a code left open behind another step, or after the session it was made on ended, is still claimed. Leaving a step ends its pairing.</summary>
    [Fact]
    public void A_code_lives_no_longer_than_its_step_and_its_session()
    {
        var view = App("PhoneGuideView.cs");
        var to = view[view.IndexOf("void To(PhoneGuide.Step step)", StringComparison.Ordinal)..];
        Assert.InRange(to.IndexOf("run?.End(); run = null;", StringComparison.Ordinal), 1, to.IndexOf("run = new PairingRun(", StringComparison.Ordinal));
        Assert.Contains("void End() { run?.End();", view);
        // Each step gives the keyboard a place: its button, or the way out of the one that waits.
        Assert.Contains("(step.Go is null ? (Control)leave : go).Focus(FocusState.Programmatic);", to);
        // The phone just added ends the session before it, and doesn't close the guide.
        Assert.Contains("phoneGuide?.Leave();", App("MainWindow.xaml.cs"));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_step_reads_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var said = PhoneGuide.All.SelectMany(s => new[] { w.Get(s.Title) }.Concat((s.Body ?? []).Select(k => w.Get(k))).Concat((s.List ?? []).Select(l => l.Said(w)))
            .Concat(new[] { s.Leave, s.Go, s.Waits }.Where(b => b?.Words is not null).Select(b => w.Get(b!.Words!)))
            .Concat(s.Waited is { } on ? [w.Get(on.Words, (on.With, "Office paper"))] : [])
            .Concat(s.Check is { } code ? [w.Get(code.Words, [.. code.With.Select(d => (d, w.Get("device.windows")))])] : []));
        Assert.All(said, line => { Assert.NotEmpty(line); Assert.DoesNotContain("{", line); });
    }

    /// <summary>
    /// Every place asks whether this PC can approve by itself in one way, and the option to try the app without it only takes it away.
    /// </summary>
    [Fact]
    public void One_place_says_whether_this_pc_can_approve_by_itself()
    {
        Assert.Contains("IsAvailable() => !without && WindowsHello.IsAvailable();", App("HelloHere.cs"));
        // The option for a person with no phone sends nothing, and ends with the phone that's added.
        Assert.Contains("if (PhoneHere.Refused is { } none) return none; using var key = TpmKey.Open(session.KeyName); var sent = await AskFlow.AskAsync(", App("MainWindow.Asks.cs"));
        Assert.Contains("PairingRun.Paired += session => { PhoneHere.Added();", App("MainWindow.xaml.cs"));
        foreach (var file in (string[])["MainWindow.xaml.cs", "PairingPage.xaml.cs", "PairingRun.cs"])
        {
            Assert.Contains("HelloHere.IsAvailable()", App(file));
            Assert.DoesNotContain("WindowsHello.IsAvailable()", App(file));
        }
    }

    /// <summary>
    /// The guide opens where a yes is wanted and there's no phone to ask (<c>opened_by</c>), whichever page wants it: Coach, a call that
    /// waits, a halted taf. Adding this PC for its own sake keeps its page: from the notice, Account, or under an answer no phone gives.
    /// Attack: somebody with a phone presses that one, and is led to add a phone again and again.
    /// </summary>
    [Fact]
    public void Every_page_that_wants_a_yes_opens_the_guide()
    {
        var window = App("MainWindow.xaml.cs");
        Assert.Contains("NeedsYouPage.AddThisDeviceChosen += OpenPairing; NeedsYouPage.AddPhoneChosen += AddPhoneForYes;", window);
        Assert.Contains("HeldAnswers.Approves(session.Mode, session.PasskeyId), session.Mode.AsksPhone(), OpenPairing);", window);
        Assert.Equal(2, App("NeedsYouPage.xaml.cs").Split("() => AddPhoneChosen?.Invoke()").Length - 1);
        Assert.Contains("Current, resumed, AddPhoneForYes);", window);
        Assert.Contains("is { } session) _ = AddPhoneAsync(session, null, null); else OpenPairing();", window);
        Assert.Contains("AccountPage.AddThisDeviceChosen += OpenPairing;", window);
        Assert.Contains("void OnAddThisDevice(object sender, RoutedEventArgs e) => OpenPairing();", window);
    }
}
