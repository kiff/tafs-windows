using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>
/// A taf in a list (Your tafs in the sidebar, the tafs being set up, the Overview's table): the mascot's still for its state on
/// a soft round panel that reads in both themes, as the voice design's "Home, ten tafs" and the phones' rows draw it. It never
/// moves: in a list nothing does, and the open taf's Talk and the call are the mascots that move. The face takes the Talk
/// button's share of its frame (46 in 56). A screen reader skips it: the row says the taf's name and what it's doing.
/// </summary>
static class TafRowFace
{
    public static FrameworkElement Of(MascotState face, double size)
    {
        var t = MascotMotion.Timing;
        var mascot = new MascotView(size * t.ButtonFacePt / t.ButtonPt, size, face);
        mascot.SetMotion(Motion.Still);
        // Over the border's 1, so the face sits in the middle of the whole frame.
        mascot.Margin = new Thickness(-1);
        var panel = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(1),
            Background = (Brush)Application.Current.Resources["TafsPanel"],
            BorderBrush = (Brush)Application.Current.Resources["TafsLine"],
            VerticalAlignment = VerticalAlignment.Center,
            Child = mascot,
        };
        AutomationProperties.SetAccessibilityView(panel, AccessibilityView.Raw);
        AutomationProperties.SetAutomationId(panel, $"taf.face.{face.ToString().ToLowerInvariant()}");
        return panel;
    }
}
