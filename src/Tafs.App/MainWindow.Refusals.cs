using System.Text.Json;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Needs you's refusal cards (Home's <c>refusals</c>), as the phones': a taf's fill and click KIFF refused because it's closed
/// on its Card. Its button opens Coach about the taf with tafs cloud's message in the box, for the owner to send: Coach drafts
/// the Card's change, and the owner signs it. Nothing is sent from the card.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Home's refusals, as tafs cloud last listed them.</summary>
    IReadOnlyList<Refusal> refusals = [];

    /// <summary>Home's refusals read again, with each Home read.</summary>
    void ReadRefusals(JsonElement home)
    {
        refusals = Refusals.Read(home);
        ShowRefusals();
    }

    /// <summary>
    /// Drawn on Needs you when it shows, for everybody tafs cloud counts one for: whoever manages the taf. Its button is there only for
    /// someone who may use Coach, never one that does nothing.
    /// </summary>
    void ShowRefusals()
    {
        if (Pages.Content is NeedsYouPage page) page.ShowRefusals(sample ? [] : refusals, mayUseCoach);
    }

    /// <summary>
    /// Add it to its Card, as the phones' <c>askCoachAbout</c>: a new conversation about the taf, with tafs cloud's message in
    /// the box, for the owner to read, change and send.
    /// </summary>
    void AskCoachAbout(Refusal refusal)
    {
        if (!mayUseCoach) return;
        if ((refusal.TafName ?? home?.Tafs.FirstOrDefault(t => t.Id == refusal.AskTaf)?.Name) is { } name)
        {
            CoachMode.Improve(refusal.AskTaf, name);
            CoachMode.Write(refusal.AskMessage, newConversation: false);
        }
        else CoachMode.Write(refusal.AskMessage, newConversation: true);
    }

    /// <summary>Signed out: no refusal is kept for the next account.</summary>
    void ForgetRefusals() => refusals = [];
}
