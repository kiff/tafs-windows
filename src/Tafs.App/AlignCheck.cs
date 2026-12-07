using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Tafs.App;

/// <summary>
/// <c>--align-check &lt;rtl-lines.json&gt; --out &lt;log&gt;</c>: the shared file's <c>align</c> cases drawn as this app draws
/// a line, each in the layout its screen language gives the app (<see cref="App.Direction"/>), and the side each drawn line
/// sits on read from the pixels of the whole column, line by line: where the line sits in the column, never inside a block
/// sized to its own text, and a label of several paragraphs paragraph by paragraph. A line with as much room on each side
/// says no side, and fails as unclear. Two drawings per case: Coach's wrapped line (<see cref="CoachPanel.Words"/>) and a
/// name on one line, as the sidebar draws a taf's. The log says where each line's ink is; the app exits 0 when every line sits on its case's side, 1 when one
/// doesn't, or when a gap below has closed.
/// </summary>
static class AlignCheck
{
    /// <summary>The cases this app doesn't draw on their side yet, each with why. Each must still fail here.</summary>
    static readonly (string Id, string Why)[] Gaps = [];

    /// <summary>How wide the column is: room enough that a short line sits clearly at one side.</summary>
    const double Row = 640;

    /// <summary>The fewest empty pixel rows between two drawn lines.</summary>
    const int Between = 3;

    /// <summary>Room on a line's two sides closer than this (in units) says no side: the line fails as unclear.</summary>
    const double Unclear = 24;

    sealed record Case(string Id, string Lang, string Line, bool Right);

    static Window? window;

    /// <summary>Opens the check's own window and runs every case in it; the app ends when it's done.</summary>
    public static void Open(string file, string log, string? shots = null)
    {
        window = new Window { Title = "tafs align-check" };
        window.Activate();
        window.DispatcherQueue.TryEnqueue(async () =>
        {
            var said = new StringBuilder();
            int code;
            try { code = await RunAsync(Cases(file), said, shots); }
            catch (Exception e) { said.AppendLine($"align-check FAILED: {e.GetType().Name}: {e.Message}"); code = 1; }
            File.WriteAllText(Path.GetFullPath(log), said.ToString());
            Environment.Exit(code);
        });
    }

    static List<Case> Cases(string file)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        var cases = new List<Case>();
        foreach (var c in json.RootElement.GetProperty("align").GetProperty("cases").EnumerateArray())
        {
            var id = c.GetProperty("id").GetString()!;
            var right = c.GetProperty("side").GetString() switch
            {
                "right" => true,
                "left" => false,
                var other => throw new InvalidDataException($"{file}: {id}: a side this check doesn't know: {other}"),
            };
            cases.Add(new(id, c.GetProperty("lang").GetString()!, c.GetProperty("line").GetString()!, right));
        }
        if (cases.Count == 0) throw new InvalidDataException($"{file}: no align cases");
        return cases;
    }

    static async Task<int> RunAsync(List<Case> cases, StringBuilder said, string? shots)
    {
        var failed = 0;
        var drawings = 0;
        foreach (var c in cases)
        {
            // As the app does for its language, before the case's lines are made.
            App.LayOutFor(c.Lang);
            var wrapped = CoachPanel.Words(c.Line, 16, "TafsInkText");
            var single = new TextBlock { Text = App.Drawn(c.Line), TextReadingOrder = App.ReadingOrder(c.Line), FontSize = 16,
                TextTrimming = TextTrimming.CharacterEllipsis, Style = (Style)Application.Current.Resources["TafsInkText"] };
            var column = new StackPanel { Width = Row, Spacing = 12, Margin = new Thickness(20), FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            column.Children.Add(wrapped);
            column.Children.Add(single);
            window!.Content = new Grid { FlowDirection = FlowDirection.LeftToRight, Children = { column } };
            await Task.Delay(400); // let the layout settle
            string? gap = Gaps.FirstOrDefault(g => g.Id == c.Id).Why;
            // The column drawn whole, so each line is read where it sits in it, never inside a block sized to its own text.
            var drawn = await DrawnAsync(column, shots is null ? null : Path.Combine(shots, $"align-{c.Id}.png"));
            said.AppendLine($"align-check {c.Id}: the column drawn {drawn.Width}x{drawn.Height} px, {drawn.Scale:0.###} units a pixel, {column.ActualWidth:0}x{column.ActualHeight:0} units");
            // The column has no padding (its room is a margin, outside it), so its drawing starts where its lines can.
            var (inner, innerTo) = (0d, column.ActualWidth);
            foreach (var (how, block) in new[] { ("wrapped", wrapped), ("one line", single) })
            {
                drawings++;
                var at = block.TransformToVisual(column).TransformPoint(new Windows.Foundation.Point(0, 0));
                var lines = Lines(drawn, at.Y, at.Y + block.ActualHeight);
                // Room on each side of the line, inside the column: on the right when there's less room on its right.
                var sides = lines.Select(l => (l.From - inner, innerTo - l.To) switch
                {
                    var (left, right) when Math.Abs(left - right) < Unclear => (bool?)null,
                    var (left, right) => right < left,
                }).ToList();
                said.AppendLine($"align-check {c.Id}, {how} ({c.Lang}): block {at.X:0}..{at.X + block.ActualWidth:0} x {at.Y:0}..{at.Y + block.ActualHeight:0} in a column of {inner:0}..{innerTo:0}");
                for (var i = 0; i < lines.Count; i++)
                    said.AppendLine($"align-check {c.Id}, {how} ({c.Lang}), line {i + 1}: ink {lines[i].From:0}..{lines[i].To:0}, {Side(sides[i])}");
                var held = lines.Count > 0 && sides.All(s => s == c.Right);
                switch (held, gap)
                {
                    case (true, null):
                        break;
                    case (false, not null):
                        said.AppendLine($"align-check gap, {c.Id}, {how}: {gap}");
                        break;
                    case (true, not null):
                        said.AppendLine($"align-check FAILED: {c.Id}, {how}: this gap is closed, take it off Gaps");
                        failed++;
                        break;
                    default:
                        var want = c.Right ? "right" : "left";
                        var got = lines.Count == 0 ? "with no ink" : string.Join(", ", sides.Select(Side));
                        said.AppendLine($"align-check FAILED: {c.Id}, {how} ({c.Lang}): the file says {want}, drawn {got}");
                        failed++;
                        break;
                }
            }
        }
        said.AppendLine(failed == 0
            ? $"align-check ok: {cases.Count} lines in {drawings} drawings, each line on the side its screen language says, {Gaps.Length} of them a known gap"
            : $"align-check FAILED: {failed} failed of {drawings} drawings, each above");
        return failed == 0 ? 0 : 1;
    }

    static string Side(bool? right) => right switch { true => "right", false => "left", null => "unclear" };

    /// <summary>An element drawn as on screen: its pixels' opacity, and how many device pixels each of its units takes.</summary>
    sealed record Picture(byte[] Pixels, int Width, int Height, double Scale)
    {
        // A TextBlock draws no background, so a pixel with any opacity is a letter's.
        public bool Inked(int x, int y) => Pixels[(y * Width + x) * 4 + 3] > 40;
    }

    /// <summary>The element drawn, and saved as a PNG to <paramref name="png"/> when one is given (CI keeps them).</summary>
    static async Task<Picture> DrawnAsync(FrameworkElement element, string? png)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(element);
        var pixels = (await bitmap.GetPixelsAsync()).ToArray();
        if (png is not null)
        {
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
            await encoder.FlushAsync();
            var bytes = new byte[stream.Size];
            stream.Seek(0);
            await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, Windows.Storage.Streams.InputStreamOptions.None);
            await File.WriteAllBytesAsync(Path.GetFullPath(png), bytes);
        }
        return new(pixels, bitmap.PixelWidth, bitmap.PixelHeight, bitmap.PixelWidth == 0 ? 1 : element.ActualWidth / bitmap.PixelWidth);
    }

    /// <summary>
    /// Each drawn line between <paramref name="top"/> and <paramref name="bottom"/> (in the element's units), top to bottom:
    /// the first and last columns with ink, in the element's units from its left edge.
    /// </summary>
    static List<(double From, double To)> Lines(Picture d, double top, double bottom)
    {
        var lines = new List<(double, double)>();
        var (first, last) = ((int)Math.Floor(top / d.Scale), Math.Min(d.Height, (int)Math.Ceiling(bottom / d.Scale)));
        bool Ink(int y) => Enumerable.Range(0, d.Width).Any(x => d.Inked(x, y));
        var row = Math.Max(0, first);
        while (row < last)
        {
            while (row < last && !Ink(row)) row++;
            if (row >= last) break;
            var from = row;
            var empty = 0;
            while (row < last && empty < Between)
            {
                empty = Ink(row) ? 0 : empty + 1;
                row++;
            }
            var to = row - empty;
            bool Column(int x) => Enumerable.Range(from, to - from).Any(y => d.Inked(x, y));
            var left = Enumerable.Range(0, d.Width).First(Column);
            var right = Enumerable.Range(0, d.Width).Last(Column);
            lines.Add((left * d.Scale, (right + 1) * d.Scale));
        }
        return lines;
    }
}
