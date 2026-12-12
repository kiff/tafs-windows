using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Voice;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Voice;

[Part("record")]
public class VoiceSocketTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static JsonNode Contract() => JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("voice-call-socket.json")).GetRawText())!;

    static VoiceStart ContractStart()
    {
        var start = ContractFile.Answer(SharedFiles.Contract("voice-call.json")).GetProperty("start").GetProperty("answer");
        return VoiceStart.Read(start)!;
    }

    [Fact]
    public void TheAppsMessagesAreTheContracts()
    {
        var a = Contract();
        var s = ContractStart();
        var hello = JsonNode.Parse(VoiceSocket.Hello(s))!.AsObject();
        var want = a["from_app"]![0]!.AsObject();
        Assert.Equal((string?)want["type"], (string?)hello["type"]);
        Assert.Equal(want.Select(p => p.Key).Order(), hello.Select(p => p.Key).Order());
        Assert.Equal(s.Ticket, (string?)hello["ticket"]);
        Assert.Equal(s.VoiceSession, (string?)hello["voice_session"]);
        // Each of the app's other messages is one the contract names, in whatever order it lists them.
        var fromApp = a["from_app"]!.AsArray();
        foreach (var m in new[] { VoiceSocket.Stop, VoiceSocket.Hangup, VoiceSocket.Mute(true), VoiceSocket.Mute(false) })
            Assert.True(fromApp.Any(c => JsonNode.DeepEquals(c, JsonNode.Parse(m))), $"{m} isn't in the contract");
    }

    /// <summary>Muted, the status says so once the call is on, never Listening; Unmute gives the relay's state back.</summary>
    [Fact]
    public void MutedSaysMutedUntilUnmute()
    {
        var call = new Call { Muted = true };
        Assert.Equal("Connecting…", call.Status(En));
        call.Take(new FromRelay.State(Doing.Listening));
        Assert.Equal(En.Get("voice.call.muted"), call.Status(En));
        call.Take(new FromRelay.State(Doing.Speaking));
        Assert.Equal(En.Get("voice.call.muted"), call.Status(En));
        call.Muted = false;
        Assert.Equal(En.Get("voice.call.speaking"), call.Status(En));
        Assert.NotEqual(En.Get("voice.call.listening"), En.Get("voice.call.muted"));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(42, "0:42")]
    [InlineData(725, "12:05")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-5, "0:00")]
    public void TheCallBarCountsMinutesThenHours(int seconds, string shown) =>
        Assert.Equal(shown, VoiceSocket.CallTime(TimeSpan.FromSeconds(seconds)));

    /// <summary>A turn ends when the call changes sides, Listening to the voice's or back; not within a side, nor at the start.</summary>
    [Fact]
    public void ATurnEndsWhenTheCallChangesSides()
    {
        FromRelay.State S(Doing d) => new(d);
        Assert.True(Call.TurnEnded(S(Doing.Listening), S(Doing.Heard)));
        Assert.True(Call.TurnEnded(S(Doing.Speaking), S(Doing.Listening)));
        Assert.False(Call.TurnEnded(S(Doing.Heard), S(Doing.Speaking)));
        Assert.False(Call.TurnEnded(S(Doing.Listening), S(Doing.Listening)));
        Assert.False(Call.TurnEnded(null, S(Doing.Listening)));
    }

    [Fact]
    public void MutedFramesAreSilenceOfTheSameLength()
    {
        Assert.Equal(new byte[6], VoiceSocket.Silence([1, 2, 3, 4, 5, 6]));
        Assert.Empty(VoiceSocket.Silence([]));
    }

    [Fact]
    public void TheContractsCallPlaysThrough()
    {
        var call = new Call();
        Assert.Equal("Connecting…", call.Status(En));
        var seen = new List<(string Status, Then Then)>();
        foreach (var m in Contract()["from_relay"]!.AsArray())
        {
            var then = call.TakeText(m!.ToJsonString());
            seen.Add((call.Status(En), then));
        }
        Assert.Equal("Listening…", seen[0].Status);
        Assert.Equal("Thinking…", seen[1].Status);
        Assert.Equal("Book the dentist", call.Words);
        Assert.Single(call.Sent);
        Assert.Equal(Then.End, seen[^1].Then);
        Assert.Equal("The call ended.", call.EndedLine(En));
        // Once ended, nothing more is taken.
        Assert.Equal(Then.End, call.TakeText("""{"type":"state","state":"speaking"}"""));
        Assert.Equal(Doing.Listening, call.Doing!.Doing);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("{}")]
    [InlineData("""{"type":"state","state":"dancing"}""")]
    [InlineData("""{"type":"state","state":"sending"}""")]
    [InlineData("""{"type":"words","text":"no turn"}""")]
    [InlineData("""{"type":5}""")]
    [InlineData("""{"type":"held","id":"c-1"}""")]
    public void WhatTheContractDoesntNameEndsTheCall(string bad)
    {
        var call = new Call();
        Assert.Equal(Then.End, call.TakeText(bad));
        Assert.Equal("error", call.Ended);
    }

    /// <summary>
    /// A type the contract doesn't name is read and left: the call goes on as it was, so a type the relay adds later can't
    /// end a call on an app built before it.
    /// </summary>
    [Theory]
    [InlineData("""{"type":"minutes","included_seconds_left":120}""")]
    [InlineData("""{"type":"nudge","on":true}""")]
    [InlineData("""{"type":"low_credit","left_seconds":90,"credits_per_minute":10}""")]
    [InlineData("""{"type":"open_url","url":"https://example.test"}""")]
    [InlineData("""{"type":"surprise"}""")]
    public void ATypeTheContractDoesntNameKeepsTheCall(string other)
    {
        Assert.IsType<FromRelay.Other>(FromRelay.Read(other));
        var call = new Call();
        Assert.Equal(Then.Show, call.TakeText("""{"type":"words","turn":"t1","text":"Book the dentist"}"""));
        Assert.Equal(Then.Show, call.TakeText("""{"type":"state","state":"listening"}"""));
        Assert.Equal(Then.Show, call.TakeText(other));
        Assert.Null(call.Ended);
        Assert.Equal(Doing.Listening, call.Doing!.Doing);
        Assert.Equal("Book the dentist", call.Words);
        Assert.Empty(call.Sent);
        Assert.Empty(call.Held);
        Assert.Equal(Then.StopPlaying, call.TakeText("""{"type":"flush"}"""));
    }

    [Fact]
    public void AFlushStopsPlayingAndSendingKeepsItsWindow()
    {
        var call = new Call();
        Assert.Equal(Then.StopPlaying, call.TakeText("""{"type":"flush"}"""));
        Assert.Equal(Then.Show, call.TakeText("""{"type":"state","state":"sending","window_ms":2500}"""));
        Assert.Equal(new FromRelay.State(Doing.Sending, 2500), call.Doing);
    }

    [Fact]
    public void ANoteShowsUntilNewWordsCome()
    {
        var call = new Call();
        call.TakeText("""{"type":"note","text":"I'll read it back first."}""");
        Assert.Equal("I'll read it back first.", call.Note);
        call.TakeText("""{"type":"words","turn":"i2","text":"  yes  "}""");
        Assert.Equal(("yes", (string?)null), (call.Words, call.Note));
        // Blank words leave the latest ones.
        call.TakeText("""{"type":"words","turn":"i3","text":" "}""");
        Assert.Equal("yes", call.Words);
    }

    [Fact]
    public void AudioIsWhole16BitFramesOfAtMost16Kb()
    {
        Assert.True(VoiceSocket.AudioOk(new byte[2]));
        Assert.True(VoiceSocket.AudioOk(new byte[VoiceSocket.MaxFrame]));
        Assert.False(VoiceSocket.AudioOk([]));
        Assert.False(VoiceSocket.AudioOk(new byte[3]));
        Assert.False(VoiceSocket.AudioOk(new byte[VoiceSocket.MaxFrame + 2]));
        Assert.Equal(0, VoiceSocket.Level(new byte[480]));
        var loud = Enumerable.Range(0, 240).SelectMany(i => BitConverter.GetBytes(i % 2 == 0 ? short.MaxValue : short.MinValue)).ToArray();
        Assert.Equal(1, VoiceSocket.Level(loud));
        var soft = Enumerable.Range(0, 240).SelectMany(_ => BitConverter.GetBytes((short)1638)).ToArray();
        Assert.InRange(VoiceSocket.Level(soft), 0.09, 0.11);
        Assert.Equal(0, VoiceSocket.Level([1, 2, 3]));
    }

    [Fact]
    public void AHeldCallNamesItsCardAndACancelChangesNothingShown()
    {
        var call = new Call();
        Assert.Equal(Then.Show, call.TakeText("""{"type":"held","card":"c-1"}"""));
        Assert.Equal(["c-1"], call.Held);
        Assert.Equal(Then.Show, call.TakeText("""{"type":"cancelled"}"""));
    }

    [Theory]
    [InlineData("hangup")]
    [InlineData("quiet")]
    [InlineData("time")]
    [InlineData("day")]
    [InlineData("credits")]
    [InlineData("consent")]
    [InlineData("signed_out")]
    [InlineData("error")]
    public void EveryEndedReasonHasWords(string reason)
    {
        var call = new Call();
        call.Take(new FromRelay.Ended(reason));
        Assert.False(string.IsNullOrEmpty(call.EndedLine(En)));
    }

    [Fact]
    public void AReasonTheContractDoesntNameEndsWithThePlainLine()
    {
        var call = new Call();
        Assert.Equal(Then.End, call.TakeText("""{"type":"ended","reason":"meteor"}"""));
        Assert.Equal("meteor", call.Ended);
        Assert.Equal(En.Get("voice.call.ended"), call.EndedLine(En));
        Assert.Equal(After.Nothing, call.After);
    }

    [Fact]
    public void ConsentAsksAgainAndSignedOutSignsOut()
    {
        After AfterEnd(string r)
        {
            var call = new Call();
            call.Take(new FromRelay.Ended(r));
            return call.After;
        }
        Assert.Equal(After.AskConsent, AfterEnd("consent"));
        Assert.Equal(After.SignOut, AfterEnd("signed_out"));
        foreach (var r in new[] { "hangup", "quiet", "time", "day", "credits", "error" }) Assert.Equal(After.Nothing, AfterEnd(r));
        Assert.Equal(After.Nothing, new Call().After);
    }

    [Fact]
    public void TheAppsOwnEndKeepsTheRelaysReason()
    {
        var call = new Call();
        call.EndHere("hangup");
        Assert.Equal("hangup", call.Ended);
        var said = new Call();
        said.TakeText("""{"type":"ended","reason":"time"}""");
        said.EndHere("error");
        Assert.Equal("time", said.Ended);
    }
    /// <summary>The relay's keys and nothing else, each a whole number from 0 to 2^31−1; the rate and channels are the call's.</summary>
    [Fact]
    public void The_mic_counts_are_the_relays_keys_as_whole_numbers()
    {
        var c = new MicCounts { Buffers = 5, Converted = 4, Failed = 1, Bytes = (long)int.MaxValue + 9, Sent = 3, SendFailed = 1, Peak = -2, Processed = true, Played = 7, PlayDropped = 2 };
        var said = JsonNode.Parse(VoiceSocket.Mic(c))!.AsObject();
        Assert.Equal(
            ["type", "buffers", "converted", "failed", "bytes", "channels", "rate", "sent", "send_failed", "processed", "peak", "played", "play_dropped"],
            said.Select(kv => kv.Key));
        Assert.Equal("mic", (string?)said["type"]);
        foreach (var (key, value) in said.Where(kv => kv.Key != "type"))
        {
            Assert.Equal(JsonValueKind.Number, value!.GetValueKind());
            var n = value.GetValue<long>();
            Assert.InRange(n, 0, int.MaxValue);
            Assert.Equal(value.ToJsonString(), n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        Assert.Equal([5L, 4, 1, int.MaxValue, 1, 24_000, 3, 1, 1, 0, 7, 2],
            said.Where(kv => kv.Key != "type").Select(kv => kv.Value!.GetValue<long>()));
        Assert.Equal(0, JsonNode.Parse(VoiceSocket.Mic(new MicCounts()))!["processed"]!.GetValue<int>());
        Assert.Equal(TimeSpan.FromSeconds(5), VoiceSocket.MicEvery);
    }

    /// <summary>A frame is counted as heard, and as audio or not; the peak is the loudest sample so far, the most negative counting as 32768.</summary>
    [Fact]
    public void Each_frame_is_counted_with_the_loudest_sample_so_far()
    {
        var c = new MicCounts();
        Assert.True(c.Heard([0x39, 0x30, 0x00, 0x00]));
        Assert.False(c.Heard([1, 2, 3]));
        Assert.False(c.Heard([]));
        Assert.True(c.Heard([0x10, 0x00, 0xF0, 0xFF]));
        Assert.Equal((4L, 2L, 2L, 8L, 12345L), (c.Buffers, c.Converted, c.Failed, c.Bytes, c.Peak));
        Assert.Equal(32768, VoiceSocket.Peak([0x00, 0x80]));
        Assert.Equal(32767, VoiceSocket.Peak([0xFF, 0x7F, 0x01, 0x00]));
        Assert.Equal(0, VoiceSocket.Peak([1, 2, 3]));
    }
}
