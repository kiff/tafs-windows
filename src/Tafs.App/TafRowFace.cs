using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>
/// A taf in a list (Your tafs in the sidebar, the tafs being set up, the Overview's table): the mascot's still for its state,
/// bare, as the voice design's validated "Home, ten tafs" frame draws each row: the cut-out fills its square, with no panel,
/// tile or line behind it. It never moves: in a list nothing does, and the open taf's Talk and the call are the mascots that
/// move. A screen reader skips it: the row says the taf's name and what it's doing.
/// </summary>
static class TafRowFace
{
    public static FrameworkElement Of(MascotState face, double size)
    {
        var mascot = new MascotView(size, size, face) { VerticalAlignment = VerticalAlignment.Center };
        mascot.SetMotion(Motion.Still);
        AutomationProperties.SetAutomationId(mascot, $"taf.face.{face.ToString().ToLowerInvariant()}");
        return mascot;
    }
}
