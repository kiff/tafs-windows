using System.Text.Json;

namespace Tafs.Core.Words;

/// <summary>
/// The served words between opens: tafs cloud's <c>GET /v1/app/words?lang=</c> answer (<c>{lang, version, lines}</c>, its
/// <c>ETag</c> the version), kept as sent in <c>words-&lt;lang&gt;.json</c> and laid over the built-in lines at the next open
/// (<see cref="WordBook.WithServed"/>), never while the app shows them. A read sends the kept version back as
/// <c>If-None-Match</c>; a 304 keeps the file, and an answer that isn't a pack for the language asked keeps it too.
/// </summary>
public static class ServedWordsCache
{
    /// <summary>One language's served pack: its language, its version, and its lines by key (checked one by one when laid over).</summary>
    public sealed record Pack(string Lang, string Version, JsonElement Lines);

    /// <summary>What an answer did to the kept pack.</summary>
    public enum Outcome { Kept, Unchanged, Refused }

    /// <summary>The most a kept or served pack may weigh; past it, it isn't read or kept.</summary>
    public const int MostBytes = 4 * 1024 * 1024;

    /// <summary>How long a running app waits before it asks again: the first activation asks, then at most once an hour.</summary>
    public static readonly TimeSpan AskEvery = TimeSpan.FromHours(1);

    /// <summary>
    /// Whether to ask tafs cloud now: never asked in this run, or an hour gone since the last ask (a clock set back asks too,
    /// so a wrong clock never stops the asking).
    /// </summary>
    public static bool Due(DateTimeOffset? lastAsked, DateTimeOffset now) =>
        lastAsked is not { } last || now - last >= AskEvery || now < last;

    /// <summary>
    /// The book the app opens with: <paramref name="built"/>, with the pack kept for its language laid over it key by key
    /// (<see cref="WordBook.WithServed"/>, held keys from the build's own <c>held.json</c> in <paramref name="stringsRoot"/>);
    /// the built book as it is when nothing is kept, or what's kept can't be read.
    /// </summary>
    public static WordBook AtOpen(WordBook built, string folder, string stringsRoot)
    {
        // The built lines are the floor: whatever a kept pack holds, the app opens.
        try
        {
            return Load(folder, built.Language) is { } kept ? built.WithServed(kept.Lines, ServedWords.HeldList.Read(stringsRoot), out _) : built;
        }
        catch (Exception) { return built; }
    }

    public static string FileName(string lang) => $"words-{lang}.json";

    public static string RequestPath(string lang) => $"/v1/app/words?lang={Uri.EscapeDataString(lang)}";

    /// <summary>The kept version, quoted as an entity tag; none with nothing kept.</summary>
    public static string? IfNoneMatch(Pack? kept) => kept is null ? null : $"\"{kept.Version}\"";

    /// <summary>
    /// A pack, strictly: an object whose <c>lang</c> is the language asked, whose <c>version</c> is a short visible ASCII
    /// token with no quote or backslash (it goes back in a header), and whose <c>lines</c> is an object. Anything else is none.
    /// </summary>
    public static Pack? Read(JsonElement answer, string lang)
    {
        if (answer.ValueKind != JsonValueKind.Object) return null;
        if (!answer.TryGetProperty("lang", out var l) || ServedWords.Text(l) != lang) return null;
        if (!answer.TryGetProperty("version", out var v) || ServedWords.Text(v) is not { } version || !Token(version)) return null;
        if (!answer.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Object) return null;
        return new Pack(lang, version, lines.Clone());
    }

    static bool Token(string s) => s.Length is > 0 and <= 128 && s.All(c => c is > ' ' and < '\x7f' and not '"' and not '\\');

    /// <summary>The pack kept for <paramref name="lang"/> in <paramref name="folder"/>; none when there's none, or it can't be read.</summary>
    public static Pack? Load(string folder, string lang)
    {
        try
        {
            var file = new FileInfo(Path.Combine(folder, FileName(lang)));
            if (!file.Exists || file.Length > MostBytes) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
            return Read(doc.RootElement, lang);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>
    /// tafs cloud's answer to <see cref="RequestPath"/>: a 304 leaves the kept pack as it is; a 200 that is a pack for
    /// <paramref name="lang"/> replaces it whole (written beside it, then moved over it); anything else leaves it.
    /// </summary>
    public static Outcome Answered(string folder, string lang, int status, byte[] body)
    {
        if (status == 304) return Outcome.Unchanged;
        if (status != 200 || body.Length > MostBytes) return Outcome.Refused;
        try
        {
            using (var doc = JsonDocument.Parse(body))
                if (Read(doc.RootElement, lang) is null) return Outcome.Refused;
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName(lang));
            var temp = path + ".new";
            File.WriteAllBytes(temp, body);
            File.Move(temp, path, overwrite: true);
            return Outcome.Kept;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return Outcome.Refused; }
    }
}
