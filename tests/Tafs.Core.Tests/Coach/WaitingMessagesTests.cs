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
    }, () => online, "It can't go up.");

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
        Assert.Equal([("m1", "One"), ("m1", "One")], sent.Select(s => (s.Message.Id, s.Message.Text)));
        Assert.Equal(["Two"], box.Waiting.Select(m => m.Text));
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

    /// <summary>On its way, it can't be taken back: it would be sent and in the box as well.</summary>
    [Fact]
    public async Task On_its_way_it_is_not_taken_back_nor_sent_twice()
    {
        var box = boxes.Open(Notes);
        box.Wait("One", "m1");
        var answer = new TaskCompletionSource<(string?, Refusal?)>();
        var tries = 0;
        Task Go() => boxes.GoAsync(1000, (_, _) => { tries++; return answer.Task; }, () => true, "");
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

    [Fact]
    public async Task Past_one_message_s_length_the_rest_waits_its_turn()
    {
        var box = boxes.Open(Notes);
        box.Wait("12345", "m1");
        box.Wait("67890", "m2");
        await Back(limit: 8);
        Assert.Equal(["m2"], box.Waiting.Select(m => m.Id));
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
}
