using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Account;

namespace Tafs.App;

/// <summary>
/// The AI-data consent's screen, as the iPad's <c>AIConsentView</c>: its title and lines, Allow (for this version) and Not now; for a
/// yes at an earlier version, what's new above the current version's lines.
/// </summary>
static class ConsentDialog
{
    /// <summary>Allow answered; Not now, or closed, not.</summary>
    public static async Task<bool> AskAsync(XamlRoot root, AiConsent ai)
    {
        var lines = new StackPanel { Spacing = 10 };
        // A yes at an earlier version: what's new on top, then the current version's lines, as Android's sheet.
        var upgrade = ai.UpgradeDrawable ? ai.Upgrade : null;
        if (upgrade is not null)
        {
            var whatsNew = new TextBlock { Text = upgrade.WhatsNew, TextWrapping = TextWrapping.Wrap, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            AutomationProperties.SetAutomationId(whatsNew, "ai-consent.whats-new");
            lines.Children.Add(whatsNew);
        }
        foreach (var line in upgrade?.Lines ?? ai.Words.Lines) lines.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, FontSize = 14 });
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = ai.Words.Title, Content = new ScrollViewer { Content = lines, MaxHeight = 420 },
            PrimaryButtonText = ai.Words.Allow, CloseButtonText = ai.Words.NotNow.Length > 0 ? ai.Words.NotNow : App.Words.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        AutomationProperties.SetAutomationId(dialog, "ai-consent");
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
