using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// A taf's run in planque's hosted browser, as it goes, as the iPhone's <c>RunWatchView</c> and the Mac's <c>RunWatchSheet</c>
/// (Coach step 4b), over the whole window: the page its latest step ended on, refreshed every 1.5 s while the sheet is open,
/// with the step under it in planque's words. View only: nothing here acts on the page. Every password, card and code field and
/// every other site's frame is covered by planque, a page that takes a payment is never shown, and nothing is kept, here or at
/// planque.
/// <list type="bullet">
/// <item>While the window isn't in front (<see cref="InFront"/>), the picture is replaced by a plain panel and nothing is
/// fetched (<see cref="RunWatch.WatchAsync"/>), so a window preview or a glance shows only the cover.</item>
/// <item>The window opening it keeps itself out of screenshots, recordings and screen sharing while it shows
/// (<c>CaptureGuard</c>), as for a secret.</item>
/// </list>
/// </summary>
public sealed partial class RunWatchSheet : UserControl
{
    readonly WordBook w;
    readonly Func<string, Brush> themed;
    readonly Func<CancellationToken, Task<(Uri? Link, string? Why)>> start;
    readonly Func<Uri, CancellationToken, Task<RunWatchFrame>> frame;
    readonly StackPanel body = new() { Spacing = 8 };
    /// <summary>The picture, kept between polls so a new step's replaces the last without a blank in between.</summary>
    readonly Image picture = new() { Stretch = Stretch.Uniform, MaxHeight = 480, HorizontalAlignment = HorizontalAlignment.Center };
    /// <summary>The picture's frame, one for the sheet's life: an element can't move between parents, so the frame is what's re-added.</summary>
    readonly Border framed;
    byte[]? pictured;
    int loading;
    CancellationTokenSource? watching;
    RunWatchPhase phase = new RunWatchPhase.Starting();
    bool inFront = true;

    /// <summary>Done was chosen, or Windows Hello was closed before anything was sent: the window takes the sheet away.</summary>
    public event Action? Closed;

    public RunWatchSheet(WordBook w, Func<string, Brush> themed, Func<CancellationToken, Task<(Uri? Link, string? Why)>> start,
        Func<Uri, CancellationToken, Task<RunWatchFrame>> frame)
    {
        this.w = w;
        this.themed = themed;
        this.start = start;
        this.frame = frame;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(picture, "watch_run.picture");
        framed = new Border { BorderBrush = themed("TafsLine"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = picture };

        var page = new Grid { Background = themed("TafsBackground") };
        var column = new StackPanel { Spacing = 12, MaxWidth = 720, Padding = new Thickness(24, 16, 24, 24), HorizontalAlignment = HorizontalAlignment.Stretch };
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock
        {
            Text = w.Get("watch_run.title"), FontSize = 17, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = themed("TafsInk"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        bar.Children.Add(title);
        var done = new Button { Content = w.Get("common.done"), VerticalAlignment = VerticalAlignment.Center };
        if (Application.Current.Resources.TryGetValue("TafsOutlineButton", out var outline) && outline is Style style) done.Style = style;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(done, "watch_run.done");
        done.Click += (_, _) => Closed?.Invoke();
        Grid.SetColumn(done, 1);
        bar.Children.Add(done);
        column.Children.Add(bar);
        column.Children.Add(body);
        column.Children.Add(new TextBlock { Text = w.Get("watch_run.covered"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = themed("TafsDim") });
        page.Children.Add(new ScrollViewer { Content = column });
        Content = page;
        // Escape closes it, as Done does.
        KeyboardAccelerators.Add(Escape());
        Draw();
    }

    Microsoft.UI.Xaml.Input.KeyboardAccelerator Escape()
    {
        var escape = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
        escape.Invoked += (_, e) => { e.Handled = true; Closed?.Invoke(); };
        return escape;
    }

    /// <summary>Whether the window is in front: behind another app, the picture is covered and nothing is fetched.</summary>
    public bool InFront
    {
        get => inFront;
        set
        {
            if (inFront == value) return;
            inFront = value;
            Draw();
        }
    }

    /// <summary>Asks planque for a link and watches it, ending any watch before (Watch again, Try again).</summary>
    public void Start()
    {
        watching?.Cancel();
        var run = new CancellationTokenSource();
        watching = run;
        _ = WatchAsync(run.Token);
    }

    /// <summary>The watch stops: nothing more is asked of planque.</summary>
    public void Shut()
    {
        watching?.Cancel();
        watching = null;
        picture.Source = null;
        pictured = null;
    }

    async Task WatchAsync(CancellationToken cancel)
    {
        await RunWatch.WatchAsync(w, start, frame, () => inFront, shown =>
        {
            if (cancel.IsCancellationRequested) return;
            phase = shown;
            Draw();
        }, wait => Task.Delay(RunWatch.Every, wait), cancel);
        // Windows Hello closed before anything was sent: the sheet goes, and nothing is said.
        if (!cancel.IsCancellationRequested && phase is RunWatchPhase.Starting) Closed?.Invoke();
    }

    void Draw()
    {
        body.Children.Clear();
        switch (phase)
        {
            case RunWatchPhase.Starting or RunWatchPhase.Watching { Frame: null }:
                body.Children.Add(new ProgressRing { IsActive = true, Width = 32, Height = 32, Margin = new Thickness(0, 80, 0, 80), HorizontalAlignment = HorizontalAlignment.Center });
                break;
            case RunWatchPhase.Watching { Frame: RunWatchFrame.Picture shot }:
                if (!RunWatch.ShowsPicture(inFront))
                {
                    var cover = new Border
                    {
                        MinHeight = 240, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                        Background = themed("TafsPanel"), BorderBrush = themed("TafsLine"),
                    };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(cover, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(cover, "watch_run.covered");
                    body.Children.Add(cover);
                }
                else
                {
                    if (!ReferenceEquals(pictured, shot.Jpeg)) _ = PictureAsync(shot.Jpeg);
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picture, shot.Step);
                    body.Children.Add(framed);
                }
                StepLine(shot.Step, shot.At);
                break;
            case RunWatchPhase.Watching { Frame: RunWatchFrame.Held held }:
                var withheld = Line(w.Get(held.Why == "look_payment" ? "watch_run.payment" : "watch_run.held"), 14, "TafsInk");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(withheld, "watch_run.held");
                body.Children.Add(withheld);
                if (held.Step is { } step) StepLine(step, null);
                break;
            case RunWatchPhase.Watching { Frame: RunWatchFrame.Idle }:
                var idle = Line(w.Get("watch_run.idle"), 14, "TafsSoft");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(idle, "watch_run.idle");
                body.Children.Add(idle);
                break;
            case RunWatchPhase.Ended or RunWatchPhase.Watching { Frame: RunWatchFrame.Ended }:
                body.Children.Add(Line(w.Get("watch_run.ended"), 14, "TafsSoft"));
                body.Children.Add(Again(w.Get("watch_run.again"), "watch_run.again"));
                break;
            case RunWatchPhase.Failed failed:
                body.Children.Add(Line(failed.Why, 14, "TafsNo"));
                body.Children.Add(Again(w.Get("common.try_again"), "watch_run.try_again"));
                break;
        }
    }

    /// <summary>A step's JPEG drawn into the picture; a newer step's, asked meanwhile, wins. One that won't decode draws nothing, and
    /// so does one whose header claims more than a step's picture may be (<see cref="Tafs.Core.Kiff.ChromeShots.Fits"/>): its size
    /// is read first, with no pixels decoded, as the receipt's is.</summary>
    async Task PictureAsync(byte[] jpeg)
    {
        pictured = jpeg;
        var mine = ++loading;
        try
        {
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            await stream.WriteAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(jpeg));
            stream.Seek(0);
            var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            if (!Tafs.Core.Kiff.ChromeShots.Fits(header.PixelWidth, header.PixelHeight)) return;
            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            if (mine == loading && watching is not null) picture.Source = bitmap;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException) { }
    }

    void StepLine(string step, DateTimeOffset? at)
    {
        if (step.Length > 0)
        {
            var said = Line(step, 13, "TafsInk");
            said.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(said, "watch_run.step");
            body.Children.Add(said);
        }
        if (at is { } taken) body.Children.Add(Line(ChatTime.Time(taken, ChatViews.Zone, w, ChatViews.TwentyFour), 12, "TafsDim"));
    }

    TextBlock Line(string text, double size, string brush) =>
        new() { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = themed(brush) };

    Button Again(string label, string id)
    {
        var again = new Button { Content = label };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(again, id);
        again.Click += (_, _) => Start();
        return again;
    }
}
