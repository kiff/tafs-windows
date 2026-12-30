using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Coach;

/// <summary>What's written with no internet waits in its own chat, and goes by itself, once, when it's back (<see cref="ChatBoxes.GoAsync"/>).</summary>
[Part("coach")]
public sealed class WaitingMessagesTests
{
    readonly ChatBoxes boxes = new();
    readonly List<(ChatPlace Place, WaitingMessage Message)> sent = [];
    static readonly ChatPlace Notes = ChatPlace.WithTaf("notes", trial: false);

    Task Back(Refusal? why = null, bool online = true, string? session = null, int limit = 1000) => boxes.GoAsync(limit, (place, m) =>
    {
        sent.Add((place, m));
        return Task.FromResult((session, why));
    }, () => online, "It can't go up.", _ => Task.FromResult(false), _ => Task.CompletedTask);

    static PickedFile Photo(ChatBox box, string id, Func<(ChatFile?, string?)> up)
    {
        var file = box.Files.Add(id);
        (file.Why, file.Up) = ("No internet.", () => Task.FromResult(up()));
        return file;
    }

    static ChatFile Up(string id) => new(id, "image", "image/jpeg", id, 1);

    [Fact]
    public async Task It_goes_once_in_the_order_it_was_written_as_one_message()
    {
        var box = boxes.Open(Notes);
        box.Wait("Call the plumber", "m1");
        box.Wait("tomorrow at 9", "m2");
        Assert.Equal(["Call the plumber", "tomorrow at 9"], box.Waiting.Select(m => m.Text));
        await Back();
        await Back();
        var (place, message) = Assert.Single(sent);
        Assert.Equal((Notes, "m1", "Call the plumber\ntomorrow at 9"), (place, message.Id, message.Text));
        Assert.Empty(box.Waiting);
    }

    /// <summary>It goes from a chat that was left, too: nobody has to open it again.</summary>
    [Fact]
    public async Task Every_chat_goes_on_screen_or_not()
    {
        var left = boxes.Open(ChatPlace.Chat("s1"));
        left.Wait("One", "m1");
        boxes.Leave(left);
        boxes.Open(Notes).Wait("Two", "m2");
        await Back();
        Assert.Equal(["m1", "m2"], sent.Select(s => s.Message.Id).Order());
    }

    /// <summary>Not reached, it may have landed: the same id and the same words, whatever was written since.</summary>
    [Fact]
    public async Task Tried_and_not_reached_it_goes_again_as_it_was()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        await Back(new Refusal("Not reached."), online: false);
        Assert.Single(box.Waiting);
        Assert.Empty(box.Unsent);
        box.Wait("Two", "m2");
        await Back();
        Assert.Equal([("m1", "One"), ("m1", "One"), ("m2", "Two")], sent.Select(s => (s.Message.Id, s.Message.Text)));
        Assert.Empty(box.Waiting);
    }

    /// <summary>What was joined and lost on the way goes again whole: tafs cloud may have it so under that id, and would refuse a part of it there.</summary>
    [Fact]
    public async Task Joined_and_not_reached_it_goes_again_whole()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        box.Wait("Two", "m2");
        await Back(new Refusal("Not reached."), online: false);
        Assert.Equal(["One\nTwo"], box.Waiting.Select(m => m.Text));
        box.Wait("Three", "m3");
        await Back();
        Assert.Equal([("m1", "One\nTwo"), ("m1", "One\nTwo"), ("m3", "Three")], sent.Select(s => (s.Message.Id, s.Message.Text)));
        Assert.Empty(box.Waiting);
        Assert.Empty(box.Unsent);
    }

    /// <summary>Two chats become one while each has a message under way: the one whose photo goes up leaves the other's on its way.</summary>
    [Fact]
    public async Task Chats_joined_meanwhile_each_message_stays_on_its_way()
    {
        var begun = boxes.Open(ChatPlace.New);
        begun.Wait("Two", "m2");
        var box = boxes.Open(ChatPlace.Latest);
        var up = new TaskCompletionSource<(ChatFile?, string?)>();
        Photo(box, "f1", () => default).Up = () => up.Task;
        box.Wait("One", "m1");
        var answers = new Dictionary<string, TaskCompletionSource<(string?, Refusal?)>> { ["m1"] = new(), ["m2"] = new() };
        List<string> went = [];
        var going = boxes.GoAsync(1000, (_, m) => { went.Add(m.Id); return answers[m.Id].Task; }, () => true, "", _ => Task.FromResult(false), async _ => await Task.Yield());
        boxes.Leave(box);
        up.SetResult((Up("f1"), null));
        for (var i = 0; i < 100 && went.Count < 2; i++) await Task.Delay(10);
        Assert.Equal(["m1", "m2"], went.Order());
        Assert.False(box.DontSend("m1"));
        Assert.False(box.DontSend("m2"));
        foreach (var answer in answers.Values) answer.SetResult((null, null));
        await going;
        Assert.Empty(box.Now.Waiting);
    }

    /// <summary>Joined and lost on the way, Don't send gives back all its words, once.</summary>
    [Fact]
    public async Task Joined_and_not_reached_it_is_taken_back_whole()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        box.Wait("Two", "m2");
        await Back(new Refusal("Not reached."), online: false);
        Assert.True(box.DontSend("m1"));
        Assert.Equal("One\nTwo", box.Words);
        Assert.Empty(box.Waiting);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(503, true)]
    [InlineData(400, false)]
    public async Task Refused_with_the_internet_there_it_is_kept_as_not_sent(int status, bool keepsId)
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        await Back(new Refusal("Too busy.", Status: status));
        Assert.Empty(box.Waiting);
        var unsent = Assert.Single(box.Unsent);
        Assert.Equal(("One", "Too busy.", keepsId ? "m1" : null), (unsent.Text, unsent.Why, unsent.MessageId));
    }

    [Fact]
    public async Task Dont_send_puts_it_back_in_the_box_and_nothing_goes()
    {
        var box = boxes.Open(Notes);
        var photo = Photo(box, "p1", () => (Up("p1"), null));
        box.Wait("One", "m1");
        Assert.Empty(box.Files.All);
        box.Words = "Two";
        Assert.True(box.DontSend("m1"));
        Assert.Equal("One\nTwo", box.Words);
        Assert.Equal([photo], box.Files.All);
        await Back();
        Assert.Empty(sent);
    }

    /// <summary>
    /// On its way, it says so (<see cref="ChatBox.Going"/>), so it's drawn as going with no Don't send that would do nothing, and
    /// whoever shows the chat is told as it starts and as it ends: lost on the way, it waits again, Don't send back.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task On_its_way_it_says_so_and_the_chat_is_told_as_it_starts_and_ends(bool reached)
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        var told = 0;
        box.Changed += () => told++;
        var answer = new TaskCompletionSource<(string?, Refusal?)>();
        var online = true;
        var going = boxes.GoAsync(1000, (_, _) => answer.Task, () => online, "", _ => Task.FromResult(false), _ => Task.CompletedTask);
        Assert.True(box.Going("m1"));
        Assert.True(told > 0);
        Assert.False(box.DontSend("m1"));
        var before = told;
        online = reached;
        answer.SetResult(reached ? (null, null) : (null, new Refusal("No internet.", Status: 0)));
        await going;
        Assert.False(box.Going("m1"));
        Assert.True(told > before);
        if (reached) Assert.Empty(box.Waiting);
        else Assert.True(box.DontSend("m1"));
    }

    /// <summary>On its way, it can't be taken back: it would be sent and in the box as well.</summary>
    [Fact]
    public async Task On_its_way_it_is_not_taken_back_nor_sent_twice()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        var answer = new TaskCompletionSource<(string?, Refusal?)>();
        var tries = 0;
        Task Go() => boxes.GoAsync(1000, (_, _) => { tries++; return answer.Task; }, () => true, "", _ => Task.FromResult(false), _ => Task.CompletedTask);
        var first = Go();
        await Go();
        Assert.False(box.DontSend("m1"));
        answer.SetResult((null, null));
        await first;
        Assert.Equal(1, tries);
        Assert.Empty(box.Waiting);
    }

    [Fact]
    public async Task Its_photo_goes_up_first()
    {
        var box = boxes.Open(Notes);
        Photo(box, "p1", () => (Up("p1"), null));
        box.Wait("Lunch", "m1");
        await Back();
        Assert.Equal(["p1"], Assert.Single(sent).Message.FileIds);
    }

    /// <summary>A message never goes without the photo that was above it.</summary>
    [Fact]
    public async Task A_photo_that_does_not_go_up_keeps_its_message()
    {
        var box = boxes.Open(Notes);
        Photo(box, "p1", () => (null, "Too big."));
        box.Wait("Lunch", "m1");
        await Back(online: false);
        Assert.Single(box.Waiting);
        await Back();
        Assert.Empty(sent);
        Assert.Equal(("Lunch", "Too big."), (Assert.Single(box.Unsent).Text, box.Unsent[0].Why));
        Assert.Single(box.Files.All);
    }

    /// <summary>
    /// What can't go as one message goes one after the other, each once the chat has answered: with the internet there nothing stays
    /// "Waiting to send", which would hold back everything written after it too.
    /// </summary>
    [Fact]
    public async Task Past_one_message_s_length_the_rest_goes_in_its_turn()
    {
        var box = boxes.Open(Notes);
        box.Wait("12345", "m1");
        box.Wait("67890", "m2");
        List<string> happened = [];
        var working = 0;
        await boxes.GoAsync(8, (_, m) =>
        {
            happened.Add(m.Id);
            working = 2;
            return Task.FromResult<(string?, Refusal?)>((null, null));
        }, () => true, "", _ => Task.FromResult(working > 0), asked =>
        {
            happened.Add($"at work {asked}");
            working--;
            // Written while the first is being answered: it waits behind the second, and goes too.
            if (happened.Count == 2) box.Wait("abc", "m3");
            return Task.CompletedTask;
        });
        Assert.Equal(["m1", "at work 0", "at work 1", "m2", "at work 0", "at work 1", "m3"], happened);
        Assert.Empty(box.Waiting);
    }

    /// <summary>The internet went while a message was on its way, and another was written after it: both go, the first as it was.</summary>
    [Fact]
    public async Task Written_after_one_that_may_have_landed_it_goes_after_it()
    {
        var box = boxes.Open(Notes);
        box.WaitAgain("One", "m1", []);
        box.Wait("Two", "m2");
        await Back();
        Assert.Equal([("m1", "One"), ("m2", "Two")], sent.Select(s => (s.Message.Id, s.Message.Text)));
        Assert.Empty(box.Waiting);
    }

    /// <summary>The newest chat is left while its message is on its way, for a new one already begun: it's still on its way there, and goes once.</summary>
    [Fact]
    public async Task Its_chat_left_while_it_is_on_its_way_it_still_goes_once()
    {
        var begun = boxes.Open(ChatPlace.New);
        begun.Wait("Two", "m2");
        var box = boxes.Open(ChatPlace.Latest);
        box.Wait("One", "m1");
        var answers = new Dictionary<string, TaskCompletionSource<(string?, Refusal?)>> { ["m1"] = new(), ["m2"] = new() };
        List<string> went = [];
        Task Go() => boxes.GoAsync(1000, (_, m) => { went.Add(m.Id); return answers[m.Id].Task; }, () => true, "", _ => Task.FromResult(false), async _ => await Task.Yield());
        var first = Go();
        boxes.Leave(box);
        Assert.False(box.DontSend("m1"));
        Assert.False(box.DontSend("m2"));
        await Go();
        foreach (var id in went.ToList()) answers[id].SetResult((null, null));
        await first;
        Assert.Equal(["m1", "m2"], went.Order());
        Assert.Empty(box.Now.Waiting);
    }

    /// <summary>Waiting for the chat's answer, a message isn't on its way yet: Don't send still takes it back.</summary>
    [Fact]
    public async Task While_the_chat_is_at_work_what_waits_can_be_taken_back()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        await boxes.GoAsync(1000, (place, m) => { sent.Add((place, m)); return Task.FromResult<(string?, Refusal?)>((null, null)); }, () => true, "",
            _ => Task.FromResult(box.Waiting.Count > 0), _ => { Assert.True(box.DontSend("m1")); return Task.CompletedTask; });
        Assert.Empty(sent);
        Assert.Equal("One", box.Words);
    }

    /// <summary>The internet goes again while the chat is at work: it waits on, and goes when it's back.</summary>
    [Fact]
    public async Task Gone_again_while_the_chat_is_at_work_it_waits_on()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        await boxes.GoAsync(1000, (_, _) => throw new InvalidOperationException("nothing goes"), () => false, "", _ => Task.FromResult(true), _ => Task.CompletedTask);
        Assert.Equal(["m1"], box.Waiting.Select(m => m.Id));
        await Back();
        Assert.Single(sent);
    }

    /// <summary>Refused, what was written after it doesn't go without it: both are kept as not sent, in their order.</summary>
    [Fact]
    public async Task Refused_what_was_written_after_it_does_not_go_alone()
    {
        var box = boxes.Open(Notes);
        box.Wait("Call the plumber", "m1");
        box.Wait("tomorrow at 9", "m2");
        await Back(why: new Refusal("Too long.", Status: 400), limit: 20);
        Assert.Equal("m1", Assert.Single(sent).Message.Id);
        Assert.Equal(["Call the plumber", "tomorrow at 9"], box.Unsent.Select(m => m.Text));
        Assert.Empty(box.Waiting);
    }

    /// <summary>A new chat with Coach is named by its first message's answer, as any other.</summary>
    [Fact]
    public async Task A_new_chat_is_the_one_its_message_made()
    {
        var box = boxes.Open(ChatPlace.New);
        box.Wait("One", "m1");
        await Back(session: "s9");
        Assert.Same(box, boxes.Open(ChatPlace.Chat("s9")));
    }

    /// <summary>
    /// And that chat is the one shown from then on, by the one way a message sent at once takes: read as a new one still, it showed what
    /// Coach is for, with the message gone from the screen.
    /// </summary>
    [Fact]
    public void Its_new_chat_is_the_one_shown()
    {
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.Chats.cs"));
        string From(string start) => panel[panel.IndexOf(start, StringComparison.Ordinal)..];
        foreach (var way in new[] { "async Task<bool?> SendCoachAsync(", "async void OnWaitingWent(" })
        {
            var body = From(way);
            Assert.Contains("await ShowSentIntoAsync(into", body[..body.IndexOf("\n    }", StringComparison.Ordinal)]);
        }
    }

    [Fact]
    public async Task Signed_out_nothing_goes()
    {
        boxes.Open(Notes).Wait("One", "m1");
        boxes.Forget();
        await Back();
        Assert.Empty(sent);
    }

    /// <summary>Looked at once more and left again before the internet is back, it goes by itself all the same, with a taf and with Coach.</summary>
    [Fact]
    public async Task A_chat_opened_again_and_left_sends_what_waits_by_itself()
    {
        var coach = ChatPlace.Chat("s_1");
        foreach (var place in new[] { Notes, coach })
        {
            var box = boxes.Open(place);
            box.Wait("Call the plumber", "m-" + place.Session);
            boxes.Leave(box);
            var again = boxes.Open(place);
            Assert.Same(box.Now, again.Now);
            boxes.Leave(again);
        }
        await Back();
        Assert.Equal([Notes, coach], sent.Select(s => s.Place));
        Assert.False(boxes.Waits);
    }

    /// <summary>Closing tafs asks while something waits for the internet, in any chat, and never otherwise.</summary>
    [Fact]
    public async Task What_waits_is_known_in_every_chat_until_it_went_or_was_taken_back()
    {
        Assert.False(boxes.Waits);
        var (notes, coach) = (boxes.Open(Notes), boxes.Open(ChatPlace.New));
        notes.Words = "Still being typed";
        Assert.False(boxes.Waits);
        coach.Wait("Call the plumber", "m1");
        Assert.True(boxes.Waits);
        Assert.True(coach.DontSend("m1"));
        Assert.False(boxes.Waits);
        notes.Wait("Tomorrow at 9", "m2");
        Assert.True(boxes.Waits);
        await Back();
        Assert.False(boxes.Waits);
        notes.Wait("And at 10", "m3");
        boxes.Forget();
        Assert.False(boxes.Waits);
    }

    [Fact]
    public void Both_ways_out_of_the_app_ask_first()
    {
        string Read(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        Assert.Contains("        AskBeforeClosing();\n", Read("MainWindow.xaml.cs"));
        var closing = Read("MainWindow.Closing.cs");
        Assert.InRange(closing.IndexOf("e.Cancel = true;", StringComparison.Ordinal), 1, closing.IndexOf("await MayLeaveAsync(Leaving.Close)", StringComparison.Ordinal));
        Assert.Contains("keep.Loaded += (_, _) => keep.Focus(FocusState.Programmatic);", closing);
        // Another language starts tafs again, which loses what waits as closing does. It isn't closing, so it asks in words of its own.
        Assert.Contains("AccountPage.MayStartAgain = () => MayLeaveAsync(Leaving.Language);", Read("MainWindow.xaml.cs"));
        Assert.Contains(": (\"chat.offline.language_waiting\", \"chat.offline.keep_language\", \"chat.offline.change_anyway\");", closing);
        var account = Read("AccountPage.xaml.cs");
        Assert.InRange(account.IndexOf("await mayStartAgain()", StringComparison.Ordinal), 1, account.IndexOf("App.ChooseLanguage(chosen.Code)", StringComparison.Ordinal));
    }

    /// <summary>
    /// A language is chosen by an act of its own. Heard as the selection moved, the sheet closed while the keyboard's focus was
    /// moving, which Windows refuses, and tafs stopped; and the first arrow key chose the next language.
    /// </summary>
    [Fact]
    public void A_language_is_chosen_by_a_press_and_never_by_passing_over_it()
    {
        var account = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AccountPage.xaml.cs")).ReplaceLineEndings("\n");
        Assert.DoesNotContain("SelectionChanged", account);
        Assert.Contains("IsItemClickEnabled = true,\n            SingleSelectionFollowsFocus = false", account);
        Assert.Contains("list.ItemClick += (_, e) =>\n        {\n            chosen = e.ClickedItem as LanguageRow;\n            dialog.Hide();\n", account);
    }
}
