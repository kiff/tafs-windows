using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// A question that ran out (<c>ran_out</c> on Home, kiff/tafs docs/api.md › A question that ran out): a call KIFF held whose person
/// didn't answer in time. KIFF closed it, so nothing was done, and no yes reaches it any more.
/// </summary>
/// <param name="Amount">KIFF's own words for how much, where it held a sum: none made up where it didn't.</param>
/// <param name="About">What the taf said it was for, drawn as the taf's.</param>
/// <param name="Money">A call that moves money: "Nothing was paid.", where any other says "Nothing was done.".</param>
public sealed record RanOut(string Id, string Taf, string TafName, string Title, string? Amount, string? About, DateTimeOffset Asked,
    DateTimeOffset EndedAt, bool Money);

/// <summary>The two ways on. Neither answers the old question, and neither is signed: nothing is approved by them.</summary>
public enum RanOutPress
{
    /// <summary>The taf starts again with that one piece of work, in a chat of its own, and asks anew if it has to.</summary>
    DoItNow,

    /// <summary>It's set aside, once for the whole account.</summary>
    LeaveIt,
}

/// <summary>A question that ran out, as drawn (design/a-question-that-ran-out-mockup): never as something about to happen.</summary>
public sealed record RanOutLines(string Label, string Title, string TafName, string? About, string Nothing, string Times, string DoItNow, string LeaveIt);

/// <summary>What Home said of them: the rows, and whether tafs cloud couldn't read them, which is never the same as none.</summary>
public sealed record RanOuts(IReadOnlyList<RanOut> Rows, bool Unread)
{
    public static readonly RanOuts None = new([], false);

    /// <summary>
    /// Home's questions that ran out, in tafs cloud's order, once for each. One that doesn't read whole is left out alone, never the list
    /// with it; a <c>nothing</c> this app doesn't know keeps its row, as "Nothing was done.", true of any of them.
    /// </summary>
    public static RanOuts Read(JsonElement home)
    {
        var rows = new List<RanOut>();
        foreach (var r in Lenient.Array(home, "ran_out"))
        {
            if (r.ValueKind != JsonValueKind.Object) continue;
            var taf = Lenient.Field(r, "taf") ?? default;
            if (Said(r, "id") is { } id && Said(taf, "id") is { } of && Said(taf, "name") is { } name && Said(r, "title") is { } title
                && Lenient.At(r, "asked") is { } asked && Lenient.At(r, "ran_out") is { } ended && rows.All(had => had.Id != id))
                rows.Add(new(id, of, name, title, Said(r, "amount"), Said(r, "about"), asked, ended, Lenient.Text(r, "nothing") == "paid"));
        }
        return new(rows, Lenient.Bool(home, "ran_out_unread"));
    }

    /// <summary>Those that couldn't be read now, over <paramref name="before"/>: what stood stays, and it says that it couldn't be read.</summary>
    public RanOuts Over(RanOuts before, bool unread) => unread ? new(Rows.Count > 0 ? Rows : before.Rows, true) : this;

    /// <summary>One taf's, for its own chat, where each stands for its week: in tafs cloud's order, and never another taf's.</summary>
    public IReadOnlyList<RanOut> Of(string taf) => Rows.Where(r => r.Taf == taf).ToList();

    static string? Said(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && Lenient.Text(o, name) is { } t && KiffHeld.Visible(t).Trim() is { Length: > 0 } said ? said : null;

    /// <summary>Where a press goes: <c>POST /v1/tafs/{taf}/holds/{id}/again</c>, or <c>…/leave</c>, with <c>{}</c>.</summary>
    public static string Path(RanOut r, RanOutPress press) =>
        $"/v1/tafs/{CloudRead.PathPart(r.Taf)}/holds/{CloudRead.PathPart(r.Id)}/{(press == RanOutPress.DoItNow ? "again" : "leave")}";

    /// <summary>
    /// Whether the question is over after a press: tafs cloud took it, or says by its code that it was over already, answered on another
    /// device or a week old. Any other refusal, a 409 for a taf that waits for its Start among them, leaves the question, and is said on it.
    /// </summary>
    public static bool Over(CloudRead answer) => answer.Answer is not null || answer.Code == "ran_out_over";

    public static RanOutLines Lines(WordBook w, RanOut r, DateTimeOffset now, TimeZoneInfo zone) => new(
        w.Get("needs_you.ran_out.label"), r.Amount is { } much ? $"{r.Title} · {much}" : r.Title, r.TafName, r.About,
        w.Get(r.Money ? "needs_you.ran_out.nothing_paid" : "needs_you.ran_out.nothing_done"),
        w.Get("needs_you.ran_out.asked", ("time", ChatTime.Deadline(r.Asked, now, zone, w))) + " · "
            + w.Get("needs_you.ran_out.ran_out", ("time", ChatTime.Deadline(r.EndedAt, now, zone, w))),
        w.Get("needs_you.ran_out.do_it_now"), w.Get("needs_you.ran_out.leave_it"));
}
