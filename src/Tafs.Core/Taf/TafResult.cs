using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>The kind a result was written as.</summary>
public enum ResultKind { Summary, List, Table }

/// <summary>Where a run is: working, waiting (on an app's event, else on the person, as Needs you says), done, or stopped.</summary>
public enum ResultState { Working, Waiting, Done, Stopped }

/// <summary>A long result's file, in Files for everyone on the account (<c>GET /v1/files/{id}</c>).</summary>
public sealed record ResultFile(string Id, string Name, string Type, long Size);

/// <summary>
/// A run's result (tafs cloud's <c>TafResult</c>): its title, what the voice says (<c>Short</c> first, then <c>More</c> if the
/// person wants more), and its body by kind. A body past what a card holds is a <see cref="File"/> made from the kind written
/// (<see cref="Of"/>). A kind this app doesn't know has <see cref="Kind"/> and <see cref="File"/> null: its title and short line alone.
/// </summary>
public sealed record TafResult(string Title, string Short, string? More, ResultKind? Kind,
    string? Text = null, IReadOnlyList<(string Label, string Value)>? Fields = null, IReadOnlyList<string>? Items = null,
    IReadOnlyList<string>? Columns = null, IReadOnlyList<IReadOnlyList<string>>? Rows = null,
    ResultKind? Of = null, ResultFile? File = null)
{
    /// <summary>A kind this app doesn't know: drawn by its title and short line.</summary>
    public bool Other => Kind is null && File is null;
}

/// <summary>One run's item in the taf's chat (tafs cloud's <c>ThreadResult</c>), keyed by <c>result.&lt;run&gt;</c> and replaced in place.</summary>
public sealed record RunResult(string Id, DateTimeOffset At, string Session, string Run, string From, ResultState State,
    bool WaitsOnApp, TafResult? Result, string? Answer, bool AnswerCut);

/// <summary>
/// A taf's result in its chat (tafs cloud's <c>docs/api.md</c>, "A run's result"; the owner-validated card, work#337): what a
/// run no person's chat, agent or door started (an app's event, its timetable, Run now) found, as a card in the taf's chat,
/// never a notification. Every word may be a stranger's (an email's sender): it's drawn as plain text, with no link made
/// clickable, no image or file it names loaded, no markup drawn, and nothing acts on it. It's checked again here as tafs
/// cloud checks it (<c>result.ts</c>, <c>checkedResult</c>), and the pinned <c>vectors/taf-result.json</c> holds the cases.
/// </summary>
public static class TafResults
{
    /// <summary>What a card holds (<c>CARD</c>): past these, kiff/agents keeps the body as a file.</summary>
    public const int CardItems = 50, CardRows = 20, CardText = 20_000;

    const int TitleMax = 80, ShortMax = 280, MoreMax = 1_200, FieldsMax = 20, FieldLabel = 60, FieldValue = 1_000,
        ItemMax = 2_000, ColumnsMax = 30, ColumnMax = 60, CellMax = 2_000;

    static readonly string[] FileTypes = ["text/csv", "text/plain", "text/markdown", "application/json"];

    /// <summary>
    /// Text as plain text (<c>plain.ts</c>): every control or format character, direction marks included, and U+FFFD taken
    /// out, but line breaks, tabs and the zero-width non-joiner and joiner (Persian, the Indic scripts, emoji sequences); trimmed.
    /// </summary>
    public static string Plain(string s)
    {
        var b = new StringBuilder(s.Length);
        foreach (var r in s.EnumerateRunes())
        {
            var kept = r.Value is '\n' or '\t' or 0x200C or 0x200D
                || (r.Value != 0xFFFD && Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format));
            if (kept) b.Append(r.ToString());
        }
        return b.ToString().Trim();
    }

    /// <summary>Plain text on one line, its spaces each one (<c>line</c>).</summary>
    public static string Line(string s) =>
        string.Join(' ', Plain(s).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Characters as tafs cloud counts them: code points, never a half of one.</summary>
    static int Chars(string s) => s.EnumerateRunes().Count();

    static string Words(JsonElement o, string name) => Lenient.Text(o, name) ?? "";

    static ResultKind? KindOf(string? s) => s switch
    {
        "summary" => ResultKind.Summary,
        "list" => ResultKind.List,
        "table" => ResultKind.Table,
        _ => null,
    };

    /// <summary>
    /// A result as tafs cloud serves it, checked again as tafs cloud checks it: its kind known, each word within its cap and
    /// plain text, its body the kind's (or, for a file, the file alone). Anything else is none, and the run's plain answer
    /// stands. A kind this app doesn't know, with a title and a short line that check, is <see cref="TafResult.Other"/>.
    /// </summary>
    public static TafResult? Read(JsonElement r)
    {
        if (r.ValueKind != JsonValueKind.Object) return null;
        var title = Line(Words(r, "title"));
        var spoken = Lenient.Field(r, "spoken") ?? default;
        var shortLine = Line(Words(spoken, "short"));
        var more = Plain(Words(spoken, "more"));
        if (title.Length == 0 || Chars(title) > TitleMax || shortLine.Length == 0 || Chars(shortLine) > ShortMax || Chars(more) > MoreMax)
            return null;
        var moreOrNone = more.Length > 0 ? more : null;
        var kindText = Lenient.Field(r, "kind") is { ValueKind: JsonValueKind.String } k ? k.GetString() : null;
        if (kindText is null) return null;
        if (kindText == "file")
        {
            if (KindOf(Lenient.Text(r, "of")) is not { } of || Lenient.Field(r, "file") is not { ValueKind: JsonValueKind.Object } f) return null;
            var id = Words(f, "id");
            var name = Line(Words(f, "name"));
            var type = Words(f, "type");
            if (id.Length is < 1 or > 64 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') || name.Length == 0
                || !FileTypes.Contains(type) || Lenient.Field(f, "size") is not { ValueKind: JsonValueKind.Number } size
                || !size.TryGetInt64(out var bytes) || bytes < 0)
                return null;
            return new TafResult(title, shortLine, moreOrNone, null, Of: of, File: new ResultFile(id, name, type, bytes));
        }
        if (KindOf(kindText) is not { } kind) return new TafResult(title, shortLine, moreOrNone, null);
        var body = Lenient.Field(r, "body") ?? default;
        if (body.ValueKind is not (JsonValueKind.Object or JsonValueKind.Undefined or JsonValueKind.Null)) return null;
        bool Has(string name) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out _);
        string AsText(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        switch (kind)
        {
            case ResultKind.Summary:
            {
                if (Has("items") || Has("columns") || Has("rows")) return null;
                var text = Plain(Words(body, "text"));
                var fields = Lenient.Array(body, "fields").Select(x => (Label: Line(Words(x, "label")), Value: Line(Words(x, "value")))).ToList();
                if ((text.Length == 0 && fields.Count == 0) || Chars(text) > CardText || fields.Count > FieldsMax
                    || fields.Any(x => x.Label.Length == 0 || Chars(x.Label) > FieldLabel || Chars(x.Value) > FieldValue))
                    return null;
                return new TafResult(title, shortLine, moreOrNone, kind, Text: text.Length > 0 ? text : null, Fields: fields);
            }
            case ResultKind.List:
            {
                if (Has("text") || Has("fields") || Has("columns") || Has("rows")) return null;
                var items = Lenient.Array(body, "items").Select(i => Plain(AsText(i))).ToList();
                if (items.Count == 0 || items.Count > CardItems || items.Any(i => i.Length == 0 || Chars(i) > ItemMax)
                    || items.Sum(Chars) > CardText)
                    return null;
                return new TafResult(title, shortLine, moreOrNone, kind, Items: items);
            }
            default:
            {
                if (Has("text") || Has("fields") || Has("items")) return null;
                var columns = Lenient.Array(body, "columns").Select(c => Line(AsText(c))).ToList();
                if (columns.Count == 0 || columns.Count > ColumnsMax || columns.Any(c => c.Length == 0 || Chars(c) > ColumnMax)) return null;
                var rows = new List<IReadOnlyList<string>>();
                foreach (var row in Lenient.Array(body, "rows"))
                {
                    if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != columns.Count) return null;
                    var cells = new List<string>();
                    foreach (var c in row.EnumerateArray())
                    {
                        if (c.ValueKind != JsonValueKind.String) return null;
                        var cell = Line(c.GetString()!);
                        if (Chars(cell) > CellMax) return null;
                        cells.Add(cell);
                    }
                    rows.Add(cells);
                }
                if (rows.Count > CardRows || columns.Sum(Chars) + rows.SelectMany(x => x).Sum(Chars) > CardText) return null;
                return new TafResult(title, shortLine, moreOrNone, kind, Columns: columns, Rows: rows);
            }
        }
    }

    /// <summary>The result as tafs cloud serves it: what the cases compare.</summary>
    public static JsonObject Json(TafResult r)
    {
        var spoken = new JsonObject { ["short"] = r.Short };
        if (r.More is { } more) spoken["more"] = more;
        var o = new JsonObject { ["title"] = r.Title, ["spoken"] = spoken };
        string Name(ResultKind k) => k.ToString().ToLowerInvariant();
        if (r.File is { } f)
        {
            o["kind"] = "file";
            o["of"] = Name(r.Of!.Value);
            o["file"] = new JsonObject { ["id"] = f.Id, ["name"] = f.Name, ["type"] = f.Type, ["size"] = f.Size };
            return o;
        }
        if (r.Kind is not { } kind) return o;
        o["kind"] = Name(kind);
        var body = new JsonObject();
        switch (kind)
        {
            case ResultKind.Summary:
                if (r.Text is { } text) body["text"] = text;
                if (r.Fields is { Count: > 0 } fields)
                    body["fields"] = new JsonArray(fields.Select(x => (JsonNode)new JsonObject { ["label"] = x.Label, ["value"] = x.Value }).ToArray());
                break;
            case ResultKind.List:
                body["items"] = new JsonArray(r.Items!.Select(i => (JsonNode)JsonValue.Create(i)!).ToArray());
                break;
            default:
                body["columns"] = new JsonArray(r.Columns!.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray());
                body["rows"] = new JsonArray(r.Rows!.Select(row => (JsonNode)new JsonArray(row.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray())).ToArray());
                break;
        }
        o["body"] = body;
        return o;
    }

    /// <summary>
    /// One of the thread's <c>results</c>, leniently: one the app can't read is none, never the thread with it. A result that
    /// doesn't check is none, and the item stands with its answer, held to a card's characters as tafs cloud cuts it.
    /// </summary>
    public static RunResult? ReadItem(JsonElement v)
    {
        if (Lenient.Text(v, "id") is not { } id || !id.StartsWith("result.", StringComparison.Ordinal) || Lenient.At(v, "at") is not { } at)
            return null;
        ResultState? state = Lenient.Text(v, "state") switch
        {
            "working" => ResultState.Working,
            "waiting" => ResultState.Waiting,
            "done" => ResultState.Done,
            "stopped" => ResultState.Stopped,
            _ => null,
        };
        if (state is not { } s) return null;
        var answer = Lenient.Text(v, "answer") is { } a ? Plain(a) : null;
        if (answer is { Length: 0 }) answer = null;
        var over = answer is not null && Chars(answer) > CardText;
        if (over) answer = string.Concat(answer!.EnumerateRunes().Take(CardText).Select(r => r.ToString()));
        return new RunResult(id, at, Lenient.Text(v, "session") ?? "", Lenient.Text(v, "run") ?? "", Line(Lenient.Text(v, "from") ?? ""), s,
            s == ResultState.Waiting && Lenient.Text(v, "waits_on") == "app",
            Lenient.Field(v, "result") is { } r ? Read(r) : null, answer, answer is not null && (over || Lenient.Bool(v, "answer_cut")));
    }

    /// <summary>The thread's <c>results</c>, oldest first, each leniently, and one per run id (<see cref="Unique"/>).</summary>
    public static IReadOnlyList<RunResult> ReadAll(JsonElement answer) =>
        Unique(Lenient.Array(answer, "results").Select(ReadItem).OfType<RunResult>()).OrderBy(r => r.At).ToList();

    /// <summary>
    /// One item per run id, as the other apps keep them: a later item with an id already read replaces the earlier one in its
    /// place, so a run goes on in one card.
    /// </summary>
    public static List<RunResult> Unique(IEnumerable<RunResult> items)
    {
        var at = new Dictionary<string, int>(StringComparer.Ordinal);
        var kept = new List<RunResult>();
        foreach (var item in items)
        {
            if (at.TryGetValue(item.Id, out var i)) kept[i] = item;
            else
            {
                at[item.Id] = kept.Count;
                kept.Add(item);
            }
        }
        return kept;
    }

    /// <summary>A run no person's chat started works or waits, so its card is still to come: the thread is read again for it.</summary>
    public static bool ToCome(IEnumerable<RunResult> results) =>
        results.Any(r => r.State is ResultState.Working or ResultState.Waiting);

    /// <summary>
    /// What ▶ reads, in order, as the voice does (work#337): the short line; then a list's items one by one; never a table cell
    /// by cell; for a file, that it's in the chat as a file, never the file. "Want more?" then reads <see cref="TafResult.More"/>.
    /// Read as plain text and acted on by nothing.
    /// </summary>
    public static IReadOnlyList<string> Spoken(WordBook w, TafResult r)
    {
        var lines = new List<string> { r.Short };
        if (r.File is not null) lines.Add(w.Get("result.in_chat_as_file"));
        else if (r.Kind == ResultKind.List) lines.AddRange(r.Items!);
        return lines;
    }

    /// <summary>
    /// The card's lines (work#337's card), in the person's language. None for a done run with neither a result nor an answer:
    /// nothing to show. <paramref name="time"/> is when the run started, as the chat writes a time.
    /// </summary>
    public static ResultLines? Lines(WordBook w, RunResult r, string time)
    {
        var from = r.From.Length == 0 ? time : $"{r.From} · {time}";
        string? head = null;
        string? title = null;
        ResultBody body;
        if (r.Result is { } res)
        {
            title = res.Title;
            if (res.File is { } f)
            {
                head = w.Get("result.kind.file");
                body = new ResultBody.FileOf(res.Short, f, $"{f.Name} · {Files.FileSizes.Words(w.Language, f.Size)}");
            }
            else switch (res.Kind)
            {
                case ResultKind.Summary:
                    head = w.Get("result.kind.summary");
                    body = new ResultBody.Summary(res.Text, res.Fields ?? []);
                    break;
                case ResultKind.List:
                    head = $"{w.Get("result.kind.list")} · {w.Count("result.items", res.Items!.Count)}";
                    body = new ResultBody.List(res.Items);
                    break;
                case ResultKind.Table:
                    head = $"{w.Get("result.kind.table")} · {w.Count("result.rows", res.Rows!.Count)}";
                    body = new ResultBody.Table(res.Columns!, res.Rows);
                    break;
                default:
                    body = new ResultBody.Note(res.Short);
                    break;
            }
        }
        else
        {
            switch (r.State)
            {
                case ResultState.Working:
                    body = new ResultBody.Note(w.Get("result.reading"));
                    break;
                case ResultState.Waiting:
                    body = new ResultBody.Note(w.Get(r.WaitsOnApp ? "taf.state.waiting" : "chat.waiting_for_you"));
                    break;
                default:
                    if (r.Answer is { } answer) body = new ResultBody.Answer(r.AnswerCut ? answer + "…" : answer);
                    else if (r.State == ResultState.Stopped) body = new ResultBody.Note(w.Get("coach.stopped_part_way_before_finished"));
                    else return null;
                    break;
            }
        }
        var label = string.Join(", ", new[] { from, head, title }.OfType<string>());
        // Neither ▶ nor "Want more?" while the run is working, even with a result in: it may still change.
        var spoken = r.State != ResultState.Working ? r.Result : null;
        var aloud = spoken is { } said ? (Spoken(w, said), w.Get("result.read_aloud")) : ((IReadOnlyList<string>, string)?)null;
        var more = spoken?.More is { } rest ? (rest, w.Get("result.want_more")) : ((string, string)?)null;
        return new ResultLines(r.Id, from, head, title, body, label, aloud, more);
    }
}

/// <summary>What a result's card shows under its head.</summary>
public abstract record ResultBody
{
    /// <summary>Still going, waiting, stopped with nothing kept, or a kind this app doesn't know: one line, soft.</summary>
    public sealed record Note(string Words) : ResultBody;
    /// <summary>A summary's text, then its fields.</summary>
    public sealed record Summary(string? Text, IReadOnlyList<(string Label, string Value)> Fields) : ResultBody;
    /// <summary>A list's items, numbered.</summary>
    public sealed record List(IReadOnlyList<string> Items) : ResultBody;
    /// <summary>A table's columns in full, then its rows.</summary>
    public sealed record Table(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows) : ResultBody;
    /// <summary>A long result: its short line, then its file, in Files ("Refunds, week 49.csv · 1 kB").</summary>
    public sealed record FileOf(string Short, ResultFile File, string Line) : ResultBody;
    /// <summary>A done or stopped run's plain answer, with no result kept; "…" after it when it was cut.</summary>
    public sealed record Answer(string Text) : ResultBody;
}

/// <summary>A result's card: <c>result.&lt;run&gt;</c>, where it came from and when, its kind (none without a result, or for a kind this app doesn't know), its title, its body, and what a screen reader says for it.</summary>
/// <param name="ReadAloud">What ▶ reads (<see cref="TafResults.Spoken"/>) and ▶'s words; none without a result.</param>
/// <param name="More">What "Want more?" reads, and its words; none when the taf wrote no more.</param>
public sealed record ResultLines(string Id, string From, string? Head, string? Title, ResultBody Body, string Label,
    (IReadOnlyList<string> Lines, string Words)? ReadAloud = null, (string Text, string Words)? More = null);
