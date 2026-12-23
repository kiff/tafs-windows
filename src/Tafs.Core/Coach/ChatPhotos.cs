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

/// <summary>
/// The bytes of a chat's photos, each read once while this session lasts, at most two at a time. One that couldn't be read is
/// asked again the next time it's drawn, and what a session read is gone with it (<see cref="Clear"/>).
/// </summary>
public sealed class PhotoShelf
{
    const int AtOnce = 2;

    readonly SemaphoreSlim turns = new(AtOnce);
    readonly Dictionary<(string Taf, string File), Task<(byte[]? Bytes, string? Why)>> kept = [];
    int session;

    public Task<(byte[]? Bytes, string? Why)> GetAsync(string taf, ChatFile file, Func<Task<(byte[]? Bytes, string? Why)>> read)
    {
        var key = (taf, file.Id);
        if (kept.TryGetValue(key, out var held) && !(held.IsCompletedSuccessfully && held.Result.Bytes is null) && !held.IsFaulted) return held;
        return kept[key] = ReadAsync(read, session);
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
    }
}
