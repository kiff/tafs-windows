using System.Globalization;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>Which of Talk's screens a page opens on, for a screenshot: the chat with Talk, consent A asked, or the call.</summary>
public enum TalkScreen { Chat, Consent, Call }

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
        TalkLayer.Visibility = Visibility.Collapsed;
        // Another taf's face starts at its own state, with no bounce carried over.
        TalkFace.Child = talkFace = null;
        CallFace.Child = callFace = null;
        runsSeen = new Dictionary<string, Tafs.Core.Taf.ResultState>();
    }

    /// <summary>The call's mascot, calling.</summary>
    MascotView? callFace;

    /// <summary>Talk's face, the taf's state as the mascot shows it, made for each opening.</summary>
    MascotView? talkFace;

    /// <summary>The chat's results as last drawn, by id: a run seen working or waiting that comes back done is a Success.</summary>
    IReadOnlyDictionary<string, Tafs.Core.Taf.ResultState> runsSeen = new Dictionary<string, Tafs.Core.Taf.ResultState>();

    /// <summary>Talk's face for the taf as tafs cloud names its state (the head's key), and only that, as the phones'.</summary>
    MascotState TafFace() => MascotMotion.TalkFace(opening?.Head.StateKey);

    /// <summary>
    /// The face: the taf's state, and Success, one bounce, when a result arrives while the chat is on screen (the phones' rule).
    /// One that came while it was unseen shows none.
    /// </summary>
    void ShowFace(bool drawn)
    {
        var results = chat?.Results ?? [];
        var arrived = MascotMotion.ResultArrived(runsSeen, results);
        runsSeen = results.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.Last().State);
        talkFace?.Hide(!drawn);
        if (!drawn) return;
        if (talkFace is null)
        {
            talkFace = new MascotView(MascotMotion.Timing.ButtonFacePt, MascotMotion.Timing.ButtonPt, TafFace())
            {
                InChat = true,
                AfterSuccess = TafFace,
                // Over the border's 1, so the 46 face sits in the middle of the whole 56.
                Margin = new Thickness(-1),
            };
            TalkFace.Child = talkFace;
            return;
        }
        if (arrived && talkFace.IsLoaded && IsLoaded) talkFace.Show(MascotState.Success);
        // While it bounces it stays Success; it shows the taf's state again itself.
        else if (talkFace.State != MascotState.Success) talkFace.Show(TafFace());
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
        var drawn = tab == TafTab.Chat && opening is { Talk: not null, InTrial: null }
            && VoiceAccount.Talkable(TafVoice.TalkDrawn(voice), voiceAccount);
        TalkLayer.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
        ChatPane.Margin = new Thickness(0, 0, 0, drawn ? 84 : 0);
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
        // Asked for at most VoiceStart.Within (15 s), as the iPhone's: a start over a line that dropped gives Talk back then,
        // with "unavailable", never the requests' 70 s.
        var path = VoiceStart.SessionPath(id);
        var startBody = VoiceStart.Body(CallLanguage(w.Language), Tafs.Core.Account.AccountTimeZone.ThisPc(TimeZoneInfo.Local));
        var (status, body) = await VoiceStart.AskWithinAsync(cancel => talk.Post(path, startBody, cancel));
        // An answer for a page since opened on another taf is dropped.
        if (!Here(mine)) return true;
        VoiceStart? start = null;
        if (status is >= 200 and <= 299)
            try { start = VoiceStart.Read(JsonDocument.Parse(body).RootElement.Clone()); }
            catch (JsonException) { }
        if (start is not null)
        {
            OpenCall(start);
            if (audio is not null) _ = RunCallAsync(talk, start, audio, call!);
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
        CallName.Text = opening?.Head.Name ?? "";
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
    }

    /// <summary>End call: the screen closes and the chat is where the call left it, its results there as cards.</summary>
    void OnEndCall(object sender, RoutedEventArgs e)
    {
        call?.EndHere("hangup");
        callHangup?.Cancel();
        CloseCall();
    }

    void CloseCall()
    {
        call = null;
        CallLayer.Visibility = Visibility.Collapsed;
        // Back in the chat at its newest, what the call said last in view, as Android and the iPhone land.
        landing.CallEnded();
        Unpin();
        if (tab == TafTab.Chat) _ = LoadChatAsync();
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
        using var hangup = new CancellationTokenSource();
        callHangup = hangup;
        var queue = DispatcherQueue;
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
                    h => queue.TryEnqueue(() => OnHeard(c, h)), hangup.Token, processed: VoiceAudio.Processed));
                if (why == "error") VoiceLink.Log(VoiceSocket.SocketFailedLine(0, true, dialled.ElapsedMilliseconds));
                if (why is not null) c.EndHere(why);
            }
        }
        finally
        {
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
        c.TakeText(text);
        if (FromRelay.Read(text) is FromRelay.Sent or FromRelay.Held && tab == TafTab.Chat) _ = LoadChatAsync();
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
