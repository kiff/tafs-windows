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
        // Choose a plan, the desktop's wide view.
        ["plans.month_vat_included"] = "a month, VAT included",
        ["plans.per_thousand"] = "{price} per 1,000",
        ["plans.what_you_get"] = "What you get",
        ["plans.current"] = "Current plan",
        ["plans.choose"] = "Choose {plan} · {price} a month",
        ["plans.buy_on_web"] = "Buy on kiff.dev",
        ["plans.compare"] = "Compare plans",
        // Get tafs ready, at the top of Home.
        ["ready.title"] = "Get tafs ready",
        ["ready.progress"] = "{done} of {total} done",
        ["ready.plan.title"] = "Choose a plan",
        ["ready.plan.why"] = "Credits for your tafs' AI each month.",
        ["ready.plan.button"] = "Choose",
        ["ready.alerts.title"] = "Turn on alerts",
        ["ready.alerts.why"] = "So a yes never waits, on your phone or watch.",
        ["ready.alerts.button"] = "Turn on",
        ["ready.app.title"] = "Connect your first app",
        ["ready.app.why"] = "Your helpdesk, shop, mail or CRM: where the work is.",
        ["ready.app.button"] = "Connect",
        ["ready.job.title"] = "Tell Coach the first job",
        ["ready.job.why"] = "In your own words, or pick a ready-made one.",
        ["ready.job.button"] = "Start",
        ["ready.card.title"] = "Sign the first Card",
        ["ready.card.why"] = "What the taf does alone, asks first, and never does.",
        ["ready.card.button"] = "Review",
        ["ready.optional"] = "Optional: add Chrome, your computer or your watch",
        ["ready.show"] = "Show",
        ["ready.leaves"] = "The checklist leaves Home once every step is done, or when you hide it.",
        // The desktop's own: a computer has no alerts of its own to turn on, and the optional steps need a name and a button.
        ["ready.alerts.on_phone"] = "Turn alerts on in the tafs app on your phone.",
        ["ready.hide"] = "Hide",
        ["ready.chrome.title"] = "Add Chrome",
        ["ready.computer.title"] = "Add your computer",
        ["ready.watch.title"] = "Add your watch",
        ["ready.add"] = "Add",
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
