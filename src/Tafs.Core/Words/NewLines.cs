namespace Tafs.Core.Words;

/// <summary>
/// The lines Choose a plan and Get tafs ready need that the pinned word book doesn't have yet, each under the key it's asked
/// for in the shared repository's <c>app/strings</c> (docs/words-and-contracts.md lists them). Each is read from the word book
/// first: once the pin has a key, its line is the word book's, in every language, and its English here is no longer read.
/// Until then the line is this English. Nothing else in the app reads words this way.
/// </summary>
public static class NewLines
{
    /// <summary>Each key and its English, as the word book is asked to have it.</summary>
    public static readonly IReadOnlyDictionary<string, string> English = new Dictionary<string, string>
    {
        // Choose a plan, the desktop's wide view. "Choose a plan" itself is the word book's usage.choose_plan.
        ["plans.a_month_vat"] = "a month, VAT included",
        ["plans.per_thousand"] = "{price} per {thousand} credits",
        ["plans.what_you_get"] = "What you get",
        ["plans.choose_price"] = "Choose {plan} · {price} a month",
        ["plans.buy_web"] = "Buy on kiff.dev",
        ["plans.compare"] = "Compare plans",
        // Not in the word book's batch yet: kept under this key, in English, until it is.
        ["plans.current"] = "Current plan",
        // Get tafs ready, at the top of Home. The plan's and alerts' titles are the word book's usage.choose_plan and
        // needs_you.turn_alerts, Chrome's chrome.pair; the buttons common.choose, connect.apps.connect and coach.start; Show and
        // Hide record.show and record.hide.
        ["ready.title"] = "Get tafs ready",
        ["ready.progress"] = "{done} of {total} done",
        ["ready.plan_why"] = "Credits for your tafs' AI each month.",
        ["ready.alerts_why"] = "So you know at once when a taf needs your yes.",
        ["ready.app"] = "Connect your first app",
        ["ready.app_why"] = "Your helpdesk, shop, mail or CRM: where the work is.",
        ["ready.job"] = "Tell Coach the first job",
        ["ready.job_why"] = "In your own words, or pick a ready-made one.",
        ["ready.card"] = "Sign the first Card",
        ["ready.card_why"] = "What the taf does alone, asks first, and never does.",
        ["ready.review"] = "Review",
        ["ready.optional"] = "Optional: add Chrome, your computer or your watch",
        ["ready.leaves"] = "The checklist leaves Home once every step is done, or when you hide it.",
        // A computer has no alerts of its own to turn on: this line takes the alerts button's place.
        ["ready.alerts_desktop"] = "Turn alerts on in the tafs app on your phone.",
        ["ready.computer"] = "Add your computer",
        ["ready.watch"] = "Ask something from your watch",
    };

    /// <summary>The word book's line for <paramref name="key"/> when the pin has it, else its English, filled the same way.</summary>
    public static string Get(WordBook w, string key, params (string Name, string Value)[] values)
    {
        if (w.Has(key)) return w.Get(key, values);
        var text = English[key];
        foreach (var (name, value) in values) text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);
        return text;
    }
}
