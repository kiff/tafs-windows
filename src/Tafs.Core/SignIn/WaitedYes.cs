using Tafs.Core.Kiff;

namespace Tafs.Core.SignIn;

/// <summary>
/// What wanted a yes when the guide that adds a phone opened (<see cref="PhoneGuide"/>). Adding one gives this PC a new session, and with
/// it every page is read again, so which card waited is kept here, and its conversation opens once the new session is in use. The card is
/// then read again, and asked of the phone as it is then. Nothing of the yes itself is kept: the phone's person gives it.
/// </summary>
/// <param name="Card">The card that waited, by its <see cref="Coach.ShownCard.Ref"/>; none for what is no card, Coach's tools say.</param>
/// <param name="Conversation">The conversation the card stands in.</param>
public sealed record WaitedYes(string? Card, string Conversation, string Tenant, string Subject)
{
    /// <summary>
    /// How long after the phone was added a card goes on by itself. Read later than that, by a slow list or a chat opened again, it's
    /// asked by its own button: a request never reaches a phone long after anybody pressed anything.
    /// </summary>
    public static readonly TimeSpan GoesOnFor = TimeSpan.FromMinutes(1);

    /// <summary>Whether <paramref name="card"/> is the one that goes on by itself, added at <paramref name="added"/>, still now.</summary>
    public static bool GoesOnNow((string Card, DateTimeOffset Added)? waits, string card, DateTimeOffset now) =>
        waits is { } w && w.Card == card && now - w.Added < GoesOnFor;

    public static WaitedYes In(KeptSession session, string? card, string conversation) => new(card, conversation, session.Tenant, session.Subject);

    /// <summary>
    /// Whether it goes on in this session: the same person's, on the same account. A phone signed in to another one adds this PC there,
    /// and what waited here is neither opened nor asked.
    /// </summary>
    public bool GoesOnIn(KeptSession? now) => now is not null && now.Tenant == Tenant && now.Subject == Subject;
}
