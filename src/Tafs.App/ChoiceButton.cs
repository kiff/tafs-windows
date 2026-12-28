using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace Tafs.App;

/// <summary>
/// One of several choices of which one stands: a segment, a filter, a day. A button that tells Narrator whether it's the one chosen
/// (the SelectionItem pattern), so Narrator says "selected" in its own language, and not a word of ours in English.
/// </summary>
sealed partial class ChoiceButton : Button
{
    bool chosen;

    /// <summary>Whether this is the choice that stands now; what it looks like is its style's.</summary>
    public bool Chosen
    {
        get => chosen;
        set
        {
            if (chosen == value) return;
            chosen = value;
            if (FrameworkElementAutomationPeer.FromElement(this) is ChoicePeer peer)
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !value, value);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChoicePeer(this);

    sealed partial class ChoicePeer(ChoiceButton owner) : ButtonAutomationPeer(owner), ISelectionItemProvider
    {
        public bool IsSelected => owner.chosen;

        /// <summary>None: the choices stand side by side, with no list of their own around them.</summary>
        public IRawElementProviderSimple? SelectionContainer => null;

        /// <summary>Choosing is the button's own press. One that's chosen already stays: some let go when they're pressed again.</summary>
        public void Select()
        {
            if (!owner.chosen) Invoke();
        }

        public void AddToSelection() => Select();

        /// <summary>One of them always stands, so none is taken away by itself.</summary>
        public void RemoveFromSelection() { }

        protected override object GetPatternCore(PatternInterface pattern) =>
            pattern == PatternInterface.SelectionItem ? this : base.GetPatternCore(pattern);
    }
}
