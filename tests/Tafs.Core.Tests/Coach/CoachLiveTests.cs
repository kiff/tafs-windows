using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Coach at work, followed as it goes: the run tafs cloud names as at work is the one opened again, once, and nothing is opened
/// with no run named, a run already followed, or one stream already open.
/// </summary>
[Part("coach")]
public class CoachLiveTests
{
    static CoachThread Thread(string working) => CoachThread.Read(JsonDocument.Parse($$"""
        {"messages": [{"at": "2026-12-29T23:34:49Z", "from": "owner", "text": "I tune pianos for a living.", "session": "s1", "id": "s1.in"}],
         "working": {{working}}}
        """).RootElement)!;

    [Fact]
    public void The_run_at_work_is_followed_once_with_its_chat()
    {
        var thread = Thread("""{"session": "s1", "run": "r1"}""");
        Assert.Equal(("r1", "s1"), CoachLive.ToFollow(thread, following: false, new HashSet<string>()));
        // Followed once: the thread says the rest after its stream ends.
        Assert.Null(CoachLive.ToFollow(thread, following: false, new HashSet<string> { "r1" }));
        // One stream at a time.
        Assert.Null(CoachLive.ToFollow(thread, following: true, new HashSet<string>()));
        // The next run of the same chat, after a card's answer, is followed too.
        Assert.Equal(("r2", "s1"), CoachLive.ToFollow(Thread("""{"session": "s1", "run": "r2"}"""), following: false, new HashSet<string> { "r1" }));
    }

    [Fact]
    public void Nothing_is_followed_with_no_run_named_or_nothing_at_work()
    {
        // An older tafs cloud names the chat alone: the thread is read as before.
        Assert.Null(CoachLive.ToFollow(Thread("""{"session": "s1"}"""), false, new HashSet<string>()));
        Assert.Null(CoachLive.ToFollow(Thread("""{"session": "s1", "run": ""}"""), false, new HashSet<string>()));
        Assert.Null(CoachLive.ToFollow(Thread("""{"session": "s1", "run": 7}"""), false, new HashSet<string>()));
        Assert.Null(CoachLive.ToFollow(Thread("null"), false, new HashSet<string>()));
        Assert.Null(CoachLive.ToFollow(null, false, new HashSet<string>()));
    }
}
