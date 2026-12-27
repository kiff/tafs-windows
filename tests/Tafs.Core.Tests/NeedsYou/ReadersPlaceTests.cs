using Tafs.Core.Tests.Ci;
using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>The card that stays where it is while Needs you is read again is the one being read, not the one at the window's top.</summary>
[Part("approvals")]
public class ReadersPlaceTests
{
    const double Window = 837;

    static CardInSight Card(double top, double height, bool focused = false, bool opened = false) => new(top, height, () => focused, () => opened);

    /// <summary>As it was met: a card that's done with at the top, and under it the one being read, its Details open.</summary>
    [Fact]
    public void The_card_with_its_details_open_is_held_though_another_stands_above_it() =>
        Assert.Equal(1, ReadersPlace.Holds([Card(73, 110), Card(197, 573, opened: true), Card(784, 90)], Window));

    [Fact]
    public void The_one_with_the_focus_goes_before_one_that_is_only_open() =>
        Assert.Equal(2, ReadersPlace.Holds([Card(0, 200, opened: true), Card(210, 200), Card(420, 200, focused: true)], Window));

    [Fact]
    public void One_that_was_opened_and_scrolled_away_holds_nothing() =>
        Assert.Equal(1, ReadersPlace.Holds([Card(-700, 600, opened: true), Card(-90, 300), Card(900, 300, focused: true)], Window));

    [Fact]
    public void With_nothing_opened_it_is_the_first_whole_card_in_sight() =>
        Assert.Equal(1, ReadersPlace.Holds([Card(-300, 320), Card(34, 400), Card(448, 300)], Window));

    [Fact]
    public void A_card_taller_than_the_window_is_held_alone_in_it() =>
        Assert.Equal(0, ReadersPlace.Holds([Card(-300, 1300), Card(1014, 200)], Window));

    /// <summary>One that has just come in has no height yet: it's never the one being read.</summary>
    [Fact]
    public void One_not_laid_out_yet_holds_nothing()
    {
        Assert.Equal(1, ReadersPlace.Holds([Card(0, 0), Card(100, 300)], Window));
        Assert.Null(ReadersPlace.Holds([Card(0, 0)], Window));
        Assert.Null(ReadersPlace.Holds([], Window));
    }

    /// <summary>A long list is scrolled: a card nobody sees isn't looked through, and none is for what's open once one has the focus.</summary>
    [Fact]
    public void Only_a_card_in_sight_is_looked_through()
    {
        var asked = new List<string>();
        CardInSight Asks(double top, string name, bool focused = false) =>
            new(top, 300, () => { asked.Add(name + " focus"); return focused; }, () => { asked.Add(name + " open"); return false; });
        Assert.Equal(1, ReadersPlace.Holds([Asks(-400, "above"), Asks(10, "seen"), Asks(900, "below")], Window));
        Assert.Equal(["seen focus", "seen open"], asked);
        asked.Clear();
        Assert.Equal(0, ReadersPlace.Holds([Asks(10, "read", focused: true), Asks(320, "next")], Window));
        Assert.Equal(["read focus"], asked);
    }

    [Fact]
    public void The_page_asks_it_which_card_to_hold()
    {
        static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));
        var cards = App("StandingCards.cs");
        Assert.Contains("page.AnchorRequested += (_, e) => e.Anchor = Read(page, e.AnchorCandidates) ?? e.Anchor;", cards);
        Assert.Contains("ReadersPlace.Holds(", cards);
        // Both pages that are read again under their reader, each with the ratio its ScrollViewer needs to hold a card at all.
        foreach (var page in new[] { "NeedsYouPage", "BriefPage" })
        {
            Assert.Contains("StandingCards.HoldTheOneRead(PageScroll);", App(page + ".xaml.cs"));
            Assert.Contains("<ScrollViewer x:Name=\"PageScroll\" VerticalAnchorRatio=\"0.01\">", App(page + ".xaml"));
        }
    }
}
