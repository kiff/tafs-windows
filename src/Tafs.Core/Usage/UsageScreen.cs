using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>tafs cloud's tone for a line: ok (calm), warning (amber, from 80%) or waiting (red: no new run starts).</summary>
public enum Tone { Ok, Warning, Waiting }

/// <summary>
/// The balance now (GET /v1/usage/balance), in tafs cloud's words: a bar at <see cref="MeterPct"/> where something bounds it.
/// <see cref="Raise"/> is tafs cloud's offer to raise the limit, set only for someone who may raise it.
/// </summary>
public sealed record Balance(Tone State, string Words, int? MeterPct, string? Detail, string? Warning, RaiseOffer? Raise,
    bool CreditsPanel, string? PlanLine, Tone PlanTone, string? HomeLine)
{
    /// <summary>tafs cloud sells packs of credits here (its <c>buy.packs</c>, as the iPad's <c>Buy</c>): where the iPad offers Buy credits.</summary>
    public bool SellsPacks { get; init; }

    /// <summary>tafs cloud sells Solo here (its <c>buy.solo</c>): where the iPad offers the plan.</summary>
    public bool SellsSolo { get; init; }

    /// <summary>
    /// Where to buy on a PC, which has no store: where tafs cloud sells packs or Solo (the iPad's <c>BalancePanel</c> with
    /// <c>buy</c>), "Buy Solo or credits in the tafs app on your phone." (<c>billing.buy_on_phone</c>), and with it, unless the
    /// plan is Team already, "Get Team on kiff.dev" (<c>billing.team_on_web</c>). Nothing where tafs cloud sells nothing:
    /// a Company admin raises the limit instead, and a member asks an admin. Plan &amp; usage says the phone's line only when
    /// KIFF's offering has nothing to draw; else Solo and credits are Choose a plan's Get {plan} on kiff.dev.
    /// </summary>
    public (bool OnPhone, bool TeamOnWeb) WhereToBuy(string? plan) =>
        SellsPacks || SellsSolo ? (true, plan != "team") : (false, false);

    /// <summary>Where Team is bought on the web: kiff.dev's checkout, which signs the person in first.</summary>
    public static readonly Uri TeamCheckout = new("https://kiff.dev/dashboard/checkout");
}

/// <summary>One taf's part of a period. A row with no <see cref="Taf"/> is the tafs removed since.</summary>
public sealed record CreditsTaf(string? Taf, int Credits, int Runs, string Words);

/// <summary>Runs not counted, and each reason (`coach`, `trial`, `failed`) in tafs cloud's words.</summary>
public sealed record NotCounted(int Runs, string Words, IReadOnlyList<(string Why, int Runs, string Words)> Lines);

/// <summary>
/// The credits the tafs used in a period (GET /v1/usage/credits): in all, by taf, Coach's paid use past its fair use
/// (counted, its own row), what wasn't counted and why, and a note. Every line is tafs cloud's words.
/// </summary>
public sealed record Credits(int Total, int Runs, string Words, IReadOnlyList<CreditsTaf> Tafs, string? Coach, NotCounted? NotCounted,
    string? Note);

/// <summary>Plan &amp; usage, as on the iPad (its UsageView): the balance, then the Credits panel. The app adds nothing to tafs cloud's words but their order.</summary>
public static class UsageScreen
{
    /// <summary>
    /// Whether <c>buy</c> offers <paramref name="name"/>, as the iPad's <c>Buy.offered</c>: <c>true</c>, or anything there but
    /// <c>false</c> and <c>null</c> (an offer's object); absent, <c>false</c> or <c>null</c> isn't offered.
    /// </summary>
    static bool Offered(JsonElement buy, string name) =>
        buy.ValueKind == JsonValueKind.Object && buy.TryGetProperty(name, out var v) && v.ValueKind is not (JsonValueKind.False or JsonValueKind.Null);

    public static Tone ToneOf(string? word) => word switch { "warning" => Tone.Warning, "waiting" => Tone.Waiting, _ => Tone.Ok };

    /// <summary>The balance, leniently: a field it can't read is left out, never the read; no words, no balance.</summary>
    public static Balance? ReadBalance(string json)
    {
        var root = JsonDocument.Parse(json).RootElement;
        if (!root.TryGetProperty("balance", out var b) || b.ValueKind != JsonValueKind.Object || Text(b, "words") is not { } words) return null;
        int? pct = b.TryGetProperty("meter_pct", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetInt32(out var n) ? Math.Clamp(n, 0, 100) : null;
        var raise = RaiseOffer.Read(b);
        var panel = !(b.TryGetProperty("credits_panel", out var p) && p.ValueKind == JsonValueKind.False);
        var buy = b.TryGetProperty("buy", out var y) && y.ValueKind == JsonValueKind.Object ? y : default;
        return new Balance(ToneOf(Text(b, "state")), words, pct, Text(b, "detail"), Text(b, "warning"), raise, panel,
            Text(root, "plan_line"), ToneOf(Text(root, "plan_tone")), Text(root, "home_line"))
        { SellsPacks = Offered(buy, "packs"), SellsSolo = Offered(buy, "solo") };
    }

    /// <summary>A period's credits, leniently: a line it can't read is left out, not the read.</summary>
    public static Credits? ReadCredits(string json)
    {
        var root = JsonDocument.Parse(json).RootElement;
        if (Text(root, "words") is not { } words || !root.TryGetProperty("credits", out var c) || c.ValueKind != JsonValueKind.Number || !c.TryGetInt32(out var total)) return null;
        var tafs = Items(root, "tafs").Select(t => Text(t, "words") is { } w ? new CreditsTaf(Text(t, "taf"), Int(t, "credits"), Int(t, "runs"), w) : null)
            .OfType<CreditsTaf>().ToList();
        NotCounted? not = null;
        if (root.TryGetProperty("not_counted", out var nc) && nc.ValueKind == JsonValueKind.Object)
            not = new NotCounted(Int(nc, "runs"), Text(nc, "words") ?? "",
                Items(nc, "lines").Where(l => Text(l, "why") is not null && Text(l, "words") is not null)
                    .Select(l => (Text(l, "why")!, Int(l, "runs"), Text(l, "words")!)).ToList());
        var coach = root.TryGetProperty("coach", out var co) && co.ValueKind == JsonValueKind.Object ? Text(co, "words") : null;
        return new Credits(total, Int(root, "runs"), words, tafs, coach, not, Text(root, "note"));
    }

    static IEnumerable<JsonElement> Items(JsonElement o, string name) =>
        o.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object) : [];

    static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    static int Int(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    /// <summary>The not-counted panel shows when it has its words or a reason.</summary>
    public static bool ShowsNotCounted(Credits c) => c.NotCounted is { } n && (n.Words.Length > 0 || n.Lines.Count > 0);

    /// <summary>The iPad's sample, the same as Android's: Solo, about half the period's credits left.</summary>
    public static Balance SampleBalance(WordBook w) => new(Tone.Ok, w.Get("sample.credits.balance_words"), 48,
        w.Get("sample.credits.balance_detail"), null, null, true, w.Get("sample.credits.plan_line"), Tone.Ok, null);

    /// <summary>The sample's credits, this period or the one before, in its tafs' words as tafs cloud writes them.</summary>
    public static Credits SampleCredits(WordBook w, bool previous = false) => previous
        ? new(2310, 126, w.Get("sample.credits.last_period"),
            [new("sample-support", 1480, 74, w.Get("sample.credits.refunds_last")), new("sample-parcels", 830, 52, w.Get("sample.credits.invoices_last"))],
            null, null, w.Get("sample.credits.note"))
        : new(1240, 69, w.Get("sample.credits.this_period"),
            [new("sample-support", 820, 41, w.Get("sample.credits.refunds_this")), new("sample-parcels", 420, 28, w.Get("sample.credits.invoices_this"))],
            null,
            new NotCounted(9, w.Get("sample.credits.not_counted"),
                [("coach", 6, w.Get("sample.credits.not_counted_coach")), ("trial", 2, w.Get("sample.credits.not_counted_trials")),
                 ("failed", 1, w.Get("sample.credits.not_counted_failed"))]),
            w.Get("sample.credits.note"));
}
