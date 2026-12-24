using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Coach;

/// <summary>What a person writes to Coach, or to a taf, stays with the conversation they wrote it in (<see cref="ChatBoxes"/>).</summary>
[Part("coach")]
public sealed class ChatBoxesTests
{
    readonly ChatBoxes boxes = new();

    static readonly ChatPlace Bookings = ChatPlace.Improving("bookings");
    static ChatPlace Chat(string id) => ChatPlace.Chat(id);

    ChatBox Written(ChatPlace place, string words)
    {
        var box = boxes.Open(place);
        box.Words = words;
        return box;
    }

    static UnsentMessage NotSent(string text) => UnsentMessage.Of(text, "Too busy.", DateTimeOffset.UnixEpoch);

    static PickedFile Picked(ChatBox box, string id)
    {
        var file = box.Files.Add(id + ".jpg");
        file.Ready = new ChatFile(id, "image", "image/jpeg", id + ".jpg", 1);
        return file;
    }

    [Fact]
    public void Each_conversation_keeps_its_own_words_and_files()
    {
        Picked(Written(ChatPlace.New, "Chase late invoices."), "f1");
        Written(Bookings, "Ask me first.");
        Assert.Equal("", boxes.Open(Chat("s1")).Words);
        Assert.Empty(boxes.Open(Chat("s1")).Files.All);
        Assert.Equal("Ask me first.", boxes.Open(Bookings).Words);
        Assert.Equal("Chase late invoices.", boxes.Open(ChatPlace.New).Words);
        Assert.Equal(["f1"], boxes.Open(ChatPlace.New).Files.Ready);
    }

    [Fact]
    public void A_late_answer_names_the_box_its_message_left_and_not_the_one_opened_since()
    {
        var first = boxes.Open(ChatPlace.New);
        boxes.Sending(first);
        first.Words = "only up to €50";
        // Another new conversation, before the first is answered.
        boxes.Leave(first);
        var second = Written(ChatPlace.New, "Book the van.");
        Assert.NotSame(first, second);
        boxes.Named(first, "s1");
        Assert.Equal("Book the van.", second.Now.Words);
        Assert.Same(second, boxes.Open(ChatPlace.New));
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
        var first = boxes.Open(ChatPlace.New);
        boxes.Sending(first);
        first.Words = "only up to €50";
        Picked(first, "f1");
        var second = Written(ChatPlace.New, "Book the van.");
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
        var newest = Written(ChatPlace.Latest, typed);
        boxes.Named(newest, "s1");
        Assert.Same(noted, newest.Now);
        Assert.Equal(shows, newest.Now.Words);
        Assert.Same(noted, boxes.Open(Chat("s1")));
    }

    // The newest is opened by that name once, at launch: left before it was read, its words must still be found.
    [Fact]
    public void Words_written_before_the_newest_chat_was_named_go_on_in_the_new_conversation()
    {
        var newest = Written(ChatPlace.Latest, "Set up refunds");
        boxes.Leave(newest);
        Assert.Equal("Set up refunds", boxes.Open(ChatPlace.New).Words);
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
        Written(ChatPlace.New, "Book the van.");
        var ended = Written(Chat("s1"), "Pause it");
        boxes.Ended(ended);
        Assert.Equal("Pause it\nBook the van.", boxes.Open(ChatPlace.New).Words);
        Assert.Equal("", boxes.Open(Chat("s1")).Words);
        Written(Chat("s2"), "secret");
        boxes.Deleted("s2");
        Assert.Equal("", boxes.Open(Chat("s2")).Words);
    }

    [Fact]
    public void Nothing_of_one_account_reaches_the_next()
    {
        var from = Written(ChatPlace.New, "typed since");
        boxes.Sending(from);
        boxes.Forget();
        var next = boxes.Open(ChatPlace.New);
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
        var newest = boxes.Open(ChatPlace.Latest);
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
        var newest = boxes.Open(ChatPlace.Latest);
        foreach (var id in new[] { "f1", "f2", "f3" }) Picked(kept, id);
        foreach (var id in new[] { "f4", "f5", "f6" }) Picked(newest, id);
        boxes.Named(newest, "s1");
        Assert.Equal(["f1", "f2", "f3", "f4", "f5"], kept.Files.Ready);
        Assert.Equal(0, kept.Files.Room);
        // They leave with their message, whoever opens the chat meanwhile; not taken, they're back first.
        var going = kept.Files.Take(kept.Files.Ready);
        Assert.Equal(["f6"], boxes.Open(Chat("s1")).Files.Ready);
        kept.Files.PutBack(going);
        Assert.Equal(["f1", "f2", "f3", "f4", "f5"], kept.Files.Ready);
        going = kept.Files.Take(kept.Files.Ready);
        boxes.Forget();
        kept.Files.PutBack(going);
        Assert.Empty(kept.Files.All);
    }

    /// <summary>
    /// No network, then network: the photo keeps its place and its bytes, Send waits for it, and it goes up by itself, once, in every
    /// conversation. A message never leaves without a file that's above it.
    /// </summary>
    [Fact]
    public async Task A_photo_picked_with_no_network_goes_up_once_theres_one_and_Send_waits_for_it()
    {
        var (online, tries) = (false, 0);
        var there = new ChatFile("f1", "image", "image/jpeg", "photo.jpg", 1);
        var shown = boxes.Open(ChatPlace.WithTaf("refunds", trial: false)).Files;
        var other = boxes.Open(Chat("s1")).Files;
        PickedFile Photo(PickedFiles of)
        {
            var file = of.Add("photo.jpg");
            file.Up = () => { tries++; return Task.FromResult(online ? (there, null) : ((ChatFile?)null, (string?)"It didn't reach the server.")); };
            return file;
        }
        var photo = Photo(shown);
        await shown.SendUpAsync(photo);
        await other.SendUpAsync(Photo(other));
        Assert.True(photo.CanRetry);
        Assert.True(shown.HoldsSend);
        Assert.Equal("It didn't reach the server.", photo.Why);
        Assert.Empty(shown.Ready);
        online = true;
        await boxes.RetryFilesAsync();
        Assert.False(shown.HoldsSend || other.HoldsSend);
        Assert.Equal(["f1"], shown.Ready);
        Assert.Null(photo.Why);
        // Up once: another change of network sends nothing.
        await boxes.RetryFilesAsync();
        Assert.Equal(4, tries);
    }

    /// <summary>The network back while a file is still going up: if it fails then, it goes once more by itself, and only once.</summary>
    [Fact]
    public async Task A_file_going_up_as_the_network_comes_back_goes_once_more_if_it_fails()
    {
        var files = boxes.Open(ChatPlace.New).Files;
        var photo = files.Add("photo.jpg");
        var tries = new List<TaskCompletionSource<(ChatFile?, string?)>>();
        photo.Up = () => { tries.Add(new()); return tries[^1].Task; };
        var up = files.SendUpAsync(photo);
        await boxes.RetryFilesAsync();
        Assert.Single(tries);
        tries[0].SetResult((null, "It didn't reach the server."));
        Assert.Equal(2, tries.Count);
        tries[1].SetResult((null, "It didn't reach the server."));
        await up;
        Assert.Equal(2, tries.Count);
        Assert.True(photo.CanRetry);
    }

    /// <summary>One tafs doesn't take can't go up again: Send waits until the person takes it away. Signed out, nothing goes up.</summary>
    [Fact]
    public async Task A_file_that_can_never_go_holds_Send_until_its_taken_away_and_nothing_goes_after_a_sign_out()
    {
        var files = boxes.Open(ChatPlace.New).Files;
        var film = files.Add("film.mov");
        film.Why = "It can't be attached.";
        Assert.False(film.CanRetry);
        Assert.True(files.HoldsSend);
        files.Remove(film);
        Assert.False(files.HoldsSend);
        var went = false;
        var late = files.Add("photo.jpg");
        late.Up = () => { went = true; return Task.FromResult<(ChatFile?, string?)>((null, "no")); };
        boxes.Forget();
        await files.SendUpAsync(late);
        Assert.False(went);
    }

    /// <summary>
    /// Both chats hold Send by the one rule, but for a message that waits for the internet, which takes its files with it (<see cref="ChatBox.Wait"/>);
    /// and the app sends the files up again once the internet is back, before any message.
    /// </summary>
    [Fact]
    public void Both_chats_wait_for_every_file_above_the_box()
    {
        string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("if (FilesHoldSend && !waits) return;", App("TafPage.xaml.cs"));
        // Every other way to send goes through these two: an example, Retry, Try again.
        foreach (var (page, send, held) in new[] { ("TafPage.xaml.cs", "Task<bool?> SendTextAsync(", "if (FilesHoldSend)"), ("CoachPanel.Chats.cs", "Task<bool?> SendCoachAsync(", "if (from.Files.HoldsSend)") })
        {
            var code = App(page);
            var body = code[code.IndexOf(send, StringComparison.Ordinal)..];
            Assert.True(body.IndexOf(held, StringComparison.Ordinal) is > 0 and var at && at < body.IndexOf("Ready", StringComparison.Ordinal));
            Assert.Contains("from.Files.PutBack(going);", body);
        }
        Assert.Contains("bool FilesHoldSend => Tray.Files.HoldsSend;", App("TafPage.Attach.cs"));
        Assert.Contains("if (Box.Files.HoldsSend && !waits) return;", App("CoachPanel.Chats.cs"));
        foreach (var page in new[] { "TafPage.xaml.cs", "TafPage.Attach.cs", "CoachPanel.Chats.cs" }) Assert.DoesNotContain("Files.Uploading", App(page));
        Assert.Contains("Internet.Changed += OnInternet;", App("MainWindow.xaml.cs"));
        var back = App("MainWindow.Waiting.cs");
        Assert.True(back.IndexOf("await App.Boxes.RetryFilesAsync();", StringComparison.Ordinal) is > 0 and var up && up < back.IndexOf("App.Boxes.GoAsync(", StringComparison.Ordinal));
        Assert.Contains("if (f.CanRetry)", App("AttachTray.cs"));
    }

    /// <summary>A taf's chat keeps what's typed as Coach's does: another taf's is another box, and so is the trial's of the same taf.</summary>
    [Fact]
    public void A_tafs_chat_keeps_its_own_words_and_files()
    {
        Picked(Written(ChatPlace.WithTaf("refunds", trial: false), "And the one from"), "f1");
        Written(ChatPlace.WithTaf("refunds", trial: true), "Try a refund.");
        Assert.Equal("", boxes.Open(ChatPlace.WithTaf("inbox", trial: false)).Words);
        Assert.Equal("Try a refund.", boxes.Open(ChatPlace.WithTaf("refunds", trial: true)).Words);
        var back = boxes.Open(ChatPlace.WithTaf("refunds", trial: false));
        Assert.Equal("And the one from", back.Words);
        Assert.Equal(["f1"], back.Files.Ready);
        boxes.Forget();
        Assert.Equal("", boxes.Open(ChatPlace.WithTaf("refunds", trial: false)).Words);
    }

    /// <summary>
    /// With no network: a message that couldn't be sent, and the photo it was to carry, are still there after another
    /// conversation, or another taf, was opened and left again; the other one never shows them.
    /// </summary>
    [Fact]
    public void What_couldnt_be_sent_is_there_on_coming_back()
    {
        foreach (var (here, elsewhere) in new[]
        {
            (Chat("s1"), Chat("s2")), (Chat("s1"), ChatPlace.New), (ChatPlace.New, Chat("s1")),
            (ChatPlace.WithTaf("refunds", trial: false), ChatPlace.WithTaf("inbox", trial: false)),
        })
        {
            boxes.Forget();
            var box = boxes.Open(here);
            Picked(box, "f1");
            var going = box.Files.Take(box.Files.Ready);
            box.Files.PutBack(going);
            box.Unsent.Add(NotSent("Refund this"));
            Assert.Empty(boxes.Open(elsewhere).Unsent);
            Assert.Empty(boxes.Open(elsewhere).Files.All);
            Assert.Equal(["Refund this"], boxes.Open(here).Now.Unsent.Select(m => m.Text));
            Assert.Equal(["f1"], boxes.Open(here).Files.Ready);
        }
    }

    /// <summary>A message that ends after its page went tells the page its chat is open on now.</summary>
    [Fact]
    public void What_ends_later_is_told_to_whoever_shows_the_box()
    {
        var left = boxes.Open(ChatPlace.WithTaf("refunds", trial: false));
        var (words, files, rest) = (0, 0, 0);
        var shown = boxes.Open(ChatPlace.WithTaf("refunds", trial: false));
        // A letter the page has and the box hasn't yet is kept first.
        shown.Rewriting += () => shown.Words = "and then";
        shown.Rewritten += () => words++;
        shown.Changed += () => rest++;
        shown.Files.Changed += () => files++;
        left.GiveBack("First this");
        left.Files.Tell();
        Assert.Equal(("First this\nand then", 1, 1, 0), (shown.Words, words, files, rest));
        left.Tell();
        Assert.Equal((1, 1), (words, rest));
    }

    /// <summary>
    /// Every message box the app has, found by its look and not by name, so a new chat can't be left out: its words are written to a
    /// box of the one store as they're typed, that box is opened there, and nothing not sent is kept by the page.
    /// </summary>
    [Fact]
    public void Every_message_box_keeps_its_words_in_the_one_store()
    {
        var app = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        var found = new List<string>();
        foreach (var xaml in Directory.GetFiles(app, "*.xaml").Where(f => Path.GetFileName(f) != "Theme.xaml"))
        {
            foreach (System.Text.RegularExpressions.Match box in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(xaml), "<TextBox [^>]*TafsComposerField[^>]*>"))
            {
                var name = System.Text.RegularExpressions.Regex.Match(box.Value, "x:Name=\"(\\w+)\"").Groups[1].Value;
                var page = Path.GetFileNameWithoutExtension(xaml);
                found.Add($"{page}.{name}");
                var code = string.Concat(Directory.GetFiles(app, page + "*.cs").Select(File.ReadAllText));
                Assert.Contains($"Box.Words = {name}.Text;", code);
                Assert.Matches(@"(App\.Boxes|\bboxes)\.Open\(", code);
                Assert.DoesNotContain("new ChatBoxes()", code);
                Assert.DoesNotContain("List<UnsentMessage> ", code);
                Assert.DoesNotContain("new SentBefore()", code);
                Assert.DoesNotContain("SentBefore sentBefore", code);
                Assert.DoesNotContain($"{name}.Text.Length == 0) {name}.Text =", code);
            }
        }
        Assert.Equal(["CoachPanel.CoachDraft", "TafPage.Draft"], found.Order());
        // The taf's page: kept as it's typed and when it's left, and opened with its taf.
        var taf = string.Concat(Directory.GetFiles(app, "TafPage*.cs").Select(File.ReadAllText)).ReplaceLineEndings("\n");
        Assert.Contains("    {\n        KeepWords();\n        ShowSend();", taf);
        Assert.Contains("protected override void OnNavigatedFrom(NavigationEventArgs e) => LeaveBox();", taf);
        Assert.Contains("if (opening is null) return;\n        OpenBox(opening);", taf);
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
        Assert.StartsWith("async Task<bool?> SendCoachAsync(ChatBox from, ", send);
        Assert.True(At("var files = from.Files.Ready;") is > 0 and var taken && taken < At("await TalkFirstAsync()"));
        Assert.True(At("await TalkFirstAsync()") < At("if (from.Now != Box) return null;"));
        Assert.True(At("if (from.Now != Box) return null;") is > 0 and var compared && compared < At("conversationGen") && compared < At("improving"));
        Assert.DoesNotContain("Box", send.Replace("ChatBox from", "").Replace("from.Now != Box", "").Replace("from.Now == Box", "").Replace("ChangeBoxes", ""));
        // Signed out first; then what the answer says of the box it came from; then what's on screen.
        Assert.True(At("if (gen != generation) return null;") < At("boxes.Named(from, into!);"));
        Assert.True(At("boxes.Named(from, into!);") < At("if (mine != conversationGen)"));
        Assert.True(At("boxes.NotSent(from);") < At("if (mine != conversationGen)"));
        Assert.Contains("return refused is null ? true : refused.Consent ? null : false;", send);
        // Every way to another conversation opens its box.
        Assert.Contains("OpenBox(to.Session is { } chat ? ChatPlace.Chat(chat) : ChatPlace.New);", chats);
        Assert.Contains("improving = (taf, name);\n        OpenBox(ChatPlace.Improving(taf));", chats);
        Assert.Equal(1, chats.Split("conversationGen++;\n        (conversation, session, thread,").Length - 1);
    }
}
