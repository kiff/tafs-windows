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
public sealed record TafTalk(Func<string, Task<CloudRead>> Read, Func<string, string, Task<(int Status, string Body)>> Post,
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

    /// <summary>The account's voice, read with the chat; a read that doesn't come draws no Talk.</summary>
    async Task LoadVoiceAsync()
    {
        if (opening is not { Talk: { } talk } mine) return;
        var read = await talk.Read(VoiceAccount.MeVoice);
        if (opening != mine) return;
        voiceAccount = read.Answer is { } answer ? VoiceAccount.Read(answer) : null;
        ShowTalk();
        // A screenshot of consent A or the call: as a tap on Talk.
        if (talk.Shows != TalkScreen.Chat && TalkButton.Visibility == Visibility.Visible) OnTalk(TalkButton, new RoutedEventArgs());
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
        if (!drawn) return;
        TalkLabel.Text = w.Get("voice.bubble.talk");
        AutomationProperties.SetName(TalkButton, w.Get("voice.bubble.label", ("taf", opening!.Head.Name)));
        TalkButton.IsEnabled = !talking;
    }

    /// <summary>A tap on Talk, as the account says: consent A first where it isn't given for the version in force, else the call.</summary>
    async void OnTalk(object sender, RoutedEventArgs e)
    {
        if (talking || call is not null || voiceAccount?.OnTap() is not { } tap || opening is not { Talk: { } talk, CloudId: { } id } mine) return;
        talking = true;
        ShowTalk();
        try
        {
            if (tap is Tap.Consent consent && !await AskConsentAsync(talk, consent.Words)) return;
            // Live, the microphone first, before a call (and its minutes) is asked for: refused, or none, says so instead.
            VoiceAudio? audio = null;
            if (talk.Live)
            {
                (audio, var refused) = await VoiceAudio.OpenAsync();
                if (audio is null)
                {
                    chatError = App.Words.Get(refused ? "voice.call.mic_refused" : "voice.call.unavailable");
                    if (opening == mine) ShowChat();
                    return;
                }
            }
            try
            {
                // A start refused because consent A no longer holds asks it again, once, with the words the refusal carried.
                if (opening == mine && !await StartCallAsync(talk, id, audio) && opening == mine && voiceAccount?.OnTap() is Tap.Consent again
                    && await AskConsentAsync(talk, again.Words) && opening == mine)
                    await StartCallAsync(talk, id, audio);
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
            if (opening == mine) ShowTalk();
        }
    }

    /// <summary>
    /// Consent A as tafs cloud serves it, word for word: its title, its words, Allow and Not now. Allow posts the yes for its
    /// version and hash; words changed since (409 <c>consent_changed</c>) are shown again, as they now are.
    /// </summary>
    async Task<bool> AskConsentAsync(TafTalk talk, VoiceConsentWords words)
    {
        var w = App.Words;
        while (opening is not null)
        {
            if (!await ConsentAsync(words, asks: true)) return false;
            var (status, body) = await talk.Post(VoiceAccount.ConsentPath, words.Yes());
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
    async Task<bool> StartCallAsync(TafTalk talk, string id, VoiceAudio? audio)
    {
        var w = App.Words;
        var (status, body) = await talk.Post(VoiceStart.SessionPath(id), VoiceStart.Body(CallLanguage(w.Language)));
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
            voiceAccount = voiceAccount is { } a ? a with { Consent = null, Words = asked.Words ?? a.Words } : null;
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
        if (tab == TafTab.Chat) _ = LoadChatAsync();
    }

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
            using var socket = await VoiceLink.ConnectAsync(start);
            if (socket is null) c.EndHere("error");
            else
            {
                var why = await Task.Run(() => VoiceLink.RunAsync(socket, start, audio.Mic, audio.Play, audio.Flush,
                    h => queue.TryEnqueue(() => OnHeard(c, h)), hangup.Token));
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
            case After.AskConsent:
                voiceAccount = voiceAccount is { } a ? a with { Consent = null } : null;
                _ = LoadVoiceAsync();
                break;
        }
        if (call != c) return;
        await Task.Delay(TimeSpan.FromSeconds(3));
        if (call == c) CloseCall();
    }

    /// <summary>A message of the relay's on the call's screen; what went to the taf, or waits, read into the thread.</summary>
    void OnHeard(Call c, Heard heard)
    {
        if (call != c || heard is not Heard.Text { Message: var text }) return;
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
    /// Consent A's sheet, word for word: its body by paragraph, Allow and Not now to answer (asks), else only Close to read
    /// it again. Answered when the person chooses.
    /// </summary>
    Task<bool> ConsentAsync(VoiceConsentWords words, bool asks)
    {
        consentAnswer?.TrySetResult(false);
        consentAnswer = new TaskCompletionSource<bool>();
        ConsentTitle.Text = words.Title;
        ConsentBody.Children.Clear();
        foreach (var paragraph in words.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            ConsentBody.Children.Add(new TextBlock { Text = paragraph, TextWrapping = TextWrapping.Wrap, FontSize = 14,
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
