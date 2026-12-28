using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// A taf's items on its Activity, in tafs cloud's order: one card each (<see cref="TafItems.Card"/>), laid out by the fields it
/// fills (<see cref="TafItems.Layout"/>), drawn from what tafs cloud served and nothing else. They sit after the Card unit's requests and before the
/// work. Where tafs cloud keeps none (its switch off, an older tafs cloud: a 404), nothing is drawn.
/// </summary>
public sealed partial class TafPage
{
    /// <summary>A product's picture through tafs cloud as the session (<c>/v1/thumbs/</c>); null signed out or in a screenshot,
    /// where nothing is read and the cards stand without pictures.</summary>
    public static Func<string, Task<(byte[]? Raw, string? Why)>>? ThumbBytes { get; set; }

    readonly List<TafItem> items = [];
    string? itemsNext;
    bool itemsLoading;

    /// <summary>Whether More was pressed since the list was read from its start.</summary>
    bool itemsFurther;

    /// <summary>
    /// Reads the taf's items: the first page, or with <paramref name="more"/> the page after the last one read. A read that
    /// fails keeps what was drawn, as a list read again does.
    /// </summary>
    async Task LoadItemsAsync(bool more = false)
    {
        if (opening is not { CloudId: { } id, Read: { } read } || itemsLoading) return;
        if (more && itemsNext is null) return;
        itemsLoading = true;
        try
        {
            var page = TafItems.Page(await read(TafItems.Path(id, more ? itemsNext : null)));
            if (opening?.CloudId != id || page is null) return;
            // More leaves out an item already drawn: one that changed between the reads comes back on the next page.
            List<TafItem> now = more ? TafItems.After(items, page) : [.. page.Items];
            items.Clear();
            items.AddRange(now);
            (itemsNext, itemsFurther) = (page.Next, more);
        }
        finally { itemsLoading = false; }
        ShowWork();
    }

    /// <summary>Each item's card, then "More" while tafs cloud has a next page.</summary>
    void ItemCards(WordBook w)
    {
        // In the page's own theme: Account's Appearance can differ from Windows', which the app's own resources follow.
        itemsTheme = ActualTheme;
        foreach (var item in items)
        {
            var card = TafItems.Card(item);
            WorkHost.Children.Add(ItemCardView(card));
            if (OpenItemShot == item.Id) { OpenItemShot = null; OpenItem(card); }
        }
        if (itemsNext is null) return;
        var more = new HyperlinkButton { Content = w.Get("common.more"), Padding = new Thickness(0) };
        more.Click += (_, _) => _ = LoadItemsAsync(more: true);
        WorkHost.Children.Add(more);
    }

    /// <summary>The item to open once it's drawn, for the taf-item-opened screenshot; null otherwise.</summary>
    public static string? OpenItemShot { get; set; }

    /// <summary>The item open over the page, if any, and its card, so a theme change opens it again in the new theme.</summary>
    Grid? openItem;
    ItemCard? openCard;

    /// <summary>
    /// One item's card, laid out by the fields its item fills (<see cref="TafItems.Layout"/>, the typed items mockup's frame 2):
    /// the whole card is one button that opens the item (frame 3). One that waits on the person is outlined in the amber. A taf's
    /// or tafs cloud's word is drawn with its own direction marks taken out and the layout's reading order (<see cref="Words"/>);
    /// a value's <c>display</c> keeps the marks tafs cloud put inside it. Words the taf quoted from someone else (<c>by: them</c>)
    /// are drawn as a quotation.
    /// </summary>
    Button ItemCardView(ItemCard card)
    {
        var layout = TafItems.Layout(card, opened: false);
        var body = new StackPanel { Spacing = 8 };
        PartsInto(body, card, layout);
        var face = new Border
        {
            Background = ItemBrush("TafsPanel"), BorderBrush = layout.Outlined ? Faint(ItemBrush("TafsAmber"), 0x8C) : ItemBrush("TafsLine"),
            BorderThickness = new Thickness(layout.Outlined ? 2 : 1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16),
            Child = body,
        };
        if (layout.Outlined) face.Background = Faint(ItemBrush("TafsAmber"), 0x0D);
        var button = new Button
        {
            Content = face, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(default),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, Locale.WithoutDirection(card.Title.Text));
        button.Click += (_, _) => OpenItem(card);
        return button;
    }

    /// <summary>
    /// The item opened (frame 3), over the taf's page: all of it, the picture, the headline, every fact, every step with its time,
    /// its links and its source, with Close (and Esc). A second one replaces the first.
    /// </summary>
    void OpenItem(ItemCard card)
    {
        CloseItem();
        itemsTheme = ActualTheme;
        var body = new StackPanel { Spacing = 10 };
        PartsInto(body, card, TafItems.Layout(card, opened: true));
        var close = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 12 }, Width = 32, Height = 32, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Right,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(close, App.Words.Get("common.close"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(close, "item.close");
        close.KeyboardAccelerators.Add(new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape });
        close.Click += (_, _) => CloseItem();
        var column = new StackPanel { Spacing = 4 };
        column.Children.Add(close);
        column.Children.Add(body);
        var sheet = new Border
        {
            Background = ItemBrush("TafsBackground"), BorderBrush = ItemBrush("TafsLine"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 12, 20, 20), MaxWidth = 560,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24),
            Child = new ScrollViewer { Content = column, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(sheet, "item.opened");
        var over = new Grid { Background = Faint(ItemBrush("TafsInk"), 0x38), Margin = new Thickness(-24, -16, -24, 0) };
        over.Children.Add(sheet);
        Grid.SetRowSpan(over, Math.Max(1, Root.RowDefinitions.Count));
        openItem = over;
        openCard = card;
        Root.Children.Add(over);
        close.Loaded += (_, _) => close.Focus(FocusState.Programmatic);
    }

    /// <summary>The opened item goes.</summary>
    void CloseItem()
    {
        if (openItem is not { } open) return;
        openItem = null;
        openCard = null;
        Root.Children.Remove(open);
    }

    /// <summary>Draws the layout's parts into <paramref name="into"/>, in its order.</summary>
    static void PartsInto(StackPanel into, ItemCard card, ItemLayout layout)
    {
        var tone = ToneBrush(card.Tone);
        foreach (var part in layout.Parts)
        {
            switch (part)
            {
                case ItemPart.Head:
                    into.Children.Add(HeadView(card, tone));
                    break;
                case ItemPart.Title:
                    into.Children.Add(Said(card.Title, 16, "TafsInkText", semibold: true));
                    break;
                case ItemPart.Note when card.Note is { } note:
                    into.Children.Add(Said(note, 13, "TafsDimText"));
                    break;
                case ItemPart.Headline when card.Headline is { } headline:
                    into.Children.Add(HeadlineView(headline));
                    break;
                case ItemPart.Preview when card.Preview is { } preview:
                    into.Children.Add(PreviewView(preview));
                    break;
                case ItemPart.Progress when TafItems.Progress(card) is { } bar:
                    into.Children.Add(ProgressView(bar));
                    break;
                case ItemPart.Facts:
                    into.Children.Add(FactsView(card.Facts));
                    break;
                case ItemPart.Steps:
                    var steps = new StackPanel { Spacing = 6 };
                    if (card.StepsLine is { } line)
                    {
                        var l = Served(line, 12, "TafsDimText");
                        l.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                        steps.Children.Add(l);
                    }
                    foreach (var step in card.Steps) steps.Children.Add(StepRow(step));
                    into.Children.Add(steps);
                    break;
                case ItemPart.Links:
                    foreach (var link in card.Links) into.Children.Add(LinkView(link));
                    break;
                case ItemPart.Source:
                    into.Children.Add(Served(card.Source, 12, "TafsDimText"));
                    break;
            }
        }
    }

    /// <summary>The head: its icon and kind, its state as a pill in its tone.</summary>
    static Grid HeadView(ItemCard card, Brush tone)
    {
        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new FontIcon { Glyph = Glyph(card.Icon), FontSize = 13, Foreground = tone, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        head.Children.Add(icon);
        var kind = Served(card.KindLabel.Text, 12, "TafsDimText");
        kind.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        Grid.SetColumn(kind, 1);
        head.Children.Add(kind);
        if (card.StateLabel is { } label)
        {
            var pill = new Border
            {
                Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(10), Background = Wash(tone),
                Child = new TextBlock
                {
                    Text = Locale.WithoutDirection(label), TextReadingOrder = App.ReadingOrder(label), FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = tone,
                },
            };
            Grid.SetColumn(pill, 2);
            head.Children.Add(pill);
        }
        return head;
    }

    /// <summary>The headline, drawn large: its label small, its <c>display</c> under it as served.</summary>
    static StackPanel HeadlineView(ItemValue headline)
    {
        var b = new StackPanel { Spacing = 2 };
        b.Children.Add(Said(headline.Label, 13, "TafsDimText"));
        b.Children.Add(Shown(headline, 26, bold: true));
        return b;
    }

    /// <summary>The steps folded into a bar, one segment each in its tone, and under it tafs cloud's <c>steps_line</c> and the
    /// current step's words.</summary>
    static StackPanel ProgressView(ItemProgress bar)
    {
        var b = new StackPanel { Spacing = 6 };
        var segments = new Grid { ColumnSpacing = 4 };
        for (var i = 0; i < bar.Segments.Count; i++)
        {
            segments.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var seg = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = ToneBrush(bar.Segments[i]) };
            if (bar.Segments[i] == "neutral") seg.Background = Faint(ItemBrush("TafsDim"), 0x4D);
            Grid.SetColumn(seg, i);
            segments.Children.Add(seg);
        }
        b.Children.Add(segments);
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (bar.Line is { } line) words.Children.Add(Served(line, 13, "TafsDimText"));
        if (bar.Current is { } current)
        {
            if (bar.Line is not null) words.Children.Add(Words("·", 13, "TafsDimText"));
            words.Children.Add(Said(current, 13, "TafsDimText"));
        }
        if (words.Children.Count > 0) b.Children.Add(words);
        return b;
    }

    /// <summary>The facts in two columns, in the served order: each label small over its <c>display</c>.</summary>
    static Grid FactsView(IReadOnlyList<ItemValue> facts)
    {
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < (facts.Count + 1) / 2; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < facts.Count; i++)
        {
            var cell = new StackPanel { Spacing = 2 };
            cell.Children.Add(Said(facts[i].Label, 12, "TafsDimText"));
            cell.Children.Add(Shown(facts[i], 14, bold: false));
            Grid.SetColumn(cell, i % 2);
            Grid.SetRow(cell, i / 2);
            grid.Children.Add(cell);
        }
        return grid;
    }

    /// <summary>A value's <c>display</c> at the start, as served, as a quotation when the taf quoted it.</summary>
    static FrameworkElement Shown(ItemValue value, double size, bool bold)
    {
        var display = Display(value.Display, size, bold);
        display.HorizontalAlignment = HorizontalAlignment.Left;
        display.TextAlignment = TextAlignment.Left;
        if (!value.Quoted) return display;
        display.FontStyle = Windows.UI.Text.FontStyle.Italic;
        return Quotation(display);
    }

    /// <summary>A colour at the given opacity.</summary>
    static SolidColorBrush Faint(Brush brush, byte alpha) =>
        new(brush is SolidColorBrush s ? Windows.UI.Color.FromArgb(alpha, s.Color.R, s.Color.G, s.Color.B) : default);

    /// <summary>A word of tafs cloud's or the taf's: its own direction marks out, laid out in the layout's reading order.</summary>
    static TextBlock Served(string text, double size, string style) => Words(Locale.WithoutDirection(text), size, style);

    /// <summary>A line as its words are: the taf's own plainly, someone else's (<c>them</c>) as a quotation, set apart by a bar.</summary>
    static FrameworkElement Said(ItemSaid line, double size, string style, bool semibold = false)
    {
        var text = Served(line.Text, size, style);
        if (semibold) text.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        return line.Quoted ? Quotation(text) : text;
    }

    /// <summary>A value's <c>display</c>, exactly as served: the marks inside a date or an amount kept.</summary>
    static TextBlock Display(string display, double size, bool bold) => new()
    {
        Text = App.Drawn(display), TextReadingOrder = App.ReadingOrder(display), FontSize = size, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
        Style = Look("TafsInkText"), HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = TextAlignment.Right,
    };

    static Grid StepRow(ItemStep step)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Width = 7, Height = 7, Fill = ToneBrush(TafItems.DrawnTone(step.State.Tone)), VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(dot);
        var text = Said(new ItemSaid(step.Text, step.By), 13, "TafsInkText");
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        if (step.AtDisplay is { } at)
        {
            var when = Display(at, 12, bold: false);
            when.Style = Look("TafsDimText");
            Grid.SetColumn(when, 2);
            row.Children.Add(when);
        }
        return row;
    }

    static FrameworkElement PreviewView(ItemPreview preview)
    {
        switch (preview)
        {
            case ItemPreview.Text t:
                return Said(t.Line, 13, "TafsDimText");
            case ItemPreview.Table t:
                var table = new Grid { ColumnSpacing = 12, RowSpacing = 4 };
                var columns = Math.Max(t.Columns.Count, t.Rows.Count == 0 ? 0 : t.Rows.Max(r => r.Count));
                for (var c = 0; c < columns; c++) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                for (var r = 0; r <= t.Rows.Count; r++) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var c = 0; c < t.Columns.Count; c++)
                {
                    var cell = Served(t.Columns[c], 12, "TafsDimText");
                    cell.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    Grid.SetColumn(cell, c);
                    table.Children.Add(cell);
                }
                for (var r = 0; r < t.Rows.Count; r++)
                    for (var c = 0; c < t.Rows[r].Count; c++)
                    {
                        var cell = Served(t.Rows[r][c], 13, "TafsInkText");
                        Grid.SetRow(cell, r + 1);
                        Grid.SetColumn(cell, c);
                        table.Children.Add(cell);
                    }
                return t.Quoted ? Quotation(table) : table;
            case ItemPreview.Picture p:
                return PictureView(p);
            case ItemPreview.Products p:
                var list = new StackPanel { Spacing = 8 };
                foreach (var product in p.Items) list.Children.Add(ProductView(product));
                // How the picks were made: tafs cloud's one line, always there, under the cards.
                list.Children.Add(Said(p.How, 12, "TafsDimText"));
                return list;
            default:
                return new StackPanel();
        }
    }

    /// <summary>
    /// One product, as the product-cards mockup's frame 2 draws it: a light card of its own with its picture, its rank, the shop's
    /// title, the price as served ("from" when a choice changes it), the shop's earlier price as the shop's words, and the shop.
    /// No Buy button: buying is the taf's offer in the chat.
    /// </summary>
    static Border ProductView(ItemProduct product)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (product.ThumbSrc is { } src && product.ThumbAlt is { } alt) row.Children.Add(Thumb(src, alt));
        var words = new StackPanel { Spacing = 2 };
        var head = new Grid { ColumnSpacing = 6 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (product.Rank is { } rank)
        {
            var r = Words($"#{rank}", 13, "TafsInkText");
            r.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
            r.Foreground = ItemBrush("TafsBlue");
            head.Children.Add(r);
        }
        var title = Served(product.Title.Text, 13, "TafsInkText");
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        Grid.SetColumn(title, 1);
        head.Children.Add(title);
        words.Children.Add(head);
        var w = App.Words;
        var (price, was) = product.PriceLines((key, value) => w.Has(key) ? w.Get(key, ("price", value)) : null);
        var priceLine = Display(price, 14, bold: true);
        priceLine.HorizontalAlignment = HorizontalAlignment.Left;
        priceLine.TextAlignment = TextAlignment.Left;
        words.Children.Add(priceLine);
        if (was is not null) words.Children.Add(Served(was, 12, "TafsDimText"));
        words.Children.Add(Served(product.Shop, 12, "TafsDimText"));
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        return new Border
        {
            Background = ItemBrush("TafsPanel"), BorderBrush = ItemBrush("TafsLine"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 10), Child = row,
        };
    }

    /// <summary>A product's picture, read through tafs cloud as the session, never from a shop's address: nothing while it loads or
    /// when it doesn't, so no grey square stands in for it. Its words name it to a screen reader.</summary>
    static Image Thumb(string src, string alt)
    {
        var image = new Image
        {
            Width = 64, Height = 64, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(image, alt);
        if (TafItems.ThumbPath(src) && ThumbBytes is { } read) _ = DrawThumbAsync(image, read, src);
        return image;
    }

    static async Task DrawThumbAsync(Image image, Func<string, Task<(byte[]? Raw, string? Why)>> read, string src)
    {
        try
        {
            if ((await read(src)).Raw is not { Length: > 0 } bytes) return;
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            await stream.WriteAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(bytes));
            stream.Seek(0);
            // Decoded at the size it's shown, read from its header first: a large picture never takes its full size in memory.
            var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            if (!Tafs.Core.Files.PictureSize.Fits(header.PixelWidth, header.PixelHeight)) return;
            var decode = Tafs.Core.Files.PictureSize.DecodeWidth(header.OrientedPixelWidth, header.OrientedPixelHeight,
                Tafs.Core.Files.PictureSize.ThumbSide, Tafs.Core.Files.PictureSize.ThumbSide);
            stream.Seek(0);
            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            if (decode > 0) bitmap.DecodePixelWidth = decode;
            await bitmap.SetSourceAsync(stream);
            image.Source = bitmap;
            image.Visibility = Visibility.Visible;
        }
        // Drawn unawaited, so nothing may escape it: a picture that doesn't draw leaves the card's words alone.
        catch (Exception) { image.Visibility = Visibility.Collapsed; }
    }

    /// <summary>A picture preview through tafs cloud as the session; null signed out or in a screenshot, where its words stand for it.</summary>
    public static Func<string, Task<(byte[]? Raw, string? Why)>>? PreviewBytes { get; set; }

    /// <summary>A picture's bytes where tafs cloud's answer says they are for a minute, read bare: no bearer, no redirect.</summary>
    public static Func<Uri, Task<byte[]?>>? PreviewFetch { get; set; }

    /// <summary>A picture preview: its words, with the picture's icon, until tafs cloud's bytes are read, then the picture alone at the
    /// card's full width, named by its words to a screen reader. Only a path <see cref="TafItems.PreviewPath"/> allows is read.</summary>
    static Grid PictureView(ItemPreview.Picture p)
    {
        var holder = new Grid();
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        words.Children.Add(new FontIcon { Glyph = Glyph("image"), FontSize = 13, Foreground = ItemBrush("TafsDim") });
        words.Children.Add(Served(p.Alt, 13, "TafsDimText"));
        holder.Children.Add(words);
        if (TafItems.PreviewPath(p.Src) && PreviewBytes is { } read && PreviewFetch is { } fetch) _ = DrawPictureAsync(holder, words, read, fetch, p);
        return holder;
    }

    static async Task DrawPictureAsync(Grid holder, StackPanel words, Func<string, Task<(byte[]? Raw, string? Why)>> read,
        Func<Uri, Task<byte[]?>> fetch, ItemPreview.Picture p)
    {
        try
        {
            // tafs cloud answers where the picture is for a minute; it's read there bare, so the bearer only goes to tafs cloud.
            if (TafItems.PreviewUrl((await read(p.Src)).Raw) is not { } url) return;
            if (await fetch(url) is not { Length: > 0 } bytes) return;
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            await stream.WriteAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(bytes));
            stream.Seek(0);
            var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            if (!Tafs.Core.Files.PictureSize.Fits(header.PixelWidth, header.PixelHeight)) return;
            var decode = Tafs.Core.Files.PictureSize.DecodeWidth(header.OrientedPixelWidth, header.OrientedPixelHeight,
                Tafs.Core.Files.PictureSize.BoxWidth, Tafs.Core.Files.PictureSize.BoxHeight);
            stream.Seek(0);
            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            if (decode > 0) bitmap.DecodePixelWidth = decode;
            await bitmap.SetSourceAsync(stream);
            var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, MaxHeight = Tafs.Core.Files.PictureSize.BoxHeight, HorizontalAlignment = HorizontalAlignment.Stretch };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(image, p.Alt);
            holder.Children.Remove(words);
            holder.Children.Add(image);
        }
        // Drawn unawaited, so nothing may escape it: a picture that doesn't draw leaves its words in its place.
        catch (Exception) { }
    }

    /// <summary>A link: https to the host the item names opens, with the host as its tooltip; anything else is text and never opens.</summary>
    static FrameworkElement LinkView(ItemLink link)
    {
        if (!TafItems.Opens(link)) return Served(link.Text, 13, "TafsDimText");
        var button = new HyperlinkButton { Content = Locale.WithoutDirection(link.Text), NavigateUri = new Uri(link.Url), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(button, link.Host);
        return button;
    }

    /// <summary>Someone else's words, set apart by a bar at the start.</summary>
    static Grid Quotation(FrameworkElement content)
    {
        var g = new Grid { ColumnSpacing = 8 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(new Border { Width = 2, CornerRadius = new CornerRadius(1), Background = ItemBrush("TafsLine") });
        Grid.SetColumn(content, 1);
        if (content is TextBlock t) t.FontStyle = Windows.UI.Text.FontStyle.Italic;
        g.Children.Add(content);
        return g;
    }

    /// <summary>The contract's tones as the app's colours, as the Mac's; <c>neutral</c> (dim) for any other.</summary>
    static Brush ToneBrush(string tone) => ItemBrush(tone switch
    {
        "done" => "TafsOk",
        "waiting_on_you" => "TafsAmber",
        "in_progress" => "TafsBlue",
        "failed" => "TafsNo",
        _ => "TafsDim",
    });

    /// <summary>The theme the cards are drawn in: the page's, as it shows, set as they're drawn.</summary>
    static ElementTheme itemsTheme;

    /// <summary>A colour of Theme.xaml's in the page's theme, not the app's (<see cref="ChatViews.ThemeBrush"/>).</summary>
    static Brush ItemBrush(string key) => ChatViews.ThemeBrush(itemsTheme, key);

    /// <summary>A tone's colour, faint, behind its state's label.</summary>
    static SolidColorBrush Wash(Brush tone) =>
        new(tone is SolidColorBrush s ? Windows.UI.Color.FromArgb(0x24, s.Color.R, s.Color.G, s.Color.B) : default);

    /// <summary>The contract's icons as Segoe Fluent Icons glyphs; the generic one for any other (the card's fallback).</summary>
    static string Glyph(string icon) => ((char)(icon switch
    {
        "receipt" => 0xE9F9, "cart" => 0xE7BF, "plane" => 0xE709, "train" => 0xE7C0, "car" => 0xE804, "bed" => 0xE80F,
        "calendar" => 0xE787, "clock" => 0xE823, "document" => 0xE8A5, "signature" => 0xEE56, "person" => 0xE77B,
        "people" => 0xE716, "chat" => 0xE8BD, "mail" => 0xE715, "phone" => 0xE717, "ticket" => 0xE8AE, "chart" => 0xE9D2,
        "image" => 0xEB9F, "money" => 0xE8C7, "box" => 0xE7B8, "truck" => 0xE806, "pin" => 0xE707, "star" => 0xE734,
        "bell" => 0xEA8F, "check" => 0xE73E, "flag" => 0xE7C1, "tag" => 0xE8EC, "link" => 0xE71B, "folder" => 0xE8B7,
        _ => 0xE8FD,
    })).ToString();
}
