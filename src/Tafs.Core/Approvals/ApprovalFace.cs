using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>
/// A new taf's approval as one sentence and Approve (design/one-sentence-approval-mockup): what's on its face, above "What it may
/// do", which opens the whole Card before Approve. Every line is KIFF's, as it marks it; nothing here decides by its own words
/// which line stays in sight.
/// </summary>
/// <param name="Sentence">The job, in one sentence, as KIFF's card heads it: the taf by its name, and the job where KIFF quotes it.</param>
/// <param name="WorksIn">The apps it joins, each with its account, as KIFF's connection lines say them.</param>
/// <param name="ByItself">What it does by itself that can't be taken back, each line or each marked term as KIFF serves it.</param>
public sealed record ApprovalFace(string Sentence, IReadOnlyList<string> WorksIn, IReadOnlyList<string> ByItself)
{
    /// <summary>
    /// The face of <paramref name="draft"/>'s approval: none unless KIFF says its lines carry the marks (<c>says_in_sight</c>), and none
    /// on a Card approved next, so the whole card is drawn as before. A line KIFF marks is on the face whole, or as its marked terms
    /// where it marks some, in their order; a connection line says where it works; nothing else is.
    /// </summary>
    public static ApprovalFace? Of(WordBook w, AgentDraft draft, bool next)
    {
        if (next || !draft.SaysInSight || draft.MayDoLines.Count == 0) return null;
        var worksIn = draft.MayDoLines.Where(l => l.Category == "connection").Select(l => l.Words).ToList();
        var byItself = draft.MayDoLines.Where(l => l.Category != "connection")
            .SelectMany(l => l.Terms.Any(t => t.InSight) ? l.Terms.Where(t => t.InSight).Select(t => t.Words)
                : l.InSight ? [l.Words] : [])
            .ToList();
        // The draft's own heading, as the whole card draws it: the taf by its name now, with KIFF's quote of the job where it sends one.
        return new ApprovalFace(draft.Heading(w).Text, worksIn, byItself);
    }

    /// <summary>
    /// Whether the face holds every line and term KIFF marks, so a yes is never given to a drawing that left one out: Approve stands
    /// only when it does. A marked term counts as drawn where its line is drawn whole.
    /// </summary>
    public static bool HoldsEveryMark(ApprovalFace face, AgentDraft draft) =>
        draft.MayDoLines.Where(l => l.Category != "connection").All(l =>
            l.Terms.Where(t => t.InSight).All(t => face.ByItself.Contains(t.Words) || face.ByItself.Contains(l.Words))
            && (!l.InSight || face.ByItself.Contains(l.Words) || (l.Terms.Count > 0 && l.Terms.Where(t => t.InSight).Any())));
}
