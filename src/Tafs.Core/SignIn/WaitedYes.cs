using Tafs.Core.Kiff;

namespace Tafs.Core.SignIn;

/// <summary>
/// What wanted a yes when the guide that adds a phone opened (<see cref="PhoneGuide"/>). Adding one gives this PC a new session, and with
/// it every page is read again, so what waited is kept here and opened once the new session is in use. Nothing of the yes itself is kept:
/// the person sees the card again, as it is then, and presses its own button.
/// </summary>
/// <param name="What">Its own name, as the guide's end says it (<c>guide.goes_on</c>).</param>
/// <param name="Conversation">The conversation its card stands in.</param>
public sealed record WaitedYes(string What, string Conversation, string Tenant, string Subject)
{
    public static WaitedYes In(KeptSession session, string what, string conversation) => new(what, conversation, session.Tenant, session.Subject);

    /// <summary>
    /// Whether it goes on in this session: the same person's, on the same account. A phone signed in to another one adds this PC there,
    /// and what waited here is neither opened nor named.
    /// </summary>
    public bool GoesOnIn(KeptSession? now) => now is not null && now.Tenant == Tenant && now.Subject == Subject;
}
