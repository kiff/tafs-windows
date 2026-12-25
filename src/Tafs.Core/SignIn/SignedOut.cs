namespace Tafs.Core.SignIn;

/// <summary>What the window opens on: the app, or the signed-out window.</summary>
public enum Opening { App, SignedOut }

/// <summary>
/// Signed out, the whole window signs in (the owner's approved mockup, 16 Nov, as the iPad's <c>SignInView</c>), never the app
/// with nothing in it. Never over the sample.
/// </summary>
public static class SignedOut
{
    /// <summary>
    /// At launch: the screen asked for (<c>--page signed-out</c>, for screenshots); else the signed-out
    /// window with no session, unless it's the sample or a screenshot of another screen; else the app.
    /// </summary>
    public static Opening AtLaunch(string? page, bool screenshot, bool sample, bool hasSession) => page switch
    {
        "signed-out" => Opening.SignedOut,
        null when !screenshot && !sample && !hasSession => Opening.SignedOut,
        _ => Opening.App,
    };
}
