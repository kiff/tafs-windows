using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>A line and whose words it is: <c>taf</c> (the taf's own), <c>them</c> (someone else's, which the taf quoted) or
/// <c>tafs</c> (tafs cloud's own word).</summary>
public sealed record ItemSaid(string Text, string By)
{
    /// <summary>Someone else's words the taf quoted: drawn as a quotation, never in a state's place.</summary>
    public bool Quoted => By == "them";
}

/// <summary>An item's state, or a step's: its code, its label in the viewer's language, its tone, and a note.</summary>
public sealed record ItemState(string Code, string? Label, string Tone, ItemSaid? Note);

/// <summary>A labelled value: tafs cloud's <c>display</c> is drawn exactly as served, never formatted here.</summary>
public sealed record ItemValue(ItemSaid Label, string Display, string? By)
{
    public bool Quoted => By == "them";
}

public sealed record ItemStep(string Text, string By, ItemState State, string? AtDisplay);

public sealed record ItemLink(string Text, string Host, string Url);

/// <summary>A producer's action (a case's, a purchase's), from tafs cloud's own list. A taf's item never has one.</summary>
public sealed record ItemAction(string Id, string Label);

/// <summary>What an item shows under its facts: plain text, a small table, a picture the taf made, or a type this app doesn't know.</summary>
public abstract record ItemPreview
{
    public sealed record Text(ItemSaid Line) : ItemPreview;
    public sealed record Table(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, string By) : ItemPreview
    {
        public bool Quoted => By == "them";
        public bool Equals(Table? other) => other is not null && Columns.SequenceEqual(other.Columns) && By == other.By
            && Rows.Count == other.Rows.Count && Rows.Zip(other.Rows).All(p => p.First.SequenceEqual(p.Second));
        public override int GetHashCode() => HashCode.Combine(Columns.Count, Rows.Count, By);
    }
    public sealed record Picture(string Src, string Alt) : ItemPreview;
    public sealed record Unknown : ItemPreview;
}

/// <summary>
/// A taf's item (kiff/tafs <c>contracts/taf-item.json</c>, <c>served</c>): what a taf made and keeps up to date, as tafs cloud
/// serves it to every app. Windows draws it with one generic card (<see cref="ItemCard"/>) and decides nothing: every word and
/// every value's <c>display</c> comes in the viewer's language. <see cref="Kind"/> and <see cref="Look"/> are kept as read and
/// never used to pick a drawing (the contract's "no kind switch"; <c>TafItemsTests</c> checks it on the sources).
/// </summary>
public sealed record TafItem(string Id, string Kind, ItemSaid KindLabel, string Icon, string? Look, string Taf, string At,
    string UpdatedAt, int Version, ItemSaid Title, ItemState State, string SourceLine, ItemValue? Headline,
    IReadOnlyList<ItemValue> Facts, ItemPreview? Preview, IReadOnlyList<ItemStep> Steps, string? StepsLine,
    IReadOnlyList<ItemLink> Links, IReadOnlyList<ItemAction> Actions);

/// <summary>One page of a taf's items, newest change first, and the cursor of the next page when there is one.</summary>
public sealed record TafItemPage(IReadOnlyList<TafItem> Items, string? Next)
{
    public static readonly TafItemPage None = new([], null);
}

/// <summary>What the generic card draws, in order, made from a served item and nothing else.</summary>
public sealed record ItemCard(string Icon, string Tone, ItemSaid KindLabel, ItemSaid Title, string? StateLabel, ItemSaid? Note,
    string Source, ItemValue? Headline, IReadOnlyList<ItemValue> Facts, ItemPreview? Preview, IReadOnlyList<ItemStep> Steps,
    string? StepsLine, IReadOnlyList<ItemLink> Links, IReadOnlyList<ItemAction> Actions)
{
    /// <summary>Two cards are the same when every part is: the lists compared item by item.</summary>
    public bool Equals(ItemCard? o) => o is not null && Icon == o.Icon && Tone == o.Tone && KindLabel == o.KindLabel
        && Title == o.Title && StateLabel == o.StateLabel && Note == o.Note && Source == o.Source && Headline == o.Headline
        && Facts.SequenceEqual(o.Facts) && Equals(Preview, o.Preview) && Steps.SequenceEqual(o.Steps)
        && StepsLine == o.StepsLine && Links.SequenceEqual(o.Links) && Actions.SequenceEqual(o.Actions);

    public override int GetHashCode() => HashCode.Combine(Icon, Tone, Title, Source);
}

/// <summary>A taf's items as tafs cloud serves them (<c>GET /v1/tafs/{id}/items</c>), and the generic card each one makes.</summary>
public static class TafItems
{
    /// <summary>The icons the contract names (<c>icons</c>); any other is drawn as <c>item</c>, the generic card's fallback.</summary>
    public static readonly IReadOnlySet<string> Icons = new HashSet<string>(StringComparer.Ordinal)
    {
        "item", "receipt", "cart", "plane", "train", "car", "bed", "calendar", "clock", "document", "signature", "person",
        "people", "chat", "mail", "phone", "ticket", "chart", "image", "money", "box", "truck", "pin", "star", "bell",
        "check", "flag", "tag", "link", "folder",
    };

    /// <summary>The tones the contract names (<c>tones</c>); any other is drawn as <c>neutral</c>.</summary>
    public static readonly IReadOnlySet<string> Tones = new HashSet<string>(StringComparer.Ordinal)
    {
        "done", "waiting_on_you", "in_progress", "failed", "neutral",
    };

    /// <summary>The action ids this app answers. None yet: a taf's item never carries one, and a producer's is answered on its
    /// own screen. An id outside this list draws no button.</summary>
    public static readonly IReadOnlySet<string> KnownActions = new HashSet<string>(StringComparer.Ordinal);

    public static string DrawnIcon(string icon) => Icons.Contains(icon) ? icon : "item";

    public static string DrawnTone(string tone) => Tones.Contains(tone) ? tone : "neutral";

    /// <summary><c>GET /v1/tafs/{id}/items</c>, and with a cursor the page after it.</summary>
    public static string Path(string taf, string? cursor = null) =>
        $"/v1/tafs/{CloudRead.PathPart(taf)}/items" + (cursor is null ? "" : "?cursor=" + CloudRead.QueryPart(cursor));

    /// <summary>
    /// A page as tafs cloud answers it. A 404 (no items kept here: its switch off, an older tafs cloud) is no items, never a
    /// failed read, so the taf's page draws as before; any other failure is null, and what was drawn stays.
    /// </summary>
    public static TafItemPage? Page(CloudRead answer) =>
        answer.Answer is { } a ? Page(a) : answer.Status == 404 ? TafItemPage.None : null;

    /// <summary>
    /// What More draws: the items already drawn, then this page's others. Items come newest change first, so one that changed
    /// between two reads can come back on the next page though it's drawn; it stays where it was and is never drawn twice, as
    /// the Mac's More.
    /// </summary>
    public static List<TafItem> After(IReadOnlyList<TafItem> drawn, TafItemPage page)
    {
        var ids = drawn.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        return [.. drawn, .. page.Items.Where(i => !ids.Contains(i.Id))];
    }

    /// <summary>A page's items; one that doesn't read as an item is left out, never the page.</summary>
    public static TafItemPage Page(JsonElement answer) =>
        new(Lenient.Array(answer, "items").Select(Read).OfType<TafItem>().ToList(), Lenient.Text(answer, "next"));

    static ItemSaid? Said(JsonElement o, string name) =>
        Lenient.Field(o, name) is { ValueKind: JsonValueKind.Object } s && Lenient.Text(s, "text") is { Length: > 0 } text
            ? new ItemSaid(text, Lenient.Text(s, "by") ?? "taf")
            : null;

    static ItemState? StateOf(JsonElement o)
    {
        if (Lenient.Field(o, "state") is not { ValueKind: JsonValueKind.Object } s) return null;
        if (Lenient.Text(s, "code") is not { Length: > 0 } code || Lenient.Text(s, "tone") is not { Length: > 0 } tone) return null;
        return new ItemState(code, Lenient.Text(s, "label"), tone, Said(s, "note"));
    }

    static ItemValue? ValueOf(JsonElement v) =>
        Said(v, "label") is { } label && Lenient.Text(v, "display") is { Length: > 0 } display
            ? new ItemValue(label, display, Lenient.Text(v, "by"))
            : null;

    static ItemPreview? PreviewOf(JsonElement o)
    {
        if (Lenient.Field(o, "preview") is not { ValueKind: JsonValueKind.Object } p) return null;
        var by = Lenient.Text(p, "by") ?? "taf";
        return Lenient.Text(p, "type") switch
        {
            "text" when Lenient.Text(p, "text") is { Length: > 0 } t => new ItemPreview.Text(new ItemSaid(t, by)),
            "table" => new ItemPreview.Table(
                Lenient.Array(p, "columns").Select(c => c.ValueKind == JsonValueKind.String ? c.GetString()! : "").ToList(),
                Lenient.Array(p, "rows").Where(r => r.ValueKind == JsonValueKind.Array)
                    .Select(r => (IReadOnlyList<string>)r.EnumerateArray()
                        .Select(c => c.ValueKind == JsonValueKind.String ? c.GetString()! : "").ToList())
                    .ToList(),
                by),
            "image" or "chart" when Lenient.Text(p, "src") is { Length: > 0 } src && Lenient.Text(p, "alt") is { Length: > 0 } alt
                => new ItemPreview.Picture(src, alt),
            _ => new ItemPreview.Unknown(),
        };
    }

    /// <summary>One served item, or null when what every card needs (its id, title, state, source line) isn't there.</summary>
    public static TafItem? Read(JsonElement o)
    {
        if (Lenient.Text(o, "id") is not { Length: > 0 } id || Said(o, "title") is not { } title || StateOf(o) is not { } state)
            return null;
        if (Lenient.Field(o, "source") is not { } source || Lenient.Text(source, "line") is not { Length: > 0 } line) return null;
        if (!new[] { "amounts", "bare", "case", "icons", "k1cav_a", "k1e5o_q9", "k1hjl_zz", "k1keg_a", "k1p6m_zz", "k1zzl_a", "k243x_zz", "k4fy_zz", "k8ny_q9", "k9up_zz", "kv56_q9", "kw4z_a", "lead", "long_text", "meeting", "over", "probe", "quote_doc", "refund", "reminder", "run_result", "shared_document", "signature_request", "social_post", "states", "support_ticket", "trip" }.Contains(Lenient.Text(o, "kind") ?? "")) return null;
        var steps = Lenient.Array(o, "steps")
            .Select(s => Lenient.Text(s, "text") is { Length: > 0 } t && StateOf(s) is { } st
                ? new ItemStep(t, Lenient.Text(s, "by") ?? "taf", st, Lenient.Text(s, "at_display"))
                : null)
            .OfType<ItemStep>().ToList();
        var links = Lenient.Array(o, "links")
            .Select(l => Lenient.Text(l, "text") is { Length: > 0 } t && Lenient.Text(l, "host") is { Length: > 0 } h
                && Lenient.Text(l, "url") is { Length: > 0 } u ? new ItemLink(t, h, u) : null)
            .OfType<ItemLink>().ToList();
        var actions = Lenient.Array(o, "actions")
            .Select(a => Lenient.Text(a, "id") is { Length: > 0 } i && Lenient.Text(a, "label") is { Length: > 0 } l
                ? new ItemAction(i, l) : null)
            .OfType<ItemAction>().ToList();
        return new TafItem(id, Lenient.Text(o, "kind") ?? "", Said(o, "kind_label") ?? new ItemSaid("", "tafs"),
            Lenient.Text(o, "icon") ?? "", Lenient.Text(o, "look"), Lenient.Text(o, "taf") ?? "", Lenient.Text(o, "at") ?? "",
            Lenient.Text(o, "updated_at") ?? "",
            Lenient.Field(o, "version") is { } v ? Lenient.Int(v, "n") ?? 1 : 1,
            title, state, line,
            Lenient.Field(o, "headline") is { ValueKind: JsonValueKind.Object } h ? ValueOf(h) : null,
            Lenient.Array(o, "facts").Select(ValueOf).OfType<ItemValue>().ToList(),
            PreviewOf(o), steps, Lenient.Text(o, "steps_line"), links, actions);
    }

    /// <summary>
    /// The generic card an item makes: the one place an item becomes the card's parts. Its kind and look are never read here,
    /// so two items that differ only there make the same card. An icon or tone the contract doesn't name falls back, a preview
    /// of a type this app doesn't know is drawn as nothing, and an action id this app doesn't answer draws no button.
    /// </summary>
    public static ItemCard Card(TafItem item) => new(
        DrawnIcon(item.Icon), DrawnTone(item.State.Tone), item.KindLabel, item.Title, item.State.Label, item.State.Note,
        item.SourceLine, item.Headline, item.Facts, item.Preview is ItemPreview.Unknown ? null : item.Preview, item.Steps,
        item.StepsLine, item.Links, item.Actions.Where(a => KnownActions.Contains(a.Id)).ToList());

    /// <summary>
    /// Whether a link opens: https, to exactly the host the item names, with no userinfo or port. Anything else is drawn as
    /// text and never opens.
    /// </summary>
    public static bool Opens(ItemLink link) =>
        Uri.TryCreate(link.Url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort
            && u.UserInfo.Length == 0 && string.Equals(u.Host, link.Host, StringComparison.OrdinalIgnoreCase);
}
