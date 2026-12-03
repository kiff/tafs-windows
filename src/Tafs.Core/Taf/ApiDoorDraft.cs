using System.Globalization;
using System.Text;
using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>One field the application sends: its name, its type, and for a choice its values.</summary>
public sealed record DoorDraftField(string Name, string Type, IReadOnlyList<string>? Values);

/// <summary>
/// The door Coach drafted for a taf (<c>GET /v1/tafs/{id}/doors/drafts/{draft}</c>, <c>contracts/doors-api-draft.json</c>), as the
/// iPad's <c>TafsCloud.DoorDraft</c>: what's drawn is read from <c>body</c>, the bytes this PC signs and sends, never from a
/// copy beside it, so the owner approves exactly what they see. <paramref name="Body"/> is <c>body</c> in its canonical form
/// (RFC 8785): what's signed, and the same bytes posted to <c>…/doors</c>.
/// </summary>
public sealed record DoorDraft(string Id, string Name, IReadOnlyList<DoorDraftField> Fields, string Job, IReadOnlyList<string> Outcomes, bool Text,
    byte[] Body);

/// <summary>The door an approval opened, and its first key, shown in this one answer only.</summary>
public sealed record AddedApiDoor(Door Door, IssuedKey Key);

public static class ApiDoorDrafts
{
    public static string DraftPath(string taf, string draft) => TafDoors.Path(taf) + "/drafts/" + CloudRead.PathPart(draft);

    /// <summary>The only keys a signed body may carry, by object, as kiff/tafs' <c>vectors/door-draft-keys.json</c> lists them.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Keys = new Dictionary<string, IReadOnlyList<string>>
    {
        ["body"] = ["kind", "draft_id", "draft"],
        ["draft"] = ["name", "fields", "job", "outcomes", "text"],
        ["field"] = ["name", "type", "max", "values"],
    };

    /// <summary>The only types a field may have.</summary>
    public static readonly IReadOnlyList<string> FieldTypes = ["string", "number", "boolean", "enum"];

    /// <summary>
    /// tafs cloud's draft; none for an answer with no draft, a body that isn't an <c>api</c> door's, or a draft with no name or job,
    /// and none for a body this PC wouldn't draw in full (<see cref="Drawable"/>): Approve signs the whole body, so nothing in it goes
    /// unseen. An answer with text .NET can't read as a string (a lone surrogate escaped anywhere in it, a key name too) is none
    /// as well, never an error out of here.
    /// </summary>
    public static DoorDraft? Read(JsonElement answer)
    {
        try { return ReadWhole(answer); }
        catch (InvalidOperationException) { return null; }
    }

    static DoorDraft? ReadWhole(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || Lenient.Text(answer, "draft_id") is not { Length: > 0 } id
            || Lenient.Field(answer, "body") is not { ValueKind: JsonValueKind.Object } body || Lenient.Text(body, "kind") != "api"
            || Lenient.Field(body, "draft") is not { ValueKind: JsonValueKind.Object } d || !Drawable(body, id)) return null;
        var name = Lenient.Text(d, "name")?.Trim() ?? "";
        var job = Lenient.Text(d, "job")?.Trim() ?? "";
        if (name.Length == 0 || job.Length == 0) return null;
        var fields = Lenient.Array(d, "fields")
            .Where(f => f.ValueKind == JsonValueKind.Object && Lenient.Text(f, "name") is not null && Lenient.Text(f, "type") is not null)
            .Select(f => new DoorDraftField(Lenient.Text(f, "name")!, Lenient.Text(f, "type")!,
                Lenient.Field(f, "values") is { ValueKind: JsonValueKind.Array } vs ? vs.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToList() : null))
            .ToList();
        var outcomes = Lenient.Array(d, "outcomes").Where(o => o.ValueKind == JsonValueKind.String).Select(o => o.GetString()!).ToList();
        return new(id, name, fields, job, outcomes, Lenient.Bool(d, "text"), Jcs.Canonical(Encoding.UTF8.GetBytes(body.GetRawText())));
    }

    /// <summary>
    /// Whether every key of the body is one the card draws, with a value of its kind (kiff/tafs' <c>vectors/door-draft-keys.json</c>):
    /// the body's, the draft's and each field's keys only those <see cref="Keys"/> lists (a key there with null counts as present);
    /// <c>kind</c> <c>api</c>; a <c>draft_id</c>, when sent, the draft read; a name and job of text, not blank; <c>fields</c> a list
    /// of objects, each with a name, one of <see cref="FieldTypes"/>, a <c>max</c> (a positive whole number) on a string only, and
    /// <c>values</c> (a list of text, not empty) on an enum, which must have them, and on nothing else; <c>outcomes</c> a list of
    /// text; <c>text</c> true or false. And nothing hidden in what the card draws (<see cref="Shown"/>): the name, the job, each
    /// field's name, each enum value and each outcome, checked before trimming.
    /// </summary>
    public static bool Drawable(JsonElement body, string draftId)
    {
        static bool Only(JsonElement o, string kind) => o.EnumerateObject().All(p => Keys[kind].Contains(p.Name));
        static bool Text(JsonElement o, string key) =>
            o.TryGetProperty(key, out var v) && Drawn(v) is { } t && t.Trim().Length > 0 && Draws(t);
        if (!Only(body, "body") || !body.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != "api") return false;
        if (body.TryGetProperty("draft_id", out var named) && (named.ValueKind != JsonValueKind.String || named.GetString() != draftId)) return false;
        if (!body.TryGetProperty("draft", out var d) || d.ValueKind != JsonValueKind.Object || !Only(d, "draft") || !Text(d, "name") || !Text(d, "job")) return false;
        if (d.TryGetProperty("text", out var text) && text.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        if (d.TryGetProperty("outcomes", out var outcomes)
            && (outcomes.ValueKind != JsonValueKind.Array || outcomes.EnumerateArray().Any(o => Drawn(o) is null))) return false;
        if (!d.TryGetProperty("fields", out var fields)) return true;
        if (fields.ValueKind != JsonValueKind.Array) return false;
        foreach (var f in fields.EnumerateArray())
        {
            if (f.ValueKind != JsonValueKind.Object || !Only(f, "field") || !Text(f, "name")
                || !f.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || !FieldTypes.Contains(type.GetString())) return false;
            var t = type.GetString();
            if (f.TryGetProperty("max", out var max) && (t != "string" || max.ValueKind != JsonValueKind.Number || !max.TryGetInt64(out var most) || most < 1)) return false;
            var hasValues = f.TryGetProperty("values", out var values);
            if (t == "enum" != hasValues) return false;
            if (hasValues && (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() == 0
                || values.EnumerateArray().Any(v => Drawn(v) is not { } t || !Draws(t)))) return false;
            // No two values may draw the same: compared without what draws nothing, in NFKC.
            if (hasValues && values.EnumerateArray().Select(v => Seen(v.GetString()!)).Distinct(StringComparer.Ordinal).Count() != values.GetArrayLength()) return false;
        }
        return true;
    }

    /// <summary>A drawn value's text, untrimmed, only when it is text and <see cref="Shown"/>; else none.</summary>
    static string? Drawn(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.String) return null;
        string text;
        // A lone surrogate escaped in the JSON isn't text this PC can draw: refused, never repaired.
        try { text = v.GetString()!; }
        catch (InvalidOperationException) { return null; }
        return Shown(text) ? text : null;
    }

    /// <summary>
    /// Whether text draws as it reads, as kiff/tafs' <c>vectors/door-draft-keys.json</c> says: no control (Cc), line or paragraph
    /// separator (Zl, Zp), surrogate (Cs, a lone one), private-use (Co) or format character (Cf, so no override, isolate, zero
    /// width space, BOM, soft hyphen or tag), except U+200C and U+200D, which join letters in Persian and emoji; no code point
    /// .NET's Unicode doesn't assign (Cn, a noncharacter included), which it can't know how to draw; and none of the letters
    /// that draw as blank space (<see cref="Blank"/>). A line feed would draw a second line that looks like the card's own, and
    /// an override reorders what's read; the signature binds the bytes, but the owner signs what they see.
    /// </summary>
    public static bool Shown(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            UnicodeCategory category;
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                category = CharUnicodeInfo.GetUnicodeCategory(text, i);
                i++;
            }
            else if (char.IsSurrogate(c)) return false;
            else if (c is '\u200C' or '\u200D') continue;
            else if (Blank.Contains(c)) return false;
            else category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
                or UnicodeCategory.OtherNotAssigned) return false;
        }
        return true;
    }

    /// <summary>
    /// Letters that draw as blank space, refused wherever they stand: the Hangul fillers (U+115F, U+1160, U+3164, U+FFA0), the
    /// Khmer invisible vowels (U+17B4, U+17B5), the braille blank (U+2800) and the combining grapheme joiner (U+034F), as tafs
    /// cloud's <c>HIDDEN</c> refuses them. All are in the Basic Multilingual Plane.
    /// </summary>
    static readonly HashSet<char> Blank = ['\u034F', '\u115F', '\u1160', '\u17B4', '\u17B5', '\u2800', '\u3164', '\uFFA0'];

    /// <summary>
    /// Whether text has a character that draws as something: a letter, a digit, a symbol or punctuation (Unicode L, N, S, P), as
    /// tafs cloud's <c>DRAWS</c>. A name, a job or a value of only a variation selector, a combining mark or the joiners draws
    /// blank.
    /// </summary>
    public static bool Draws(string text)
    {
        for (var i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
        {
            switch (CharUnicodeInfo.GetUnicodeCategory(text, i))
            {
                case UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                    or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
                    or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
                    or UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol
                    or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation
                    or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation
                    or UnicodeCategory.OtherPunctuation:
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Text as it draws beside other text: without the joiners and the variation selectors (U+200C, U+200D, U+180B–U+180F,
    /// U+FE00–U+FE0F, U+E0100–U+E01EF), in NFKC (a ligature, a fullwidth letter or a letter with its accent is its plain
    /// spelling), trimmed, as tafs cloud's <c>UNSEEN</c>. Two enum values the same this way draw the same option.
    /// </summary>
    public static string Seen(string text)
    {
        var kept = new StringBuilder(text.Length);
        foreach (var r in text.EnumerateRunes())
        {
            var v = r.Value;
            if (v is 0x200C or 0x200D or >= 0x180B and <= 0x180F or >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF) continue;
            kept.Append(r.ToString());
        }
        return kept.ToString().Normalize(NormalizationForm.FormKC).Trim();
    }

    /// <summary>A field as a developer reads it: its name, then its choices or its type.</summary>
    public static string Field(DoorDraftField f) => f.Name + " · " + (f.Values is { Count: > 0 } v ? string.Join(" | ", v) : f.Type);

    /// <summary>The approval's answer: the door it opened and its first key; none when it isn't both.</summary>
    public static AddedApiDoor? ReadAdded(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object && TafDoors.Changed(answer) is { } door && Lenient.Field(answer, "key") is { } k && ApiDoor.ReadIssued(k) is { } key
            ? new(door, key) : null;

    /// <summary>Whether tafs cloud refused the read because a door was already made from this draft (410 <c>draft_used</c>).</summary>
    public static bool Used(CloudRead read) => read.Code == "draft_used";

    /// <summary>"refunded, refused and needs_review", in the reader's language's list.</summary>
    public static string OutcomesLine(WordBook w, DoorDraft d) => w.Get("door.api.draft_back", ("outcomes", Lists.And(w.Language, d.Outcomes)));
}
