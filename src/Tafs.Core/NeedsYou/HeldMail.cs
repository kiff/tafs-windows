using System.Globalization;
using System.Text.Json;
using Tafs.Core.Files;
using Tafs.Core.Words;

namespace Tafs.Core.NeedsYou;

/// <summary>A file on a held mail send: the taf's own label for it, the file the mail app actually attaches (<c>s3key</c>), its size.</summary>
public sealed record HeldMailFile(string Name, string File, long? Size);

/// <summary>
/// A held mail send as it will leave, as the iPad's <c>HeldMail</c> (kiff/tafs docs/approvals.md, the held mail card): KIFF's
/// <c>mail</c> on the held call, read from the call's own arguments. Every field is drawn as sent: the app works nothing out,
/// and an address, subject or body never reads as checked beyond what KIFF says.
/// </summary>
public sealed record HeldMail(
    IReadOnlyList<string> To, IReadOnlyList<string> Cc, IReadOnlyList<string> Bcc, string? From, string? Subject, string Body,
    bool Html, IReadOnlyList<HeldMailFile> Attachments, bool Reply, bool Draft, bool Signature)
{
    /// <summary>
    /// The hold's <c>mail</c>, read whole or not at all, as the iPad's <c>MailBlock</c>: none when it isn't sent, or doesn't read
    /// (<see cref="KiffHeld.MailReads"/>), never the hold. Each address, From and each file's two lines without direction marks
    /// (<see cref="KiffHeld.Visible"/>) and trimmed; the subject on one line, its breaks as spaces; the body with its breaks.
    /// </summary>
    public static HeldMail? Of(JsonElement hold)
    {
        if (hold.ValueKind != JsonValueKind.Object || !hold.TryGetProperty("mail", out var m) || !KiffHeld.MailReads(m)) return null;
        static string Shown(string s) => KiffHeld.Visible(s).Trim();
        string? Text(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool Flag(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        IReadOnlyList<string> List(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(a => Shown(a.GetString()!)).ToList() : [];
        var files = m.TryGetProperty("attachments", out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(f => new HeldMailFile(Shown(f.GetProperty("name").GetString()!), Shown(f.GetProperty("s3key").GetString()!), Size(f))).ToList()
            : [];
        return new(List("to"), List("cc"), List("bcc"), Text("from") is { } from ? Shown(from) : null,
            Text("subject") is { } subject ? Shown(subject.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ')) : null,
            VisibleLines(Text("body")!), Text("format") == "html", files, Flag("reply"), Flag("draft"), Flag("signature"));
    }

    /// <summary>A file's size as KIFF writes it, digits in a string or a number; none when it isn't sent.</summary>
    static long? Size(JsonElement f) =>
        !f.TryGetProperty("size", out var s) ? null
        : s.ValueKind == JsonValueKind.Number ? s.GetInt64()
        : s.ValueKind == JsonValueKind.String ? long.Parse(s.GetString()!, NumberStyles.None, CultureInfo.InvariantCulture)
        : null;

    /// <summary>
    /// <see cref="KiffHeld.Visible"/>, keeping the text's line breaks, as the iPad's <c>visibleLines</c>: "\r\n" and "\r" are one
    /// break, and every other control character still becomes a space.
    /// </summary>
    public static string VisibleLines(string text) =>
        string.Join('\n', text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(KiffHeld.Visible));

    /// <summary>To, and Cc, Bcc and From when sent, then the subject: each its label and its value whole, with its automation id.</summary>
    public IReadOnlyList<(string Label, string Value, string Id)> Fields(WordBook w)
    {
        var fields = new List<(string, string, string)> { (w.Get("needs_you.mail.to"), string.Join(", ", To), "to") };
        if (Cc.Count > 0) fields.Add((w.Get("needs_you.mail.cc"), string.Join(", ", Cc), "cc"));
        if (Bcc.Count > 0) fields.Add((w.Get("needs_you.mail.bcc"), string.Join(", ", Bcc), "bcc"));
        if (From is { } from) fields.Add((w.Get("needs_you.mail.from"), from, "from"));
        if (Subject is { } subject) fields.Add((w.Get("needs_you.mail.subject"), subject, "subject"));
        return fields;
    }

    /// <summary>What the call does besides send, in the card's words, when KIFF says so.</summary>
    public IReadOnlyList<string> Flags(WordBook w) =>
        new[] { Reply ? "needs_you.mail.reply" : null, Draft ? "needs_you.mail.draft" : null, Signature ? "needs_you.mail.signature" : null }
            .OfType<string>().Select(k => w.Get(k)).ToList();

    /// <summary>
    /// A file's two lines: the taf's own label ("Attached by the taf: agenda.pdf"), then the file it sends, whole, with its size
    /// in the person's language after it ("File it sends: uploads/agenda.pdf · 2 kB"). Never drawn as a checked file.
    /// </summary>
    public static (string Label, string Sends) FileLines(WordBook w, HeldMailFile file)
    {
        var sends = w.Get("needs_you.mail.attached_file", ("file", file.File));
        return (w.Get("needs_you.mail.attached_by_taf", ("name", file.Name)),
            file.Size is { } size ? sends + " · " + FileSizes.Words(w.Language, size) : sends);
    }
}
