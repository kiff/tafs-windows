using System.Globalization;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>Which of Talk's screens a page opens on, for a screenshot: the chat with Talk, consent A asked, or the call.</summary>
public enum TalkScreen { Chat, Consent, Call, CallSmall, CallMuted }

/// <summary>
/// Talk, voice F (docs/voice.md, "A call"): the account's voice and consent A read (<c>GET /v1/me/voice</c>), and each post
/// (consent A's yes, a call asked for) answered with tafs cloud's status and body as they came. Live, a call carries audio
/// over the relay's socket; a screenshot's, from the contracts, opens its screen only. A call ended signed out signs out.
/// </summary>
public sealed record TafTalk(Func<string, Task<CloudRead>> Read, Func<string, string, CancellationToken, Task<(int Status, string Body)>> Post,
    TalkScreen Shows = TalkScreen.Chat, bool Live = false, Func<Task>? SignedOut = null);

public sealed partial class TafPage
{
    /// <summary>tafs cloud's per-taf flag, from the chat's last read.</summary>
    TafVoice? voice;

    /// <summary>The account's voice and consent A, read with the chat.</summary>
    VoiceAccount? voiceAccount;

    /// <summary>A tap on Talk being answered (consent A asked, or a call asked for): a second tap waits for it.</summary>
    bool talking;

    /// <summary>The call on screen, if any.</summary>
    Call? call;

    /// <summary>The person's microphone off (Mute on the call screen or its bar, one state): its frames go as silence, read by the call's link.</summary>
    volatile bool micMuted;

    /// <summary>When the call on screen began, for the call bar's time.</summary>
    DateTime callSince;

    /// <summary>The call bar's clock: its time and status redrawn each second while the bar shows.</summary>
    DispatcherTimer? callTick;

    /// <summary>The call bar's mascot, calling.</summary>
    MascotView? barFace;

    /// <summary>End call for the live call: hangup sent and its socket, microphone and speaker closed.</summary>
    CancellationTokenSource? callHangup;

    /// <summary>The page left (Back, or another page opened beside): its chat no longer on screen, as leaving the app.</summary>
    bool talkLeft;

    /// <summary>
    /// A tap's answers still count: the same opening, and its chat still on screen. A page left while a start is on its way
    /// opens nothing, no call screen, no relay, no microphone, as on the phones.
    /// </summary>
    bool Here(TafOpening mine) => opening == mine && !talkLeft;

    /// <summary>The page left: a start on its way opens nothing, a consent sheet is answered Not now, and an open call ends.</summary>
    void LeaveTalk()
    {
        talkLeft = true;
        consentAnswer?.TrySetResult(false);
        call?.EndHere("hangup");
        callHangup?.Cancel();
    }

    /// <summary>The account's voice asked for on this opening: read once, and again only when a refusal says it changed.</summary>
    bool voiceAsked;

    /// <summary>
    /// A page opened (on this taf or another): nothing of Talk carries over, the flag, the account's voice, a tap being
    /// answered, a sheet or a call.
    /// </summary>
    void ResetTalk()
    {
        voice = null;
        voiceAccount = null;
        voiceAsked = false;
        talking = false;
        callHangup?.Cancel();
        call = null;
        consentAnswer?.TrySetResult(false);
        consentAnswer = null;
        ConsentLayer.Visibility = Visibility.Collapsed;
        CallLayer.Visibility = Visibility.Collapsed;
        HideCallBar();
        micMuted = false;
        TalkLayer.Visibility = Visibility.Collapsed;
        // Another taf's faces are made afresh.
        TalkFace.Child = talkFace = null;
        CallFace.Child = callFace = null;
    }

    /// <summary>The call's mascot, calling.</summary>
    MascotView? callFace;

    /// <summary>Talk's face, the Calling mascot, made for each opening.</summary>
    MascotView? talkFace;

    /// <summary>
    /// The face: the Calling still, floating slowly, whatever the taf's state, with no rings and no bounce: what the design
    /// draws for the button, and nothing more.
    /// </summary>
    void ShowFace(bool drawn)
    {
        talkFace?.Hide(!drawn);
        if (!drawn || talkFace is not null) return;
        talkFace = new MascotView(MascotMotion.Timing.ButtonFacePt, MascotMotion.Timing.ButtonPt, MascotMotion.TalkButtonFace)
        {
            InChat = true,
            Rings = false,
            // Over the border's 1, so the 46 face sits in the middle of the whole 56.
            Margin = new Thickness(-1),
        };
        TalkFace.Child = talkFace;
    }

    /// <summary>The account's voice, read with the chat; a read that doesn't come draws no Talk.</summary>
    async Task LoadVoiceAsync()
    {
        if (voiceAsked || opening is not { Talk: { } talk } mine) return;
        voiceAsked = true;
        var read = await talk.Read(VoiceAccount.MeVoice);
        if (!Here(mine)) return;
        voiceAccount = read.Answer is { } answer ? VoiceAccount.Read(answer) : null;
        ShowTalk();
        // A screenshot of consent A or the call: as a tap on Talk.
        if (talk.Shows != TalkScreen.Chat && TalkLayer.Visibility == Visibility.Visible) OnTalk(TalkButton, new RoutedEventArgs());
    }

    /// <summary>
    /// Talk over the thread's foot, for a taf tafs cloud says can take a call, someone whose tap does something, and never a
    /// trial's chat; the thread keeps room under its last message for it.
    /// </summary>
    void ShowTalk()
    {
        var w = App.Words;
        // Never while a call is on, made small or not: the bar stands for it.
        var drawn = tab == TafTab.Chat && opening is { Talk: not null, InTrial: null } && call is null
            && VoiceAccount.Talkable(TafVoice.TalkDrawn(voice), voiceAccount);
        TalkLayer.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
        var room = drawn ? 84 : 0;
        if (ChatPane.Margin.Bottom != room)
        {
            // The room comes once the voice read is in, after the chat landed at its newest: a chat at its end goes back to
            // it once laid out, so its newest ends above Talk. A pinned message keeps its place.
            var atEnd = PageScroll.VerticalOffset >= PageScroll.ScrollableHeight - 24;
            ChatPane.Margin = new Thickness(0, 0, 0, room);
            if (drawn && atEnd && !Pinner.Holding) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () => PageScroll.ChangeView(null, PageScroll.ScrollableHeight, null, disableAnimation: true));
        }
        ShowFace(drawn);
        if (!drawn) return;
        TalkLabel.Text = w.Get("voice.bubble.talk");
        AutomationProperties.SetName(TalkButton, w.Get("voice.bubble.label", ("taf", opening!.Head.Name)));
        TalkButton.IsEnabled = !talking;
    }

    /// <summary>A tap on Talk, as the account says: consent A first where it isn't given for the version in force, else the call.</summary>
    async void OnTalk(object sender, RoutedEventArgs e)
    {
        if (talking || call is not null || voiceAccount?.OnTap() is not { } tap || tap is Tap.Nothing
            || opening is not { Talk: { } talk, CloudId: { } id } mine)
            return;
        talking = true;
        ShowTalk();
        // From the tap on, a lock, sleep or the window out of view is kept: a start that answers after it opens nothing (StartCallAsync).
        startLock = new Tafs.Core.Voice.StartLock();
        Microsoft.Win32.SystemEvents.SessionSwitch += OnStartSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnStartPowerModeChanged;
        MainWindow.HiddenChanged += OnStartWindowHidden;
        try
        {
            if (tap is Tap.Consent consent && !await AskConsentAsync(talk, consent.Words, mine)) return;
            // Live, the microphone first, before a call (and its minutes) is asked for: refused, or none, says so instead.
            VoiceAudio? audio = null;
            if (talk.Live)
            {
                (audio, var refused) = await VoiceAudio.OpenAsync();
                if (audio is null)
                {
                    if (!Here(mine)) return;
                    chatError = App.Words.Get(refused ? "voice.call.mic_refused" : "voice.call.unavailable");
                    ShowChat();
                    return;
                }
            }
            try
            {
                if (!Here(mine) || await StartCallAsync(talk, id, mine, audio) || !Here(mine)) return;
                // Refused because consent A no longer holds: asked again, once, with the words the refusal carried. Refused
                // again, or with no words to ask, it says so, and the account's voice is read afresh.
                if (voiceAccount?.OnTap() is Tap.Consent again)
                {
                    if (!await AskConsentAsync(talk, again.Words, mine) || !Here(mine) || await StartCallAsync(talk, id, mine, audio) || !Here(mine))
                        return;
                }
                chatError = App.Words.Get("voice.call.unavailable");
                ShowChat();
                voiceAccount = null;
                voiceAsked = false;
                _ = LoadVoiceAsync();
            }
            finally
            {
                // Kept by the call it opened; otherwise closed here.
                if (audio is not null && callAudio != audio) audio.Dispose();
            }
        }
        finally
        {
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnStartSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnStartPowerModeChanged;
            MainWindow.HiddenChanged -= OnStartWindowHidden;
            startLock = null;
            talking = false;
            if (Here(mine)) ShowTalk();
        }
    }

    /// <summary>
    /// Consent A as tafs cloud serves it, word for word: its title, its words, Allow and Not now. Allow posts the yes for its
    /// version and hash; words changed since (409 <c>consent_changed</c>) are shown again, as they now are.
    /// </summary>
    async Task<bool> AskConsentAsync(TafTalk talk, VoiceConsentWords words, TafOpening mine)
    {
        var w = App.Words;
        while (Here(mine))
        {
            if (!await ConsentAsync(words, asks: true) || !Here(mine)) return false;
            var (status, body) = await talk.Post(VoiceAccount.ConsentPath, words.Yes(), CancellationToken.None);
            if (!Here(mine)) return false;
            if (status is >= 200 and <= 299)
            {
                voiceAccount = voiceAccount is { } a ? a with { Consent = words.Version } : null;
                return voiceAccount is not null;
            }
            JsonElement answer = default;
            try { answer = JsonDocument.Parse(body).RootElement.Clone(); }
            catch (JsonException) { }
            if (answer.ValueKind == JsonValueKind.Object && VoiceAccount.ConsentChanged(answer) is { } now)
            {
                // Changed since it was read: the words now in force, asked again.
                words = now;
                voiceAccount = voiceAccount is { } changed ? changed with { VersionInForce = now.Version, Words = now } : null;
                continue;
            }
            chatError = Refused.Read(body, w) is Refused.Said said ? said.Line : w.Get("voice.call.unavailable");
            ShowChat();
            return false;
        }
        return false;
    }

    /// <summary>
    /// A call asked for, in the person's language (<c>POST /v1/tafs/{id}/voice/session</c>): its screen once tafs cloud gives
    /// one; any refusal but consent A's in tafs cloud's words under the thread. False only when refused for consent A, which
    /// is then no longer held.
    /// </summary>
    async Task<bool> StartCallAsync(TafTalk talk, string id, TafOpening mine, VoiceAudio? audio)
    {
        var w = App.Words;
        // Locked or asleep since the tap: nothing is asked of tafs cloud.
        if (startLock?.Locked == true) return true;
        // Asked for at most VoiceStart.Within (15 s), as the iPhone's: a start over a line that dropped gives Talk back then,
        // with "unavailable", never the requests' 70 s.
        var path = VoiceStart.SessionPath(id);
        var startBody = VoiceStart.Body(CallLanguage(w.Language), Tafs.Core.Account.AccountTimeZone.ThisPc(TimeZoneInfo.Local));
        var (status, body) = await VoiceStart.AskWithinAsync(cancel => talk.Post(path, startBody, cancel));
        // An answer for a page since opened on another taf is dropped.
        if (!Here(mine)) return true;
        // Locked or asleep while it was asked: the answer opens nothing, no call screen, no socket, and the microphone opened
        // for it is closed (OnTalk).
        if (startLock?.Locked == true) return true;
        VoiceStart? start = null;
        if (status is >= 200 and <= 299)
            try { start = VoiceStart.Read(JsonDocument.Parse(body).RootElement.Clone()); }
            catch (JsonException) { }
        if (start is not null)
        {
            OpenCall(start);
            // A screenshot of the call made small, muted or not: connected and listening, at the mockup's time, as no relay
            // answers a screenshot (else it reads Connecting… 0:00, and never Muted).
            if (talk.Shows is TalkScreen.CallSmall or TalkScreen.CallMuted)
            {
                call!.Take(new FromRelay.State(Doing.Listening));
                callSince = DateTime.UtcNow - TimeSpan.FromSeconds(talk.Shows == TalkScreen.CallMuted ? 58 : 42);
                if (talk.Shows == TalkScreen.CallMuted) SetMuted(true);
                MakeSmall();
            }
            if (audio is not null)
            {
                _ = RunCallAsync(talk, start, audio, call!);
                // A lock, sleep or the window out of view in OpenCall's pass, before the call's own listeners were on, was
                // still the start's: read once more now that RunCallAsync listens (it subscribes before its first await).
                if (startLock?.Locked == true || MainWindow.Hidden) EndCallForLock();
            }
            return true;
        }
        if (status is >= 200 and <= 299 || Refused.Read(body, w) is not { } refused)
            chatError = w.Get("voice.call.unavailable");
        else if (refused is Refused.Consent asked)
        {
            // Consent A no longer holds: asked again, with the words the refusal carried where it carried them.
            voiceAccount = voiceAccount is { } a
                ? a with { Consent = null, Words = asked.Words ?? a.Words, VersionInForce = asked.Words?.Version ?? a.VersionInForce } : null;
            return false;
        }
        else chatError = ((Refused.Said)refused).Line;
        ShowChat();
        return true;
    }

    /// <summary>The language a call is in: the app's, with the region Windows uses where it's the same language.</summary>
    static string CallLanguage(string app)
    {
        var ui = CultureInfo.CurrentUICulture.Name;
        return app.Contains('-') || !ui.StartsWith(app + "-", StringComparison.OrdinalIgnoreCase) ? app : ui;
    }

    /// <summary>The call's screen over the page: the taf's name, the status, and the soft lines its start gave.</summary>
    void OpenCall(VoiceStart start)
    {
        var w = App.Words;
        call = new Call();
        micMuted = false;
        callSince = DateTime.UtcNow;
        CallName.Text = opening?.Head.Name ?? "";
        // The chevron, only once its name is in the app's words: never a button with no name.
        var small = w.Has("voice.call.minimize") ? w.Get("voice.call.minimize") : "";
        CallSmall.Visibility = string.IsNullOrWhiteSpace(small) ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(CallSmall, small);
        ToolTipService.SetToolTip(CallSmall, string.IsNullOrWhiteSpace(small) ? null : small);
        // The mascot calling: the rings pulse while the call lasts.
        CallFace.Child = callFace = new MascotView(MascotMotion.Timing.CallDrawnPt, MascotMotion.Timing.CallFramePt, MascotState.Calling);
        CallSoft.Children.Clear();
        foreach (var line in new[] { w.Get("voice.call.line"), start.MinutesLine(w), start.LanguageLine })
            if (!string.IsNullOrWhiteSpace(line))
                CallSoft.Children.Add(new TextBlock { Text = line, FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                    Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xC9, 0xCE, 0xDE)) });
        // Underlined, as the mockup's link.
        CallAbout.Content = new TextBlock { Text = w.Get("voice.call.about"), TextDecorations = Windows.UI.Text.TextDecorations.Underline };
        AutomationProperties.SetName(CallAbout, w.Get("voice.call.about"));
        CallEnd.Content = w.Get("voice.call.end_call");
        AutomationProperties.SetName(CallEnd, w.Get("voice.call.end_call"));
        ShowCall();
        CallLayer.Visibility = Visibility.Visible;
        CallEnd.Focus(FocusState.Programmatic);
    }

    /// <summary>The call's status right under the face, the latest words under it, and a note the relay gave.</summary>
    void ShowCall()
    {
        if (call is null) return;
        var w = App.Words;
        CallStatus.Text = call.EndedLine(w) ?? call.Status(w);
        CallWords.Text = call.Words ?? "";
        CallWords.Visibility = string.IsNullOrEmpty(call.Words) ? Visibility.Collapsed : Visibility.Visible;
        CallNote.Text = call.Note ?? "";
        CallNote.Visibility = string.IsNullOrEmpty(call.Note) ? Visibility.Collapsed : Visibility.Visible;
        ShowCallControls();
        ShowCallBar();
    }

    /// <summary>The chevron: the call made small, a bar over the taf's chat, the chat read at its newest. The call goes on.</summary>
    void OnCallSmall(object sender, RoutedEventArgs e) => MakeSmall();

    void MakeSmall()
    {
        if (call is null) return;
        CallLayer.Visibility = Visibility.Collapsed;
        var w = App.Words;
        CallBarFace.Child = barFace = new MascotView(26, 30, MascotState.Calling);
        AutomationProperties.SetName(CallBarOpen, w.Get("voice.call.bar_label", ("taf", opening?.Head.Name ?? "")));
        CallBarEnd.Content = w.Get("voice.call.end_call");
        AutomationProperties.SetName(CallBarEnd, w.Get("voice.call.end_call"));
        CallBar.Visibility = Visibility.Visible;
        // The chat keeps room above for the bar, as it does below for Talk.
        PageScroll.Margin = new Thickness(0, 12 + 62, 0, 0);
        callTick ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        callTick.Tick -= OnCallTick;
        callTick.Tick += OnCallTick;
        callTick.Start();
        ShowCallBar();
        ShowTalk();
        landing.CallMadeSmall();
        if (tab == TafTab.Chat) _ = LoadChatAsync();
        CallBarOpen.Focus(FocusState.Programmatic);
    }

    void OnCallTick(object? sender, object e) => ShowCallBar();

    /// <summary>The bar's status (Muted while the microphone is off, or why it ended), its time, and Mute as it stands.</summary>
    void ShowCallBar()
    {
        if (call is null || CallBar.Visibility != Visibility.Visible) return;
        var w = App.Words;
        CallBarStatus.Text = call.EndedLine(w) ?? call.Status(w);
        CallBarTime.Text = VoiceSocket.CallTime(DateTime.UtcNow - callSince);
        var name = w.Get(call.Muted ? "voice.call.unmute" : "voice.call.mute");
        AutomationProperties.SetName(CallMute, name);
        ToolTipService.SetToolTip(CallMute, name);
        // Off: the microphone struck through, on a light pill, as the mockup's.
        CallMuteIcon.Glyph = call.Muted ? "\uEC54" : "\uE720";
        CallMute.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(call.Muted
            ? Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xE9, 0xEC, 0xF3) : Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x2A, 0x2E, 0x3A));
        CallMute.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(call.Muted
            ? Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x11, 0x13, 0x1A) : Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xE9, 0xEC, 0xF3));
    }

    /// <summary>A tap on the bar: the call's full screen again.</summary>
    void OnCallBarOpen(object sender, RoutedEventArgs e)
    {
        if (call is null) return;
        HideCallBar();
        CallLayer.Visibility = Visibility.Visible;
        ShowCall();
        CallEnd.Focus(FocusState.Programmatic);
    }

    /// <summary>Mute or Unmute: the microphone's frames go as silence until Unmute, and the relay is told.</summary>
    void OnCallMute(object sender, RoutedEventArgs e) => SetMuted(!micMuted);

    void SetMuted(bool muted)
    {
        if (call is null) return;
        micMuted = muted;
        call.Muted = muted;
        ShowCall();
    }

    void HideCallBar()
    {
        callTick?.Stop();
        CallBar.Visibility = Visibility.Collapsed;
        CallBarFace.Child = barFace = null;
        PageScroll.Margin = new Thickness(0, 12, 0, 0);
    }

    /// <summary>End call: the screen closes and the chat is where the call left it, its results there as cards.</summary>
    void OnEndCall(object sender, RoutedEventArgs e)
    {
        call?.EndHere("hangup");
        callHangup?.Cancel();
        CloseCall();
    }

    /// <summary>
    /// The screen locked, or this session left the screen, while a call is on (<see cref="Tafs.Core.Voice.CallLock"/>):
    /// it ends as End call ends it, hangup sent and the screen gone, so a locked computer never keeps listening.
    /// </summary>
    void OnSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (!Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.SessionChange)(int)e.Reason)) return;
        // Windows raises it on a thread of its own: the call is ended on the page's.
        DispatcherQueue.TryEnqueue(EndCallForLock);
    }

    /// <summary>The computer going to sleep while a call is on ends it the same way, as on the Mac.</summary>
    void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (!Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.PowerChange)(int)e.Mode)) return;
        DispatcherQueue.TryEnqueue(EndCallForLock);
    }

    /// <summary>The window minimised or hidden while a call is on ends it the same way, as on the Mac.</summary>
    void OnWindowHidden()
    {
        if (!MainWindow.Hidden) return;
        DispatcherQueue.TryEnqueue(EndCallForLock);
    }

    /// <summary>As End call: the call ended here, the hangup sent (no frame after it), the screen gone.</summary>
    void EndCallForLock()
    {
        if (call is not { } c || c.Ended is not null) return;
        c.EndHere("hangup");
        callHangup?.Cancel();
        CloseCall();
    }

    /// <summary>A lock or sleep heard while a tap on Talk is starting a call: its answer then opens nothing.</summary>
    Tafs.Core.Voice.StartLock? startLock;

    void OnStartSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        startLock?.Heard((Tafs.Core.Voice.SessionChange)(int)e.Reason);
    }

    void OnStartPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        startLock?.Heard((Tafs.Core.Voice.PowerChange)(int)e.Mode);
    }

    void OnStartWindowHidden()
    {
        if (MainWindow.Hidden) startLock?.HeardOutOfView();
    }

    void CloseCall()
    {
        call = null;
        micMuted = false;
        CallLayer.Visibility = Visibility.Collapsed;
        HideCallBar();
        // Back in the chat at its newest, what the call said last in view, as Android and the iPhone land.
        landing.CallEnded();
        Unpin();
        if (tab == TafTab.Chat) _ = LoadChatAsync();
        ShowTalk();
    }

    /// <summary>Where the chat lands once a call ends: at its newest, once.</summary>
    readonly Tafs.Core.Taf.CallLanding landing = new();

    /// <summary>The live call's microphone and speaker, while it lasts.</summary>
    VoiceAudio? callAudio;

    /// <summary>
    /// The live call, until it ends: the relay's socket opened, then its messages shown as they come (what went to the taf, or
    /// waits, read into the thread under it). Ended, why stays on screen a moment, then the chat; consent A ended asks it
    /// again at the next tap; signed out signs out.
    /// </summary>
    async Task RunCallAsync(TafTalk talk, VoiceStart start, VoiceAudio audio, Call c)
    {
        callAudio = audio;
        WatchOutputs(audio);
        ShowCallControls();
        using var hangup = new CancellationTokenSource();
        callHangup = hangup;
        var queue = DispatcherQueue;
        // While it lasts, a lock, sleep or the window out of view ends it (OnSessionSwitch, OnPowerModeChanged, OnWindowHidden).
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
        MainWindow.HiddenChanged += OnWindowHidden;
        try
        {
            // The call stays on connecting while the socket opens, through a redial too; End call stops it.
            var dialled = System.Diagnostics.Stopwatch.StartNew();
            using var socket = await VoiceLink.ConnectAsync(start, hangup.Token);
            if (socket is null) c.EndHere("error");
            else
            {
                // The microphone opens for communications, so Windows processes the voice (VoiceAudio): processed is 1.
                var why = await Task.Run(() => VoiceLink.RunAsync(socket, start, audio.Mic, audio.Play, audio.Flush,
                    h => queue.TryEnqueue(() => OnHeard(c, h)), hangup.Token, processed: VoiceAudio.Processed, muted: () => micMuted));
                if (why == "error") VoiceLink.Log(VoiceSocket.SocketFailedLine(0, true, dialled.ElapsedMilliseconds));
                if (why is not null) c.EndHere(why);
            }
        }
        finally
        {
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            MainWindow.HiddenChanged -= OnWindowHidden;
            StopWatchingOutputs(audio);
            callAudio = null;
            callHangup = null;
            audio.Dispose();
        }
        // Messages still queued for the screen come first.
        await Task.Yield();
        if (call == c) ShowCall();
        switch (c.After)
        {
            case After.SignOut when talk.SignedOut is { } signedOut:
                await signedOut();
                return;
            case After.AskConsent when call == c:
                // Read afresh when the chat comes back: the next tap asks consent A as it now stands.
                voiceAccount = null;
                voiceAsked = false;
                break;
        }
        if (call != c) return;
        await Task.Delay(TimeSpan.FromSeconds(3));
        if (call == c) CloseCall();
    }

    /// <summary>A message of the relay's on the call's screen; what went to the taf, or waits, read into the thread.</summary>
    void OnHeard(Call c, Heard heard)
    {
        if (call != c) return;
        // How loud the voice is sets the rings' pace, in the file's three steps.
        if (heard is Heard.Level { Loud: var loud })
        {
            callFace?.SetVoiceLevel(loud);
            return;
        }
        if (heard is not Heard.Text { Message: var text }) return;
        var before = c.Doing;
        c.TakeText(text);
        // What went to the taf, or waits, and each turn as it ends (the call's turns in the chat under the bar).
        if ((FromRelay.Read(text) is FromRelay.Sent or FromRelay.Held || Call.TurnEnded(before, c.Doing)) && tab == TafTab.Chat)
            _ = LoadChatAsync();
        ShowCall();
    }

    /// <summary>About voice: consent A's words, to read again during the call.</summary>
    async void OnCallAbout(object sender, RoutedEventArgs e)
    {
        if (voiceAccount?.Words is { } words) await ConsentAsync(words, asks: false);
    }

    /// <summary>Consent A's sheet being answered: Allow is true; Not now, Close, Escape or a tap beside it, false.</summary>
    TaskCompletionSource<bool>? consentAnswer;

    /// <summary>
    /// Consent A's sheet, word for word: its body as served, Allow and Not now to answer (asks), else only Close to read
    /// it again. Answered when the person chooses.
    /// </summary>
    Task<bool> ConsentAsync(VoiceConsentWords words, bool asks)
    {
        consentAnswer?.TrySetResult(false);
        consentAnswer = new TaskCompletionSource<bool>();
        ConsentTitle.Text = words.Title;
        // Its body exactly as served and hashed, its line breaks and blank lines kept.
        ConsentBody.Children.Clear();
        ConsentBody.Children.Add(new TextBlock { Text = words.Body, TextWrapping = TextWrapping.Wrap, FontSize = 14,
            Foreground = ChatViews.ThemeBrush(ActualTheme, "TafsSoft") });
        ConsentAllow.Content = words.Allow;
        ConsentAllow.Visibility = asks ? Visibility.Visible : Visibility.Collapsed;
        ConsentNotNow.Content = asks ? words.NotNow : App.Words.Get("common.close");
        ConsentLayer.Visibility = Visibility.Visible;
        (asks ? ConsentAllow : ConsentNotNow).Focus(FocusState.Programmatic);
        return consentAnswer.Task;
    }

    void ConsentAnswered(bool allow)
    {
        ConsentLayer.Visibility = Visibility.Collapsed;
        consentAnswer?.TrySetResult(allow);
        consentAnswer = null;
        if (call is not null) CallEnd.Focus(FocusState.Programmatic);
    }

    void OnConsentAllow(object sender, RoutedEventArgs e) => ConsentAnswered(true);

    void OnConsentNotNow(object sender, RoutedEventArgs e) => ConsentAnswered(false);

    void OnConsentScrim(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) => ConsentAnswered(false);

    void OnConsentKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape) return;
        e.Handled = true;
        ConsentAnswered(false);
    }
}
