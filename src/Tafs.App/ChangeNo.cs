using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Tafs.App;

/// <summary>
/// Decline for a change that waits, the one button for each place where somebody meets it: Coach's card, whichever kind it is, and the
/// version's own row beside Install. What it does is tafs cloud's (<see cref="Tafs.Core.Taf.ChangeDecline"/>).
/// </summary>
internal static class ChangeNo
{
    /// <param name="n">The version it turns down: read out with it, as Install's is.</param>
    public static Button Button(int n, bool enabled, Func<Task> decline)
    {
        var no = new Button
        {
            Content = App.Words.Get("coach.answer.decline"), Style = (Style)Application.Current.Resources["TafsOutlineButton"],
            Padding = new Thickness(18, 8, 18, 8), IsEnabled = enabled,
        };
        AutomationProperties.SetAutomationId(no, "knob.decline");
        AutomationProperties.SetName(no, App.Words.Get("coach.answer.decline") + ", " + App.Words.Get("version.number", ("version", n.ToString(CultureInfo.InvariantCulture))));
        no.Click += (_, _) => _ = decline();
        return no;
    }
}
