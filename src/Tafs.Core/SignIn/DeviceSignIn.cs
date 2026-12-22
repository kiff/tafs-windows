using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.Pairing;

namespace Tafs.Core.SignIn;

/// <summary>The session KIFF hands over once a sign-in is complete. Its token is never printed.</summary>
/// <param name="Mode">From approval_mode: unknown or missing is View.</param>
public sealed record SignedInSession(string AccessToken, string Tenant, string Subject, TimeSpan ExpiresIn,
    ApprovalMode Mode = ApprovalMode.View)
{
    public override string ToString() => $"SignedInSession {{ Tenant = {Tenant}, AccessToken = (hidden) }}";
}

public enum SignInStatus { SignedIn, Failed }

public sealed record SignInResult(SignInStatus Status, SignedInSession? Session = null, string? Detail = null);

/// <summary>
/// What a sign-in from this computer sends and reads, whichever way it goes: KIFF's address, how this PC names its key, and
/// the session's answer. The ways themselves are <see cref="AppSignIn"/> (KIFF's page in the browser) and
/// <see cref="PairingClaim"/> (the phone); each carries the terms version the person ticked. Transport is the caller's;
/// nothing here touches the network.
/// </summary>
public static class DeviceSignIn
{
    /// <summary>KIFF's API (the contract's §1).</summary>
    public static readonly Uri Api = new("https://api.kiff.dev");

    /// <summary>
    /// This PC's keys and name, as a sign-in sends them. Keys are standard base64 of SPKI DER. With no approval key the computer asks for a
    /// passkey-only session; a device key outside hardware says so and is passkey-only too.
    /// </summary>
    public static byte[] StartBody(byte[] devicePub, byte[]? approvalPub, string name, bool deviceKeyInSoftware = false)
    {
        // The same rules as the pairing offer: P-256, two different keys, KIFF's name limits.
        var offer = PairingOffer.Create(devicePub, approvalPub, name, DateTimeOffset.UnixEpoch, deviceKeyInSoftware: deviceKeyInSoftware);
        var body = new Dictionary<string, string> { ["public_key"] = Convert.ToBase64String(offer.PublicKeyDer) };
        if (offer.ApprovalPublicKeyDer is not null) body["approval_public_key"] = Convert.ToBase64String(offer.ApprovalPublicKeyDer);
        else body["approval"] = "passkey";
        body["device_name"] = offer.Name;
        body["platform"] = "windows";
        body["kind"] = "other";
        if (offer.DeviceKeyInSoftware) body["key_store"] = "software";
        return JsonSerializer.SerializeToUtf8Bytes(body);
    }

    public static SignInResult ReadToken(int status, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            if (status == 200)
                return new SignInResult(SignInStatus.SignedIn, new SignedInSession(
                    r.GetProperty("access_token").GetString()!,
                    r.GetProperty("tenant").GetString()!,
                    r.GetProperty("subject").GetString()!,
                    TimeSpan.FromSeconds(r.GetProperty("expires_in").GetInt64()),
                    KeptSession.ModeOf(r.TryGetProperty("approval_mode", out var m) ? m.GetString() : null)));

            var error = r.TryGetProperty("error", out var e) ? e.GetString() : null;
            return new SignInResult(SignInStatus.Failed, Detail: $"{status} {error}");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Never echo the body: a 200 holds the token.
            return new SignInResult(SignInStatus.Failed, Detail: $"{status}, an answer this app can't read");
        }
    }
}
