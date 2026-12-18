using System.Text.Json;

namespace Tafs.Core.Kiff;

/// <summary>
/// This session's approval window as the app keeps it between taps (KIFF's sliding window: it ends after 5 minutes with no
/// use). The window the app read or opened is kept; the person using tafs renews it, at most once in
/// <see cref="ApprovalWindow.RenewEvery"/>, taking KIFF's slid end; the screen locking closes it. <c>post</c> sends
/// <c>POST</c> on a path, device-signed with an empty body, and answers KIFF's status and body (0 when offline).
/// </summary>
public sealed class WindowKeeper(Func<string, Task<(int Status, string Body)>> post)
{
    readonly object gate = new();
    OpenWindow? known;
    DateTimeOffset? lastSent;

    /// <summary>The window kept now, if any.</summary>
    public OpenWindow? Window { get { lock (gate) return known; } }

    /// <summary>A window read or opened: kept when it's open and the device key's. Another (closed, an approval key's) changes nothing.</summary>
    public void Known(OpenWindow? w)
    {
        if (w is not { Open: true, Key: "device" }) return;
        lock (gate)
        {
            if (known?.Id != w.Id) lastSent = null;
            known = w;
        }
    }

    /// <summary>The person used tafs at <paramref name="now"/>: the kept window is renewed when it's due.</summary>
    public async Task UsedAsync(DateTimeOffset now)
    {
        OpenWindow w;
        lock (gate)
        {
            if (!ApprovalWindow.RenewDue(known, lastSent, now)) return;
            w = known!;
            lastSent = now;
        }
        var (status, body) = await post(ApprovalWindow.RenewPath(w.Id));
        lock (gate)
        {
            // Another window kept since: that one stays as it is.
            if (known?.Id != w.Id) return;
            if (status is >= 200 and < 300 && Answered(body) is { } slid && slid.Id == w.Id) known = slid.Open ? slid : null;
            // Gone for this session (another's, closed or ended): forgotten, so nothing more is sent for it.
            else if (status is 404 or 409) known = null;
            // Offline or KIFF unavailable: kept, tried again at the next use past RenewEvery.
        }
    }

    /// <summary>The screen locked: the kept window is closed and forgotten. With none, nothing is sent.</summary>
    public async Task LockedAsync()
    {
        OpenWindow? w;
        lock (gate)
        {
            w = known;
            known = null;
            lastSent = null;
        }
        if (w is not null) await post(ApprovalWindow.ClosePath(w.Id));
    }

    static OpenWindow? Answered(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return ApprovalWindow.Read(doc.RootElement);
        }
        catch (JsonException) { return null; }
    }
}
