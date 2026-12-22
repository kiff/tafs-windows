using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Coach;

/// <summary>What a person writes to Coach stays with the conversation they wrote it in (<see cref="CoachBoxes"/>).</summary>
[Part("coach")]
public sealed class CoachBoxesTests
{
    readonly CoachBoxes boxes = new();

    static readonly CoachPlace Bookings = CoachPlace.Improving("bookings");
    static CoachPlace Chat(string id) => CoachPlace.Chat(id);

    CoachBox Written(CoachPlace place, string words)
    {
        var box = boxes.Open(place);
        box.Words = words;
        return box;
    }

    static UnsentMessage NotSent(string text) => UnsentMessage.Of(text, "Too busy.", DateTimeOffset.UnixEpoch);

    static PickedFile Picked(CoachBox box, string id)
    {
        var file = box.Files.Add(id + ".jpg");
        file.Ready = new ChatFile(id, "image", "image/jpeg", id + ".jpg", 1);
        return file;
    }

    [Fact]
    public void Each_conversation_keeps_its_own_words_and_files()
    {
        Picked(Written(CoachPlace.New, "Chase late invoices."), "f1");
        Written(Bookings, "Ask me first.");
        Assert.Equal("", boxes.Open(Chat("s1")).Words);
        Assert.Empty(boxes.Open(Chat("s1")).Files.All);
        Assert.Equal("Ask me first.", boxes.Open(Bookings).Words);
        Assert.Equal("Chase late invoices.", boxes.Open(CoachPlace.New).Words);
        Assert.Equal(["f1"], boxes.Open(CoachPlace.New).Files.Ready);
    }

    [Fact]
    public void A_late_answer_names_the_box_its_message_left_and_not_the_one_opened_since()
    {
        var first = boxes.Open(CoachPlace.New);
        boxes.Sending(first);
        first.Words = "only up to €50";
        // Another new conversation, before the first is answered.
        boxes.Leave(first);
        var second = Written(CoachPlace.New, "Book the van.");
        Assert.NotSame(first, second);
        boxes.Named(first, "s1");
        Assert.Equal("Book the van.", second.Now.Words);
        Assert.Same(second, boxes.Open(CoachPlace.New));
        Assert.Equal("only up to €50", boxes.Open(Chat("s1")).Words);
    }

    [Fact]
    public void Words_that_were_not_taken_go_back_where_they_were_written_and_keep_what_was_written_since()
    {
        var from = boxes.Open(Bookings);
        boxes.Sending(from);
        boxes.Leave(from);
        var shown = boxes.Open(Chat("s1"));
        boxes.NotSent(from);
        from.GiveBack("Move Tuesday's booking");
        Assert.Equal("", shown.Words);
        Assert.Equal("Move Tuesday's booking", boxes.Open(Bookings).Words);
        from.GiveBack("First of all");
        Assert.Equal("First of all\nMove Tuesday's booking", boxes.Open(Bookings).Words);
    }

    [Fact]
    public void A_new_conversation_that_was_never_made_joins_the_one_opened_since_with_all_it_held()
    {
        var first = boxes.Open(CoachPlace.New);
        boxes.Sending(first);
        first.Words = "only up to €50";
        Picked(first, "f1");
        var second = Written(CoachPlace.New, "Book the van.");
        second.Unsent.Add(NotSent("later"));
        Picked(second, "f2");
        boxes.NotSent(first);
        first.Now.Unsent.Insert(0, NotSent("Set up refunds"));
        Assert.Same(second, first.Now);
        Assert.Equal("only up to €50\nBook the van.", second.Words);
        Assert.Equal(["Set up refunds", "later"], second.Unsent.Select(m => m.Text));
        Assert.Equal(["f1", "f2"], second.Files.Ready);
    }

    [Theory]
    [InlineData("", "", "")]
    [InlineData("older", "", "older")]
    [InlineData("", "newer", "newer")]
    [InlineData("older", "newer", "older\nnewer")]
    public void The_newest_chat_keeps_its_older_box_and_what_was_typed_while_it_was_read(string older, string typed, string shows)
    {
        var noted = Written(Chat("s1"), older);
        var newest = Written(CoachPlace.Latest, typed);
        boxes.Named(newest, "s1");
        Assert.Same(noted, newest.Now);
        Assert.Equal(shows, newest.Now.Words);
        Assert.Same(noted, boxes.Open(Chat("s1")));
    }

    // The newest is opened by that name once, at launch: left before it was read, its words must still be found.
    [Fact]
    public void Words_written_before_the_newest_chat_was_named_go_on_in_the_new_conversation()
    {
        var newest = Written(CoachPlace.Latest, "Set up refunds");
        boxes.Leave(newest);
        Assert.Equal("Set up refunds", boxes.Open(CoachPlace.New).Words);
    }

    [Fact]
    public void What_waited_for_Coach_goes_back_in_the_words_when_its_conversation_is_left()
    {
        var box = Written(Chat("s1"), "and the invoices");
        box.Queued = "Pause it";
        boxes.Leave(box);
        Assert.Null(box.Queued);
        Assert.Equal("Pause it\nand the invoices", boxes.Open(Chat("s1")).Words);
    }

    [Fact]
    public void An_ended_chats_words_go_on_in_the_new_conversation_and_a_deleted_ones_go()
    {
        Written(CoachPlace.New, "Book the van.");
        var ended = Written(Chat("s1"), "Pause it");
        boxes.Ended(ended);
        Assert.Equal("Pause it\nBook the van.", boxes.Open(CoachPlace.New).Words);
        Assert.Equal("", boxes.Open(Chat("s1")).Words);
        Written(Chat("s2"), "secret");
        boxes.Deleted("s2");
        Assert.Equal("", boxes.Open(Chat("s2")).Words);
    }

    [Fact]
    public void Nothing_of_one_account_reaches_the_next()
    {
        var from = Written(CoachPlace.New, "typed since");
        boxes.Sending(from);
        boxes.Forget();
        var next = boxes.Open(CoachPlace.New);
        // The last account's send ends after the next one signed in.
        boxes.NotSent(from);
        from.GiveBack("Set up refunds");
        boxes.Named(from, "s1");
        Assert.Equal("", next.Now.Words);
        Assert.Equal("", boxes.Open(Chat("s1")).Words);
        // Nor does a photo taken while they signed out.
        Assert.Equal(0, from.Files.Room);
        Assert.Equal(5, next.Files.Room);
    }

    [Fact]
    public void An_upload_ends_on_its_own_file_wherever_it_went()
    {
        var kept = boxes.Open(Chat("s1"));
        var newest = boxes.Open(CoachPlace.Latest);
        var (invoice, photo) = (kept.Files.Add("invoice.pdf"), newest.Files.Add("photo.jpg"));
        boxes.Named(newest, "s1");
        Assert.True(kept.Files.Uploading);
        photo.Why = "no";
        Assert.True(kept.Files.Uploading);
        invoice.Why = "no";
        Assert.False(newest.Files.Uploading);
        Assert.Equal([invoice, photo], newest.Files.All);
    }

    [Fact]
    public void A_message_carries_five_files_and_the_rest_wait_for_the_next()
    {
        var kept = boxes.Open(Chat("s1"));
        var newest = boxes.Open(CoachPlace.Latest);
        foreach (var id in new[] { "f1", "f2", "f3" }) Picked(kept, id);
        foreach (var id in new[] { "f4", "f5", "f6" }) Picked(newest, id);
        boxes.Named(newest, "s1");
        Assert.Equal(["f1", "f2", "f3", "f4", "f5"], kept.Files.Ready);
        Assert.Equal(0, kept.Files.Room);
        kept.Files.Sent(kept.Files.Ready);
        Assert.Equal(["f6"], kept.Files.Ready);
    }

    /// <summary>The panel, which only a Windows app build runs: a send holds the box it left, and its answer alone says what was taken.</summary>
    [Fact]
    public void The_panel_sends_from_a_box_and_never_from_whats_on_screen()
    {
        var chats = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.Chats.cs")).ReplaceLineEndings("\n");
        // The one place words that weren't tried go back, and never "unless something new is there".
        Assert.DoesNotContain("CoachDraft.Text.Length == 0", chats);
        var send = chats[chats.IndexOf("async Task<bool?> SendCoachAsync(", StringComparison.Ordinal)..chats.IndexOf("string? coachFailedRetried;", StringComparison.Ordinal)];
        int At(string s) => send.IndexOf(s, StringComparison.Ordinal);
        // Coach may be started first, and another conversation opened while it is: the box is compared before anything of the
        // conversation on screen is read, and never taken from the screen.
        Assert.StartsWith("async Task<bool?> SendCoachAsync(CoachBox from, ", send);
        Assert.True(At("var files = from.Files.Ready;") is > 0 and var taken && taken < At("await TalkFirstAsync()"));
        Assert.True(At("await TalkFirstAsync()") < At("if (from.Now != Box) return null;"));
        Assert.True(At("if (from.Now != Box) return null;") is > 0 and var compared && compared < At("conversationGen") && compared < At("improving"));
        Assert.DoesNotContain("Box", send.Replace("CoachBox from", "").Replace("from.Now != Box", "").Replace("from.Now == Box", "").Replace("ChangeBoxes", ""));
        // Signed out first; then what the answer says of the box it came from; then what's on screen.
        Assert.True(At("if (gen != generation) return null;") < At("boxes.Named(from, into!);"));
        Assert.True(At("boxes.Named(from, into!);") < At("if (mine != conversationGen)"));
        Assert.True(At("boxes.NotSent(from);") < At("if (mine != conversationGen)"));
        Assert.Contains("return refused is null ? true : refused.Consent ? null : false;", send);
        // Every way to another conversation opens its box.
        Assert.Contains("OpenBox(to.Session is { } chat ? CoachPlace.Chat(chat) : CoachPlace.New);", chats);
        Assert.Contains("improving = (taf, name);\n        OpenBox(CoachPlace.Improving(taf));", chats);
        Assert.Equal(1, chats.Split("conversationGen++;\n        (conversation, session, thread,").Length - 1);
    }
}
