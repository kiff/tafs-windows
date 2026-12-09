using System.Globalization;
using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.Protect;

/// <summary>What a held act is served as (the protect-the-job design, frames J3, J4 and J5).</summary>
public enum AskKind
{
    /// <summary>Should it do this step? With the answers served.</summary>
    Ask,
    /// <summary>The person's own step (a sign-in, a payment, a secret field, or anything unreadable): no answers here.</summary>
    Handed,
    /// <summary>Clearly outside the job: not done, with no retry.</summary>
    RefusedOutsideJob,
    /// <summary>An uncertain step with nobody to answer: the run stopped, and the question goes to Needs you.</summary>
    NobodyThere,
    /// <summary>The run went further than the job looked: Carry on or Stop.</summary>
    PastTheJob,
}

/// <summary>One answer as served, and whether this device signs it.</summary>
public sealed record AskAnswer(string Id, bool Signed);

/// <summary>One field the request sends, its value as tafs cloud served it (a secret already shown as ••••).</summary>
public sealed record AskField(string Name, string Value);

/// <summary>Where the request goes, served only when it isn't one of the job's sites (bound (a)).</summary>
public sealed record AskRecipient(string Host, string Path)
{
    /// <summary>The host and its path, as the person reads an address: the host alone for the root.</summary>
    public string Shown => Path is "" or "/" ? Host : Host + Path;
}

/// <summary>
/// The ask a held act is served as, as tafs cloud's <c>serveAsk</c> answers it (kiff/tafs
/// <c>runtime/src/cloud/protect-ask.ts</c>, walked by <c>vectors/protect-ask.json</c>). The app draws what's served and decides
/// nothing: which answers there are, which are signed, and which values are masked all come from tafs cloud. Reading is
/// strict the other way only: anything this app can't read lands where tafs cloud puts what it can't read, handed to the
/// person, so an answer the app doesn't know is never drawn and nothing is drawn wider than served.
/// </summary>
public sealed record ServedAsk(
    AskKind Kind,
    string? Category,
    string? Site,
    IReadOnlyList<AskField> Fields,
    AskRecipient? Recipient,
    IReadOnlyList<AskAnswer> Answers)
{
    /// <summary>The categories an ask names its act by (<c>protect.action.*</c>); sign-in and money are always handed.</summary>
    public static readonly IReadOnlyList<string> Asked = ["read", "search", "change", "send", "data_leaving"];

    /// <summary>The categories that send nothing, the only ones "Always" can be drawn for.</summary>
    public static readonly IReadOnlyList<string> SendNothing = ["read", "search"];

    /// <summary>An ask's answers, in the order drawn.</summary>
    public static readonly IReadOnlyList<string> AskAnswers = ["just_this", "for_this_job", "always", "not_this"];

    /// <summary>Past the job's answers, in the order drawn.</summary>
    public static readonly IReadOnlyList<string> PastAnswers = ["carry_on", "stop"];

    /// <summary>The answers that refuse: never signed, as served.</summary>
    public static readonly IReadOnlyList<string> Refusals = ["not_this", "stop"];

    static readonly ServedAsk HandedUnread = new(AskKind.Handed, null, null, [], null, []);

    /// <summary>Handed, with nothing more read.</summary>
    public static ServedAsk Unreadable => HandedUnread;

    /// <summary>Reads what tafs cloud served. Anything it can't read is handed, never an ask with less in it.</summary>
    public static ServedAsk Of(JsonElement served)
    {
        if (served.ValueKind != JsonValueKind.Object) return HandedUnread;
        var kind = Text(served, "kind") switch
        {
            "ask" => AskKind.Ask,
            "handed" => AskKind.Handed,
            "refused_outside_job" => AskKind.RefusedOutsideJob,
            "nobody_there" => AskKind.NobodyThere,
            "past_the_job" => AskKind.PastTheJob,
            _ => (AskKind?)null,
        };
        if (kind is null) return HandedUnread;
        var category = Text(served, "category");
        var site = Text(served, "site");
        if (kind == AskKind.Handed) return new(AskKind.Handed, category, site, [], null, []);

        // Every kind but handed names its act: "{action} on {site}", or the step it stopped at.
        if (category is null || !Asked.Contains(category) || string.IsNullOrEmpty(site)) return HandedUnread;

        var fields = new List<AskField>();
        if (served.TryGetProperty("fields", out var fs))
        {
            if (fs.ValueKind != JsonValueKind.Array) return HandedUnread;
            foreach (var f in fs.EnumerateArray())
            {
                if (Text(f, "name") is not { Length: > 0 } name || Text(f, "value") is not { } value) return HandedUnread;
                fields.Add(new(name, value));
            }
        }

        AskRecipient? recipient = null;
        if (served.TryGetProperty("recipient", out var r))
        {
            // A send to somewhere this app can't name can't be asked about: handed, as tafs cloud hands no readable action.
            if (Text(r, "host") is not { Length: > 0 } host || Text(r, "path") is not { } path) return HandedUnread;
            recipient = new(host, path);
        }

        var known = kind switch
        {
            AskKind.Ask => AskAnswers.Where(a => a != "always" || SendNothing.Contains(category)).ToList(),
            AskKind.PastTheJob => PastAnswers.ToList(),
            _ => [],
        };
        var answers = new List<AskAnswer>();
        if (served.TryGetProperty("answers", out var a) && a.ValueKind == JsonValueKind.Array)
        {
            foreach (var answer in a.EnumerateArray())
            {
                if (Text(answer, "id") is not { } id || !known.Contains(id) || answers.Any(x => x.Id == id)) continue;
                // Every answer that lets an act go ahead is signed, whatever came; a refusal is signed only if served so.
                var signed = answer.TryGetProperty("signed", out var s) && s.ValueKind == JsonValueKind.True;
                answers.Add(new(id, signed || !Refusals.Contains(id)));
            }
        }
        answers.Sort((x, y) => known.IndexOf(x.Id).CompareTo(known.IndexOf(y.Id)));
        // An ask or a past-the-job question must be answerable, and answerable with no: else it's the person's own step.
        if (kind is AskKind.Ask or AskKind.PastTheJob && !answers.Any(x => Refusals.Contains(x.Id))) return HandedUnread;

        return new(kind.Value, category, site, fields, recipient, answers);
    }

    static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}

/// <summary>One answer as drawn: its words, the line under it, and whether pressing it asks for this device's signature.</summary>
public sealed record SheetAnswer(string Id, string Label, string? Hint, bool Signed);

/// <summary>
/// The sheet a served ask is drawn as, in the person's words (<c>protect.json</c>): J3's and J4's "Should it do this step?",
/// J5's refused or stopped step, and past the job's Carry on or Stop. A handed act draws no sheet here.
/// </summary>
/// <param name="Heading">"Should it do this step?" for an ask; none otherwise.</param>
/// <param name="Line">The act in words, or why the step stopped.</param>
/// <param name="Step">For a step that stopped, the act in words, under <paramref name="Line"/>.</param>
/// <param name="Recipient">"The request didn't name {recipient}." when the send goes off the job's sites.</param>
/// <param name="SeeSent">"See what it sends" when a value is too long for the line; the request as it would go is then <see cref="SentTo"/> and <see cref="Sent"/>.</param>
/// <param name="SentTo">The host the request goes to, and its path when it's off the job's sites.</param>
/// <param name="Sent">Each field and its whole value, as served.</param>
/// <param name="SentNote">"Sent exactly as shown…" whenever the request sends fields.</param>
/// <param name="ToNeedsYou">The question goes to Needs you: nobody was there to answer it.</param>
public sealed record AskSheet(
    string? Heading,
    string Line,
    string? Step,
    string? Recipient,
    string? SeeSent,
    string SentTo,
    IReadOnlyList<AskField> Sent,
    string? SentNote,
    IReadOnlyList<SheetAnswer> Answers,
    bool ToNeedsYou)
{
    /// <summary>How much of a value the line shows, in characters as the person reads them; the rest is behind See what it sends.</summary>
    public const int LineMost = 36;

    /// <summary>The sheet for what's served, or none for a handed act.</summary>
    public static AskSheet? Of(WordBook words, ServedAsk served)
    {
        if (served.Kind == AskKind.Handed || served.Category is null || served.Site is null) return null;
        var site = Locale.Isolated(served.Site);
        var action = words.Get("protect.action." + served.Category);
        var clipped = served.Fields.Any(f => new StringInfo(f.Value).LengthInTextElements > LineMost);
        var act = served.Fields.Count == 0
            ? words.Get("protect.ask.what_no_fields", ("action", action), ("site", site))
            : words.Get("protect.ask.what", ("action", action), ("site", site), ("fields", Fields(words.Language, served.Fields)));
        var recipient = served.Recipient is { } r ? words.Get("protect.ask.new_recipient", ("recipient", Locale.Isolated(r.Shown))) : null;
        var sentTo = served.Recipient?.Shown ?? served.Site;
        var note = served.Fields.Count > 0 ? words.Get("protect.ask.sent_as_shown") : null;
        var answers = served.Answers.Select(a => new SheetAnswer(
            a.Id,
            words.Get("protect.ask." + a.Id),
            a.Id switch
            {
                "just_this" => words.Get("protect.ask.just_this_hint"),
                "for_this_job" => words.Get("protect.ask.for_this_job_hint"),
                "always" => words.Get("protect.ask.always_hint", ("site", site)),
                _ => null,
            },
            a.Signed)).ToList();
        return served.Kind switch
        {
            AskKind.Ask => new(words.Get("protect.ask.heading"), act, null, recipient, clipped ? words.Get("protect.ask.see_sent") : null,
                sentTo, served.Fields, note, answers, false),
            AskKind.PastTheJob => new(null, words.Get("protect.ask.past_the_job"), null, null, null, sentTo, [], null, answers, false),
            AskKind.RefusedOutsideJob => new(null, words.Get("protect.refused.outside_job"), act, null, null, sentTo, [], null, [], false),
            AskKind.NobodyThere => new(null, words.Get("protect.ask.nobody_there"), act, null, null, sentTo, [], null, [], true),
            _ => null,
        };
    }

    /// <summary>
    /// Each field with its value in the language's own quotation marks, joined with the language's own "and" list,
    /// never an English ", … and". A value too long for the line ends in "…".
    /// </summary>
    public static string Fields(string language, IReadOnlyList<AskField> fields)
    {
        var (open, close) = Cldr.Quotes.TryGetValue(language, out var q) ? q : Cldr.Quotes["en"];
        return Lists.And(language, fields.Select(f => Locale.Isolated(f.Name) + " " + open + Locale.Isolated(Clip(f.Value)) + close).ToList());
    }

    /// <summary>The value as the line shows it: whole, or its first <see cref="LineMost"/> characters and "…".</summary>
    public static string Clip(string value)
    {
        var info = new StringInfo(value);
        return info.LengthInTextElements <= LineMost ? value : info.SubstringByTextElements(0, LineMost).TrimEnd() + "…";
    }
}
