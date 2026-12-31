using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Coach at work shows its words as they come, as Android does and a taf's own chat here does: under the live line and its steps,
/// kept in step with the stream in place, and not read in a second time once the thread brings the same answer.
/// </summary>
[Part("coach")]
public class CoachLiveWordsTests
{
    static string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));

    /// <summary>The stream's text pieces add up to the answer the live block draws.</summary>
    [Fact]
    public void The_live_answer_keeps_the_words_as_they_come()
    {
        var live = LiveAnswer.Start;
        foreach (var piece in new[] { "I'll set ", "up the taf ", "now." })
            live = live.Apply(new StreamEvent("text", System.Text.Json.JsonDocument.Parse($$"""{"text":"{{piece}}"}""").RootElement.Clone()));
        Assert.Equal("I'll set up the taf now.", live.Text);
    }

    [Fact]
    public void Coachs_live_block_draws_its_words_and_a_text_event_grows_them_in_place()
    {
        var chats = App("CoachPanel.Chats.cs");
        // The words under the live line, in their own host.
        Assert.Contains("coachLiveText = new Border { Child = MarkdownView.Build(Markdown.Healed(live.Text)", chats);
        Assert.Contains("block.Children.Add(coachLiveText);", chats);
        // A text event changes that host, not the whole conversation; nothing else skips the text any more.
        Assert.Contains("host.Child = MarkdownView.Build(Markdown.Healed(coachLive.Text)", chats);
        Assert.DoesNotContain("Coach's words come in the thread, not here", chats);
        // Once the stream ends, its words are marked read, and the reveal shows that message whole.
        Assert.Contains("streamedAnswers.Add(said);", chats);
        Assert.Contains("streamedAnswers.Add(\"run:\" + streamedRun);", chats);
        Assert.Contains("streamedAnswers.Remove(m.Text.Trim()) | StreamedRun(m)", App("CoachPanel.Reveal.cs"));
        Assert.Contains("streamedAnswers.Contains(\"run:\" + sid[..dot])", App("CoachPanel.Reveal.cs"));
    }
}
