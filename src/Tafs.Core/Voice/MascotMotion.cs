using System.Text.Json;

namespace Tafs.Core.Voice;

/// <summary>How the apps move the mascot, as tafs cloud serves it on Home (<c>look.mascot_motion</c>).</summary>
public enum Motion { Simple, Rich, Still }

/// <summary>A taf's state, as the mascot shows it.</summary>
public enum MascotState { Idle, Calling, Working, NeedsYou, Success }

/// <summary>One ring of the Calling pulse: its scale (1 is the drawn face's width across) and opacity.</summary>
public readonly record struct Ring(double Scale, double Opacity);

/// <summary>What to draw at one moment.</summary>
/// <param name="Dy">The still's vertical move in points, up negative.</param>
/// <param name="Scale">The still's scale around its centre.</param>
/// <param name="Rings">Calling's rings, oldest first; empty in every other state.</param>
/// <param name="DotsTurn">Working's dots: the first dot's angle in radians, clockwise from the top; null otherwise.</param>
/// <param name="Glow">Needs you's glow opacity; null otherwise.</param>
/// <param name="Settled">
/// True once the mascot rests on its still and needs no more frames (Idle after its loops, Success after its bounce, or motion
/// off).
/// </param>
public sealed record MascotFrame(double Dy, double Scale, IReadOnlyList<Ring> Rings, double? DotsTurn, double? Glow, bool Settled)
{
    public static readonly MascotFrame Rest = new(0, 1, [], null, null, true);
}

/// <summary>The shared numbers, read once from the file.</summary>
public sealed record MascotTiming(
    double FloatPeriodMs, double IdleSettleLoops, double BreatheScale, double BreathePeriodMs,
    double RingFrom, double RingTo, double RingOpacity, double RingPeriodMs, int Rings, double RingStaggerMs, string RingColor,
    double RingStrokeDivisor, double RingMinStroke,
    int Dots, double DotsTurnMs, double DotsRadius, double DotPxAt220, string DotColor,
    double GlowFrom, double GlowTo, double GlowPeriodMs, string GlowColor, double GlowDiameter, double GlowSolidTo,
    double BouncePxAt220, double BounceMs,
    double ButtonPt, double ButtonFacePt, double CallFramePt, double CallDrawnPt)
{
    /// <summary>
    /// The float's height for a face drawn <paramref name="d"/> wide (the file's <c>px_rule</c>): 3 at the button's 46, 8 at
    /// the call's 200, linear between, in proportion below 46 and above 200.
    /// </summary>
    public double FloatPx(double d) =>
        d < ButtonFacePt ? 3 * d / ButtonFacePt
        : d > CallDrawnPt ? 8 * d / CallDrawnPt
        : 3 + (d - ButtonFacePt) * 5 / (CallDrawnPt - ButtonFacePt);

    /// <summary>The bounce's height: the file's 14 at the call's drawn 200, in proportion.</summary>
    public double BouncePx(double d) => BouncePxAt220 * d / CallDrawnPt;

    /// <summary>A dot's size: 6 at the call's drawn 200, in proportion, never under 2.</summary>
    public double DotPx(double d) => Math.Max(DotPxAt220 * d / CallDrawnPt, 2);

    /// <summary>A ring's stroke: max(1, d / 60).</summary>
    public double RingStroke(double d) => Math.Max(d / RingStrokeDivisor, RingMinStroke);

    /// <summary>
    /// The ring's period for a voice level from 0 (quiet) to 1 (full): 1600, 1250 or 900 ms, never anything between, so it
    /// changes in at most three steps.
    /// </summary>
    public double RingPeriodFor(double level)
    {
        double[] steps = [RingPeriodMs, 1250, 900];
        return steps[Math.Min((int)Math.Floor(Math.Clamp(level, 0, 1) * 3), 2)];
    }
}

/// <summary>
/// The mascot's <c>simple</c> motion: each state is its cut-out still, moved by the app's own code. Every number is read
/// from tafs's shared <c>vectors/mascot-motion.json</c> at the pin, never typed again, so this app floats, breathes, rings,
/// turns, glows and bounces exactly as the phones, the Mac and Linux do. This is the rules: what a frame looks like at a
/// time. Drawing it is the app's.
/// </summary>
public static class MascotMotion
{
    /// <summary>The served value. Anything unknown, or nothing yet, is simple, so a value added later never breaks this build.</summary>
    public static Motion Of(string? served) => served?.Trim().ToLowerInvariant() switch
    {
        "rich" => Motion.Rich,
        "still" => Motion.Still,
        _ => Motion.Simple,
    };

    /// <summary>
    /// What's drawn: the still when Windows' animations are off (Settings › Accessibility › Visual effects), or when tafs
    /// cloud says still. Rich isn't built in this app, so it moves as simple, its floor.
    /// </summary>
    public static Motion Shown(this Motion motion, bool animationsOn) =>
        !animationsOn || motion == Motion.Still ? Motion.Still : Motion.Simple;

    /// <summary>
    /// What's drawn under a screenshot's frozen clock (<c>TAFS_MASCOT_AT_MS</c>): a mascot that moves is drawn as simple at
    /// that moment, whatever the machine's animation setting, so every shot is the same; one asked to stay still (a taf's
    /// row) stays still, so a shot never shows a frame the app doesn't draw.
    /// </summary>
    public static Motion ShownFrozen(this Motion motion) => motion == Motion.Still ? Motion.Still : Motion.Simple;

    public static readonly MascotState[] All =
        [MascotState.Idle, MascotState.Calling, MascotState.Working, MascotState.NeedsYou, MascotState.Success];

    /// <summary>The state's key in the shared file.</summary>
    public static string Key(this MascotState state) => state switch
    {
        MascotState.Calling => "calling",
        MascotState.Working => "working",
        MascotState.NeedsYou => "needs_you",
        MascotState.Success => "success",
        _ => "idle",
    };

    /// <summary>The still's file name, as the shared file lists it (only Needs you's has a dash).</summary>
    public static string Still(this MascotState state) => state switch
    {
        MascotState.NeedsYou => "needs-you.png",
        _ => state.Key() + ".png",
    };

    /// <summary>The shared file, as carried in the library once shared/ is synced.</summary>
    internal static JsonElement Vector => vector.Value;

    static readonly Lazy<JsonElement> vector = new(() =>
    {
        using var stream = typeof(MascotMotion).Assembly.GetManifestResourceStream("mascot-motion.json")
            ?? throw new InvalidOperationException("mascot-motion.json isn't in the library: build with shared/ synced");
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.Clone();
    });

    static JsonElement At(params string[] path) =>
        path.Aggregate(Vector, (e, k) => e.TryGetProperty(k, out var v) ? v
            : throw new InvalidOperationException($"mascot-motion.json has nothing at {string.Join('.', path)}"));

    static double Num(params string[] path) => At(path).GetDouble();

    static string Text(params string[] path) => At(path).GetString()!;

    /// <summary>The shared timing. The file is part of the build, so a broken one fails the tests, not a run.</summary>
    public static MascotTiming Timing => timing.Value;

    static readonly Lazy<MascotTiming> timing = new(() => new(
        FloatPeriodMs: Num("all", "float", "period_ms"),
        IdleSettleLoops: Num("all", "float", "idle_settle_loops"),
        BreatheScale: Num("all", "breathe", "scale"),
        BreathePeriodMs: Num("all", "breathe", "period_ms"),
        RingFrom: Num("states", "calling", "ring_pulse", "from_scale"),
        RingTo: Num("states", "calling", "ring_pulse", "to_scale"),
        RingOpacity: Num("states", "calling", "ring_pulse", "from_opacity"),
        RingPeriodMs: Num("states", "calling", "ring_pulse", "period_ms"),
        Rings: (int)Num("states", "calling", "ring_pulse", "rings"),
        RingStaggerMs: Num("states", "calling", "ring_pulse", "stagger_ms"),
        RingColor: Text("states", "calling", "ring_pulse", "color"),
        RingStrokeDivisor: Num("states", "calling", "ring_pulse", "stroke_d_divisor"),
        RingMinStroke: Num("states", "calling", "ring_pulse", "min_stroke_pt"),
        Dots: (int)Num("states", "working", "dots", "count"),
        DotsTurnMs: Num("states", "working", "dots", "turn_ms"),
        DotsRadius: Num("states", "working", "dots", "radius_ratio"),
        DotPxAt220: Num("states", "working", "dots", "dot_px_at_220"),
        DotColor: Text("states", "working", "dots", "color"),
        GlowFrom: Num("states", "needs_you", "glow", "from_opacity"),
        GlowTo: Num("states", "needs_you", "glow", "to_opacity"),
        GlowPeriodMs: Num("states", "needs_you", "glow", "period_ms"),
        GlowColor: Text("states", "needs_you", "glow", "color"),
        GlowDiameter: Num("states", "needs_you", "glow", "diameter_of_d"),
        GlowSolidTo: Num("states", "needs_you", "glow", "solid_to_radius"),
        BouncePxAt220: Num("states", "success", "bounce", "px_at_220"),
        BounceMs: Num("states", "success", "bounce", "duration_ms"),
        ButtonPt: Num("sizes", "button_pt"),
        ButtonFacePt: Num("sizes", "button_face_pt"),
        CallFramePt: Num("sizes", "call_frame_pt"),
        CallDrawnPt: Num("sizes", "call_drawn_pt")));

    /// <summary>Ease-in-out over one period: 0 at the ends, 1 in the middle.</summary>
    static double Wave(double t, double period)
    {
        var p = (t % period + period) % period / period;
        return 0.5 - 0.5 * Math.Cos(2 * Math.PI * p);
    }

    /// <summary>CSS's <c>cubic-bezier(x1, y1, x2, y2)</c> at progress <paramref name="x"/> (0 to 1): the curve's y where its x is x.</summary>
    public static double CubicBezier(double x1, double y1, double x2, double y2, double x)
    {
        x = Math.Clamp(x, 0, 1);
        static double Bez(double a, double b, double t)
        {
            var u = 1 - t;
            return 3 * u * u * t * a + 3 * u * t * t * b + t * t * t;
        }
        double lo = 0, hi = 1;
        for (var i = 0; i < 60; i++)
        {
            var mid = (lo + hi) / 2;
            if (Bez(x1, x2, mid) < x) lo = mid;
            else hi = mid;
        }
        return Bez(y1, y2, (lo + hi) / 2);
    }

    /// <summary>
    /// The Success bounce's height as a share of its full height, t ms in: it rises for the first half on
    /// <c>cubic-bezier(.3,1.6,.5,1)</c> (a small overshoot), then falls on <c>cubic-bezier(.42,0,1,1)</c>.
    /// </summary>
    static double Bounce(double t, double total)
    {
        var half = total / 2;
        return t < half ? CubicBezier(0.3, 1.6, 0.5, 1, t / half) : 1 - CubicBezier(0.42, 0, 1, 1, (t - half) / half);
    }

    /// <summary>
    /// The frame for <paramref name="state"/> drawn <paramref name="d"/> points wide, <paramref name="t"/> ms after it was
    /// shown, under <paramref name="motion"/> as shown (<see cref="Shown"/>). <paramref name="ringPeriod"/> is Calling's
    /// current period (<see cref="MascotTiming.RingPeriodFor"/>).
    /// </summary>
    public static MascotFrame Frame(MascotState state, Motion motion, double d, double t, double ringPeriod)
    {
        var tm = Timing;
        if (motion == Motion.Still) return MascotFrame.Rest;
        t = Math.Max(t, 0);
        if (state == MascotState.Idle && t >= tm.IdleSettleLoops * tm.FloatPeriodMs) return MascotFrame.Rest;
        if (state == MascotState.Success)
            return t >= tm.BounceMs ? MascotFrame.Rest
                : MascotFrame.Rest with { Dy = -tm.BouncePx(d) * Bounce(t, tm.BounceMs), Settled = false };
        var dy = -tm.FloatPx(d) * Wave(t, tm.FloatPeriodMs);
        var scale = 1 + (tm.BreatheScale - 1) * Wave(t, tm.BreathePeriodMs);
        var rings = new List<Ring>();
        double? dots = null, glow = null;
        switch (state)
        {
            case MascotState.Calling:
                for (var i = 0; i < tm.Rings; i++)
                {
                    var local = t - i * tm.RingStaggerMs;
                    if (local < 0) continue;
                    var p = local % ringPeriod / ringPeriod;
                    rings.Add(new(tm.RingFrom + (tm.RingTo - tm.RingFrom) * p, tm.RingOpacity * (1 - p)));
                }
                break;
            case MascotState.Working:
                dots = 2 * Math.PI * (t % tm.DotsTurnMs) / tm.DotsTurnMs;
                break;
            case MascotState.NeedsYou:
                glow = tm.GlowFrom + (tm.GlowTo - tm.GlowFrom) * Wave(t, tm.GlowPeriodMs);
                break;
        }
        return new(dy, scale, rings, dots, glow, false);
    }

    /// <summary>
    /// How long a state has played once it rests with no motion left: Idle after its settle loops, Success after its bounce;
    /// Calling, Working and Needs you move for as long as they last, so they start over.
    /// </summary>
    public static double RestedAt(MascotState state) => state switch
    {
        MascotState.Idle => Timing.IdleSettleLoops * Timing.FloatPeriodMs,
        MascotState.Success => Timing.BounceMs,
        _ => 0,
    };

    /// <summary>
    /// The state the chat's Talk button shows when it comes back into view after <paramref name="missed"/>, the state that
    /// changed while it was unseen: missed motion isn't replayed, and a missed Success shows Idle (the file's
    /// <c>chat_button.while_unseen</c>).
    /// </summary>
    public static MascotState WhenSeenAgain(MascotState missed) => missed == MascotState.Success ? MascotState.Idle : missed;

    /// <summary>
    /// The face on the chat's Talk button: the Calling mascot, the one the call shows, whatever the taf's state. A result arriving still bounces it once as Success, then
    /// it shows Calling again. The taf's state stays on its row (<see cref="TalkFace"/>).
    /// </summary>
    public const MascotState TalkButtonFace = MascotState.Calling;

    /// <summary>
    /// Talk's face for a taf in <paramref name="state"/>, as tafs cloud names it (the head's key), and only that: Working
    /// while it runs, Needs you while it waits, else Idle, as the phones draw it. Success is apart: <see cref="ResultArrived"/>.
    /// </summary>
    public static MascotState TalkFace(string? state) =>
        state == "waiting" ? MascotState.NeedsYou
        : state == "working" ? MascotState.Working
        : MascotState.Idle;

    /// <summary>
    /// Whether a result just arrived in the chat (the mascot's Success, <c>chat_button.success</c>): a run the chat showed
    /// working or waiting (<paramref name="before"/>, by id) is now done with something to show. A run first seen already done
    /// isn't one: nothing says it arrived while the chat was open. The same rule as the phones', so it reads the same everywhere.
    /// </summary>
    public static bool ResultArrived(IReadOnlyDictionary<string, Taf.ResultState> before, IEnumerable<Taf.RunResult> now) =>
        now.Any(r => r.State == Taf.ResultState.Done && (r.Result is not null || !string.IsNullOrWhiteSpace(r.Answer))
            && before.TryGetValue(r.Id, out var was) && was is Taf.ResultState.Working or Taf.ResultState.Waiting);
}
