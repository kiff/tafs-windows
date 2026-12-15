using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Coach;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A run that ended done with no answer while a call wasn't sent or its outcome isn't known (<c>ended</c>, tafs docs/chat.md,
/// Stop, caps and failures): tafs cloud's words, Activity's line for that run, drawn as they are, last in a taf's chat. Read from
/// contracts/conversation-failed.json's conversation, with <c>ended</c> in place of <c>failed</c>.
/// </summary>
[Part("coach")]
public class RunEndedTests
{
    const string Line = "Ended at 11:23 · 1 action's outcome isn't known";

    /// <summary>The contract's conversation with no <c>failed</c>, with <paramref name="ended"/> set and then changed by <paramref name="edit"/>.</summary>
    static CoachThread With(JsonNode? ended, Action<JsonObject>? edit = null)
    {
        var answer = (JsonObject)JsonNode.Parse(JsonSerializer.Serialize(ContractFile.Answer(SharedFiles.Contract("conversation-failed.json"))))!;
        answer.Remove("failed");
        answer["ended"] = ended;
        edit?.Invoke(answer);
        return CoachThread.Read(JsonDocument.Parse(answer.ToJsonString()).RootElement)!;
    }

    static JsonObject Ended(string? run = "r-7", string? words = Line)
    {
        var o = new JsonObject();
        if (run is not null) o["run"] = run;
        if (words is not null) o["words"] = words;
        return o;
    }

    [Fact]
    public void The_conversation_s_ended_is_its_run_and_tafs_cloud_s_words_as_they_are()
    {
        var t = With(Ended(words: "  " + Line + " "));
        Assert.Equal(new RunEnded("r-7", Line), t.Ended);
        Assert.Equal(Line, RunEnded.Shown(t, busy: false));
    }

    [Fact]
    public void An_ended_without_its_run_or_words_or_not_an_object_is_no_line()
    {
        Assert.Null(With(Ended(run: null)).Ended);
        Assert.Null(With(Ended(words: null)).Ended);
        Assert.Null(With(Ended(words: " ")).Ended);
        Assert.Null(With(Ended(run: "")).Ended);
        Assert.Null(With(null).Ended);
        Assert.Null(With(JsonValue.Create(Line)).Ended);
        Assert.Null(With(new JsonArray()).Ended);
        var none = With(Ended(), a => a.Remove("ended"));
        Assert.Null(none.Ended);
        Assert.Null(RunEnded.Shown(none, busy: false));
    }

    /// <summary>A failed run says its own line, so <c>ended</c> isn't drawn beside it.</summary>
    [Fact]
    public void Not_while_failed_is_served()
    {
        var t = With(Ended(), a => a["failed"] = new JsonObject { ["run"] = "r-7", ["words"] = "The taf stopped before it finished." });
        Assert.NotNull(t.Failed);
        Assert.Null(RunEnded.Shown(t, busy: false));
    }

    /// <summary>While the taf is at work its line says so, and while a message sends or a run is followed live, the end isn't yet.</summary>
    [Fact]
    public void Not_while_the_taf_is_at_work_or_the_chat_is_busy()
    {
        var working = With(Ended(), a => a["working"] = new JsonObject { ["session"] = "s-1", ["run"] = "r-8" });
        Assert.NotNull(working.Working);
        Assert.Null(RunEnded.Shown(working, busy: false));
        Assert.Null(RunEnded.Shown(With(Ended()), busy: true));
        // `working: null` is no work.
        Assert.Equal(Line, RunEnded.Shown(With(Ended(), a => a["working"] = null), busy: false));
    }

    /// <summary>A taf's chat draws it last, in the soft colour (it isn't a failure), only when nothing else is at work.</summary>
    [Fact]
    public void A_taf_s_chat_draws_it_last()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")).Replace("\r\n", "\n");
        Assert.Contains("if (chat is not null && Tafs.Core.Coach.RunEnded.Shown(chat, sending || live is not null) is { } ended && chatNote != ended)", page);
        Assert.Contains("ChatPane.Children.Add(ChatViews.EndedLine(ended, Brush));", page);
        var views = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "ChatViews.cs"));
        Assert.Contains("AutomationProperties.SetAutomationId(words, \"chat.ended\");", views);
        Assert.Contains("Foreground = brush(\"TafsSoftText\")", views[views.IndexOf("public static TextBlock EndedLine", StringComparison.Ordinal)..]);
    }
}
