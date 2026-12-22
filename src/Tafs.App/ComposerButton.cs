using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>The round Send and Stop of a message box, drawn from <see cref="ComposerSend"/>: one of the two shows, with its name read and as its tip.</summary>
static class ComposerButton
{
    public static void Show(Button send, Button stop, ComposerSend now, string sendName, string stopName)
    {
        send.Visibility = now.Stops ? Visibility.Collapsed : Visibility.Visible;
        stop.Visibility = now.Stops ? Visibility.Visible : Visibility.Collapsed;
        var shown = now.Stops ? stop : send;
        shown.IsEnabled = now.On;
        shown.Opacity = now.On ? 1 : ComposerSend.Faded;
        Name(send, sendName);
        Name(stop, stopName);
    }

    static void Name(Button button, string name)
    {
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
    }
}
