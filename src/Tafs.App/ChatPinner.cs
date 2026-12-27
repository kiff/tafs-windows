using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// The sent message at the top, as the iPad's TafChatView and SetupChatView: once the person sends,
/// their message moves to the top of the chat and stays there while the answer grows below it, rather than the answer
/// pushing it away. Under it, room enough for it to reach the top at once: the screen less its turn (the iPad's
/// <c>PinnedTurn.room</c>), which shrinks as the answer grows into it. Each redraw puts it back at the top, unless the person
/// has scrolled since; the next message sent is pinned in its place. Used by a taf's chat and by Coach.
/// </summary>
sealed class ChatPinner
{
    readonly ScrollViewer scroll;
    readonly Panel thread;
    readonly double paddingUnder;
    readonly Func<bool> showing;

    /// <summary>What the person just sent, and whether they scrolled since.</summary>
    readonly SentAtTop sent = new();

    /// <summary>A sent message is pinned at the top now.</summary>
    public bool Holding => sent.Words is not null;

    /// <summary>The first move to the top slides; putting it back after a redraw doesn't.</summary>
    bool animate;

    /// <summary>The room under the pinned turn, at the thread's end.</summary>
    readonly Border room = new() { Height = 0 };

    /// <param name="scroll">The chat's scroll.</param>
    /// <param name="thread">The panel the thread is drawn in, inside it.</param>
    /// <param name="paddingUnder">The scroll's own space under the thread.</param>
    /// <param name="showing">Whether the chat shows now: the pin moves nothing otherwise.</param>
    public ChatPinner(ScrollViewer scroll, Panel thread, double paddingUnder, Func<bool> showing)
    {
        (this.scroll, this.thread, this.paddingUnder, this.showing) = (scroll, thread, paddingUnder, showing);
        // A move of the view that isn't the pin's own is the person's: the pin stays where they put it.
        scroll.ViewChanged += (_, e) =>
        {
            if (!e.IsIntermediate) sent.Moved(scroll.VerticalOffset);
        };
        // A wheel or a finger on the chat is theirs before the view has moved. The scroll takes the wheel for itself, so it's heard handled too.
        scroll.AddHandler(UIElement.PointerWheelChangedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => sent.Hand()), true);
        scroll.DirectManipulationStarted += (_, _) => sent.Hand();
    }

    /// <summary>A bubble of the person's own words, which the pin finds by its words.</summary>
    sealed record OwnWords(string Text);

    /// <summary>Marks a bubble of the person's own words.</summary>
    public static T Own<T>(T bubble, string text) where T : FrameworkElement
    {
        if (text.Trim().Length > 0) bubble.Tag = new OwnWords(text.Trim());
        return bubble;
    }

    /// <summary>Pins what's being sent: the next redraw puts its bubble at the top.</summary>
    public void Next(string text)
    {
        sent.Next(text);
        animate = true;
    }

    /// <summary>Nothing pinned: another chat, or a message that wasn't sent at all.</summary>
    public void Clear() => sent.Clear();

    /// <summary>
    /// After the thread is drawn: the pinned message's bubble (the last with its words) at the top, with the room under its
    /// turn. False when nothing is pinned, or its bubble isn't drawn any more, which ends the pin: the caller then follows the
    /// thread's end as before.
    /// </summary>
    public bool Pin()
    {
        if (sent.Words is not { } pinned) return false;
        var bubble = thread.Children.OfType<FrameworkElement>().LastOrDefault(e => e.Tag is OwnWords own && own.Text == pinned);
        if (bubble is null)
        {
            Clear();
            return false;
        }
        // The room stays as high as it was until the turn is measured: with none, the view's own end would pull it up.
        sent.Drawn();
        if (room.Parent is Panel old) old.Children.Remove(room);
        thread.Children.Add(room);
        thread.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            // Drawn again before this ran: that drawing puts it back.
            if (!ReferenceEquals(bubble.Parent, thread)) return;
            if (!showing() || scroll.Content is not UIElement content) { sent.Left(); return; }
            scroll.UpdateLayout();
            double Y(UIElement e) => e.TransformToVisual(content).TransformPoint(default).Y;
            var top = Y(bubble);
            room.Height = ChatPin.Room(scroll.ViewportHeight, Y(room) - top, paddingUnder);
            if (sent.Touched) { sent.Left(); return; }
            scroll.UpdateLayout();
            // As far as the view can go: a hair short of the top is still the top.
            var offset = sent.Put(Math.Min(ChatPin.Offset(top), scroll.ScrollableHeight), scroll.VerticalOffset);
            scroll.ChangeView(null, offset, null, disableAnimation: !animate);
            animate = false;
        });
        return true;
    }
}
