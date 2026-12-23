using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>How large an opened photo is drawn: whole in the window, at its own size, or twice that.</summary>
public enum PhotoZoom { Fit, Actual, Double }

/// <summary>A photo of a conversation, and when its message was sent.</summary>
public sealed record SentPhoto(ChatFile File, DateTimeOffset At);

/// <summary>
/// The photos of a chat, drawn as pictures and opened large: which files are photos, the conversation's photos in order for the
/// arrows, and the line under an opened one. Any other file stays its icon and name.
/// </summary>
public static class ChatPhotos
{
    /// <summary>A file drawn as a picture: an image tafs keeps, under a name this PC may open (<see cref="Attachments.OpenableName"/>).</summary>
    public static bool IsPhoto(ChatFile file) =>
        file.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && Attachments.OpenableName(file) is not null;

    /// <summary>Every photo of the conversation, in the order the chat shows them.</summary>
    public static IReadOnlyList<SentPhoto> Of(IEnumerable<ChatMessage> messages) =>
        [.. messages.SelectMany(m => (m.Files ?? []).Where(IsPhoto).Select(f => new SentPhoto(f, m.At)))];

    /// <summary>The photo before (-1) or after (1) this one; none at either end, or when it's no longer in the conversation.</summary>
    public static SentPhoto? Beside(IReadOnlyList<SentPhoto> photos, string id, int step)
    {
        for (var i = 0; i < photos.Count; i++)
            if (photos[i].File.Id == id) return i + step >= 0 && i + step < photos.Count ? photos[i + step] : null;
        return null;
    }

    /// <summary>Two across when a message has several, one alone at its own modest width.</summary>
    public static int Across(int photos) => photos > 1 ? 2 : 1;

    /// <summary>
    /// Under an opened photo, when it was sent: the time alone when it's today where the person is, else with its day, as a time
    /// to answer by does (<see cref="ChatTime.Deadline"/>), so another day's never reads as today's.
    /// </summary>
    public static string SentLine(WordBook w, DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone, bool twentyFour)
    {
        var (day, today) = (TimeZoneInfo.ConvertTime(at, zone).Date, TimeZoneInfo.ConvertTime(now, zone).Date);
        var time = ChatTime.Time(at, zone, w, twentyFour);
        if (day == today) return w.Get("attachment.sent_at", ("time", time));
        var culture = Locale.Culture(w.Language);
        return w.Get("attachment.sent_on", ("date", day.ToString(ChatTime.DayPattern(culture, withYear: day.Year != today.Year), culture)), ("time", time));
    }
}

/// <summary>What was used last, up to a total weight: past it, what was used longest ago goes first.</summary>
public sealed class Recent<TKey, TValue>(long most, Func<TValue, long> weigh) where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> held = [];
    readonly LinkedList<(TKey Key, TValue Value)> order = new();
    long weight;

    public bool TryGet(TKey key, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out TValue value)
    {
        value = default;
        if (!held.TryGetValue(key, out var node)) return false;
        order.Remove(node);
        order.AddLast(node);
        value = node.Value.Value;
        return true;
    }

    public void Keep(TKey key, TValue value)
    {
        if (held.Remove(key, out var before)) Drop(before);
        held[key] = order.AddLast((key, value));
        weight += weigh(value);
        // The newest always stays, however large it is alone.
        while (weight > most && order.Count > 1)
        {
            held.Remove(order.First!.Value.Key);
            Drop(order.First);
        }
    }

    public void Clear()
    {
        held.Clear();
        order.Clear();
        weight = 0;
    }

    void Drop(LinkedListNode<(TKey Key, TValue Value)> node)
    {
        weight -= weigh(node.Value.Value);
        order.Remove(node);
    }
}

/// <summary>
/// The bytes of a chat's photos, at most two read at a time, the latest kept up to <see cref="Most"/>. One that couldn't be read
/// is read again when a person asks for it, or a minute later when it's drawn again, never at each draw. What a session read is
/// gone with it (<see cref="Clear"/>).
/// </summary>
public sealed class PhotoShelf(Func<DateTimeOffset>? clock = null, long most = PhotoShelf.Most)
{
    const int AtOnce = 2;
    public const long Most = 48 * 1024 * 1024;
    static readonly TimeSpan Again = TimeSpan.FromMinutes(1);

    readonly Func<DateTimeOffset> now = clock ?? (() => DateTimeOffset.UtcNow);
    readonly SemaphoreSlim turns = new(AtOnce);
    readonly Recent<(string Taf, string File), byte[]> kept = new(most, b => b.Length);
    readonly Dictionary<(string Taf, string File), Task<(byte[]? Bytes, string? Why)>> reading = [];
    readonly Dictionary<(string Taf, string File), (string? Why, DateTimeOffset At)> failed = [];
    int session;

    /// <param name="asked">A person asked for it (a click, Share, Download): one that failed is read again at once.</param>
    public async Task<(byte[]? Bytes, string? Why)> GetAsync(string taf, ChatFile file, Func<Task<(byte[]? Bytes, string? Why)>> read, bool asked)
    {
        var key = (taf, file.Id);
        if (kept.TryGet(key, out var bytes)) return (bytes, null);
        if (reading.TryGetValue(key, out var under)) return await under;
        if (!asked && failed.TryGetValue(key, out var no) && now() - no.At < Again) return (null, no.Why);
        var of = session;
        var task = ReadAsync(read, of);
        reading[key] = task;
        try
        {
            var came = await task;
            if (of != session) return (null, null);
            if (came.Bytes is { } got) { kept.Keep(key, got); failed.Remove(key); }
            else failed[key] = (came.Why, now());
            return came;
        }
        finally { if (of == session) reading.Remove(key); }
    }

    async Task<(byte[]? Bytes, string? Why)> ReadAsync(Func<Task<(byte[]? Bytes, string? Why)>> read, int of)
    {
        await turns.WaitAsync();
        try
        {
            if (of != session) return (null, null);
            var came = await read();
            // Another session began meanwhile: what this one read is never handed over.
            return of == session ? came : (null, null);
        }
        finally { turns.Release(); }
    }

    /// <summary>Another session: nothing the last one read stays.</summary>
    public void Clear()
    {
        session++;
        kept.Clear();
        reading.Clear();
        failed.Clear();
    }
}
