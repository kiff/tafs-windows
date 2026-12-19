using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Voice;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Voice;

[Part("record")]
public class VoiceTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static JsonNode Contract() => JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("voice-call.json")).GetRawText())!;

    static JsonElement El(JsonNode? n) => JsonDocument.Parse(n?.ToJsonString() ?? "null").RootElement.Clone();

    static VoiceAccount? Account(JsonNode n) => VoiceAccount.Read(El(n));

    static VoiceStart? Start(JsonNode n) => VoiceStart.Read(El(n));

    [Fact]
    public void TheContractsWordsHashAsTafsCloudHashesThem()
    {
        var a = Contract();
        var read = Account(a["consent_read"]!)!;
        var words = read.Words ?? throw new Xunit.Sdk.XunitException("not drawable");
        Assert.Equal((string?)a["consent_read"]!["words"]!["sha256"], words.Hash());
        Assert.True(read.On);
        Assert.Null(read.Consent);
        Assert.False(read.Consented);
        Assert.Equal(new Tap.Consent(words), read.OnTap());
        var yes = JsonNode.Parse(words.Yes())!;
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["version"] = words.Version, ["sha256"] = words.Sha256 }, yes));
        var given = Account(a["consent_given"]!)!;
        Assert.True(given.Consented);
        Assert.IsType<Tap.Start>(given.OnTap());
        Assert.True(VoiceAccount.Talkable(true, read) && VoiceAccount.Talkable(true, given));
        Assert.False(VoiceAccount.Talkable(false, given));
        Assert.False(VoiceAccount.Talkable(true, null));
    }

    [Theory]
    [InlineData("title", "\"Talk to your taf\"")]
    [InlineData("body", "\"Your voice stays here.\"")]
    [InlineData("allow", "\"Allow\"")]
    [InlineData("not_now", "\"\"")]
    [InlineData("sha256", "\"0000000000000000000000000000000000000000000000000000000000000000\"")]
    [InlineData("allow", "null")]
    public void WordsAreDrawnOnlyWhole(string key, string to)
    {
        var v = Contract()["consent_read"]!.DeepClone();
        v["words"]![key] = JsonNode.Parse(to);
        var read = Account(v) ?? throw new Xunit.Sdk.XunitException("the read stands without its words");
        Assert.Null(read.Words);
        Assert.IsType<Tap.Nothing>(read.OnTap());
        Assert.False(VoiceAccount.Talkable(true, read));
    }

    [Fact]
    public void AYesThatStandsNeedsNoWords()
    {
        var v = Contract()["consent_given"]!.DeepClone();
        v["words"] = null;
        Assert.IsType<Tap.Start>(Account(v)!.OnTap());
    }

    [Fact]
    public void CallsOffOrAnOldYesNeverStart()
    {
        var a = Contract();
        var off = a["consent_given"]!.DeepClone();
        off["on"] = false;
        Assert.IsType<Tap.Nothing>(Account(off)!.OnTap());
        // A yes to an earlier version asks again, with the words in force.
        var old = a["consent_given"]!.DeepClone();
        old["consent"]!["version"] = "2026-12-05.2";
        var oldRead = Account(old)!;
        Assert.False(oldRead.Consented);
        Assert.IsType<Tap.Consent>(oldRead.OnTap());
        // Words of another version than the one in force are never asked.
        var other = a["consent_read"]!.DeepClone();
        other["version_in_force"] = "2026-12-07";
        Assert.IsType<Tap.Nothing>(Account(other)!.OnTap());
    }

    [Theory]
    [InlineData("on", "\"true\"")]
    [InlineData("on", "null")]
    [InlineData("version_in_force", "null")]
    [InlineData("consent", "\"2026-12-06\"")]
    public void TheReadIsStrictWhereItDecides(string key, string to)
    {
        var v = Contract()["consent_given"]!.DeepClone();
        v[key] = JsonNode.Parse(to);
        Assert.Null(Account(v));
        Assert.Null(VoiceAccount.Read(El(new JsonArray())));
    }

    [Fact]
    public void AChangedConsentShowsTheWordsInForce()
    {
        var words = Contract()["consent_read"]!["words"]!.DeepClone();
        var body = new JsonObject { ["code"] = "consent_changed", ["message"] = "read them again", ["words"] = words };
        Assert.True(VoiceAccount.ConsentChanged(El(body))!.Drawable);
        Assert.Null(VoiceAccount.ConsentChanged(El(new JsonObject { ["code"] = "consent_changed" })));
        Assert.Null(VoiceAccount.ConsentChanged(El(new JsonObject { ["code"] = "consent_a", ["words"] = words.DeepClone() })));
    }

    [Fact]
    public void TheTafsFlagIsReadLenientlyAndOnlyAvailableDrawsTalk()
    {
        Assert.True(TafVoice.TalkDrawn(TafVoice.Read(El(JsonNode.Parse("""{"messages":[],"voice":{"available":true}}""")))));
        var off = TafVoice.Read(El(JsonNode.Parse("""{"voice":{"available":false,"why":"coach"}}""")))!;
        Assert.Equal("coach", off.Why);
        Assert.False(TafVoice.TalkDrawn(off));
        foreach (var bad in new[] { """{"messages":[]}""", """{"voice":true}""", """{"voice":{"available":"yes"}}""", "[]" })
            Assert.False(TafVoice.TalkDrawn(TafVoice.Read(El(JsonNode.Parse(bad)))), bad);
    }

    [Fact]
    public void AStartOpensOnlyOnWssWithItsTicketAndSessionNeverPrinted()
    {
        var a = Contract();
        var s = Start(a["start"]!["answer"]!) ?? throw new Xunit.Sdk.XunitException("the contract's start");
        Assert.Equal(600, s.MaxSeconds);
        Assert.Null(s.LanguageLine);
        var shown = s.ToString();
        Assert.DoesNotContain(s.Ticket, shown);
        Assert.DoesNotContain(s.VoiceSession, shown);
        Assert.Equal("/v1/tafs/taf%2F1%20x/voice/session", VoiceStart.SessionPath("taf/1 x"));
        // The contract's request, with this PC's zone where Windows names one; none where it doesn't.
        Assert.True(JsonNode.DeepEquals(a["start"]!["request"], JsonNode.Parse(VoiceStart.Body("en-GB", null))));
        var zoned = a["start"]!["request"]!.DeepClone();
        zoned["time_zone"] = "Europe/Paris";
        Assert.True(JsonNode.DeepEquals(zoned, JsonNode.Parse(VoiceStart.Body("en-GB", "Europe/Paris"))));
        Assert.True(JsonNode.DeepEquals(a["start"]!["request"], JsonNode.Parse(VoiceStart.Body("en-GB", ""))));
        // The call screen's start sends it.
        var talk = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.Talk.cs"));
        Assert.Contains("VoiceStart.Body(CallLanguage(w.Language), Tafs.Core.Account.AccountTimeZone.ThisPc(TimeZoneInfo.Local))", talk);
        // The microphone opens for communications, so the counts say processed 1, and the call screen passes it on.
        Assert.Contains("processed: VoiceAudio.Processed, muted: () => micMuted)", talk);
        var audio = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "VoiceAudio.cs"));
        Assert.Contains("public const bool Processed = true;", audio);
        Assert.Contains("graph.CreateDeviceInputNodeAsync(MediaCategory.Communications)", audio);
        foreach (var (key, to) in new[]
                 {
                     ("url", "\"ws://voice.example.test\""), ("url", "\"https://voice.example.test\""), ("url", "\"wss://\""),
                     ("ticket", "\" \""), ("voice_session", "null"), ("max_seconds", "0"), ("call", "3"),
                 })
        {
            var v = a["start"]!["answer"]!.DeepClone();
            v[key] = JsonNode.Parse(to);
            Assert.True(Start(v) is null, $"{key} {to}");
        }
    }

    [Fact]
    public void TheMinutesLineIsWholeMinutesElseCreditsElseNone()
    {
        var v = Contract()["start"]!["answer"]!.DeepClone();
        Assert.Equal("Included minutes left this month: 10", Start(v)!.MinutesLine(En));
        v["included_seconds_left"] = 119;
        Assert.EndsWith(": 1", Start(v)!.MinutesLine(En));
        v["included_seconds_left"] = 59;
        Assert.Equal("This call uses credits: 20 a minute.", Start(v)!.MinutesLine(En));
        v["credits_per_minute"] = null;
        Assert.Null(Start(v)!.MinutesLine(En));
        // The day's cap is never the minutes left.
        var d = Contract()["start"]!["answer"]!.DeepClone();
        d["included_seconds_left"] = null;
        d["credits_per_minute"] = null;
        Assert.Null(Start(d)!.MinutesLine(En));
    }

    [Fact]
    public void ALanguageLineIsKeptAsWrittenAndABlankOneIsNone()
    {
        var a = Contract();
        var line = (string?)a["start_language_line"]!["language_line"];
        Assert.False(string.IsNullOrWhiteSpace(line));
        var v = a["start"]!["answer"]!.DeepClone();
        v["language_line"] = line;
        Assert.Equal(line, Start(v)!.LanguageLine);
        v["language_line"] = "  ";
        Assert.Null(Start(v)!.LanguageLine);
    }

    [Fact]
    public void ARefusalSaysTafsCloudsWordsAndConsentAAsksAgain()
    {
        var a = Contract();
        foreach (var r in a["refused"]!.AsArray())
        {
            var got = Refused.Read(r!.ToJsonString(), En);
            if ((string?)r["code"] == "consent_a") Assert.Equal(new Refused.Consent(null), got);
            else Assert.Equal(new Refused.Said((string)r["line"]!), got);
        }
        var with = new JsonObject { ["code"] = "consent_a", ["words"] = a["consent_read"]!["words"]!.DeepClone() };
        Assert.IsType<VoiceConsentWords>(Assert.IsType<Refused.Consent>(Refused.Read(with.ToJsonString(), En)).Words);
        // An older tafs cloud's message, then the app's own line for none.
        Assert.Equal(new Refused.Said("A call is already open."),
            Refused.Read("""{"code":"voice_open","message":"A call is already open."}""", En));
        Assert.Equal(new Refused.Said("Voice isn't available right now. Try again in a moment."), Refused.Read("<html>", En));
    }

    [Fact]
    public void AnEndedCallSaysWhy()
    {
        Assert.Contains("ran out", VoiceEnded.Line("credits", En));
        Assert.Equal("The call reached its time limit.", VoiceEnded.Line("time", En));
        Assert.Equal("No voice minutes left today.", VoiceEnded.Line("day", En));
        Assert.Equal("The call ended.", VoiceEnded.Line("meteor", En));
    }

    /// <summary>
    /// The start gives up at the wait it's given, by its own clock: not a moment before, and then at once, whether the post
    /// heeds its token or not. No wall clock, so a busy machine can't move it.
    /// </summary>
    [Fact]
    public async Task A_calls_start_gives_up_at_the_wait_it_is_given_by_its_clock()
    {
        var wait = TimeSpan.FromMilliseconds(300);
        var guard = TimeSpan.FromSeconds(60);

        var time = new ManualTime();
        CancellationToken seen = default;
        var heeds = VoiceStart.AskWithinAsync(async cancel =>
        {
            seen = cancel;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancel);
            return (200, "late");
        }, wait, time);
        time.Advance(wait - TimeSpan.FromMilliseconds(1));
        Assert.False(seen.IsCancellationRequested);
        Assert.False(heeds.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(seen.IsCancellationRequested);
        Assert.Equal((0, ""), await heeds.WaitAsync(guard));

        var never = new TaskCompletionSource<(int, string)>();
        var ignores = VoiceStart.AskWithinAsync(_ => never.Task, wait, time);
        time.Advance(wait - TimeSpan.FromMilliseconds(1));
        Assert.False(ignores.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal((0, ""), await ignores.WaitAsync(guard));
        never.SetResult((200, "late"));
    }

    /// <summary>A clock that moves only when the test moves it, firing each timer that falls due.</summary>
    sealed class ManualTime : TimeProvider
    {
        readonly List<Timer> timers = [];
        DateTimeOffset now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state);
            timer.Change(dueTime, period);
            lock (timers) timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            now += by;
            List<Timer> due;
            lock (timers) due = timers.Where(t => t.Due is { } d && d <= now).ToList();
            foreach (var t in due) t.Fire();
        }

        sealed class Timer(ManualTime time, TimerCallback callback, object? state) : ITimer
        {
            public DateTimeOffset? Due { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : time.now + dueTime;
                return true;
            }

            public void Fire()
            {
                Due = null;
                callback(state);
            }

            public void Dispose() => Due = null;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    /// <summary>
    /// A call's start waits at most VoiceStart.Within (15 s, as the iPhone's): tafs cloud's answer in time goes through as it
    /// came; one that doesn't come, a cancelled post, or one not reached is (0, ""), which the chat says as "unavailable".
    /// </summary>
    [Fact]
    public async Task A_calls_start_gives_up_at_its_wait_and_Talk_comes_back()
    {
        Assert.Equal(TimeSpan.FromSeconds(15), VoiceStart.Within);
        Assert.Equal((201, "{}"), await VoiceStart.AskWithinAsync(_ => Task.FromResult((201, "{}")), TimeSpan.FromSeconds(5)));
        Assert.Equal((403, "no"), await VoiceStart.AskWithinAsync(_ => Task.FromResult((403, "no")), TimeSpan.FromSeconds(5)));

        // The clock checks only that it waited: the upper bounds are hang guards, never a timing claim. Under the full
        // suite's load a 300 ms timer has fired 8 to 10 s late (CI run 48846195935 and the v1.2.15 release run 48891347602),
        // so a 5 s bound failed a start that did give up at its wait. Giving up at the wait is the token's cancellation.
        var guard = TimeSpan.FromSeconds(60);

        // Heeds its token: cancelled at the wait, and that cancellation is the token's.
        CancellationToken seen = default;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var heeds = await VoiceStart.AskWithinAsync(async cancel =>
        {
            seen = cancel;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancel);
            return (200, "late");
        }, TimeSpan.FromMilliseconds(300));
        Assert.Equal((0, ""), heeds);
        Assert.True(seen.IsCancellationRequested);
        Assert.InRange(clock.Elapsed, TimeSpan.FromMilliseconds(250), guard);

        // Ignores it: still back at the wait, and its late answer is dropped.
        var never = new TaskCompletionSource<(int, string)>();
        clock.Restart();
        Assert.Equal((0, ""), await VoiceStart.AskWithinAsync(_ => never.Task, TimeSpan.FromMilliseconds(300)).WaitAsync(guard));
        Assert.InRange(clock.Elapsed, TimeSpan.FromMilliseconds(250), guard);
        never.SetResult((200, "late"));

        // Not reached, or failing later: (0, ""), never an exception out of Talk.
        Assert.Equal((0, ""), await VoiceStart.AskWithinAsync(_ => throw new HttpRequestException("down"), TimeSpan.FromSeconds(5)));
        Assert.Equal((0, ""), await VoiceStart.AskWithinAsync(async _ => { await Task.Yield(); throw new HttpRequestException("reset"); }, TimeSpan.FromSeconds(5)));
        var failsLate = new TaskCompletionSource<(int, string)>();
        Assert.Equal((0, ""), await VoiceStart.AskWithinAsync(_ => failsLate.Task, TimeSpan.FromMilliseconds(100)).WaitAsync(guard));
        failsLate.SetException(new HttpRequestException("after"));
    }

    /// <summary>Talk's start goes through VoiceStart.AskWithinAsync, and the live post heeds its token (the app's source).</summary>
    [Fact]
    public void The_app_asks_a_calls_start_within_its_wait()
    {
        var root = Ci.RepoFiles.Root;
        var talk = File.ReadAllText(Path.Combine(root, "src/Tafs.App/TafPage.Talk.cs"));
        Assert.Contains("await VoiceStart.AskWithinAsync(cancel => talk.Post(path, startBody, cancel))", talk);
        Assert.DoesNotContain("await talk.Post(VoiceStart.SessionPath", talk);
        var main = File.ReadAllText(Path.Combine(root, "src/Tafs.App/MainWindow.xaml.cs"));
        Assert.Contains("bearer, App.Words.Language, cancel); }", main);
        Assert.Contains("catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return (0, \"\"); }", main);
        var audio = File.ReadAllText(Path.Combine(root, "src/Tafs.App/VoiceAudio.cs"));
        Assert.Contains("if (opened?.Voice is null) return false;", audio);
    }

    /// <summary>Words that draw nothing are none, even under their own hash (table B, B2g/B2h): no screen.</summary>
    [Fact]
    public void Consent_words_that_draw_nothing_are_not_drawn_even_hashed()
    {
        var w = new VoiceConsentWords("en", "1", "Talk to your taf", "Your voice stays here.", "Allow", "Not now", "");
        w = w with { Sha256 = w.Hash() };
        Assert.True(w.Drawable);
        var unseen = w with { NotNow = "\u200B" };
        unseen = unseen with { Sha256 = unseen.Hash() };
        Assert.False(unseen.Drawable);
    }
}
