using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>A card whose request for a connection is over, as tafs cloud marks it (<c>ended</c>): it says so once, and waits on nobody.</summary>
[Part("coach")]
public class EndedAskTests
{
    const string Over = "This request is no longer open, so there's nothing to approve here. If you still want it, tell Coach.";
    const string Again = """, "again": {"words": {"button": "Ask again"}, "ask": "I still want to connect Stripe."}""";

    static CoachThread Thread(string kind, string? ended) => CoachThread.Read(JsonDocument.Parse(
        $$"""{"messages": [], "components": [{"at": "2026-12-26T14:00:00Z", "component": {"type": "{{kind}}", "id": "a1", "grant": "g_1", "service": "Stripe", "waits": "owner"{{(ended is null ? "" : $$""", "ended": {{ended}}""")}}}, "session": "s1", "run": "r1"}]}""").RootElement)!;

    static string End(string more = "") => $$"""{"at": "2026-12-28T13:05:00.000Z", "words": "{{Over}}"{{more}}}""";

    /// <summary>It waits on nobody, everywhere at once: no bar, no step that needs its person, no fast read, no ask on the phone.</summary>
    [Theory]
    [InlineData("sign_in")]
    [InlineData("approval")]
    public void A_request_that_is_over_waits_on_nobody(string kind)
    {
        var (open, over) = (Thread(kind, null), Thread(kind, End(Again)));
        Assert.NotNull(CoachShape.Waiting(open, []));
        Assert.Null(CoachShape.Waiting(over, []));
        Assert.True(ChatFollow.CardWaits(open));
        Assert.False(ChatFollow.CardWaits(over));
        var en = WordBook.Load(SharedFiles.Strings, "en");
        Assert.Equal(ShapeStepState.NeedsYou, Assert.Single(CoachShape.Of(en, open, [], new Dictionary<string, AgentDraft>()).Steps).State);
        Assert.Equal(ShapeStepState.Skipped, Assert.Single(CoachShape.Of(en, over, [], new Dictionary<string, AgentDraft>()).Steps).State);
        // And the open chat is drawn again as it ends.
        Assert.NotEqual(ChatFollow.Signature(open, 0), ChatFollow.Signature(over, 0));
        // As when a newer request takes its place later: Ask again goes, and only its end says so.
        Assert.NotEqual(ChatFollow.Signature(over, 0), ChatFollow.Signature(Thread(kind, End()), 0));
    }

    /// <summary>Its line, and the button with what it sends; one that a newer request took the place of, or that was turned down, has the line alone.</summary>
    [Fact]
    public void It_says_why_and_offers_to_ask_again_only_with_words_to_send()
    {
        Assert.Equal(new EndedAsk(Over, "Ask again", "I still want to connect Stripe."), Thread("sign_in", End(Again)).Shown[0].Card.Ended);
        Assert.Equal(new EndedAsk(Over, null, null), Thread("sign_in", End()).Shown[0].Card.Ended);
        Assert.Equal(new EndedAsk(Over, null, null), Thread("sign_in", End(""", "again": {"words": {"button": "Ask again"}}""")).Shown[0].Card.Ended);
    }

    /// <summary>An end that can't be read isn't one: the card stays as it was, and still waits.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("{\"words\": \"\"}")]
    public void An_end_that_cant_be_read_is_no_end(string ended)
    {
        var card = Thread("approval", ended).Shown[0].Card;
        Assert.Null(card.Ended);
        Assert.Equal("owner", card.Waits);
    }

    /// <summary>In the panel: said in the card's place, before anything asks for a yes, and Ask again never touches what's typed in the box.</summary>
    [Fact]
    public void The_panel_says_it_in_the_cards_place()
    {
        var panel = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(3, panel.Split("if (c.Ended is { } over && thread.AnswerTo(c.Id) is null) return EndedLine(over);").Length);
        Assert.Contains("if (await SendCoachAsync(Box, ask) is not null) return; Pinner.Clear(); b.IsEnabled = true;", panel);
    }
}
