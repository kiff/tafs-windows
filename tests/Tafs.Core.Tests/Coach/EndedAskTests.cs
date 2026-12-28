using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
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

    static PlanqueGrant Grant(string status) => Assert.Single(PlanqueGrants.Read(System.Text.Encoding.UTF8.GetBytes(
        $$$"""{"grants":[{"id":"g_1","status":"{{{status}}}","text":"t","digest":"d","events":[],"vendor":"Stripe","request":{"server":"s","agent":"a","tools":[]}}]}"""))!);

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

    /// <summary>
    /// tafs cloud's own answer (<c>contracts/conversation-ended.json</c>): an approval, a sign-in that can be asked anew and one that was turned
    /// down. None of the three waits, though each still says that it does, and Ask again sends what each one says.
    /// </summary>
    [Fact]
    public void Tafs_clouds_own_ended_cards_wait_on_nobody_and_ask_again_in_their_own_words()
    {
        // The sample is the conversation's cards alone, so its messages are put beside them.
        var cards = Tafs.Core.Contracts.ContractFile.Answer(SharedFiles.Contract("conversation-ended.json")).GetProperty("components").GetRawText();
        var thread = CoachThread.Read(JsonDocument.Parse($$"""{"messages": [], "components": {{cards}}}""").RootElement)!;
        Assert.Equal(new[] { ("approval", "a1"), ("sign_in", "s2"), ("sign_in", "s3") }, thread.Shown.Select(s => (s.Card.Kind, s.Card.Id)).ToArray());
        Assert.Equal(new[] { new EndedAsk(Over, "Ask again", "I still want to connect Stripe."), new EndedAsk(Over, "Ask again", "I still want to connect Gmail."),
            new EndedAsk(Over, null, null) }, thread.Shown.Select(s => s.Card.Ended!).ToArray());
        Assert.All(thread.Shown, s => Assert.Null(s.Card.Waits));
        Assert.Null(CoachShape.Waiting(thread, []));
        Assert.False(ChatFollow.CardWaits(thread));
    }

    /// <summary>A connection that went through, read after the chat was: it's done, on the card and in the side panel, and never said to be over.</summary>
    [Theory]
    [InlineData("sign_in")]
    [InlineData("approval")]
    public void What_went_through_isnt_said_to_be_over(string kind)
    {
        var over = Thread(kind, End(Again));
        var card = over.Shown[0].Card;
        var en = WordBook.Load(SharedFiles.Strings, "en");
        ShapeStepState Step(PlanqueGrant grant) => Assert.Single(CoachShape.Of(en, over, [grant], new Dictionary<string, AgentDraft>()).Steps).State;
        Assert.NotNull(card.Ended);
        foreach (var through in new[] { "connected", "listed" })
        {
            Assert.Null(EndedAsk.Of(over, card, Grant(through)));
            Assert.NotEqual(ShapeStepState.Skipped, Step(Grant(through)));
        }
        foreach (var still in new[] { "failed", "disconnected", "requested" })
        {
            Assert.Equal(card.Ended, EndedAsk.Of(over, card, Grant(still)));
            Assert.Equal(ShapeStepState.Skipped, Step(Grant(still)));
        }
        Assert.Equal(card.Ended, EndedAsk.Of(over, card, null));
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
        Assert.Equal(3, panel.Split("if (EndedAsk.Of(thread, c, grant) is { } over) return EndedLine(over);").Length);
        Assert.Contains("if (await SendCoachAsync(Box, ask) is not null) return; Pinner.Clear(); b.IsEnabled = true;", panel);
    }
}
