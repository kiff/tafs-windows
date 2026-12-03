using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Home;

/// <summary>Where a step of Get tafs ready goes when its button is pressed, on the desktop.</summary>
public enum ReadyGoes
{
    /// <summary>No button here (a watch is added from the phone).</summary>
    None,
    /// <summary>Choose a plan, with its Get {plan} on kiff.dev.</summary>
    Plans,
    /// <summary>No push on a computer: the step says to turn alerts on in the tafs app on the phone, in place of a button.</summary>
    AlertsOnPhone,
    ConnectApps,
    /// <summary>Coach, on a new conversation for the first job.</summary>
    Coach,
    /// <summary>Coach, where a taf's Card is drafted and signed: a computer has no other place that signs one.</summary>
    Card,
    Chrome,
    /// <summary>Adding this computer with the phone.</summary>
    Pairing,
}

/// <summary>A step of Get tafs ready: its id, whether it's done (unknown isn't), and whether it's optional (not counted).</summary>
public sealed record ReadyStep(string Id, bool Done, bool Optional);

/// <summary>A step as drawn: its title, its why-line (none for an optional one), and its button, or the line in its place.</summary>
public sealed record ReadyLine(ReadyStep Step, string Title, string? Why, string? Button, string? InPlace, ReadyGoes Goes);

/// <summary>
/// Get tafs ready, at the top of Home: tafs cloud's <c>GET /v1/ready</c> for the person asking, read as Home is. Each step is
/// ticked from the server's state, never a local flag. <c>unknown</c> counts as not done and is drawn as to do; a step id the app
/// doesn't know is skipped, and so is one listed twice. The count is over the steps that aren't optional; the optional ones sit
/// behind Show. It leaves Home once every counted step is done, or when the person hides it; a read that fails hides it too.
/// </summary>
public sealed record ReadyList(IReadOnlyList<ReadyStep> Steps)
{
    public const string Path = "/v1/ready";

    /// <summary>The step ids the app draws, in tafs cloud's order.</summary>
    public static readonly IReadOnlyList<string> Known = ["plan", "alerts", "app", "job", "card", "chrome", "computer", "watch"];

    public IReadOnlyList<ReadyStep> Counted => Steps.Where(s => !s.Optional).ToList();
    public IReadOnlyList<ReadyStep> Optionals => Steps.Where(s => s.Optional).ToList();
    public int Done => Counted.Count(s => s.Done);
    public int Total => Counted.Count;
    public int Left => Total - Done;

    /// <summary>Every counted step done; never for a list with none counted (an empty list is never complete).</summary>
    public bool Complete => Total > 0 && Left == 0;

    /// <summary>Whether Home shows it: some counted step left, and not hidden here.</summary>
    public bool Shows(bool hidden) => !hidden && Left > 0;

    /// <summary>tafs cloud's read as it came: only a 2xx with an answer is read; anything else is none, and hides the checklist.</summary>
    public static ReadyList? Of(CloudRead? read) =>
        read is { Answer: { } answer, Status: >= 200 and <= 299 } ? Read(answer) : null;

    /// <summary>tafs cloud's answer; none when it isn't an object with a list of steps.</summary>
    public static ReadyList? Read(JsonElement answer)
    {
        if (Lenient.Field(answer, "steps") is not { ValueKind: JsonValueKind.Array } listed) return null;
        var steps = new List<ReadyStep>();
        foreach (var s in listed.EnumerateArray())
        {
            if (Lenient.Text(s, "id") is not { } id || !Known.Contains(id) || steps.Any(t => t.Id == id)) continue;
            steps.Add(new ReadyStep(id, Lenient.Text(s, "state") == "done", Lenient.Bool(s, "optional")));
        }
        return new(steps);
    }

    /// <summary>Where a step's button goes on the desktop.</summary>
    public static ReadyGoes Goes(string id) => id switch
    {
        "plan" => ReadyGoes.Plans,
        "alerts" => ReadyGoes.AlertsOnPhone,
        "app" => ReadyGoes.ConnectApps,
        "job" => ReadyGoes.Coach,
        "card" => ReadyGoes.Card,
        "chrome" => ReadyGoes.Chrome,
        "computer" => ReadyGoes.Pairing,
        _ => ReadyGoes.None,
    };

    /// <summary>"3 of 5 done".</summary>
    public string Progress(WordBook w) => w.Get("ready.progress",
        ("done", Done.ToString(Locale.Culture(w.Language))), ("total", Total.ToString(Locale.Culture(w.Language))));

    /// <summary>How far along, 0 to 1, for the progress bar.</summary>
    public double Fraction => Total == 0 ? 0 : (double)Done / Total;

    /// <summary>
    /// Each step as drawn: a counted one with its title, why-line and button (alerts with its line in the button's place); an
    /// optional one with its title, and Open (the word book's <c>setup.open</c>, as on Linux) where this computer has a screen for it:
    /// Chrome and the computer; the watch has none. A done step keeps its title and has no button.
    /// </summary>
    public static ReadyLine Line(WordBook w, ReadyStep step)
    {
        var goes = Goes(step.Id);
        var title = Title(w, step.Id);
        if (step.Optional)
            return new(step, title, null, !step.Done && goes != ReadyGoes.None ? w.Get("setup.open") : null, null, goes);
        var why = w.Get($"ready.{step.Id}_why");
        if (step.Done || goes == ReadyGoes.None) return new(step, title, why, null, null, goes);
        return goes == ReadyGoes.AlertsOnPhone
            ? new(step, title, why, null, w.Get("ready.alerts_desktop"), goes)
            : new(step, title, why, Button(w, step.Id), null, goes);
    }

    /// <summary>A step's title: the word book's own where it has the line already, else the 1.2 batch's <c>ready.{id}</c>.</summary>
    static string Title(WordBook w, string id) => id switch
    {
        "plan" => w.Get("usage.choose_plan"),
        "alerts" => w.Get("needs_you.turn_alerts"),
        "chrome" => w.Get("chrome.pair"),
        _ => w.Get($"ready.{id}"),
    };

    /// <summary>A counted step's button: Choose, Connect and Start are the word book's, Review the 1.2 batch's; any other is Open, as an optional step's.</summary>
    static string Button(WordBook w, string id) => id switch
    {
        "plan" => w.Get("common.choose"),
        "app" => w.Get("connect.apps.connect"),
        "job" => w.Get("coach.start"),
        "card" => w.Get("ready.review"),
        _ => w.Get("setup.open"),
    };
}
