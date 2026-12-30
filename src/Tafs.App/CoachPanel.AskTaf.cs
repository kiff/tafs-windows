using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;

namespace Tafs.App;

/// <summary>
/// Coach handing the person to a taf's own chat with their words ready (<c>show {type: "ask_taf", taf_id, text}</c>), as
/// Android's <c>AskTafCard</c>: the taf's name from Home's list above the person's words, never Coach's. Open in the taf's chat
/// puts the words in that chat's box, ahead of what's typed there, and sends nothing: the person sends them. A taf Home lists
/// no more says it's gone; one the person may not use has no button. A tap answers it, and no run waits on it.
/// </summary>
public sealed partial class CoachPanel
{
    /// <summary>An ask_taf card's Open: the taf's chat, by its tafs cloud id, with these words put in its box; Coach closes.</summary>
    public event Action<string, string>? TafChosenWith;

    /// <summary>Whether this person may send in a taf's chat, by its id: KIFF's use for it, as tafs cloud asks. ask_taf's button shows only then.</summary>
    public Func<string, bool>? UsesTaf { get; set; }

    /// <summary>Whether Home has been read, its list of tafs empty or not: only then is a taf it lacks said to be gone.</summary>
    public Func<bool>? HomeRead { get; set; }

    UIElement AskTafCard(CoachCard card)
    {
        var w = App.Words;
        var panel = new StackPanel { Spacing = 8 };
        AutomationProperties.SetAutomationId(panel, "coach.ask-taf." + card.Id);
        var tafs = Tafs?.Invoke() ?? [];
        var listed = card.TafId is { } id ? tafs.FirstOrDefault(t => t.Id == id) : null;
        if (listed is not null)
        {
            var name = Words(listed.Name, 13, "TafsSoftText");
            name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            panel.Children.Add(name);
        }
        // The person's words stay, whatever became of the taf.
        var said = Words(card.Text ?? "", 15, "TafsInkText");
        said.IsTextSelectionEnabled = true;
        panel.Children.Add(said);
        // Gone, under them, once Home is read (an account with no taf included) and it isn't there, or the card names none.
        // Home not read yet says nothing of the taf.
        if (listed is null && (card.TafId is null || HomeRead?.Invoke() == true))
        {
            panel.Children.Add(Words(w.Get("taf.gone"), 14, "TafsSoftText"));
            return Carded(panel);
        }
        if (listed is not null && card.Text?.Trim() is { Length: > 0 } words && UsesTaf?.Invoke(listed.Id) == true)
        {
            var open = new Button
            {
                Content = w.Get("record.open_taf_chat"), Style = (Style)Application.Current.Resources["TafsPrimary"],
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetAutomationId(open, "coach.ask-taf.open." + card.Id);
            open.Click += (_, _) => TafChosenWith?.Invoke(listed.Id, words);
            panel.Children.Add(open);
        }
        return Carded(panel);
    }

    static Border Carded(UIElement child) =>
        new() { Style = (Style)Application.Current.Resources["TafsCard"], Child = child };
}
