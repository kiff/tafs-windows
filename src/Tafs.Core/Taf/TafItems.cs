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

/// <summary>What an item shows under its facts: plain text, a small table, a picture the taf made, tafs cloud's products, or a type this
/// app doesn't know.</summary>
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
    /// <summary>tafs cloud's products (a search it ran for the taf): the picks in rank order, then the late finds, and its one line on
    /// how they were picked. No Buy button: buying is the taf's offer in the chat.</summary>
    public sealed record Products(ItemSaid How, IReadOnlyList<ItemProduct> Items) : ItemPreview
    {
        public bool Equals(Products? other) => other is not null && How == other.How && Items.SequenceEqual(other.Items);
        public override int GetHashCode() => HashCode.Combine(How, Items.Count);
    }
    public sealed record Unknown : ItemPreview;
}

/// <summary>
/// One product of a <c>products</c> preview, as the shop gave it: its words quoted (<c>them</c>), its price's <c>display</c> as served,
/// and its picture only through tafs cloud (<c>/v1/thumbs/</c>), never a shop's address. <see cref="Rank"/> is 1 to 8, fixed once
/// shown, and null for a late find. <see cref="From"/>: the price depends on a choice. <see cref="Was"/>: the shop's own earlier price,
/// in the price's currency, drawn as the shop's words and never as a saving.
/// </summary>
public sealed record ItemProduct(string Id, int? Rank, ItemSaid Title, string? ThumbSrc, string? ThumbAlt, string Price, bool From,
    string? Was, string Shop)
{
    /// <summary>The words under its title, in the viewer's language: the price ("from" when a choice changes it), then the shop's
    /// earlier price as its claim. <paramref name="words"/> answers a key with its <c>{price}</c> filled, or null when it can't.</summary>
    public (string Price, string? Was) PriceLines(Func<string, string, string?> words) => (
        From ? words("commerce.price_from", Price) ?? Price : Price,
        Was is { } w ? words("commerce.price_was", w) : null);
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

/// <summary>One part of a card, in the order it's drawn. Which parts a card has, and where, comes from the fields its item
/// fills (<see cref="TafItems.Layout"/>), never from its kind.</summary>
public enum ItemPart
{
    /// <summary>The icon, the kind's label and the state's pill.</summary>
    Head,
    Title,
    /// <summary>The state's note, under the title.</summary>
    Note,
    /// <summary>A money, date or count, drawn large: its label small over its <c>display</c>.</summary>
    Headline,
    /// <summary>The quote, the table, the picture or the products, at the card's full width.</summary>
    Preview,
    /// <summary>The steps folded into a bar, one segment each in its tone, with <c>steps_line</c> and the current step: on the card.</summary>
    Progress,
    /// <summary>The facts in two columns, each label small over its <c>display</c>.</summary>
    Facts,
    /// <summary>Every step with its time: once the item is opened.</summary>
    Steps,
    /// <summary>Its links: once the item is opened.</summary>
    Links,
    /// <summary>The source line, last and small.</summary>
    Source,
}

/// <summary>How a card is laid out: its parts in order, and whether it's outlined because it waits on the person. Made from the
/// card alone, so two items that differ only in their kind or look are laid out the same (the typed items mockup: "the card's
/// layout follows its fields, never its kind").</summary>
public sealed record ItemLayout(IReadOnlyList<ItemPart> Parts, bool Outlined)
{
    public bool Equals(ItemLayout? o) => o is not null && Outlined == o.Outlined && Parts.SequenceEqual(o.Parts);
    public override int GetHashCode() => HashCode.Combine(Parts.Count, Outlined);
}

/// <summary>The steps folded into a bar: each segment's tone as drawn (<see cref="TafItems.DrawnTone"/>), in the served order, and
/// the words under it, tafs cloud's <c>steps_line</c> then the current step's.</summary>
public sealed record ItemProgress(IReadOnlyList<string> Segments, string? Line, ItemSaid? Current)
{
    public bool Equals(ItemProgress? o) => o is not null && Line == o.Line && Current == o.Current && Segments.SequenceEqual(o.Segments);
    public override int GetHashCode() => HashCode.Combine(Segments.Count, Line, Current);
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

    /// <summary>At most 8 picks and the late finds after them (<c>maxItems</c>).</summary>
    public const int MostProducts = 12;

    /// <summary>A thumbnail's path as the contract allows it: <c>/v1/thumbs/</c> and a reference of 1 to 128 letters, digits, <c>_</c> or
    /// <c>-</c>. Anything else is never read.</summary>
    public static bool ThumbPath(string src) =>
        src.StartsWith("/v1/thumbs/", StringComparison.Ordinal) && src["/v1/thumbs/".Length..] is { Length: >= 1 and <= 128 } r
        && r.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-');

    static string? Currency(JsonElement? v) =>
        v is { ValueKind: JsonValueKind.Object } m && Lenient.Text(m, "type") == "money" && Lenient.Long(m, "amount_minor") is not null
            ? Lenient.Text(m, "currency")
            : null;

    static ItemProduct? ProductOf(JsonElement o)
    {
        if (o.ValueKind != JsonValueKind.Object) return null;
        var rankField = Lenient.Field(o, "rank");
        var late = Lenient.Field(o, "late");
        int? rank;
        if (rankField is { } && late is null)
        {
            if (Lenient.Int(o, "rank") is not int r || r is < 1 or > 8) return null;
            rank = r;
        }
        else if (rankField is null && late is { ValueKind: JsonValueKind.True }) rank = null;
        else return null;
        if (Said(o, "title") is not { } title) return null;
        if (Lenient.Field(o, "price") is not { ValueKind: JsonValueKind.Object } price) return null;
        if (Currency(Lenient.Field(price, "value")) is not { Length: > 0 } currency) return null;
        if (Lenient.Text(price, "display") is not { Length: > 0 } display) return null;
        if (Lenient.Text(o, "product") is not { Length: > 0 } id || Lenient.Text(o, "shop_domain") is not { Length: > 0 } shop) return null;
        // The shop's earlier price is drawn only in the price's own currency, as tafs cloud serves it.
        string? was = Lenient.Field(o, "was") is { ValueKind: JsonValueKind.Object } w && Currency(Lenient.Field(w, "value")) == currency
            ? Lenient.Text(w, "display") is { Length: > 0 } d ? d : null
            : null;
        string? src = null, alt = null;
        if (Lenient.Field(o, "thumb") is { ValueKind: JsonValueKind.Object } t
            && Lenient.Text(t, "src") is { } s && ThumbPath(s) && Lenient.Text(t, "alt") is { Length: > 0 } a)
            (src, alt) = (s, a);
        return new ItemProduct(id, rank, title, src, alt, display, Lenient.Bool(price, "from"), was, shop);
    }

    /// <summary>The products in the order they're drawn: the picks by rank, then the late finds as served. One that doesn't read, or a
    /// second with a rank already drawn, is left out, never the preview.</summary>
    static List<ItemProduct> ProductsOf(JsonElement p)
    {
        var read = Lenient.Array(p, "items").Take(MostProducts).Select(ProductOf).OfType<ItemProduct>().ToList();
        var picks = new List<ItemProduct>();
        foreach (var r in read.Where(x => x.Rank is not null))
            if (!picks.Any(d => d.Rank == r.Rank)) picks.Add(r);
        return picks.OrderBy(x => x.Rank).Concat(read.Where(x => x.Rank is null)).ToList();
    }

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
            "products" when Said(p, "how") is { } how && ProductsOf(p) is { Count: > 0 } items => new ItemPreview.Products(how, items),
            _ => new ItemPreview.Unknown(),
        };
    }

    /// <summary>One served item, or null when what every card needs (its id, title, state, source line) isn't there.</summary>
    public static TafItem? Read(JsonElement o)
    {
        if (Lenient.Text(o, "id") is not { Length: > 0 } id || Said(o, "title") is not { } title || StateOf(o) is not { } state)
            return null;
        if (Lenient.Field(o, "source") is not { } source || Lenient.Text(source, "line") is not { Length: > 0 } line) return null;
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
    /// The card's parts in the mockup's order (<c>design/typed-items-mockup</c>, frames 2 and 3), only the ones its item fills. A
    /// picture leads, right under the title and note, as a file's first page does; any other preview comes after the headline. On
    /// the card the steps fold into a bar and the links wait for the opened item; <paramref name="opened"/> draws every step with
    /// its time, then the links. Every fact is on the card until tafs cloud serves which ones the card shows; the order is the one
    /// served. An item that fills only a title and a state is drawn with its head, its title and its source line, as before.
    /// </summary>
    public static ItemLayout Layout(ItemCard card, bool opened)
    {
        var parts = new List<ItemPart> { ItemPart.Head, ItemPart.Title };
        if (card.Note is not null) parts.Add(ItemPart.Note);
        var picture = card.Preview is ItemPreview.Picture;
        if (picture) parts.Add(ItemPart.Preview);
        if (card.Headline is not null) parts.Add(ItemPart.Headline);
        if (card.Preview is not null && !picture) parts.Add(ItemPart.Preview);
        if (opened)
        {
            if (card.Facts.Count > 0) parts.Add(ItemPart.Facts);
            if (card.Steps.Count > 0) parts.Add(ItemPart.Steps);
            if (card.Links.Count > 0) parts.Add(ItemPart.Links);
        }
        else
        {
            if (card.Steps.Count > 0) parts.Add(ItemPart.Progress);
            if (card.Facts.Count > 0) parts.Add(ItemPart.Facts);
        }
        parts.Add(ItemPart.Source);
        return new ItemLayout(parts, card.Tone == "waiting_on_you");
    }

    /// <summary>The card's bar, or null with no steps. The current step is the first that isn't done; when every step is done,
    /// <c>steps_line</c> says so alone.</summary>
    public static ItemProgress? Progress(ItemCard card)
    {
        if (card.Steps.Count == 0) return null;
        var current = card.Steps.FirstOrDefault(s => DrawnTone(s.State.Tone) != "done") is { } c ? new ItemSaid(c.Text, c.By) : null;
        return new ItemProgress(card.Steps.Select(s => DrawnTone(s.State.Tone)).ToList(), card.StepsLine, current);
    }

    /// <summary>
    /// A picture preview's path, as tafs cloud serves it: <c>/v1/tafs/{taf}/items/{item}/preview</c>, the taf's id in letters,
    /// digits and <c>-</c>, the item's id percent-encoded (letters, digits, <c>%</c>, <c>_</c>, <c>.</c>, <c>~</c>, <c>-</c>). The
    /// item's id is read decoded too, as a URL parser reads it: one that decodes to <c>.</c> or <c>..</c>, holds a <c>/</c>,
    /// <c>\</c>, <c>?</c>, <c>#</c> or a control character, or has a <c>%</c> not followed by two hex digits, is refused, so the
    /// path can never step out of the item. Anything else is never read: its words stand for it.
    /// </summary>
    public static bool PreviewPath(string src)
    {
        if (!src.StartsWith("/v1/tafs/", StringComparison.Ordinal)) return false;
        var parts = src["/v1/tafs/".Length..].Split('/');
        if (parts is not [var taf, "items", var item, "preview"]) return false;
        return taf.Length is >= 1 and <= 64 && taf.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            && item.Length is >= 1 and <= 512 && item.All(c => char.IsAsciiLetterOrDigit(c) || "%_.~-".Contains(c))
            && Decoded(item) is { } d && d is not "." and not ".." && !d.Any(c => "/\\?#".Contains(c) || char.IsControl(c));
    }

    /// <summary>
    /// Where tafs cloud's answer for a preview (<c>{url, url_expires}</c>) says the picture is, for a minute: https with a host and
    /// no credentials in it (<see cref="Files.DeliveredFiles.ReadDownload"/>), else none. It's read bare, as a sent file is: no
    /// bearer goes to it, and no redirect is followed.
    /// </summary>
    public static Uri? PreviewUrl(byte[]? answer)
    {
        if (answer is not { Length: > 0 }) return null;
        try
        {
            using var doc = JsonDocument.Parse(answer);
            return Files.DeliveredFiles.ReadDownload(doc.RootElement);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// The most a picture preview's bytes may weigh where <see cref="PreviewUrl"/> says they are: <c>most_bytes</c> in tafs's
    /// <c>vectors/item-preview.json</c>, the same in every app. It's the picture's own cap, never the file cap
    /// (<see cref="Coach.Attachments.MostDownloaded"/>), so a picture past it reads as none and its words stand for it.
    /// </summary>
    public static long PreviewMostBytes => previewMostBytes.Value;

    static readonly Lazy<long> previewMostBytes = new(() => PreviewVector.GetProperty("most_bytes").GetInt64());

    /// <summary>tafs's <c>vectors/item-preview.json</c>, carried in the library once shared/ is synced.</summary>
    internal static JsonElement PreviewVector => previewVector.Value;

    static readonly Lazy<JsonElement> previewVector = new(() =>
    {
        using var stream = typeof(TafItems).Assembly.GetManifestResourceStream("item-preview.json")
            ?? throw new InvalidOperationException("item-preview.json isn't in the library: build with shared/ synced");
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.Clone();
    });

    /// <summary>A path segment with its <c>%XX</c> escapes decoded, or null when a <c>%</c> isn't followed by two hex digits or the
    /// bytes aren't UTF-8.</summary>
    static string? Decoded(string segment)
    {
        var bytes = new List<byte>(segment.Length);
        for (var i = 0; i < segment.Length; i++)
        {
            if (segment[i] != '%') { bytes.Add((byte)segment[i]); continue; }
            if (i + 2 >= segment.Length || !byte.TryParse(segment.AsSpan(i + 1, 2), System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture, out var b)) return null;
            bytes.Add(b);
            i += 2;
        }
        try { return new System.Text.UTF8Encoding(false, true).GetString(bytes.ToArray()); }
        catch (System.Text.DecoderFallbackException) { return null; }
    }

    /// <summary>
    /// Whether a link opens: https, to exactly the host the item names, with no userinfo or port. Anything else is drawn as
    /// text and never opens.
    /// </summary>
    public static bool Opens(ItemLink link) =>
        Uri.TryCreate(link.Url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort
            && u.UserInfo.Length == 0 && string.Equals(u.Host, link.Host, StringComparison.OrdinalIgnoreCase);
}
