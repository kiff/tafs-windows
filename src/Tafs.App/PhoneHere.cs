namespace Tafs.App;

/// <summary>
/// Started with <c>--no-phone</c>, this PC is as one whose person has no phone added, until one is: KIFF isn't asked, and its answer to such
/// a person is given here (<c>no_phone_to_ask</c>, <c>add_phone</c>). The option sends nothing and approves nothing.
/// </summary>
static class PhoneHere
{
    static bool without = Environment.GetCommandLineArgs().Contains("--no-phone");

    /// <summary>What an ask comes to with no phone; none where KIFF is to be asked.</summary>
    public static Tafs.Core.Kiff.Sent? Refused => without
        ? new(Tafs.Core.Kiff.SentKind.Refused, Refused: Tafs.Core.Kiff.AskRefused.NoPhone, GoOn: Tafs.Core.Kiff.GoOn.AddPhone) : null;

    public static void Added() => without = false;
}
