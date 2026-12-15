using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>
/// KIFF's previews of Setup's read Card for each connection's re-ask, by grant, each with the re-ask's digest it was read for:
/// the Card, drawn by kind on the re-ask's card, or why it wasn't read, said there with Try again as a draft read's reason is.
/// Neither counts once the re-ask is another. A preview that wasn't read isn't read again until Try again
/// (<see cref="ReadAgain"/>). Cleared at sign-out, with the panel's drafts.
/// </summary>
public sealed class SetupReadsPreviews
{
    readonly Dictionary<string, (string Digest, DraftCard Card)> cards = [];
    readonly Dictionary<string, (string Digest, string Why)> why = [];

    /// <summary>Setup's read Card for exactly <paramref name="ask"/> on <paramref name="grant"/>: none for another re-ask's or before KIFF answered.</summary>
    public DraftCard? CardFor(string grant, SetupReadsAsk ask) =>
        cards.TryGetValue(grant, out var c) && c.Digest == ask.Digest ? c.Card : null;

    /// <summary>Why KIFF's preview for exactly <paramref name="ask"/> on <paramref name="grant"/> wasn't read: none for another re-ask's.</summary>
    public string? WhyFor(string grant, SetupReadsAsk ask) =>
        why.TryGetValue(grant, out var w) && w.Digest == ask.Digest ? w.Why : null;

    /// <summary>Whether the preview for <paramref name="ask"/> is to be read: neither read nor refused for that re-ask.</summary>
    public bool Wants(string grant, SetupReadsAsk ask) => CardFor(grant, ask) is null && WhyFor(grant, ask) is null;

    /// <summary>KIFF's answer for the re-ask <paramref name="digest"/>: the Card kept, or why it wasn't read.</summary>
    public void Took(string grant, string digest, (DraftCard? Card, string? Why) read)
    {
        if (read.Card is { } card)
        {
            cards[grant] = (digest, card);
            why.Remove(grant);
        }
        else why[grant] = (digest, read.Why ?? "");
    }

    /// <summary>Try again on the re-ask's card: its reason goes, so the preview is read again.</summary>
    public void ReadAgain(string grant) => why.Remove(grant);

    public void Clear()
    {
        cards.Clear();
        why.Clear();
    }

    /// <summary>
    /// KIFF's answer to <see cref="KiffDrafts.SetupReadsPreviewPath"/> for <paramref name="grant"/>, as a draft read is taken
    /// (<see cref="KiffDrafts.Read(WordBook, Tafs.Core.Taf.CloudRead)"/>): Setup's read Card, or the read's reason when nothing
    /// came, or the plain words for an answer that isn't that Card.
    /// </summary>
    public static (DraftCard? Card, string? Why) Read(WordBook w, Tafs.Core.Taf.CloudRead read, string grant) =>
        read.Answer is { } body && KiffDrafts.SetupReadsCard(body, grant) is { } card
            ? (card, null)
            : (null, read.Answer is null && read.Why is { } reason ? reason : w.Get("kiff.kiff_did_not_answer_expected"));
}
