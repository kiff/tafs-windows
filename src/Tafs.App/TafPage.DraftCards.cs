using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Approvals;
using Tafs.Core.Words;

namespace Tafs.App;

public sealed partial class TafPage
{
    /// <summary>
    /// What a draft's yes is for, as the owner reads it before it: KIFF's own lines, what a change takes away and what stays among
    /// them, as the card in Coach's chat has them (<see cref="MayDoView"/>). Where KIFF gave none, each Card's own: its new Cards
    /// as one, "A new Card"; each Card it revises as it is now and as it will be ("Changes a Card", Now, After); one re-issued as
    /// it is, "Unchanged", its terms once. Each in a panel of its own, in the draft's order (<see cref="AgentDraft.Shown"/>).
    /// </summary>
    StackPanel DraftCards(AgentDraft draft, WordBook w)
    {
        var all = new StackPanel { Spacing = 14 };
        // What the taf is for is signed with its Cards, so it's read above them.
        if (draft.Heading(w) is { Quoted: true } said) all.Children.Add(Words(said.Text, 14, "TafsInkText"));
        if (draft.OnSheet(w) is { } mayDo)
        {
            all.Children.Add(MayDoView.Section(mayDo, folds, draft.Id, key => ChatViews.ThemeBrush(ActualTheme, key)));
            return all;
        }
        foreach (var shown in draft.Shown())
        {
            var inside = new List<Microsoft.UI.Xaml.UIElement>();
            switch (shown.Kind)
            {
                case DraftShownKind.Unchanged:
                    // Re-issued as it is: its terms once, not a now and after.
                    inside.Add(EyebrowText(w.Get("version.unchanged")));
                    inside.AddRange(shown.Lines.Select(l => Words(l, 14, "TafsSoftText")));
                    break;
                case DraftShownKind.Changes:
                    inside.Add(EyebrowText(w.Get("version.changes_card")));
                    inside.Add(Small(w.Get("version.now")));
                    inside.AddRange(shown.Now.Select(l => Words(l, 14, "TafsSoftText")));
                    inside.Add(Small(w.Get("version.after")));
                    inside.AddRange(shown.Lines.Select(Strong));
                    break;
                default:
                    inside.Add(EyebrowText(w.Get("version.new_card")));
                    inside.AddRange(shown.Lines.Select(Strong));
                    break;
            }
            all.Children.Add(Panel([.. inside]));
        }
        return all;

        static TextBlock Strong(string line)
        {
            var t = Words(line, 14, "TafsInkText");
            t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            return t;
        }

        static TextBlock Small(string text)
        {
            var t = Words(text, 12, "TafsDimText");
            t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            return t;
        }
    }

    static TextBlock EyebrowText(string text) => new() { Text = text, Style = Look("TafsEyebrow") };
}
