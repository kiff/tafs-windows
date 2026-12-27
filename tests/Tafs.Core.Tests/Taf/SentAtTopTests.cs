using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>A message just sent stands at the top while its answer grows. In a chat longer than its window it fell to the foot at the first redraw.</summary>
[Part("record")]
public class SentAtTopTests
{
    [Fact]
    public void A_redraw_that_pulls_the_view_up_is_no_move_of_its_persons()
    {
        var sent = new SentAtTop();
        sent.Next(" And the same for Thursday ");
        Assert.Equal("And the same for Thursday", sent.Words);
        Assert.Equal(2830, sent.Put(2830, now: 2100));
        // It slides there: where it still stands on the way is no move of theirs.
        sent.Moved(2100);
        sent.Moved(2830);
        // Measured on a real chat: Coach begins, the chat is drawn again and stands 500 higher until it's put back.
        sent.Drawn();
        sent.Moved(2327);
        Assert.False(sent.Touched);
        // Put back lower down, since something came above it; the jump is heard only now, and then it's there.
        sent.Put(2902, now: 2327);
        sent.Moved(2327);
        sent.Moved(2902);
        Assert.False(sent.Touched);
        // From there, a move is its person's.
        sent.Moved(2400);
        Assert.True(sent.Touched);
    }

    [Fact]
    public void Whoever_scrolls_keeps_their_place_through_each_redraw_until_the_next_message()
    {
        var sent = new SentAtTop();
        sent.Next("And the same for Thursday");
        // Before it was ever put at the top, nothing was moved away from it.
        sent.Moved(300);
        Assert.False(sent.Touched);
        sent.Put(2830, now: 2830);
        sent.Moved(2831.5);
        Assert.False(sent.Touched);
        sent.Moved(900);
        Assert.True(sent.Touched);
        sent.Drawn();
        sent.Left();
        Assert.True(sent.Touched);
        sent.Next("Thanks");
        Assert.False(sent.Touched);
    }

    [Fact]
    public void A_move_after_a_redraw_that_was_left_alone_counts_again()
    {
        var sent = new SentAtTop();
        sent.Next("And the same for Thursday");
        sent.Put(2830, now: 2830);
        sent.Drawn();
        sent.Left();
        sent.Moved(900);
        Assert.True(sent.Touched);
    }

    /// <summary>A wheel while the message still slides up: it isn't put back at the next redraw, and the next message begins anew.</summary>
    [Fact]
    public void A_hand_on_the_chat_is_its_persons_before_the_view_has_arrived()
    {
        var sent = new SentAtTop();
        sent.Hand();
        Assert.False(sent.Touched); // nothing sent: nothing to leave
        sent.Next("And the same for Thursday");
        sent.Drawn();
        sent.Put(2830, now: 2100);
        sent.Moved(2300);
        Assert.False(sent.Touched);
        sent.Hand();
        Assert.True(sent.Touched);
        sent.Drawn();
        sent.Left();
        Assert.True(sent.Touched);
        sent.Next("And for Friday");
        Assert.False(sent.Touched);
    }

    [Fact]
    public void Nothing_sent_or_another_chat_holds_nothing()
    {
        var sent = new SentAtTop();
        sent.Moved(900);
        Assert.False(sent.Touched);
        sent.Next("Hello");
        sent.Put(100, now: 100);
        sent.Clear();
        Assert.Null(sent.Words);
        sent.Moved(900);
        Assert.False(sent.Touched);
        sent.Next("   ");
        Assert.Null(sent.Words);
    }
}
