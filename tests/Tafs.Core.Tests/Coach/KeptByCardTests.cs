using Tafs.Core.Coach;
using Xunit;

namespace Tafs.Core.Tests.Coach;

/// <summary>What's kept for a card stays with its own conversation, though another conversation has a card with the same id.</summary>
[Part("coach")]
public class KeptByCardTests
{
    static CoachThread Conversation(string session, string? key = null) =>
        new([], [], null, [new ShownCard(DateTimeOffset.UnixEpoch, session, "run_1", new CoachCard("approval", "approve_outlook"), Key: key)]);

    [Fact]
    public void A_new_conversations_card_starts_with_nothing_said_of_another()
    {
        var kept = new KeptByCard<string>();
        var (first, next) = (Conversation("s_1"), Conversation("s_2"));
        kept.Keep(first, "approve_outlook", "No answer yet");
        Assert.Null(kept.Of(next, "approve_outlook"));
        Assert.False(kept.Has(next, "approve_outlook"));
        kept.Forget(next, "approve_outlook");
        Assert.Equal("No answer yet", kept.Of(Conversation("s_1"), "approve_outlook"));
        kept.Clear();
        Assert.False(kept.Has(first, "approve_outlook"));
    }

    [Fact]
    public void A_card_that_reuses_an_answered_ones_id_is_a_new_card()
    {
        var kept = new KeptByCard<string>();
        kept.Keep(Conversation("s_1", "s_1#1"), "approve_outlook", "Approved");
        Assert.Null(kept.Of(Conversation("s_1", "s_1#2"), "approve_outlook"));
    }

    [Fact]
    public void Coachs_panel_keeps_nothing_that_outlives_a_conversation_by_a_cards_id_alone()
    {
        var root = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        foreach (var (file, name) in new[] { ("CoachPanel.GrantAsk.cs", "grantAsks"), ("CoachPanel.GrantAsk.cs", "unreadSince"), ("CoachPanel.Door.cs", "doorCards"), ("CoachPanel.xaml.cs", "notes") })
            Assert.Matches($@"readonly KeptByCard<[A-Za-z?]+> {name} = new\(\);", File.ReadAllText(Path.Combine(root, file)));
        // An approval under way stands on its own conversation's card alone, its open page and its no with it.
        foreach (var file in Directory.GetFiles(root, "CoachPanel*.cs"))
            Assert.DoesNotMatch(@"approving\.(Holds|Its|Page|Begin|Over|Opened)\(c\.Id", File.ReadAllText(file));
    }
}
