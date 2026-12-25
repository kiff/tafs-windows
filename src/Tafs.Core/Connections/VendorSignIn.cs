namespace Tafs.Core.Connections;

/// <summary>
/// An app's own sign-in page, open in the browser: the code it comes back with, or the person's no. A closed page tells nobody, so
/// while it's <see cref="Open"/> the card that opened it keeps a way to open it again, and its Decline.
/// </summary>
public sealed class VendorSignIn(Uri page, string grant)
{
    readonly TaskCompletionSource<string?> code = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Uri Page { get; } = page;

    /// <summary>What the person said in the sign-in's place ("declined", "not now"); none while it's waited for, or once it came back.</summary>
    public string? Instead { get; private set; }

    /// <summary>Neither back nor given up.</summary>
    public bool Open => !code.Task.IsCompleted;

    /// <summary>The page came back to tafs with a code: taken only for this grant.</summary>
    public void Came(string forGrant, string? with)
    {
        if (forGrant == grant) code.TrySetResult(with);
    }

    /// <summary>The person's no, which ends the wait. False once the page came back: the connection is being made.</summary>
    public bool End(string answer)
    {
        // As Windows Hello closed: nothing is reported, since a sign-in said to have failed answers the card before the no does.
        if (!code.TrySetException(new OperationCanceledException())) return false;
        Instead = answer;
        return true;
    }

    /// <summary>The code, or none after <paramref name="longest"/>. Throws <see cref="OperationCanceledException"/> on the person's no.</summary>
    public async Task<string?> CodeAsync(TimeSpan longest)
    {
        if (await Task.WhenAny(code.Task, Task.Delay(longest)) != code.Task) code.TrySetResult(null);
        return await code.Task;
    }
}

/// <summary>
/// Which cards have an approval going through. One at a time, until its app's page is open in the browser: from there it holds its
/// own card alone, and the others can be answered.
/// </summary>
public sealed class ApprovalsUnderWay
{
    string? going;
    readonly Dictionary<string, VendorSignIn> pages = [];

    /// <summary>Whether <paramref name="card"/>'s buttons wait: its own approval is under way, or another's is before its page opened.</summary>
    public bool Holds(string card) => going is not null || pages.ContainsKey(card);

    public bool Its(string card) => going == card || pages.ContainsKey(card);

    /// <summary>The card's page, while it's open.</summary>
    public VendorSignIn? Page(string card) => pages.GetValueOrDefault(card) is { Open: true } page ? page : null;

    /// <summary>False while <see cref="Holds"/>: nothing begins.</summary>
    public bool Begin(string card)
    {
        if (Holds(card)) return false;
        going = card;
        return true;
    }

    /// <summary>The app's page opened for the card whose approval is going through; for any other, nothing.</summary>
    public void Opened(string card, VendorSignIn page)
    {
        if (going != card) return;
        going = null;
        pages[card] = page;
    }

    /// <summary>The card's approval is over; what its person said in its place, if anything.</summary>
    public string? Over(string card)
    {
        if (going == card) going = null;
        return pages.Remove(card, out var page) ? page.Instead : null;
    }

    public void Clear()
    {
        going = null;
        pages.Clear();
    }
}
