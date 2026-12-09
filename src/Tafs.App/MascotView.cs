using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Tafs.Core.Voice;
using Windows.UI;

namespace Tafs.App;

/// <summary>
/// The mascot in a taf's state, as <c>simple</c> moves it: its cut-out still for the state, floating and breathing, with
/// Calling's rings, Working's dots, Needs you's glow or Success's one bounce (<see cref="MascotMotion"/>, every number from
/// the shared timing file). It moves only while it's on screen and Windows animates (Settings › Accessibility › Visual
/// effects); otherwise it's the still. A screen reader skips the picture: whatever holds it (the Talk button) says what it is.
/// </summary>
public sealed class MascotView : Grid
{
    /// <summary>
    /// Screenshots (<c>--page</c>) draw every mascot at this moment of its state, with no ticking, so a picture is the same on
    /// every run: the float's top unless <c>TAFS_MASCOT_AT_MS</c> says another.
    /// </summary>
    public static double? FrozenAtMs { get; set; }

    readonly double drawn;
    readonly Image still = new() { Stretch = Stretch.Uniform };
    readonly CompositeTransform move = new();
    readonly Ellipse glow = new() { IsHitTestVisible = false };
    readonly Ellipse[] rings;
    /// <summary>Behind the still: the glow and the rings, on a canvas, which never clips what reaches past the frame.</summary>
    readonly Canvas behind = new() { IsHitTestVisible = false };
    /// <summary>In front of it: the dots.</summary>
    readonly Canvas dots = new() { IsHitTestVisible = false };
    readonly Stopwatch clock = new();
    MascotState state;
    Motion motion = Motion.Simple;
    /// <summary>Milliseconds the state had played before the clock last started, kept while off screen.</summary>
    double played;
    double ringPeriod = MascotMotion.Timing.RingPeriodMs;
    double ringWanted = MascotMotion.Timing.RingPeriodMs;
    bool ticking;
    /// <summary>Its layer is collapsed, which unloads nothing: unseen all the same.</summary>
    bool hidden;

    /// <summary>On screen: loaded, and its layer shown.</summary>
    bool Seen => IsLoaded && !hidden;

    /// <summary>
    /// The chat's Talk button: Success goes back to Idle after its bounce, and what changed while it was unseen shows its still
    /// (<c>chat_button.while_unseen</c>).
    /// </summary>
    public bool InChat { get; init; }

    /// <summary>What the chat's Talk shows once Success has bounced, or was missed: the taf's state again.</summary>
    public Func<MascotState>? AfterSuccess { get; init; }

    /// <summary>
    /// The mascot with its face drawn <paramref name="drawn"/> points wide in a <paramref name="frame"/>-point square: 46 in
    /// 56 for the Talk button, 200 in 220 on the call.
    /// </summary>
    public MascotView(double drawn, double frame, MascotState state)
    {
        var t = MascotMotion.Timing;
        this.drawn = drawn;
        this.state = state;
        Width = Height = frame;
        IsHitTestVisible = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);

        // Needs you: a soft glow behind it, 1.1 × d across, solid to 0.55 of its radius, then clear at the edge: a gradient,
        // never a blur.
        var amber = Colour(t.GlowColor);
        var transparent = Color.FromArgb(0, amber.R, amber.G, amber.B);
        glow.Width = glow.Height = t.GlowDiameter * drawn;
        glow.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Color = amber, Offset = 0 },
                new GradientStop { Color = amber, Offset = t.GlowSolidTo },
                new GradientStop { Color = transparent, Offset = 1 },
            },
        };
        behind.Width = behind.Height = frame;
        Place(glow);
        behind.Children.Add(glow);
        Children.Add(behind);

        // Calling: rings from 0.9 × d to 1.25 × d across, fading out.
        var cyan = new SolidColorBrush(Colour(t.RingColor));
        rings = Enumerable.Range(0, t.Rings).Select(_ => new Ellipse
        {
            Stroke = cyan,
            StrokeThickness = t.RingStroke(drawn),
            IsHitTestVisible = false,
        }).ToArray();
        foreach (var ring in rings) behind.Children.Add(ring);

        // The still, moved and scaled about its centre.
        still.Width = still.Height = drawn;
        still.HorizontalAlignment = HorizontalAlignment.Center;
        still.VerticalAlignment = VerticalAlignment.Center;
        still.RenderTransformOrigin = new(0.5, 0.5);
        still.RenderTransform = move;
        Children.Add(still);

        // Working: six dots turning round it, on a circle 0.52 × d from its centre.
        var violet = new SolidColorBrush(Colour(t.DotColor));
        var size = t.DotPx(drawn);
        dots.Width = dots.Height = frame;
        for (var k = 0; k < t.Dots; k++)
            dots.Children.Add(new Ellipse { Width = size, Height = size, Fill = violet });
        Children.Add(dots);

        ShowStill();
        Draw();
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) =>
        {
            Stop();
            // Unseen, the chat's button rests: its motion isn't replayed when it's seen again.
            if (InChat) Rest();
        };
    }

    /// <summary>A shape centred on the frame, whatever its size.</summary>
    void Place(FrameworkElement e)
    {
        Canvas.SetLeft(e, (Width - e.Width) / 2);
        Canvas.SetTop(e, (Height - e.Height) / 2);
    }

    static Color Colour(string hex)
    {
        var v = Convert.ToUInt32(hex.TrimStart('#'), 16);
        return Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    static bool AnimationsOn => new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;

    public MascotState State => state;

    /// <summary>A new state: its still, and its motion from the start (Idle floats its settle loops again, Success bounces once).</summary>
    public void Show(MascotState next)
    {
        if (state == next && next != MascotState.Success) return;
        Stop();
        state = next;
        played = 0;
        if (InChat && !Seen) Rest();
        ShowStill();
        Follow();
    }

    /// <summary>Its layer shown or collapsed: unseen, it rests (the chat's button with no motion to replay), and moves again when seen.</summary>
    public void Hide(bool hide)
    {
        if (hidden == hide) return;
        hidden = hide;
        if (!hide)
        {
            Follow();
            return;
        }
        Stop();
        if (InChat) Rest();
    }

    /// <summary>How tafs cloud says to move it (<c>look.mascot_motion</c>).</summary>
    public void SetMotion(Motion served)
    {
        motion = served;
        Follow();
    }

    /// <summary>Calling's voice level, 0 to 1: the rings' period follows it in three steps, changing only when a cycle ends.</summary>
    public void SetVoiceLevel(double level) => ringWanted = MascotMotion.Timing.RingPeriodFor(level);

    /// <summary>The still of the state it would show when seen again, with no motion left to play.</summary>
    void Rest()
    {
        state = state == MascotState.Success ? AfterSuccess?.Invoke() ?? MascotMotion.WhenSeenAgain(state)
            : MascotMotion.WhenSeenAgain(state);
        played = MascotMotion.RestedAt(state);
        ShowStill();
        Draw();
    }

    void ShowStill() => still.Source = new BitmapImage(new Uri($"ms-appx:///Assets/Mascot/{state.Still()}"))
    {
        DecodePixelWidth = (int)Math.Ceiling(drawn * 2),
    };

    double Elapsed => FrozenAtMs ?? played + clock.Elapsed.TotalMilliseconds;

    Motion Shown => FrozenAtMs is null ? motion.Shown(AnimationsOn) : motion.ShownFrozen();

    MascotFrame Now() => MascotMotion.Frame(state, Shown, drawn, Elapsed, ringPeriod);

    /// <summary>Moving while it's on screen, Windows animates and its state hasn't settled; the still otherwise.</summary>
    void Follow()
    {
        var moveNow = Seen && FrozenAtMs is null && !Now().Settled;
        if (moveNow && !ticking)
        {
            clock.Restart();
            CompositionTarget.Rendering += OnRendering;
            ticking = true;
        }
        else if (!moveNow) Stop();
        Draw();
    }

    void Stop()
    {
        if (!ticking) return;
        CompositionTarget.Rendering -= OnRendering;
        ticking = false;
        played += clock.Elapsed.TotalMilliseconds;
        clock.Reset();
    }

    void OnRendering(object? sender, object e)
    {
        // Calling's period changes only as a cycle ends.
        var before = played + clock.Elapsed.TotalMilliseconds;
        Draw();
        var after = played + clock.Elapsed.TotalMilliseconds;
        if (Math.Floor(before / ringPeriod) != Math.Floor(after / ringPeriod)) ringPeriod = ringWanted;
        if (!Now().Settled) return;
        Stop();
        // The chat's Success bounces once, then it shows the taf's state again.
        if (InChat && state == MascotState.Success) Show(AfterSuccess?.Invoke() ?? MascotState.Idle);
    }

    void Draw()
    {
        var f = Now();
        var t = MascotMotion.Timing;
        move.TranslateY = f.Dy;
        move.ScaleX = move.ScaleY = f.Scale;

        glow.Visibility = f.Glow is null ? Visibility.Collapsed : Visibility.Visible;
        glow.Opacity = f.Glow ?? 0;

        for (var i = 0; i < rings.Length; i++)
        {
            var ring = rings[i];
            if (i < f.Rings.Count)
            {
                // Its size, not a scale of it, so the stroke stays max(1, d / 60) as it grows.
                ring.Visibility = Visibility.Visible;
                ring.Opacity = f.Rings[i].Opacity;
                ring.Width = ring.Height = drawn * f.Rings[i].Scale;
                Place(ring);
            }
            else ring.Visibility = Visibility.Collapsed;
        }

        dots.Visibility = f.DotsTurn is null ? Visibility.Collapsed : Visibility.Visible;
        if (f.DotsTurn is { } turn)
        {
            var c = Width / 2;
            var radius = t.DotsRadius * drawn;
            for (var k = 0; k < dots.Children.Count; k++)
            {
                var dot = (Ellipse)dots.Children[k];
                var a = turn + 2 * Math.PI * k / dots.Children.Count;
                Canvas.SetLeft(dot, c + radius * Math.Sin(a) - dot.Width / 2);
                Canvas.SetTop(dot, c - radius * Math.Cos(a) - dot.Height / 2);
            }
        }
    }
}
