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
/// sits on read from its pixels, line by line, so a label of several paragraphs is read paragraph by paragraph. Two
/// drawings per case: Coach's wrapped line (<see cref="CoachPanel.Words"/>) and a name on one line, as the sidebar draws a
/// taf's. The log says where each line's ink is; the app exits 0 when every line sits on its case's side, 1 when one
/// doesn't, or when a gap below has closed.
/// </summary>
static class AlignCheck
{
    /// <summary>The cases this app doesn't draw on their side yet, each with why. Each must still fail here.</summary>
    static readonly (string Id, string Why)[] Gaps = [];

    /// <summary>How wide each drawing is: room enough that a short line sits clearly at one side.</summary>
    const double Row = 640;

    /// <summary>The fewest empty pixel rows between two drawn lines.</summary>
    const int Between = 3;

    sealed record Case(string Id, string Lang, string Line, bool Right);

    static Window? window;

    /// <summary>Opens the check's own window and runs every case in it; the app ends when it's done.</summary>
    public static void Open(string file, string log)
    {
        window = new Window { Title = "tafs align-check" };
        window.Activate();
        window.DispatcherQueue.TryEnqueue(async () =>
        {
            var said = new StringBuilder();
            int code;
            try { code = await RunAsync(Cases(file), said); }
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

    static async Task<int> RunAsync(List<Case> cases, StringBuilder said)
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
            var column = new StackPanel { Width = Row, Spacing = 12, Padding = new Thickness(20), FlowDirection = App.Direction,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            column.Children.Add(wrapped);
            column.Children.Add(single);
            window!.Content = new Grid { FlowDirection = App.Direction, Children = { column } };
            await Task.Delay(400); // let the layout settle
            string? gap = Gaps.FirstOrDefault(g => g.Id == c.Id).Why;
            foreach (var (how, block) in new[] { ("wrapped", wrapped), ("one line", single) })
            {
                drawings++;
                var lines = await InkAsync(block);
                var width = block.ActualWidth;
                var sides = lines.Select(l => width - l.To < l.From).ToList();
                for (var i = 0; i < lines.Count; i++)
                    said.AppendLine($"align-check {c.Id}, {how} ({c.Lang}), line {i + 1}: ink {lines[i].From:0}..{lines[i].To:0} of {width:0}, {(sides[i] ? "right" : "left")}");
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
                        var drawn = lines.Count == 0 ? "with no ink" : string.Join(", ", sides.Select(s => s ? "right" : "left"));
                        said.AppendLine($"align-check FAILED: {c.Id}, {how} ({c.Lang}): the file says {want}, drawn {drawn}");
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

    /// <summary>
    /// Each drawn line of <paramref name="block"/>, top to bottom: the first and last pixel columns with ink, from its left
    /// edge. A TextBlock draws no background, so a pixel with any opacity is a letter's.
    /// </summary>
    static async Task<List<(double From, double To)>> InkAsync(FrameworkElement block)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(block);
        var pixels = (await bitmap.GetPixelsAsync()).ToArray();
        var (w, h) = (bitmap.PixelWidth, bitmap.PixelHeight);
        var lines = new List<(double, double)>();
        if (w == 0 || h == 0) return lines;
        var scale = block.ActualWidth / w;
        bool Inked(int x, int y) => pixels[(y * w + x) * 4 + 3] > 40;
        var row = 0;
        while (row < h)
        {
            while (row < h && !Enumerable.Range(0, w).Any(x => Inked(x, row))) row++;
            if (row >= h) break;
            var top = row;
            var empty = 0;
            while (row < h && empty < Between)
            {
                empty = Enumerable.Range(0, w).Any(x => Inked(x, row)) ? 0 : empty + 1;
                row++;
            }
            var bottom = row - empty;
            var from = Enumerable.Range(0, w).First(x => Enumerable.Range(top, bottom - top).Any(y => Inked(x, y)));
            var to = Enumerable.Range(0, w).Last(x => Enumerable.Range(top, bottom - top).Any(y => Inked(x, y)));
            lines.Add((from * scale, (to + 1) * scale));
        }
        return lines;
    }
}
