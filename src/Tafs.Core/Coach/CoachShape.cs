using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

public enum ShapeStepState { Done, NeedsYou, Now, ToDo, Failed, Skipped }

/// <summary>A step of the plan, or what Coach asked of the person, and where it stands.</summary>
public sealed record ShapeStep(string Label, ShapeStepState State);

public enum ShapeToolState { Connected, SignedIn, Waiting, Declined, Failed }

/// <summary>A vendor the conversation connects, from planque's grant: where it stands, planque's words for that once it failed, and its tools once connected.</summary>
public sealed record ShapeTool(string Id, string Vendor, ShapeToolState State, string? Said, IReadOnlyList<string> Actions);

/// <summary>The taf's Card as KIFF drafted it: a draft until the person approves it, and signed for good after, its key claimed or not.</summary>
public sealed record ShapeCard(string Title, IReadOnlyList<string> Lines, bool Signed);

/// <summary>
/// What Coach's conversation has made so far, for "Taking shape" beside it on a wide panel, as the iPad's
/// <c>SetupShape</c>: the taf's name, the plan, the tools it connects and the Card KIFF drafted. Read only from what this PC
/// already holds (the thread, planque's grants and KIFF's drafts); nothing here asks a server for more.
/// </summary>
public sealed record CoachShape(string? Name, string? Title, IReadOnlyList<ShapeStep> Steps, IReadOnlyList<ShapeTool> Tools, ShapeCard? Card)
{
    public bool IsEmpty => Name is null && Steps.Count == 0 && Tools.Count == 0 && Card is null;

    /// <summary>The cards that ask the person something, in the order they came: what the plan is when Coach shows none.</summary>
    static readonly string[] Asks = ["approval", "sign_in", "questions", "confirm"];

    /// <summary>The card waiting for the person: the latest that waits on them, not answered nor drawn again since, of a kind that asks something, and whose connection they haven't said no to.</summary>
    public static ShownCard? Waiting(CoachThread thread, IReadOnlyList<PlanqueGrant> grants) =>
        thread.Shown.LastOrDefault(c => c.Card.Waits == "owner" && c.Answer is null && Asks.Contains(c.Card.Kind) && !ApprovalCard.Replaced(thread, c.Card.Id)
            && !grants.Any(g => g.Declined && g.Id == c.Card.Grant));

    /// <summary>
    /// The pinned bar's words for that card, as the iPad's <c>NeedsYouBar</c>: approve at its vendor, sign in at it, let Coach
    /// drive, or a question. The vendor is planque's for the grant, else the card's service.
    /// </summary>
    public static string NeedsYouBar(WordBook w, CoachCard c, IReadOnlyList<PlanqueGrant> grants)
    {
        var vendor = grants.FirstOrDefault(g => g.Id == c.Grant)?.Vendor ?? c.Service;
        return c.Kind switch
        {
            "approval" => w.Get("coach.needs_you_approve") + (vendor is { Length: > 0 } a ? " " + a : ""),
            "sign_in" => w.Get("coach.sign_in.eyebrow") + (vendor is { Length: > 0 } b ? " · " + b : ""),
            "drive" => w.Get("drive.needs_you_let_coach_drive"),
            _ => w.Get("coach.needs_you_question"),
        };
    }

    /// <summary>
    /// A card tafs cloud ended with nothing to ask again (<c>ended</c> with no <c>again</c>), answered or not: what it asked stands nowhere
    /// in the panel, its step and its tool alike. tafs cloud says which are over; nothing here works it out from planque's states.
    /// </summary>
    static bool Gone(CoachCard c) => c.Ended is { Again: null };

    public static CoachShape Of(WordBook w, CoachThread thread, IReadOnlyList<PlanqueGrant> grants, IReadOnlyDictionary<string, AgentDraft> drafts)
    {
        var shown = thread.Shown;
        // The taf that was made last, until the chat begins another: from that one's card on, KIFF's name for it, and never the last one's.
        var made = shown.Select((c, i) => (c.Card, At: i)).LastOrDefault(c => c.Card is { Kind: "result", Taf: not null });
        var next = shown.Skip(made.Card is null ? 0 : made.At + 1).Select(s => s.Card).LastOrDefault(c => c.Kind == "approval" && c.Draft is not null
            && ApprovalCard.State(thread, c, grants.FirstOrDefault(g => g.Id == c.Grant)).State != ApprovalState.Declined);
        var name = made.Card is null || next is null ? made.Card?.Taf?.Name : drafts.GetValueOrDefault(next.Draft!)?.Label;
        // The card waiting for the person: the latest that waits on them, not answered.
        var waiting = Waiting(thread, grants);

        string? title = null;
        List<ShapeStep> steps;
        if (thread.Plan is { } plan)
        {
            // The plan, as Coach keeps it. Its step at work waits for the person when a card does.
            title = plan.Card.Title;
            var waited = false;
            steps = (plan.Card.Steps ?? []).Select(step =>
            {
                switch (step.Status)
                {
                    case "done": return new ShapeStep(step.Label, ShapeStepState.Done);
                    case "failed": return new ShapeStep(step.Label, ShapeStepState.Failed);
                    case "skipped": return new ShapeStep(step.Label, ShapeStepState.Skipped);
                    case "active":
                        var needsYou = waiting is not null && !waited;
                        waited |= needsYou;
                        return new ShapeStep(step.Label, needsYou ? ShapeStepState.NeedsYou : ShapeStepState.Now);
                    default: return new ShapeStep(step.Label, ShapeStepState.ToDo);
                }
            }).ToList();
        }
        else
        {
            // No plan shown: what Coach asked of the person, and where each stands. A card Coach drew again is the step, and the one
            // before it is history, unless it had its yes: then it was a step of its own.
            steps = shown.Where(c => Asks.Contains(c.Card.Kind) && !Gone(c.Card)
                && (!ApprovalCard.Replaced(thread, c.Card.Id) || thread.AnswerTo(c.Card.Id) is { Failed: false, Text: not ("declined" or "not now") })).Select(ask =>
            {
                var c = ask.Card;
                var grant = grants.FirstOrDefault(g => g.Id == c.Grant);
                var vendor = grant?.Vendor ?? c.Service;
                var label = c.Kind switch
                {
                    // Its yes signs a taf's Card, with an app's connection or none: it's the job's, by the card's own title, else KIFF's
                    // for the draft, and never one app's.
                    "approval" when !string.IsNullOrWhiteSpace(c.Draft) => c.Title is { Length: > 0 } named ? named
                        : drafts.GetValueOrDefault(c.Draft)?.CardTitle(w) ?? w.Get("coach.answer.approve"),
                    "approval" => w.Get("coach.shape.approve_named", ("vendor", vendor ?? w.Get("coach.shape.the_connection"))),
                    "sign_in" => vendor is not null ? w.Get("coach.sign_in.at", ("vendor", vendor)) : w.Get("coach.sign_in.at_vendor"),
                    _ => c.Text ?? c.Title ?? w.Get("needs_you.answer"),
                };
                if (ReferenceEquals(ask, waiting)) return new ShapeStep(label, ShapeStepState.NeedsYou);
                var answered = thread.AnswerTo(c.Id) is not null || ask.Answer is not null;
                // A confirm answered, or written past: the conversation went on without it.
                if (c.Kind == "confirm") return new ShapeStep(label, answered ? ShapeStepState.Done : ShapeStepState.Skipped);
                if (c.Kind is "approval" or "sign_in")
                {
                    var (state, _) = c.Kind == "approval" ? ApprovalCard.State(thread, c, grant) : SignInCard.State(thread, c, grant);
                    // Over with no answer: nobody has anything left to do on it.
                    if (EndedAsk.Of(thread, c, grant) is not null) return new ShapeStep(label, ShapeStepState.Skipped);
                    return new ShapeStep(label, state switch
                    {
                        ApprovalState.Done => ShapeStepState.Done,
                        ApprovalState.Declined or ApprovalState.Noted => ShapeStepState.Skipped,
                        ApprovalState.Failed => ShapeStepState.Failed,
                        _ => ShapeStepState.ToDo,
                    });
                }
                return new ShapeStep(label, answered ? ShapeStepState.Done : ShapeStepState.ToDo);
            }).ToList();
        }

        // The latest draft an approval names that KIFF has shown this PC, with tools. One its person declined waits for nobody: then
        // the latest that was signed, if any.
        var drafted = shown.Where(s => s.Card.Kind == "approval" && s.Card.Draft is not null)
            .Select(s => (s.Card, Draft: drafts.GetValueOrDefault(s.Card.Draft!))).Where(d => d.Draft is not null && d.Draft.NoTools != true).ToList();
        var draft = drafted.LastOrDefault().Draft;
        if (draft is { Signed: false } && drafted[^1].Card is var last
            && ApprovalCard.State(thread, last, grants.FirstOrDefault(g => g.Id == last.Grant)).State == ApprovalState.Declined)
            draft = drafted.LastOrDefault(d => d.Draft!.Signed).Draft;

        // The grants the conversation's cards name, in the order they came, each once, but a card tafs cloud ended with nothing to ask
        // again (Gone): a yes that failed and gave way to a later card for the same app is that, by tafs cloud's word, and none here.
        // Then the rest of that draft's connections, in its order: a whole job's card names its first app alone, and the draft each
        // app it connects, so a job whose apps were all connected already lists every one.
        var named = shown.Where(s => !Gone(s.Card)).Select(s => s.Card.Grant).OfType<string>()
            .Concat(draft?.Connections.Select(c => c.Grant) ?? []).Distinct().Select(id => grants.FirstOrDefault(g => g.Id == id)).OfType<PlanqueGrant>().ToList();
        var tools = new List<ShapeTool>();
        foreach (var grant in named)
        {
            var state = grant.Connected ? ShapeToolState.Connected
                : grant.Declined ? ShapeToolState.Declined
                : grant.Status is "failed" or "disconnected" ? ShapeToolState.Failed
                : grant.HoldsSignIn ? ShapeToolState.SignedIn
                : ShapeToolState.Waiting;
            tools.Add(new ShapeTool(grant.Id, grant.Vendor, state, state == ShapeToolState.Failed ? grant.Said : null,
                grant.Connected ? grant.Request.Tools.Select(t => t.Title ?? t.Name ?? t.Tool).ToList() : []));
        }

        var card = draft is null ? null : new ShapeCard(draft.CardTitle(w), draft.CardLines.SelectMany(l => l).ToList(), draft.Signed);
        return new(name, title, steps, tools, card);
    }
}
