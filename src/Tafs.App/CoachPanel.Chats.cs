using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// Coach mode's conversations and width, as the iPad's <c>SetupChatView</c> toolbar and <c>CoachPanel</c> handle: New
/// conversation (✎), Previous conversations under ⋯ with Archived, the box to write to Coach, and the edge dragged to choose
/// the panel's width, kept with full screen for the next time.
/// </summary>
public sealed partial class CoachPanel
{
    /// <summary>The conversation shown: the newest, as at launch, one reopened, or a new one (the iPad's <c>setupChat</c>, <c>setupFresh</c>).</summary>
    CoachConversation conversation = CoachConversation.Newest;

    /// <summary>The session of the conversation shown, as tafs cloud named it: where the next message goes.</summary>
    string? session;

    /// <summary>Coach was started here: its conversation and box show even before anything is in it.</summary>
    bool begun;

    /// <summary>A message to Coach on its way, one at a time, as the iPad's <c>setupSending</c>.</summary>
    bool coachSending;

    /// <summary>Messages sent here that the thread doesn't have yet, shown after it.</summary>
    List<ChatMessage> coachSent = [];

    /// <summary>Why the last message didn't go, or the conversation couldn't be read, over the box.</summary>
    string? chatError;

    /// <summary>Each New conversation or reopening moves it on, so a read or send for the one before is dropped.</summary>
    int conversationGen;

    /// <summary>The thread read again while the panel is open: soon where something in it is awaited, and seldom where nothing is (<see cref="ChatFollow.Wait"/>).</summary>
    DispatcherTimer coachClock = null!;
    readonly ChatFollow coachFollow = new();

    /// <summary>
    /// The window came back: Coach's thread, open, is read once (<see cref="ChatFollow.ReadsOnReturn"/>), as a taf's chat is. One where a
    /// card waits, and any where something is known to have <paramref name="changed"/> on another device, is read however short ago the
    /// last read was: the person may just have said yes on their phone.
    /// </summary>
    internal void CameBack(bool changed = false)
    {
        if (!IsOpen || coachSending || thread is null) return;
        if (!changed && !ChatFollow.CardWaits(thread) && !ChatFollow.ReadsOnReturn(threadReadAt, DateTimeOffset.UtcNow)) return;
        coachFollow.Reset();
        _ = LookAgainAsync();
    }

    /// <summary>When the thread shown was last read.</summary>
    DateTimeOffset? threadReadAt;

    /// <summary>The thread's items as drawn, by id, so a read again keeps their order; none for a conversation not drawn yet.</summary>
    List<string>? drawnOrder;

    /// <summary>The width the person chose, kept for the next time.</summary>
    CoachWidth chosen = CoachWidth.Opening;

    static readonly string WidthFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs", "coach-width");

    void StartChats()
    {
        var w = App.Words;
        AutomationProperties.SetName(NewChat, w.Get("coach.new_conversation"));
        ToolTipService.SetToolTip(NewChat, w.Get("coach.new_conversation"));
        AutomationProperties.SetName(MoreChats, w.Get("coach.conversations"));
        ToolTipService.SetToolTip(MoreChats, w.Get("coach.conversations"));
        PreviousChats.Text = w.Get("coach.chats.previous");
        ToolTipService.SetToolTip(Back, w.Get("coach.close_coach_mode"));
        AutomationProperties.SetName(Handle, w.Get("coach.coach_mode_width"));
        AutomationProperties.SetHelpText(Handle, w.Get("coach.drag_make_wider_narrower"));
        ToolTipService.SetToolTip(Handle, w.Get("coach.drag_make_wider_narrower"));
        ChatsBack.Content = w.Get("coach.chats.back");
        // Read again while Coach's thread moves: fast, then slower, then seldom, as one with nothing awaited (ChatFollow). Minimised, it waits.
        coachClock = new DispatcherTimer { Interval = ChatFollow.Fast };
        coachClock.Tick += (_, _) =>
        {
            if (!IsOpen || coachSending) { coachClock.Stop(); return; }
            if (MainWindow.Hidden) return;
            _ = AtWork ? LoadThreadAsync() : LookAgainAsync();
        };
        try { chosen = CoachWidth.Read(File.Exists(WidthFile) ? File.ReadAllText(WidthFile) : null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ShowFull();
    }

    /// <summary>What was written and picked in each conversation while the app runs (<see cref="ChatBoxes"/>).</summary>
    static ChatBoxes boxes => App.Boxes;

    ChatBox? shownBox;

    /// <summary>The box of the conversation shown.</summary>
    ChatBox Box => (shownBox ??= boxes.Open(ChatPlace.Latest)).Now;

    /// <summary>
    /// A change to what's kept, on screen or not: what's typed is kept first, and the box and its files are drawn after as they're
    /// kept now.
    /// </summary>
    void ChangeBoxes(Action change)
    {
        Box.Words = CoachDraft.Text;
        change();
        ShowBox();
    }

    void ShowBox()
    {
        if (CoachDraft.Text != Box.Words) CoachDraft.Text = Box.Words;
        coachTray?.Show(Box.Files);
    }

    /// <summary>The conversation shown changed by the person's choice: its own box, as it was left.</summary>
    void OpenBox(ChatPlace place) => ChangeBoxes(() =>
    {
        var left = Box;
        boxes.Leave(left);
        shownBox = boxes.Open(place);
    });

    /// <summary>Another conversation in the panel, with its own box: what's on its way for the last one goes on without it.</summary>
    void ShowOther(CoachConversation to)
    {
        // Nothing of the last one's is pinned.
        pinner?.Clear();
        conversationGen++;
        (conversation, session, thread, chatError, coachSending, drawnOrder) = (to, to.Session, null, null, false, null);
        // Left, a card that was to go on is asked by its own button.
        goesOn = null;
        wentOn = null;
        coachFollow.Forget();
        // A card's id is its own chat's: what wasn't read in the last one says nothing of this one's.
        ReadAnew();
        folds.Clear();
        chatEnd.Again();
        coachSent.Clear();
        OpenBox(to.Session is { } chat ? ChatPlace.Chat(chat) : ChatPlace.New);
    }

    /// <summary>Signed out: back to the newest conversation, with nothing sent or chosen here.</summary>
    void ForgetChats()
    {
        conversationGen++;
        (conversation, session, begun, coachSending, chatError, previousAsked, drawnOrder) = (CoachConversation.Newest, null, false, false, null, false, null);
        coachSent.Clear();
        boxes.Forget();
        shownBox = null;
        ShowBox();
        coachClock.Stop();
        coachFollow.Forget();
        ChatsView.Visibility = Visibility.Collapsed;
        ChatTools.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// What a read of the conversation shows: with messages, or once Coach was started here or a conversation chosen, the
    /// thread (or what Coach is for, when empty) and the box; else the intro stays, as the iPad's before Setup starts.
    /// </summary>
    bool ShowsConversation(CoachThread? loaded) => talksFirst
        || coach is not null && (loaded is { } t && t.Drawn(Kinds).Count > 0 || begun || conversation != CoachConversation.Newest);

    /// <summary>✎ and ⋯ once Coach is there; the box for someone who may use Coach.</summary>
    void ShowChatTools()
    {
        ChatTools.Visibility = coach is not null && answer is not null ? Visibility.Visible : Visibility.Collapsed;
        var w = App.Words;
        // Coach takes no typing until its tools are approved: while the tools themselves are still to give, the box is one
        // locked line in tafs cloud's words that opens the step, and the row over it isn't drawn twice.
        var locked = coach is not null && answer is not null && tools is { LocksBox: true };
        // Coach talking first: the box is there before Coach is, and its Send starts Coach.
        CoachComposer.Visibility = (coach is not null || talksFirst) && answer is not null && !locked ? Visibility.Visible : Visibility.Collapsed;
        if (boxNext && CoachComposer.Visibility == Visibility.Visible)
        {
            boxNext = false;
            // Only from Back, where the panel put it: a person who has gone elsewhere since stays there.
            DispatcherQueue.TryEnqueue(() => { if (Back.FocusState != FocusState.Unfocused) CoachDraft.Focus(FocusState.Programmatic); });
        }
        ToolsLocked.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        ToolsLockedText.Text = tools is { LocksBox: true } t ? t.LockedLine(w) : "";
        AutomationProperties.SetName(ToolsLocked, ToolsLockedText.Text);
        if (locked) ToolsRow.Visibility = Visibility.Collapsed;
        CoachDraft.PlaceholderText = thread?.Working is not null ? w.Get("chat.write_next") : w.Get("coach.ask_anything");
        AutomationProperties.SetName(CoachDraft, CoachDraft.PlaceholderText);
        ShowCoachSend();
        ChatError.Text = chatError ?? "";
        ChatError.Visibility = chatError is null ? Visibility.Collapsed : Visibility.Visible;
    }

    void OnCoachDraftChanged(object sender, TextChangedEventArgs e) => ShowCoachSend();

    /// <summary>
    /// The box's round button (<see cref="ComposerSend"/>). While Coach sends or works, Send queues one message of words (the
    /// iPad's setupQueued); a second one, or files, wait for that one to go. Stop cancels Coach's current run.
    /// </summary>
    void ShowCoachSend()
    {
        var waits = Waits;
        var w = App.Words;
        var (busy, files) = (coachSending || CoachBusy, (waits ? Box.Files.All.Count : Box.Files.Ready.Count) > 0);
        var held = starting || !waits && (Box.Files.HoldsSend || busy && (Box.Queued is not null || files));
        ComposerButton.Show(CoachSendButton, CoachStopButton,
            ComposerSend.Of(CoachDraft.Text, files, held, CoachBusy, mayStop: answer is not null, coachStopping),
            w.Get(waits ? "common.send" : Box.Files.HoldsSend ? "chat.send_once_files_up" : CoachBusy ? "coach.send_when_answer_done" : "common.send"), w.Get("chat.stop"));
    }

    /// <summary>
    /// The conversation shown: its thread with what was sent here and isn't in it yet; with nothing in it, what Coach is
    /// for, as the iPad's empty chat ("Ask anything about your tafs").
    /// </summary>
    void ShowConversation(bool toEnd = true)
    {
        if (toEnd) chatEnd.Again();
        var now = DateTimeOffset.UtcNow;
        coachSent = TafChatSend.Merge(thread?.Messages ?? [], coachSent, thread?.Steering, now).Waiting.ToList();
        if (thread is { } t && t.Drawn(Kinds).Count > 0) ShowThread(t);
        else
        {
            ThreadItems.Children.Clear();
            PlanHost.Visibility = Visibility.Collapsed;
            // Nothing of the conversation shown before: not what it made, nor the card it waited on.
            (waitingCard, waitingElement) = (null, null);
            ShowShape(thread);
            ShowNeedsYouPill();
            if (coachSent.Count == 0 && Box.Unsent.Count == 0 && Box.Waiting.Count == 0)
            {
                var w = App.Words;
                var empty = new StackPanel { Spacing = 8, Margin = new Thickness(4, 40, 4, 0) };
                // What this conversation is about, as the iPad's startSwitch: a new taf, or the taf on screen (or being improved).
                if (StartSwitch() is { } choice) empty.Children.Add(choice);
                // Board 7, Coach with no taf or one, as the iPad's SetupChatView.starts: its spark beside one card.
                if (TafCount <= 1)
                {
                    var art = Illustrations.CoachFirst();
                    art.Margin = new Thickness(0, 0, 0, 12);
                    empty.Children.Add(art);
                }
                var heading = Words(w.Get("coach.ask_anything"), 22, "TafsInkText");
                heading.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
                empty.Children.Add(heading);
                empty.Children.Add(Words(w.Get("coach.ask_anything_line"), 15, "TafsSoftText"));
                // tafs cloud's recipes by category, for a new taf (not while improving one), as the iPad's starts: a click puts
                // the job's words in the box, to edit and send; it never sends.
                if (improving is null && Recipes is { } jobs) AddRecipes(empty, jobs);
                // Improving a taf, as the iPad's improveExamples: three questions that go at a click.
                if (improving is not null)
                    foreach (var key in new[] { "coach.improve.how_is_it_going", "coach.improve.why_refused", "coach.improve.cant_find_work" })
                        empty.Children.Add(ImproveExample(w.Get(key)));
                ThreadItems.Children.Add(empty);
            }
        }
        foreach (var m in coachSent)
            ThreadItems.Children.Add(ChatPinner.Own(new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0),
                Children = { ChatViews.OwnerBubble(m.Text, Brush) },
            }, m.Text));
        // Coach at work, as it goes, as the iPad's LiveWork under what started it: its live line and the steps done so far, in
        // place of a chat that stands still until the answer lands. Only in the conversation whose run it is.
        if (coachLive is { Ended: false } live && coachLiveFor == conversationGen)
        {
            // Its words as they come, under the live line and its steps, as Android's and a taf's own chat here: one host, kept
            // in step with the stream in place, so the thread isn't drawn again for each piece.
            var block = ChatViews.LiveWork(live, Brush);
            coachLiveText = new Border { Child = MarkdownView.Build(Markdown.Healed(live.Text), 16, Brush, LinkFrom.Answer) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(coachLiveText, "work-text");
            block.Children.Add(coachLiveText);
            ThreadItems.Children.Add(block);
        }
        // A run that ended without an answer: tafs cloud's words, last; Try again only when tafs cloud says it's safe, once.
        if (thread?.Failed is { } failed && coachSent.Count == 0)
            ThreadItems.Children.Add(ChatViews.FailedLine(App.Words, failed,
                FailedRetry.Of(failed, thread.Messages, coachFailedRetried, coachSending || CoachBusy), Brush, RetryCoachFailed));
        // How the last run ended, when the person stopped it, as the iPad's ended: "Stopped", until the next message.
        if (coachStopped && thread?.Working is null)
            ThreadItems.Children.Add(Words(App.Words.Get("taf.state.stopped"), 13, "TafsDimText"));
        // Written to a run of Coach's that waits, on a card or for its next step: it's there, and not read yet.
        foreach (var row in TafSteer.Rows(App.Words, null, thread?.Steering))
            ThreadItems.Children.Add(ChatPinner.Own(ChatViews.UnreadBubble(row, Brush), row.Text));
        // What was written while Coach works, as the iPad's QueuedBubble: faded, "Sends when this answer is done", Don't send.
        if (Box.Queued is { } queued) ThreadItems.Children.Add(ChatPinner.Own(QueuedBubble(queued), queued));
        // What was written with no internet: it goes by itself once it's back.
        foreach (var m in Box.Waiting)
            ThreadItems.Children.Add(ChatPinner.Own(ChatViews.WaitingBubble(App.Words, m, Brush, Box.Going(m.Id), () => { ChangeBoxes(() => Box.DontSend(m.Id)); ShowConversation(); }), m.Text));
        ChatViews.ShowNoInternet(CoachNoInternet, CoachNoInternetText, Box);
        // What tafs cloud didn't take, after it, where it was written.
        foreach (var m in Box.Unsent)
            ThreadItems.Children.Add(ChatPinner.Own(ChatViews.UnsentBubble(App.Words, m, Brush, coachSending,
                () => RetryCoachUnsent(m), () => EditCoachUnsent(m), () => DeleteCoachUnsent(m),
                // Refused because the account is halted: Resume opens Halt all, Coach mode closing first.
                Unsent.ResumesWith(m, inTafChat: false) is HaltScreen.Account ? () => { Close(); ChatViews.ChooseResume(null, ""); } : null), m.Text));
        Intro.Visibility = Visibility.Collapsed;
        ChatsView.Visibility = Visibility.Collapsed;
        ThreadView.Visibility = Visibility.Visible;
        ShowChatTools();
        // Coach done: what was queued goes now, as its next message.
        if (Box.Queued is { } next && !CoachBusy && !coachSending)
        {
            var from = Box;
            from.Queued = null;
            DispatcherQueue.TryEnqueue(async () =>
            {
                // Another conversation was opened first: it isn't that one's message.
                if (from.Now != Box) { GiveBack(from, next); return; }
                await SendFromAsync(from, next);
            });
        }
        FollowCoachRun();
        Follow();
        // What was just sent at the top, Coach's answer growing under it, as the iPad's SetupChatView; else the thread's end.
        if (!Pinner.Pin() && toEnd) DispatcherQueue.TryEnqueue(() =>
        {
            ThreadScroll.UpdateLayout();
            ThreadScroll.ChangeView(null, ThreadScroll.ScrollableHeight, null, disableAnimation: true);
        });
    }

    /// <summary>
    /// How the panel picks a run of Coach's back up as it goes (the session's stream host, as a taf's page has it); none for a
    /// screenshot or a session that may not use Coach, and the chat is read as before.
    /// </summary>
    public TafResumeStream? Resume
    {
        get => resumeStream;
        set
        {
            resumeStream = value;
            // Signed out: what was followed for that session ends now.
            if (value is null)
            {
                coachLiveCancel?.Cancel();
                coachLive = null;
            }
        }
    }

    TafResumeStream? resumeStream;

    /// <summary>Coach's run as it goes, drawn under the thread until it ends (<see cref="CoachLive"/>); none while nothing streams.</summary>
    LiveAnswer? coachLive;

    /// <summary>Where Coach's words at work are drawn now, and when they were last put there.</summary>
    Border? coachLiveText;
    DateTime coachLiveTextAt;

    /// <summary>
    /// Answers whose words were already read in as they came: when the thread brings the same message, it shows at once and
    /// isn't revealed again (<see cref="Revealing"/>).
    /// </summary>
    readonly HashSet<string> streamedAnswers = [];

    /// <summary>The conversation <see cref="coachLive"/> is of: another opened meanwhile draws none of it.</summary>
    int coachLiveFor;

    /// <summary>Ends the stream followed when its conversation is left or the person signs out.</summary>
    CancellationTokenSource? coachLiveCancel;

    /// <summary>The runs followed in this panel, each once: once its stream ends, the thread says the rest.</summary>
    readonly HashSet<string> coachFollowed = [];

    /// <summary>
    /// A run of Coach's that tafs cloud says is at work, followed as it goes, as the iPad's <c>followSetupStream</c>: from a
    /// message sent, a card answered here or on the phone, or a chat opened while Coach works. A stream of a conversation that
    /// was left is ended first.
    /// </summary>
    void FollowCoachRun()
    {
        if (coachLive is not null && (coachLiveFor != conversationGen || session != coachLive.Session))
        {
            coachLiveCancel?.Cancel();
            coachLive = null;
        }
        if (Resume is not { } resume || coach is not { } id) return;
        if (CoachLive.ToFollow(thread, coachLive is not null, coachFollowed) is not { } at || at.Session != session) return;
        coachFollowed.Add(at.Run);
        _ = FollowCoachRunAsync(resume, id, at.Run, at.Session);
    }

    /// <summary>
    /// The run's stream opened from its first step (<see cref="TafChatStream.ResumePath"/>, the route a taf's run takes) and drawn
    /// as it comes; once it ends, the thread is read again, which has the answer. One that doesn't open, or breaks, says nothing:
    /// the thread is read as before, at its usual pace.
    /// </summary>
    async Task FollowCoachRunAsync(TafResumeStream resume, string id, string run, string runSession)
    {
        var (gen, mine) = (generation, conversationGen);
        coachLiveCancel?.Cancel();
        var cancel = coachLiveCancel = new CancellationTokenSource();
        (int Status, string Body, System.Net.Http.HttpResponseMessage? Open) answer;
        try { answer = await resume(TafChatStream.ResumePath(id, run), cancel.Token); }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException) { return; }
        if (answer.Open is not { } open) return;
        using (open)
        // Leaving the conversation, or signing out, closes the stream: the read below ends at once.
        using (cancel.Token.Register(open.Dispose))
        {
            if (cancel.IsCancellationRequested || gen != generation || mine != conversationGen) return;
            (coachLive, coachLiveFor) = (LiveAnswer.Start with { Run = run, Session = runSession }, mine);
            if (ThreadView.Visibility == Visibility.Visible) ShowConversation(toEnd: chatEnd.Follows);
            try
            {
                using var reader = new StreamReader(await open.Content.ReadAsStreamAsync());
                await foreach (var e in ServerSentEvents.ReadAsync(reader))
                {
                    if (cancel.IsCancellationRequested || gen != generation || mine != conversationGen || coachLive is null) break;
                    coachLive = coachLive.Apply(e);
                    // Its words grow in their host, at most every 120 ms; what changes the live line or its steps draws the conversation again.
                    if (e.Name == "text")
                    {
                        if (coachLiveText is { } host && DateTime.UtcNow - coachLiveTextAt > TimeSpan.FromMilliseconds(120))
                        {
                            host.Child = MarkdownView.Build(Markdown.Healed(coachLive.Text), 16, Brush, LinkFrom.Answer);
                            coachLiveTextAt = DateTime.UtcNow;
                        }
                    }
                    else if (ThreadView.Visibility == Visibility.Visible) ShowConversation(toEnd: chatEnd.Follows);
                    if (coachLive.Ended) break;
                }
            }
            catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException or ObjectDisposedException or OperationCanceledException) { }
        }
        if (cancel.IsCancellationRequested || gen != generation || mine != conversationGen) return;
        if (coachLive?.Text.Trim() is { Length: > 0 } said) streamedAnswers.Add(said);
        // Its run, which every message of the answer carries in its id ("{run}.{n}"), so it is known whatever words were saved.
        if (coachLive?.Run is { Length: > 0 } streamedRun) streamedAnswers.Add("run:" + streamedRun);
        (coachLive, coachLiveText) = (null, null);
        await LoadThreadAsync();
    }

    /// <summary>Coach works, or a sent message waits: each read is drawn.</summary>
    bool AtWork => thread?.Working is not null || coachSent.Count > 0;

    /// <summary>
    /// And a new taf or version is still being made: the thread changes by itself. Only that being so, it's drawn again just when it
    /// changed (<see cref="LookAgainAsync"/>), since it can take minutes, and somebody may be reading further up.
    /// </summary>
    bool Moving => AtWork || thread?.AwaitsResult(DateTimeOffset.UtcNow) == true;

    /// <summary>
    /// The next read of a thread that stands open: soon while it moves or a card waits that the phone may answer, and seldom with nothing
    /// awaited (<see cref="ChatFollow.Wait"/>). A new conversation has nothing to read.
    /// </summary>
    void Follow()
    {
        var now = DateTimeOffset.UtcNow;
        var awaited = Moving || coachFollow.FollowsSeen(thread, now);
        if (awaited || thread is not null)
        {
            coachClock.Interval = coachFollow.Wait(awaited, ChatFollow.Signature(thread, coachSent.Count), now, Random.Shared.NextDouble(), ChatFollow.CardWaits(thread));
            coachClock.Start();
        }
        else
        {
            coachClock.Stop();
            coachFollow.Reset();
        }
    }

    /// <summary>
    /// While Coach isn't at work, the thread is read and drawn again just when it changed: what the person has open on the card, its
    /// Details or a button under the pointer, stays as it is. planque's grants are read again too while they're behind what the thread
    /// says (<see cref="GrantReads.Behind"/>): a read that failed, or one made before the card came or the phone's yes was through.
    /// </summary>
    async Task LookAgainAsync()
    {
        if (read is not { } reader) return;
        coachClock.Stop();
        var (gen, mine) = (generation, conversationGen);
        var loaded = await CoachChat.LoadAsync(App.Words, reader, conversation.Standing(session, thread is not null));
        if (gen != generation || mine != conversationGen || !IsOpen) return;
        threadReadAt = DateTimeOffset.UtcNow;
        if (loaded.Thread is { } now && ChatFollow.Signature(now, coachSent.Count) != ChatFollow.Signature(thread, coachSent.Count)) await LoadThreadAsync();
        else
        {
            if (thread is { } same && (grantReads.Behind(same) || ApprovalCard.DraftsBehind(same, drafts))) await ReadApprovalsAsync(same, gen);
            if (gen == generation && mine == conversationGen && IsOpen) Follow();
        }
    }

    /// <summary>Whether a read of the chat goes to its end, or leaves its person where they read.</summary>
    readonly Tafs.Core.Coach.ChatEnd chatEnd = new();

    ChatPinner? pinner;

    /// <summary>Coach's pin (<see cref="ChatPinner"/>): its thread's scroll and panel, the scroll's 16 under it, only while it shows.</summary>
    ChatPinner Pinner => pinner ??= new ChatPinner(ThreadScroll, ThreadItems, 16, () => IsOpen && ThreadView.Visibility == Visibility.Visible);

    /// <summary>
    /// New conversation, as the iPad's ✎: an empty one, and the next message starts it. One that's already empty stays,
    /// with what's typed, and the one left keeps its own.
    /// </summary>
    void OnNewChat(object sender, RoutedEventArgs e)
    {
        StartNewConversation();
        CoachDraft.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// Coach with words in its box for the person to edit and send, nothing sent: in a new conversation, as the iPad's
    /// <c>handRecipeToCoach</c> (a job's Try it with Coach), or in the one shown, as its <c>startNextMove</c> (a brief's Start).
    /// </summary>
    public void Write(string words, bool newConversation)
    {
        Open();
        if (newConversation)
        {
            StartNewConversation();
            // Coach's id, so the new conversation and its box show, even when the panel hadn't read it yet.
            _ = LoadThreadAsync();
        }
        // With no words of its own to bring, what the person had written there stays.
        if (words.Length > 0) CoachDraft.Text = words;
        DispatcherQueue.TryEnqueue(() =>
        {
            CoachDraft.Focus(FocusState.Programmatic);
            CoachDraft.SelectionStart = CoachDraft.Text.Length;
        });
    }

    /// <summary>A new, empty conversation; one that's already empty stays, with what's typed.</summary>
    void StartNewConversation()
    {
        // A new conversation improves no taf, as the iPad's newSetupChat.
        improving = null;
        ShowImproving();
        var empty = conversation.Fresh && coachSent.Count == 0 && !coachSending;
        if (empty)
        {
            pinner?.Clear();
            OpenBox(ChatPlace.New);
        }
        else
        {
            ShowOther(CoachConversation.New);
            answered.Clear();
            notes.Clear();
            cards.Clear();
            ForgetReads();
            drafts.Clear();
            draftErrors.Clear();
            kindPicks.Clear();
            ShowConversation();
        }
    }

    /// <summary>
    /// Coach on one of its own chats, as the iPad's <c>finishSetup</c>: Finish setting up opens it where the setup stopped.
    /// Reading that chat is what makes the taf at tafs cloud; the next Home read lists it with the tafs.
    /// </summary>
    public void OpenOn(string chosenSession)
    {
        OpenChat(chosenSession);
        Open();
    }

    /// <summary>The chat open on screen: Coach open on a chat that has one; none otherwise (the iPad's coachChatOnScreen).</summary>
    public string? ChatOnScreen => IsOpen ? session : null;

    /// <summary>A chat that was set aside isn't shown any more: its next message would go on in an ended chat. A new one instead.</summary>
    public void Leave(IReadOnlySet<string> ended)
    {
        if (session is not { } shown || !ended.Contains(shown)) return;
        // What was written for it goes on in the new one.
        ChangeBoxes(() => boxes.Ended(Box));
        StartNewConversation();
    }

    /// <summary>How many tafs Home lists, as the window last read it: Coach's empty chat draws board 7 with none or one.</summary>
    public int TafCount { get; set; }

    /// <summary>A conversation from the list, reopened: shown alone, and messages go on in it, as the iPad's <c>openSetupChat</c>.</summary>
    void OpenChat(string chosenSession)
    {
        // A chat that was opened improves no taf: its messages are its own.
        improving = null;
        ShowImproving();
        ShowOther(CoachConversation.Of(chosenSession));
        ChatsView.Visibility = Visibility.Collapsed;
        ThreadItems.Children.Clear();
        ThreadView.Visibility = Visibility.Visible;
        _ = LoadThreadAsync();
    }

    /// <summary>
    /// Coach talking first, as the iPhone's <c>startCoachTalksFirst</c> from Send: Start's own call, which sends tafs cloud's
    /// one draft signed by the device key with no Windows Hello, then tafs cloud's read again for Coach's tools, whose box
    /// stays open while they're to give (<c>tools.talks_first</c>). Why it didn't start shows over the box.
    /// </summary>
    async Task<bool> TalkFirstAsync()
    {
        if (TalkFirst is not { } start || starting) return false;
        var gen = generation;
        (starting, chatError) = (true, null);
        ShowCoachSend();
        var result = await start();
        if (gen != generation) return false;
        // Coach has started, or not, whichever conversation is on screen by now.
        starting = false;
        ShowCoachSend();
        if (!result.Started || result.Coach is not { } started)
        {
            chatError = result.Why;
            ShowChatTools();
            // Not talks-first any more: nothing was signed; read again and draw what's there now.
            if (result.Outcome == StartOutcome.Changed) _ = LoadThreadAsync();
            return false;
        }
        (coach, begun, talksFirst) = (started, true, false);
        if (read is { } reader && await reader(CoachStart.SetupPath) is { Answer: { } setup } && gen == generation) ShowTools(setup);
        ShowChatTools();
        return gen == generation;
    }

    /// <summary>Enter sends; Shift+Enter is a new line, as a taf's chat.</summary>
    void OnCoachDraftKey(object sender, KeyRoutedEventArgs e)
    {
        // Enter sends; Shift+Enter is a new line (seen before the box takes the Enter).
        if (ChatViews.SendsOnEnter(e)) { e.Handled = true; OnCoachSend(sender, e); }
    }

    /// <summary>
    /// Send, as the iPad's <c>deliverSetupOnce</c> without a stream: checked first (nothing to send says nothing; too long
    /// says so), shown at once, then sent into the conversation shown, or a new one. The conversation it went into is the
    /// one shown from then on. Not taken, it stays in the thread as not sent, with why, Edit and Retry (<see cref="Unsent"/>).
    /// </summary>
    async void OnCoachSend(object sender, RoutedEventArgs e)
    {
        // With no internet, or behind a message that waits for it, this one waits too, with its files, up or not.
        var waits = Waits;
        // Send waits while a file is going up or couldn't; a message may be words, files, or both.
        if (Box.Files.HoldsSend && !waits) return;
        var (text, why) = TafChatSend.Check(App.Words, CoachDraft.Text, App.MessageLimit);
        if (text is null && CoachDraft.Text.Trim().Length == 0 && (waits ? Box.Files.All.Count : Box.Files.Ready.Count) > 0) (text, why) = ("", null);
        if (text is null)
        {
            chatError = why;
            ShowChatTools();
            return;
        }
        if (waits)
        {
            CoachDraft.Text = "";
            ChangeBoxes(() => Box.Wait(text, TafChatSend.NewMessageId()));
            ShowConversation();
            return;
        }
        // Coach still sending or working: held as its next message, shown faded, sent once it's done (the iPad's setupQueued).
        if ((coachSending || CoachBusy) && Box.Queued is null && Box.Files.Ready.Count == 0)
        {
            Box.Queued = text;
            CoachDraft.Text = "";
            ShowConversation();
            return;
        }
        // Out of the box at once, as it shows in the thread.
        CoachDraft.Text = "";
        await SendFromAsync(Box, text);
    }

    /// <summary>Sent from <paramref name="from"/>, and to the top; not tried at all, back in that box, on screen or not, and nothing pinned.</summary>
    async Task SendFromAsync(ChatBox from, string text)
    {
        Pinner.Next(text);
        // Edited and sent as it was, it's the message sent before, under its id.
        var files = from.Files.Ready;
        var before = from.Now.Before.Take(text, files);
        if (await SendCoachAsync(from, text, before) is not null) return;
        from.Now.Before.Keep(text, before, files);
        if (from.Now == Box) Pinner.Clear();
        GiveBack(from, text);
    }

    void GiveBack(ChatBox from, string words) => ChangeBoxes(() => from.GiveBack(words));

    /// <summary>
    /// A message to Coach, from the box it was written in: null when it wasn't tried (already sending, no Coach to send it to, or
    /// another conversation opened while Coach was starting); true once sent; false when tafs cloud didn't take it, and its
    /// conversation keeps it as not sent. tafs cloud's answer alone says which: the conversation on screen by then decides only
    /// what's drawn.
    /// </summary>
    /// <param name="messageId">The id it was sent under before (Retry); none for a new message, which gets its own.</param>
    async Task<bool?> SendCoachAsync(ChatBox from, string text, string? messageId = null)
    {
        if (coachSending) return null;
        // However it's sent (Send, an example, Retry, Try again): never without a file that's above the box.
        if (from.Files.HoldsSend)
        {
            chatError = App.Words.Get("chat.send_once_files_up");
            ShowChatTools();
            return null;
        }
        // Its files are the ones there at the tap, as its box is: one picked while Coach starts is the next message's.
        var files = from.Files.Ready;
        // Coach talking first: its agent alone is started now, with no Windows Hello, then the words go. Not started, they stay.
        if (coach is null && talksFirst && !await TalkFirstAsync()) return null;
        // Another conversation was opened meanwhile: the taf improved and the chat below are its own, so nothing goes.
        if (from.Now != Box) return null;
        if (coachSending || coach is not { } id || answer is not { } send) return null;
        var w = App.Words;
        var (gen, mine) = (generation, conversationGen);
        var pending = TafChatSend.Pending(text, thread?.Messages ?? [], DateTimeOffset.UtcNow);
        coachSent.Add(pending);
        // The box is the Send button's to clear: Retry leaves what's being typed there alone, as the iPad's submitSetup.
        (coachSending, chatError, coachStopped) = (true, null, false);
        boxes.Sending(from);
        // Out of the tray as it leaves; not taken, they're back.
        var going = from.Files.Take(files);
        coachTray?.Show(from.Now.Files);
        ShowConversation();
        // Improving a taf: its first message goes to that taf's improve route, as the iPad's; then Coach's as usual.
        var improves = improving;
        // Coach's messages carry their id; the improve route takes none, so a taf's first message to Coach goes without.
        var mid = improves is null ? messageId ?? TafChatSend.NewMessageId() : null;
        var (into, refused) = improves is { } taf ? await CoachSend.ImproveAsync(w, taf.Id, text, send, files)
            : await CoachSend.SendAsync(w, id, text, conversation, send, files, mid);
        var gone = refused is { Status: 0 } && !await Internet.SureAsync();
        // Signed out: its box is gone.
        if (gen != generation) return null;
        ChangeBoxes(() =>
        {
            if (refused is null)
            {
                boxes.Named(from, into!);
                return;
            }
            // The internet went while it was on its way: it waits for it, under the id it went under, since it may have landed.
            if (gone && mid is not null)
            {
                boxes.NotSent(from);
                from.Now.WaitAgain(text, mid, going);
                return;
            }
            from.Files.PutBack(going);
            boxes.NotSent(from);
            if (!refused.Consent) from.Now.Unsent.Add(UnsentMessage.After(text, refused, DateTimeOffset.UtcNow, mid, files));
        });
        if (mine != conversationGen)
        {
            // The person left, and may be back: what their conversation shows is read or drawn again.
            if (from.Now == Box)
            {
                if (refused is null) await LoadThreadAsync();
                else if (ChatsView.Visibility != Visibility.Visible) ShowConversation();
            }
            return refused is null ? true : refused.Consent ? null : false;
        }
        coachSending = false;
        if (refused is not null)
        {
            coachSent.Remove(pending);
            ShowConversation();
            // Refused for want of the AI-data consent: its screen says why, and the words go back in the box, as the iPad's.
            return refused.Consent ? null : false;
        }
        await ShowSentIntoAsync(into!);
        return true;
    }

    /// <summary>A message of the conversation shown went into tafs cloud's chat <paramref name="into"/>, a new one included (new_chat, or after a hand-over): it's the one shown from now on.</summary>
    async Task ShowSentIntoAsync(string into)
    {
        // A taf's first message to Coach went by its improve route: the next ones are Coach's as usual.
        if (improving is not null)
        {
            improving = null;
            ShowImproving();
        }
        if (into != session || conversation.Fresh)
        {
            conversationGen++;
            (conversation, session) = (CoachConversation.Of(into), into);
            // Another conversation: drawn as read.
            if (thread is not null && into != thread.Working && thread.Messages.All(m => m.Session != into)) drawnOrder = null;
        }
        await LoadThreadAsync();
    }

    /// <summary>The failed run whose Try again was pressed: pressed once, it sends once, and the button goes for that run.</summary>
    string? coachFailedRetried;

    /// <summary>
    /// Try again under a failed run's line (tafs cloud's <c>retry</c>), as Android's <c>retryFailed</c>: the person's words for
    /// that run go to Coach again as a new message, once; not tried, the words go back in the box, as any message's do.
    /// </summary>
    async void RetryCoachFailed(FailedRetry again)
    {
        if (coachFailedRetried == again.Run) return;
        coachFailedRetried = again.Run;
        await SendFromAsync(Box, again.Text);
    }

    bool coachStopping;
    /// <summary>The person stopped Coach's last run: "Stopped" under the thread until the next message goes.</summary>
    bool coachStopped;

    /// <summary>Stop, as the iPad's <c>stopSetup</c>: the run at work in Coach's conversation is cancelled; not taken, why.</summary>
    async void OnCoachStop(object sender, RoutedEventArgs e)
    {
        if (coachStopping || coach is not { } id || answer is not { } send || thread?.Working is not { } working) return;
        coachStopping = true;
        ShowChatTools();
        var gen = generation;
        var why = await TafChatSend.StopAsync(App.Words, id, working, send);
        // Reset first: a chat or account switch meanwhile must never leave Stop off for good.
        coachStopping = false;
        if (gen != generation) return;
        (coachStopped, chatError) = (why is null, why);
        await LoadThreadAsync();
        ShowConversation();
    }

    /// <summary>What's written now waits for the internet: there's none, or something written before it still waits. Only with a Coach to send it to.</summary>
    bool Waits => coach is not null && (!Internet.Here || Box.Waiting.Count > 0);

    /// <summary>The internet went or came back, or what waited here changed: drawn as it is now.</summary>
    void ShowInternet()
    {
        ChatViews.ShowNoInternet(CoachNoInternet, CoachNoInternetText, Box);
        ShowCoachSend();
        if (coach is not null && ThreadView.Visibility == Visibility.Visible) ShowConversation(toEnd: false);
    }

    /// <summary>What waited here went: Coach's answer is read as after any message.</summary>
    async void OnWaitingWent(ChatBox box)
    {
        if (box != Box || box.Place.Session is not { } into) return;
        ShowBox();
        await ShowSentIntoAsync(into);
    }

    /// <summary>Coach is at work on an answer (tafs cloud's <c>working</c>): a new message waits for it.</summary>
    bool CoachBusy => thread?.Working is not null;

    /// <summary>The queued message, as the iPad's <c>QueuedBubble</c>: the person's bubble faded, its line under it, and Don't send in its menu.</summary>
    StackPanel QueuedBubble(string text)
    {
        var w = App.Words;
        var bubble = ChatViews.OwnerBubble(text, Brush);
        bubble.Opacity = 0.6;
        var box = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0) };
        box.Children.Add(bubble);
        box.Children.Add(new TextBlock { Text = w.Get("chat.queued.sends_when_done", ("who", w.Get("chat.queued.this_answer"))), FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Right, Foreground = Brush("TafsDim") });
        var dontSend = new MenuFlyoutItem { Text = w.Get("chat.queued.dont_send") };
        dontSend.Click += (_, _) =>
        {
            // Back in the box, before what's been written since: taken back, never lost.
            Box.Queued = null;
            GiveBack(Box, text);
            ShowConversation();
        };
        box.ContextFlyout = new MenuFlyout { Items = { dontSend } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, "coach.queued");
        return box;
    }

    AttachTray? coachTray;

    /// <summary>Coach's tray, as a taf's chat: files declared for Coach's own taf.</summary>
    AttachTray CoachTray
    {
        get
        {
            if (coachTray is not null) return coachTray;
            coachTray = new AttachTray(CoachFileTray, CoachAttach, () => this, ShowCoachSend);
            coachTray.Show(Box.Files);
            return coachTray;
        }
    }

    async void OnCoachAttach(object sender, RoutedEventArgs e)
    {
        if (coach is { } id && answer is { } send) await CoachTray.PickAsync(id, send);
    }

    /// <summary>tafs cloud's jobs (<c>GET /v1/recipes/gallery</c>), for an empty conversation's list; none before they're read.</summary>
    public Tafs.Core.Home.Gallery? Recipes
    {
        get => recipes;
        set
        {
            recipes = value;
            if (IsOpen) Redraw();
        }
    }

    Tafs.Core.Home.Gallery? recipes;

    /// <summary>
    /// The jobs under "Ask Coach anything", as the iPad's <c>SetupChatView.starts</c>: each category's title in capitals, then
    /// each of its jobs, by what leads it (the problem it ends, else its title) over its line. Only a category with a job shows.
    /// </summary>
    void AddRecipes(StackPanel empty, Tafs.Core.Home.Gallery jobs)
    {
        var language = new System.Globalization.CultureInfo(App.Words.Language);
        foreach (var category in jobs.Categories)
        {
            var listed = jobs.Recipes.Where(r => r.Category == category.Id).ToList();
            if (listed.Count == 0) continue;
            var title = Words(category.Title.ToUpper(language), 12, "TafsDimText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            title.Margin = new Thickness(0, 10, 0, 0);
            AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
            empty.Children.Add(title);
            foreach (var job in listed)
            {
                var lines = new StackPanel { Spacing = 2 };
                var lead = Words(job.Lead, 15, "TafsInkText");
                lead.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                lines.Children.Add(lead);
                if (job.Line.Trim().Length > 0) lines.Children.Add(Words(job.Line, 13, "TafsSoftText"));
                var row = new Button
                {
                    Content = lines, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(14, 12, 14, 12), Background = Brush("TafsPanel"), BorderBrush = Brush("TafsLine"),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                };
                AutomationProperties.SetName(row, job.Line.Trim().Length > 0 ? $"{job.Lead}. {job.Line}" : job.Lead);
                row.Click += (_, _) =>
                {
                    CoachDraft.Text = job.Say;
                    CoachDraft.Focus(FocusState.Programmatic);
                    CoachDraft.SelectionStart = CoachDraft.Text.Length;
                };
                empty.Children.Add(row);
            }
        }
    }

    /// <summary>The taf on screen beside Coach (its tafs cloud id and name), for the start switch; none when no taf's page shows.</summary>
    public Func<(string Id, string Name)?>? TafOnScreen { get; set; }

    /// <summary>
    /// The start switch, as the iPad's <c>startSwitch</c> (kiff/tafs#138): New taf, or Improve the taf on screen (or the one being
    /// improved), the chosen one filled in Coach's colour. Only when there's a taf to choose.
    /// </summary>
    UIElement? StartSwitch()
    {
        var w = App.Words;
        var onScreen = TafOnScreen?.Invoke();
        if ((improving ?? onScreen) is not { } taf) return null;
        Button Choice(string title, bool chosen, Action act)
        {
            var b = new ChoiceButton
            {
                Content = new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                Chosen = chosen,
                Style = (Style)Application.Current.Resources["TafsQuietButton"], CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 8, 14, 8),
                Background = chosen ? Brush("TafsCoach") : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Foreground = chosen ? Brush("TafsOnFill") : Brush("TafsCoach"), IsEnabled = !coachSending,
            };
            AutomationProperties.SetName(b, title);
            b.Click += (_, _) => { if (!chosen) act(); };
            return b;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0, HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(Choice(w.Get("home.new_taf"), improving is null, () =>
        {
            improving = null;
            ShowImproving();
            OpenBox(ChatPlace.New);
            ShowConversation();
        }));
        row.Children.Add(Choice(w.Get("coach.improve_taf", ("taf", taf.Name)), improving is not null, () => Improve(taf.Id, taf.Name)));
        var box = new Border { Child = row, Padding = new Thickness(3), CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1),
            BorderBrush = Brush("TafsLine"), Background = Brush("TafsPanel"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetName(box, w.Get("coach.what_conversation_about"));
        return box;
    }

    /// <summary>One of the improve examples: its words go as the first message to the taf's improve route, as a click on the iPad's.</summary>
    Button ImproveExample(string words)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = words, FontSize = 15, TextWrapping = TextWrapping.Wrap },
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 12, 14, 12),
            Style = (Style)Application.Current.Resources["TafsQuietButton"], CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1),
            BorderBrush = Brush("TafsLine"), Background = Brush("TafsPanel"), IsEnabled = !coachSending,
        };
        AutomationProperties.SetName(b, words);
        b.Click += async (_, _) =>
        {
            Pinner.Next(words);
            if (await SendCoachAsync(Box, words) is null) Pinner.Clear();
        };
        return b;
    }

    /// <summary>The taf a new conversation improves, as the iPad's <c>setupImproving</c>: its id and name; none once its first message went.</summary>
    (string Id, string Name)? improving;

    /// <summary>
    /// Improve a taf with Coach, as the iPad's <c>improveTaf</c>: Coach opens on a new conversation about that taf, "Improve
    /// Refunds" over its box and the iPad's line under it; its first message goes to the taf's own improve route. A new
    /// conversation, or another taf's, ends it.
    /// </summary>
    public void Improve(string taf, string name)
    {
        Open();
        StartNewConversation();
        improving = (taf, name);
        OpenBox(ChatPlace.Improving(taf));
        _ = LoadThreadAsync();
        ShowImproving();
        DispatcherQueue.TryEnqueue(() => CoachDraft.Focus(FocusState.Programmatic));
    }

    void ShowImproving()
    {
        var w = App.Words;
        ImprovingNote.Visibility = improving is null ? Visibility.Collapsed : Visibility.Visible;
        if (improving is not { } taf) return;
        ImprovingTitle.Text = w.Get("coach.improve_taf", ("taf", taf.Name));
        ImprovingLine.Text = w.Get("coach.improve_line", ("name", taf.Name));
    }

    /// <summary>Retry, as the iPad's <c>retrySetup</c>: sent again once; not tried at all, it goes back in its place.</summary>
    async void RetryCoachUnsent(UnsentMessage m)
    {
        if (coachSending) return;
        var from = Box;
        (from.Unsent, var at) = Unsent.Take(from.Unsent, m.Id);
        // Under the id it was sent under: if the first send reached tafs cloud after all, it's that message, not a second.
        if (await SendCoachAsync(from, m.Text, m.IdWith(from.Files.Ready)) is null) from.Now.Unsent = Unsent.PutBack(from.Now.Unsent, m, at);
        if (from.Now == Box) ShowConversation();
    }

    /// <summary>Edit, as the iPad's <c>editUnsent</c>: out of the thread, its words in the box to change, before any typed there since.</summary>
    void EditCoachUnsent(UnsentMessage m)
    {
        Box.Unsent = Unsent.Take(Box.Unsent, m.Id).Left;
        GiveBack(Box, m.Text);
        Box.Before.Keep(m.Text, m.MessageId, m.Files);
        CoachDraft.Focus(FocusState.Programmatic);
        CoachDraft.SelectionStart = CoachDraft.Text.Length;
        ShowConversation(toEnd: false);
    }

    void DeleteCoachUnsent(UnsentMessage m)
    {
        Box.Unsent = Unsent.Take(Box.Unsent, m.Id).Left;
        ShowConversation(toEnd: false);
    }

    /// <summary>Previous conversations, as the iPad's ⋯ menu: newest first, then Archived.</summary>
    void OnPreviousChats(object sender, RoutedEventArgs e) => ShowPreviousChats();

    /// <summary>Previous conversations, from ⋯, or opened on it for a screenshot (<c>--page coach-chats</c>).</summary>
    internal void ShowPreviousChats()
    {
        // Asked before Coach's id is read: it opens once it is.
        previousAsked = coach is null;
        if (!previousAsked) _ = ShowChatsAsync(archived: false);
    }

    bool previousAsked;

    bool showingArchived;

    void OnChatsBack(object sender, RoutedEventArgs e)
    {
        if (showingArchived || watchDayShown is not null) { watchDayShown = null; _ = ShowChatsAsync(archived: false); return; }
        ChatsView.Visibility = Visibility.Collapsed;
        if (ShowsConversation(thread)) ShowConversation();
        else
        {
            ThreadView.Visibility = Visibility.Collapsed;
            Intro.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// The list, as the iPad's <c>SetupChatsList</c> (or <c>ArchivedSetupChats</c>): each conversation by what was asked first
    /// and when it was last updated, the one shown marked; a tap reopens it. Archive asks first ("Archive this
    /// conversation?"), and Put back returns one; either not taken says why at the top. Archived comes at the end.
    /// </summary>
    async Task ShowChatsAsync(bool archived, string? why = null)
    {
        if (coach is not { } id || read is not { } reader) return;
        var w = App.Words;
        var gen = generation;
        showingArchived = archived;
        ChatsTitle.Text = w.Get(archived ? "coach.chats.archived" : "coach.chats.previous");
        Intro.Visibility = Visibility.Collapsed;
        ThreadView.Visibility = Visibility.Collapsed;
        ChatsView.Visibility = Visibility.Visible;
        // Focus stays in the list as it's drawn again: on its Back.
        ChatsBack.Focus(FocusState.Programmatic);
        ChatsItems.Children.Clear();
        ChatsItems.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, Margin = new Thickness(0, 20, 0, 0) });
        var (rows, unread, deleteSaid) = await CoachChats.ReadAsync(w, archived ? CoachChats.ArchivedPath(id) : CoachChats.ListPath(id), reader);
        // Delete's words, kept from the last read that sent them, so its failed line is on hand when the network isn't.
        if (deleteSaid is not null) deleteWords = deleteSaid;
        if (gen != generation || showingArchived != archived || ChatsView.Visibility != Visibility.Visible) return;
        ChatsItems.Children.Clear();
        if ((why ?? unread) is { } said) ChatsItems.Children.Add(Words(said, 13, "TafsNoText"));
        foreach (var row in rows ?? [])
            ChatsItems.Children.Add(ChatRow(id, row, archived));
        if (rows is { Count: 0 })
            ChatsItems.Children.Add(Words(w.Get(archived ? "coach.chats.nothing_archived" : "coach.chats.none"), 14, "TafsDimText", HorizontalAlignment.Center));
        // From your watch (W11), between the chats and Archived, only when there are days.
        if (!archived) await AddWatchDaysAsync(gen);
        if (!archived)
        {
            var more = new Button
            {
                Content = w.Get("coach.chats.archived"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 12, 14, 12), Style = (Style)Application.Current.Resources["TafsQuietButton"],
            };
            more.Click += (_, _) => _ = ShowChatsAsync(archived: true);
            ChatsItems.Children.Add(new Border { Child = more, CornerRadius = new CornerRadius(12), Background = Brush("TafsPanel") });
        }
    }

    /// <summary>One conversation: its title (two lines at most) and when, a tap to open it, and Archive or Put back beside it.</summary>
    UIElement ChatRow(string id, CoachChatRow row, bool archived)
    {
        var w = App.Words;
        var words = new StackPanel { Spacing = 4 };
        var title = Words(row.Title, 15, "TafsInkText");
        title.MaxLines = 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(title);
        words.Children.Add(Words(CoachChats.When(w, row.Updated, TimeZoneInfo.Local), 12, "TafsDimText"));
        var open = new Button
        {
            Content = words, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 10, 8, 10), Style = (Style)Application.Current.Resources["TafsQuietButton"],
        };
        AutomationProperties.SetName(open, $"{row.Title}, {CoachChats.When(w, row.Updated, TimeZoneInfo.Local)}");
        open.Click += (_, _) => OpenChat(row.Session);
        var grid = new Grid
        {
            ColumnSpacing = 4, CornerRadius = new CornerRadius(12),
            Background = Brush(!archived && row.Session == session ? "TafsRaised" : "TafsPanel"),
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(open);
        if (answer is { } send)
        {
            var act = new Button
            {
                Content = w.Get(archived ? "coach.chats.put_back" : "coach.chats.archive"), FontSize = 13, Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("TafsSoft"), Style = (Style)Application.Current.Resources["TafsQuietButton"],
            };
            AutomationProperties.SetName(act, $"{act.Content}: {row.Title}");
            Grid.SetColumn(act, 1);
            act.Click += async (_, _) =>
            {
                if (!archived && !await ConfirmArchiveAsync()) return;
                act.IsEnabled = false;
                var gen = generation;
                var why = archived ? await CoachChats.PutBackAsync(w, id, row.Session, send) : await CoachChats.ArchiveAsync(w, id, row.Session, send);
                if (gen != generation) return;
                // The one shown, archived, gives way to a new conversation, as the iPad's.
                if (why is null && !archived && row.Session == session) ForgetShownConversation();
                await ShowChatsAsync(archived, why);
            };
            grid.Children.Add(act);
        }
        // Delete, only in tafs cloud's words: the item shows once a list read has sent them.
        if (Delete is { } delete && deleteWords is { } said)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var bin = new Button
            {
                Content = new FontIcon { Glyph = "E74D", FontSize = 14 }, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush("TafsSoft"), Style = (Style)Application.Current.Resources["TafsQuietButton"],
            };
            ToolTipService.SetToolTip(bin, said.Item);
            AutomationProperties.SetName(bin, $"{said.Item}: {row.Title}");
            AutomationProperties.SetAutomationId(bin, "chats.delete");
            Grid.SetColumn(bin, 2);
            bin.Click += async (_, _) =>
            {
                if (!await ConfirmDeleteAsync(said, row.Title)) return;
                bin.IsEnabled = false;
                var gen = generation;
                // Gone, the files opened from a chat and the last chat export go with it, as at sign-out.
                var done = await CoachChats.DeleteAsync(w, said, id, row.Session, delete,
                    [AttachTray.Folder, global::Tafs.Core.Account.ChatsExport.Folder]);
                if (gen != generation) return;
                if (done.Gone && row.Session == session) ForgetShownConversation();
                if (done.Gone) boxes.Deleted(row.Session);
                await ShowChatsAsync(archived, done.Why);
            };
            grid.Children.Add(bin);
        }
        return grid;
    }

    /// <summary>tafs cloud's Delete words, from the last list read that sent them; none until one does.</summary>
    ChatDeleteWords? deleteWords;

    /// <summary>
    /// How the panel deletes a conversation for good (<c>DELETE</c>, as the session): only for someone who may use Coach; none
    /// for the sample. Without it, or without tafs cloud's words, there's no Delete.
    /// </summary>
    public Func<string, Task<CloudRead>>? Delete { get; set; }

    /// <summary>The conversation shown, archived or deleted, gives way to a new one, as the iPad's.</summary>
    void ForgetShownConversation() => ShowOther(CoachConversation.New);

    /// <summary>
    /// Delete's question, by name, in tafs cloud's words: its title, the conversation's, what goes and what stays, then its
    /// button or Cancel. Nothing is deleted before this yes.
    /// </summary>
    async Task<bool> ConfirmDeleteAsync(ChatDeleteWords said, string title)
    {
        var body = new StackPanel { Spacing = 8 };
        var name = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        body.Children.Add(name);
        body.Children.Add(new TextBlock { Text = said.ConfirmBody, TextWrapping = TextWrapping.Wrap });
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = said.ConfirmTitle, Content = body,
            PrimaryButtonText = said.ConfirmButton, CloseButtonText = App.Words.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        return await ask.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>"Archive this conversation?", and what it does, as the iPad's confirmation: Archive or Cancel.</summary>
    async Task<bool> ConfirmArchiveAsync()
    {
        var w = App.Words;
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = w.Get("coach.chats.archive_title"),
            Content = new TextBlock { Text = w.Get("coach.chats.archive_body"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = w.Get("coach.chats.archive"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        return await ask.ShowAsync() == ContentDialogResult.Primary;
    }

    // The edge, dragged: as the iPad's handle, wider to the left, narrower to the right, closed well past a third.

    double? dragFrom;

    void OnHandlePressed(object sender, PointerRoutedEventArgs e)
    {
        if (running is not null) return;
        dragFrom = e.GetCurrentPoint(Over).Position.X;
        Handle.CapturePointer(e.Pointer);
        // Moving, its edge shows the shadow; where it comes to rest decides after.
        EdgeShadow.Visibility = Visibility.Visible;
        e.Handled = true;
    }

    void OnHandleMoved(object sender, PointerRoutedEventArgs e)
    {
        if (dragFrom is not { } from) return;
        PanelColumn.Width = new GridLength(CoachScreen.Dragging(Over.ActualWidth, chosen, e.GetCurrentPoint(Over).Position.X - from));
        e.Handled = true;
    }

    void OnHandleReleased(object sender, PointerRoutedEventArgs e)
    {
        if (dragFrom is not { } from) return;
        dragFrom = null;
        Handle.ReleasePointerCapture(e.Pointer);
        EndDrag(e.GetCurrentPoint(Over).Position.X - from);
        e.Handled = true;
    }

    void OnHandleLost(object sender, PointerRoutedEventArgs e)
    {
        if (dragFrom is null) return;
        dragFrom = null;
        Fit(Over.ActualWidth);
        ShowShadow();
    }

    void EndDrag(double dragged)
    {
        if (CoachScreen.Dragged(Over.ActualWidth, chosen, dragged) is not { } to)
        {
            // Past its narrowest: it closes, and opens again at the width it had.
            Close();
            return;
        }
        chosen = to;
        KeepWidth();
        Fit(Over.ActualWidth);
        ShowFull();
        ShowShadow();
    }

    /// <summary>From the keyboard: Left widens it and Right narrows it, a tenth of the window at a time, never closing it.</summary>
    void OnHandleKey(object sender, KeyRoutedEventArgs e)
    {
        var step = Over.ActualWidth / 10;
        var dragged = e.Key switch { Windows.System.VirtualKey.Left => -step, Windows.System.VirtualKey.Right => step, _ => 0 };
        if (dragged == 0) return;
        e.Handled = true;
        var to = CoachScreen.Dragged(Over.ActualWidth, chosen, dragged) ?? chosen with { Share = CoachScreen.Narrowest, Full = false };
        chosen = to;
        KeepWidth();
        Fit(Over.ActualWidth);
        ShowFull();
        ShowShadow();
    }

    void OnHandleEntered(object sender, PointerRoutedEventArgs e) =>
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);

    void OnHandleExited(object sender, PointerRoutedEventArgs e)
    {
        if (dragFrom is null) ProtectedCursor = null;
    }

    /// <summary>⤢'s icon and name, for the width shown.</summary>
    void ShowFull()
    {
        FullIcon.Glyph = chosen.Full ? "" : "";
        AutomationProperties.SetName(FullScreen, App.Words.Get(chosen.Full ? "coach.back_width" : "coach.full_screen"));
        ToolTipService.SetToolTip(FullScreen, App.Words.Get(chosen.Full ? "coach.back_width" : "coach.full_screen"));
    }

    /// <summary>The width kept for the next time, as the iPad's <c>@AppStorage</c>; a file that can't be written keeps it for now.</summary>
    void KeepWidth()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(WidthFile)!);
            File.WriteAllText(WidthFile, chosen.Kept());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
