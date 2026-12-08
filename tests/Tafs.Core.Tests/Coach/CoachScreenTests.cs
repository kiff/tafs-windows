using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

[Part("coach")]
public class CoachScreenTests
{
    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Fact]
    public void Before_Coach_starts_the_intro_says_how_this_PC_asks()
    {
        var intro = CoachScreen.Intro(WordBook.Load(SharedFiles.Strings, "en"));
        Assert.Equal(new CoachIntro("Coach", "Coach mode",
            "Name an app for your taf, like your payment provider. You approve with Windows Hello.", "Start",
            "Starting asks for Windows Hello once."), intro);
    }

    [Theory]
    [InlineData(1280, 426.666)]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    public void The_panel_opens_at_a_third_of_the_window(double window, double width) =>
        Assert.Equal(width, CoachScreen.PanelWidth(window), 2);

    [Fact]
    public void It_slides_in_over_the_iPads_time_and_fades_with_animations_off()
    {
        Assert.Equal(TimeSpan.FromSeconds(0.22), CoachScreen.MotionTime);
        Assert.Equal(CoachMotion.Slide, CoachScreen.Motion(animationsEnabled: true));
        Assert.Equal(CoachMotion.Fade, CoachScreen.Motion(animationsEnabled: false));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_line_is_filled_and_names_Windows_Hello_in_every_shipped_language(string language)
    {
        var intro = CoachScreen.Intro(WordBook.Load(SharedFiles.Strings, language));
        Assert.All(new[] { intro.Title, intro.Heading, intro.Line, intro.Start, intro.Footnote }, l => Assert.DoesNotContain("{", l));
        Assert.Contains(CoachScreen.Biometry, intro.Line);
        Assert.Contains(CoachScreen.Biometry, intro.Footnote);
    }

    /// <summary>
    /// Its shadow shows while anything is beside it: at a share of the window, or full screen while it moves. Resting full
    /// screen it's off, since it would only reach past the window's edge (and widen a picture of the window).
    /// </summary>
    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(false, 300, true)]
    [InlineData(true, 0, false)]
    [InlineData(true, 0.4, false)]
    [InlineData(true, -0.4, false)]
    [InlineData(true, 1, true)]
    [InlineData(true, -240, true)]
    [InlineData(true, 1052, true)]
    public void The_shadow_shows_only_while_something_is_beside_it(bool full, double slide, bool shown) =>
        Assert.Equal(shown, CoachScreen.ShadowShown(full, slide));
}
