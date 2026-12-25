using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Account;

/// <summary>
/// What this person may do on the account, from KIFF's <c>GET /v1/me</c>. An account that lists no rights has them all, as the iPad
/// reads it; one that wasn't read has none here yet. The two were one value, so a first read that failed showed answers and alerts to
/// somebody whose answers KIFF refuses.
/// </summary>
public sealed record Rights
{
    /// <summary>Nobody has read them this session.</summary>
    public static readonly Rights NotRead = new(false, null);

    /// <summary>The sample's, which has no account to ask: all of them.</summary>
    public static readonly Rights Sample = new(true, null);

    Rights(bool read, IReadOnlyList<string>? listed) => (IsRead, Listed) = (read, listed);

    public bool IsRead { get; }

    /// <summary>The rights as KIFF lists them; none when it lists none, or nothing was read.</summary>
    public IReadOnlyList<string>? Listed { get; }

    /// <summary>The rights in KIFF's answer; null for one that isn't the account's, which says nothing about them.</summary>
    public static Rights? Of(JsonElement? answer) =>
        answer is { } said && CoachAccess.IsAccount(said) ? new(true, CoachAccess.Capabilities(said)) : null;

    /// <summary>Answers held calls, and is told of them (the iPad's <c>mayAnswerHolds</c>).</summary>
    public bool AnswersHolds => May("holds.answer");

    /// <summary>Manages the account's Cards (the iPad's <c>canManageCards</c>).</summary>
    public bool ManagesCards => May("cards.manage");

    /// <summary>
    /// Whether what stops a taf is offered: a halt, or ending a connection. Hidden only from somebody known not to manage Cards: a read
    /// that failed never takes the brake away, and KIFF decides either way.
    /// </summary>
    public bool MayStop => !IsRead || ManagesCards;

    bool May(string right) => IsRead && (Listed?.Contains(right) ?? true);
}
