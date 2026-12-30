using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Coach;

namespace Tafs.App;

/// <summary>
/// A chat's pieces, drawn the same in Coach's thread and a taf's, as the iPad's <c>ChatBubble</c>, <c>WorkSummary</c>,
/// <c>RunLine</c>, <c>RefusedLines</c> and <c>AnsweredCardLine</c> are shared by <c>SetupChatView</c> and <c>TafChatView</c>.
/// Colours come from the view drawing them (<paramref name="brush"/>), in its own theme.
/// </summary>
static class ChatViews
{
    /// <summary>
    /// Whether a key in a message box sends it: Enter alone sends, as people expect from a chat; Shift+Enter is a new line.
    /// Read on <c>PreviewKeyDown</c>, before a box that accepts returns takes the Enter.
    /// </summary>
    public static bool SendsOnEnter(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e) =>
        e.Key == Windows.System.VirtualKey.Enter && !e.KeyStatus.IsMenuKeyDown
        && !Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    /// <summary>
    /// A theme brush in a view's theme: Theme.xaml's dictionaries are merged into the app's, so they're looked for there; a
    /// brush that's the same in both themes (the brand's gradient) is the app's own.
    /// </summary>
    public static Brush ThemeBrush(ElementTheme actual, string key)
    {
        var theme = actual == ElementTheme.Dark ? "Dark" : "Light";
        foreach (var merged in Application.Current.Resources.MergedDictionaries.Prepend(Application.Current.Resources))
            if (merged.ThemeDictionaries.TryGetValue(theme, out var found) && found is ResourceDictionary d && d.TryGetValue(key, out var brush)
                && brush is Brush b)
                return b;
        return (Brush)Application.Current.Resources[key];
    }

    /// <summary>The window's theme as it shows, the one chosen in tafs (Account › Appearance) else Windows': set by the window.</summary>
    public static ElementTheme WindowTheme { get; set; } = ElementTheme.Light;

    /// <summary>
    /// A theme brush in the window's theme, for what code draws: never <c>Application.Current.Resources</c>, which follows
    /// Windows' theme, not the one chosen in tafs.
    /// </summary>
    public static Brush Themed(string key) => ThemeBrush(WindowTheme, key);

    /// <summary>The person's words, on the right in a brand bubble, as the iPad's owner <c>ChatBubble</c>.</summary>
    public static Border OwnerBubble(string words, Func<string, Brush> brush) => new()
    {
        Background = brush("TafsBrand"), CornerRadius = new CornerRadius(18),
        Padding = new Thickness(14, 10, 14, 10), HorizontalAlignment = HorizontalAlignment.Right,
        Child = new TextBlock { Text = words, FontSize = 15, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
    };

    /// <summary>
    /// Over a call's turn, small and dim: "The voice · Said in a call" on the voice's, at its side; "Said in a call" on the
    /// person's, at theirs (<see cref="Tafs.Core.Taf.TafChat.Said"/>).
    /// </summary>
    public static TextBlock SaidMark(string? by, string mark, bool voice, Func<string, Brush> brush) => new()
    {
        Text = by is { } name ? $"{name} · {mark}" : mark, FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Foreground = brush("TafsDim"), HorizontalAlignment = voice ? HorizontalAlignment.Left : HorizontalAlignment.Right,
    };

    /// <summary>The voice's words in a call, full width as plain text: never Markdown, so nothing in them is a link.</summary>
    public static TextBlock VoiceWords(string words, Func<string, Brush> brush) => new()
    {
        Text = words, FontSize = 15, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = brush("TafsInk"),
    };

    /// <summary>The account's time zone as KIFF has it (Account › Time zone), given by the window; none until it's read.</summary>
    public static Func<string?>? AccountZone { get; set; }

    /// <summary>The zone a chat's days and times are in: the account's, else this PC's.</summary>
    public static TimeZoneInfo Zone => AccountZone?.Invoke() is { } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var z) ? z : TimeZoneInfo.Local;

    /// <summary>Whether this PC's clock reads 24 hours, as Windows' own setting says; 24 when it can't be read.</summary>
    public static bool TwentyFour
    {
        get
        {
            try { return Windows.System.UserProfile.GlobalizationPreferences.Clocks.FirstOrDefault() != "12HourClock"; }
            catch (Exception) { return true; }
        }
    }

    /// <summary>The header where a day starts (<see cref="ChatTime.Day"/>): Today, Yesterday, or the date, small and centred.</summary>
    public static TextBlock DayHeader(Tafs.Core.Words.WordBook w, DateTimeOffset at, Func<string, Brush> brush)
    {
        var day = new TextBlock { Text = ChatTime.Day(at, DateTimeOffset.Now, Zone, w), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = brush("TafsDim"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetHeadingLevel(day, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        return day;
    }

    /// <summary>The time under a message (<see cref="ChatTime.Time"/>): under the person's bubble on the right, under the words on the left.</summary>
    public static TextBlock SentTime(Tafs.Core.Words.WordBook w, DateTimeOffset at, bool own, Func<string, Brush> brush) => new()
    {
        Text = ChatTime.Time(at, Zone, w, TwentyFour), FontSize = 11, Foreground = brush("TafsDim"),
        HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left,
    };

    /// <summary>
    /// A run that ended without an answer, as Android's failed line: tafs cloud's words in red as the chat's last line, and
    /// Try again under it only when <paramref name="again"/> says so (<see cref="FailedRetry.Of"/>: tafs cloud's <c>retry</c>),
    /// in its words, else the app's Retry. Pressed, it goes at once, so a second click finds nothing.
    /// </summary>
    public static StackPanel FailedLine(Tafs.Core.Words.WordBook w, RunFailed failed, FailedRetry? again, Func<string, Brush> brush,
        Action<FailedRetry> retry)
    {
        var box = new StackPanel { Spacing = 6 };
        var words = new TextBlock { Text = failed.Words, FontSize = 13, Foreground = brush("TafsNo"), TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(words, "chat.failed");
        box.Children.Add(words);
        if (again is not null)
        {
            var button = new HyperlinkButton { Content = again.Label ?? w.Get("chat.retry"), FontSize = 14, Padding = new Thickness(0),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = brush("TafsInk") };
            AutomationProperties.SetAutomationId(button, "chat.failed.retry");
            button.Click += (_, _) => { box.Children.Remove(button); retry(again); };
            box.Children.Add(button);
        }
        return box;
    }

    /// <summary>
    /// How a silent run ended (<see cref="RunEnded"/>): tafs cloud's words as they are, the chat's last line, in the soft colour,
    /// as it isn't a failure. Selectable, with nothing to press.
    /// </summary>
    public static TextBlock EndedLine(string ended, Func<string, Brush> brush)
    {
        var words = new TextBlock { Text = ended, FontSize = 13, Foreground = brush("TafsSoftText"), TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(words, "chat.ended");
        return words;
    }

    /// <summary>A message a run hasn't read, on the right, with its line under it (<see cref="Tafs.Core.Taf.TafSteer.Rows"/>).</summary>
    public static StackPanel UnreadBubble(Tafs.Core.Taf.SteerRow row, Func<string, Brush> brush) => new()
    {
        Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0),
        Children = { OwnerBubble(row.Text, brush), CoachPanel.Words(row.Line, 12, row.Error ? "TafsNoText" : "TafsDimText", HorizontalAlignment.Right) },
    };

    /// <summary>
    /// Written with no internet: in the chat with a dashed edge, plainly not sent, with "Waiting to send" and Don't send under it.
    /// On its way (<paramref name="going"/>), "Sending…" alone: it can't be taken back then, so nothing offers to.
    /// </summary>
    public static StackPanel WaitingBubble(Tafs.Core.Words.WordBook w, Tafs.Core.Coach.WaitingMessage m, Func<string, Brush> brush, bool going, Action dontSend)
    {
        var said = new StackPanel { Spacing = 4, Margin = new Thickness(16, 10, 16, 10) };
        foreach (var file in m.Files) said.Children.Add(new TextBlock { Text = file.Name, FontSize = 14, Foreground = brush("TafsSoft"), TextTrimming = TextTrimming.CharacterEllipsis });
        if (m.Text.Length > 0) said.Children.Add(new TextBlock { Text = m.Text, FontSize = 16, Foreground = brush("TafsInk"), TextWrapping = TextWrapping.Wrap });
        var bubble = new Grid { HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 520 };
        bubble.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle { RadiusX = 18, RadiusY = 18, Stroke = brush("TafsDim"), StrokeThickness = 1, StrokeDashArray = [4, 3] });
        bubble.Children.Add(said);
        var state = w.Get(going ? "common.sending" : "chat.queued.waiting");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bubble, $"{m.Text}. {state}");
        var under = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        under.Children.Add(new TextBlock { Text = state, FontSize = 13, Foreground = brush("TafsDim"), VerticalAlignment = VerticalAlignment.Center });
        if (going) return new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0), Children = { bubble, under } };
        var dont = new HyperlinkButton { Content = w.Get("chat.queued.dont_send"), FontSize = 13, Padding = new Thickness(0), Foreground = brush("TafsInk"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        dont.Click += (_, _) => dontSend();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(dont, "waiting.dont-send");
        under.Children.Add(dont);
        return new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0), Children = { bubble, under } };
    }

    /// <summary>The line above a chat's box while there's no internet: what waits goes by itself, or that writing goes on.</summary>
    public static void ShowNoInternet(Border line, TextBlock text, Tafs.Core.Coach.ChatBox box)
    {
        line.Visibility = Internet.Here ? Visibility.Collapsed : Visibility.Visible;
        text.Text = App.Words.Get(box.Waiting.Count > 0 ? "chat.offline.waiting" : "chat.offline.line");
    }

    /// <summary>
    /// A message that wasn't taken, kept where it was written, as the iPad's <c>UnsentBubble</c>: the person's bubble faded,
    /// "Not sent · why" in red under it, then Edit (its words back in the box) and Retry (sent again once). Copy and Delete
    /// in its menu. Narrator reads it as one line, with Retry and Edit as its actions' buttons.
    /// </summary>
    public static StackPanel UnsentBubble(Tafs.Core.Words.WordBook w, Tafs.Core.Taf.UnsentMessage m, Func<string, Brush> brush, bool busy,
        Action retry, Action edit, Action delete, Action? resume = null)
    {
        var box = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0) };
        var bubble = OwnerBubble(m.Text, brush);
        bubble.Opacity = 0.6;
        box.Children.Add(bubble);
        var why = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        // A halt's refusal has the iPad's raised hand; any other, its error mark.
        why.Children.Add(new FontIcon { Glyph = resume is null ? "\uEA39" : "\uE768", FontSize = 13, Foreground = brush("TafsNo"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) });
        why.Children.Add(new TextBlock { Text = Tafs.Core.Taf.Unsent.Line(w, m), FontSize = 13, Foreground = brush("TafsNo"), TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Right, MaxWidth = 520 });
        box.Children.Add(why);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Right };
        var editButton = new HyperlinkButton { Content = w.Get("setup.edit"), FontSize = 14, Padding = new Thickness(0), Foreground = brush("TafsSoft") };
        editButton.Click += (_, _) => edit();
        var retryButton = new HyperlinkButton { Content = w.Get("chat.retry"), FontSize = 14, Padding = new Thickness(0), IsEnabled = !busy,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = brush("TafsInk") };
        retryButton.Click += (_, _) => retry();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(retryButton, "unsent.retry");
        if (resume is not null)
        {
            // Retry can't pass a halt: Resume opens the Halt screen, where resuming is the person's act behind Windows Hello.
            var resumeButton = new HyperlinkButton { Content = w.Get("taf.resume"), FontSize = 14, Padding = new Thickness(0),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = brush("TafsInk") };
            resumeButton.Click += (_, _) => resume();
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(resumeButton, "unsent.resume");
            retryButton.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
            retryButton.Foreground = brush("TafsSoft");
            actions.Children.Add(resumeButton);
        }
        else actions.Children.Add(editButton);
        actions.Children.Add(retryButton);
        box.Children.Add(actions);
        var menu = new MenuFlyout();
        var copy = new MenuFlyoutItem { Text = w.Get("common.copy") };
        copy.Click += (_, _) =>
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(m.Text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
        };
        var drop = new MenuFlyoutItem { Text = w.Get("chat.delete") };
        drop.Click += (_, _) => delete();
        menu.Items.Add(copy);
        menu.Items.Add(drop);
        box.ContextFlyout = menu;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bubble, $"{m.Text}. {Tafs.Core.Taf.Unsent.Line(w, m)}");
        return box;
    }

    /// <summary>A halted refusal's Resume: the window opens Halt's screen, for the taf by tafs cloud's id, or none for the account.</summary>
    public static event Action<string?, string>? ResumeChosen;

    public static void ChooseResume(string? taf, string name) => ResumeChosen?.Invoke(taf, name);

    /// <summary>
    /// A door's stamp, as the iPad's <c>DoorStamp</c>: mono 10 medium, two lines at most, blue, red when it wasn't sent back;
    /// over the person's side of the thread on the right, under the taf's answer on the left. Narrator reads it in lower case.
    /// </summary>
    public static TextBlock DoorStamp(ChatDoor door, bool fromOwner, Func<string, Brush> brush)
    {
        var text = door.Stamp(App.Words, fromOwner);
        var stamp = new TextBlock
        {
            Text = text, FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.Medium, FontFamily = Monospace.Face,
            MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = brush(door.NotSent ? "TafsNo" : "TafsBlue"),
            HorizontalAlignment = fromOwner ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            TextAlignment = fromOwner ? TextAlignment.Right : TextAlignment.Left,
        };
        AutomationProperties.SetName(stamp, text.ToLowerInvariant());
        return stamp;
    }

    /// <summary>
    /// The files sent with a message, as the iPad's <c>MessageFiles</c>: each its own row on the right, its kind's mark and its
    /// name in 14 medium, one line, on the panel colour with a line round it, corners of 12. Opening one full size comes with
    /// reading its bytes; until then each is its name.
    /// </summary>
    public static StackPanel MessageFiles(IReadOnlyList<ChatFile> files, Func<string, Brush> brush, Action<ChatFile>? open = null,
        PhotoChat? chat = null)
    {
        var column = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        // Its photos as pictures, where this chat can read them; any other file stays its icon and name.
        var photos = chat is null ? [] : files.Where(ChatPhotos.IsPhoto).ToList();
        if (chat is not null && photos.Count > 0) column.Children.Add(ChatPhotoViews.Pictures(photos, chat, brush));
        foreach (var file in files.Except(photos))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            // An image's mark, else a document's, as the iPad's FileIcon by media type.
            row.Children.Add(new FontIcon { Glyph = file.MediaType.StartsWith("image/", StringComparison.Ordinal) ? "\uEB9F" : "\uE8A5", FontSize = 16,
                Foreground = brush("TafsSoft") });
            row.Children.Add(new TextBlock { Text = App.Drawn(file.Name), TextReadingOrder = App.ReadingOrder(file.Name), FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Medium, MaxLines = 1,
                TextTrimming = TextTrimming.CharacterEllipsis, Foreground = brush("TafsInk"), VerticalAlignment = VerticalAlignment.Center });
            var chip = new Border
            {
                Child = row, Padding = new Thickness(6, 6, 12, 6), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
                Background = brush("TafsPanel"), BorderBrush = brush("TafsLine"), HorizontalAlignment = HorizontalAlignment.Right,
            };
            AutomationProperties.SetName(chip, file.Name);
            if (open is null)
            {
                column.Children.Add(chip);
                continue;
            }
            // A tap opens it again (the iPad's Quick Look); Narrator says Open.
            var button = new Button { Content = chip, Style = (Style)Application.Current.Resources["TafsBox"], HorizontalAlignment = HorizontalAlignment.Right,
                CornerRadius = new CornerRadius(12) };
            AutomationProperties.SetName(button, App.Words.Get("chat.file.open", ("name", file.Name)));
            var shown = file;
            button.Click += (_, _) => open(shown);
            column.Children.Add(button);
        }
        return column;
    }

    /// <summary>Under an answer written while a card waited, as the iPad's <c>AnsweredCardLine</c>: "Answered the card above".</summary>
    public static TextBlock AnsweredCardLine() =>
        CoachPanel.Words(App.Words.Get("chat.answered_card_above"), 12, "TafsDimText", HorizontalAlignment.Right);

    /// <summary>A run's start, as the iPad's kickoff line: "Run started 09:00 · …", centred, two lines at most.</summary>
    public static TextBlock Kickoff(ChatMessage m)
    {
        var line = CoachPanel.Words(App.Words.Get("chat.run_started_with", ("time", TimeZoneInfo.ConvertTime(m.At, TimeZoneInfo.Local).ToString("HH:mm",
            System.Globalization.CultureInfo.InvariantCulture)), ("text", m.Text)), 12, "TafsDimText", HorizontalAlignment.Center);
        line.MaxLines = 2;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        return line;
    }

    /// <summary>One of tafs cloud's lines about a run, as the iPad's <c>RunLine</c>: small and secondary, drawn as written.</summary>
    public static TextBlock RunLine(string text)
    {
        var line = CoachPanel.Words(text, 13, "TafsSoftText");
        line.IsTextSelectionEnabled = true;
        return line;
    }

    /// <summary>
    /// A refused connection's lines, as the iPad's <c>RefusedLines</c>: the step's in the failure colour, then why and what to
    /// do next, each as tafs cloud wrote it, never folded.
    /// </summary>
    public static StackPanel RefusedLines(IReadOnlyList<string> refused, Func<string, Brush> brush)
    {
        var lines = new StackPanel { Spacing = 2 };
        for (var i = 0; i < refused.Count; i++)
        {
            var line = CoachPanel.Words(refused[i], 13, "TafsSoftText");
            line.IsTextSelectionEnabled = true;
            if (i == 0)
            {
                line.Foreground = brush("TafsNo");
                line.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
            }
            lines.Children.Add(line);
        }
        AutomationProperties.SetName(lines, string.Join(" ", refused));
        return lines;
    }

    /// <summary>
    /// The work of an answer at work, as the iPad's <c>LiveWork</c>, the same in a taf's chat and Coach's: the live line on top with
    /// its spinner (tafs cloud's <c>state</c>, else the step at work, else "Thinking…"), the steps done so far under it. The model's
    /// thinking text is never drawn (<see cref="Tafs.Core.Taf.LiveAnswer"/> keeps none).
    /// </summary>
    public static StackPanel LiveWork(Tafs.Core.Taf.LiveAnswer answer, Func<string, Brush> brush)
    {
        var block = new StackPanel { Spacing = 6 };
        if (answer.Line(App.Words) is { } line)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new ProgressRing { IsActive = true, Width = 14, Height = 14 });
            // On the line itself: a panel has no automation peer, so a screen reader never hears what's set on one.
            var said = CoachPanel.Words(line, 13, "TafsSoftText");
            AutomationProperties.SetLiveSetting(said, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(said, "work-line");
            row.Children.Add(said);
            block.Children.Add(row);
        }
        // The steps done so far: tries of one step as one row, failures left out while it works.
        if (answer.DoneRows() is { Count: > 0 } rows) block.Children.Add(StepList(rows, brush));
        return block;
    }

    /// <summary>
    /// Steps done, as the iPad's <c>StepList</c>: each row's mark (a check, a failure, not made), its words without the trailing
    /// "…", and not made or the tries it took; under a line at its left. Under "Worked for", and under the live line while a taf works.
    /// </summary>
    public static StackPanel StepList(IReadOnlyList<WorkRow> rows, Func<string, Brush> brush)
    {
        var w = App.Words;
        var steps = new StackPanel { Spacing = 4, Padding = new Thickness(6, 0, 0, 0), Margin = new Thickness(4, 0, 0, 0),
            BorderThickness = new Thickness(1, 0, 0, 0), BorderBrush = brush("TafsLine") };
        foreach (var row in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(new FontIcon { Glyph = row.Status switch { StepStatus.Error => "", StepStatus.NotMade => "", _ => "" }, FontSize = 11, Width = 14,
                Foreground = brush(row.Status == StepStatus.Error ? "TafsNo" : "TafsDim") });
            line.Children.Add(CoachPanel.Words(WorkLog.Past(row.Words), 13, "TafsSoftText"));
            if (row.Status == StepStatus.NotMade) line.Children.Add(CoachPanel.Words(w.Get("chat.work.not_made_read_first"), 12, "TafsDimText"));
            else if (row.Tries > 1) line.Children.Add(CoachPanel.Words(w.Count("chat.work.tries", row.Tries), 12, "TafsDimText"));
            steps.Children.Add(line);
        }
        return steps;
    }

    /// <summary>
    /// A finished answer's work, folded, as the iPad's <c>WorkSummary</c>: "Worked for 12 s" and a chevron, which opens its
    /// steps, each with its mark, "2 tries" after a step tried again.
    /// </summary>
    public static StackPanel WorkSummary(IReadOnlyList<WorkRow> rows, int ms, Func<string, Brush> brush, Tafs.Core.Coach.OpenFolds folds, string fold)
    {
        var w = App.Words;
        var took = WorkLog.Duration(w, ms);
        // Closed, a chevron that points the reading way (left, right to left); open, one that points down. A glyph each, never
        // a turn: a turn in a right-to-left row would turn the mirrored chevron up.
        var chevron = new FontIcon { Glyph = "\uE76C", MirroredWhenRightToLeft = true, FontSize = 11, Foreground = brush("TafsDim") };
        var closed = chevron.Glyph;
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        label.Children.Add(CoachPanel.Words(w.Get("chat.work.worked_for", ("ms", took)), 13, "TafsDimText"));
        label.Children.Add(chevron);
        var toggle = new Button { Content = label, Style = (Style)Application.Current.Resources["TafsQuietButton"], Padding = new Thickness(0) };
        AutomationProperties.SetName(toggle, w.Count("chat.work.worked_for_steps", rows.Count, ("took", took)));
        var steps = StepList(rows, brush);
        void Stand(bool open)
        {
            steps.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Glyph = open ? "\uE70D" : closed;
            AutomationProperties.SetHelpText(toggle, w.Get(open ? "chat.work.hides_steps" : "chat.work.shows_steps"));
        }
        Stand(folds.IsOpen(fold));
        toggle.Click += (_, _) =>
        {
            folds.Set(fold, !folds.IsOpen(fold));
            Stand(folds.IsOpen(fold));
        };
        var summary = new StackPanel { Spacing = 6 };
        summary.Children.Add(toggle);
        summary.Children.Add(steps);
        return summary;
    }

    /// <summary>A fold of a chat's: it stands as its person left it, however often the chat is drawn again (<see cref="Tafs.Core.Coach.OpenFolds"/>).</summary>
    public static Expander Fold(Tafs.Core.Coach.OpenFolds folds, string fold, object header, UIElement content, HorizontalAlignment inside = HorizontalAlignment.Left)
    {
        // Set before it's heard: standing open again is nobody's press.
        var view = new Expander { Header = header, Content = content, IsExpanded = folds.IsOpen(fold), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = inside };
        view.Expanding += (_, _) => folds.Set(fold, true);
        view.Collapsed += (_, _) => folds.Set(fold, false);
        return view;
    }
}
