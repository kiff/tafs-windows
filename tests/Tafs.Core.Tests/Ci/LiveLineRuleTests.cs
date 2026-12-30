using Tafs.Core.Ci;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// Attack: a screen reader told a line that isn't on the screen: one not drawn yet, hidden, inside a panel that's closed, a bar
/// that's closed, or one with no words. Each would be heard as a change nobody can see, or as silence said aloud.
/// </summary>
[Part("ci")]
public class LiveLineRuleTests
{
    [Fact]
    public void A_line_drawn_visible_with_words_is_said()
    {
        Assert.True(LiveLineRule.Heard(loaded: true, lineVisible: true, panelVisible: null, closed: false, words: "No internet."));
        Assert.True(LiveLineRule.Heard(loaded: true, lineVisible: true, panelVisible: true, closed: false, words: "No internet."));
    }

    [Theory]
    [InlineData(false, true, null, false, "Sent.")]   // not drawn yet
    [InlineData(true, false, null, false, "Sent.")]   // the line hidden
    [InlineData(true, true, false, false, "Sent.")]   // the panel showing it closed
    [InlineData(true, true, null, true, "Sent.")]     // a bar that's closed
    [InlineData(true, true, null, false, "")]         // no words
    [InlineData(true, true, null, false, "   ")]      // only spaces
    [InlineData(true, true, null, false, null)]       // none at all
    public void Each_thing_off_the_screen_keeps_it_unsaid(bool loaded, bool lineVisible, bool? panelVisible, bool closed, string? words) =>
        Assert.False(LiveLineRule.Heard(loaded, lineVisible, panelVisible, closed, words));
}
