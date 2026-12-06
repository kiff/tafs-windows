using System.Text;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.SignIn;

/// <summary>
/// The first-run welcome, kept per person by tafs cloud (kiff/tafs <c>docs/api.md</c>, <c>GET /v1/me/welcome</c>,
/// <c>contracts/welcome.json</c>): "You're connected" and the three cards after it show right after a person's first
/// sign-in, on any device, and never again. Read first, as soon as the session is taken.
/// </summary>
public static class Welcome
{
    /// <summary>tafs cloud's route: <c>GET</c> asks, <c>POST</c> records Let's go.</summary>
    public const string Path = "/v1/me/welcome";

    /// <summary>What <c>POST</c> sends: nothing more than that it was seen.</summary>
    public static byte[] SeenBody => Encoding.UTF8.GetBytes("{}");

    /// <summary>
    /// Whether the welcome shows: only when tafs cloud says <c>show</c> is true. An older tafs cloud (404), a read that
    /// failed, or an answer without <c>show</c> draws none: missing it once is better than showing it again.
    /// </summary>
    public static bool Shows(CloudRead read) =>
        read.Answer is { ValueKind: JsonValueKind.Object } answer
        && answer.TryGetProperty("welcome", out var welcome)
        && welcome.ValueKind == JsonValueKind.Object
        && welcome.TryGetProperty("show", out var show)
        && show.ValueKind == JsonValueKind.True;
}
