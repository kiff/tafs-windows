using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>
/// How a device goes on with an act that KIFF didn't take for want of a signature: KIFF's <c>go_on</c>, from its one table of acts,
/// so this PC keeps no list of what a phone may be asked for.
/// </summary>
public enum GoOn
{
    /// <summary>
    /// KIFF said none, or a word this app doesn't know: the act didn't go through, and nothing more is offered. Never drawn as done,
    /// nor as a button.
    /// </summary>
    Unsaid,
    /// <summary><c>sign</c>: this device signs it itself.</summary>
    Sign,
    /// <summary><c>ask</c>: its phone is asked.</summary>
    Ask,
    /// <summary><c>add_phone</c>: no phone approves for this PC yet.</summary>
    AddPhone,
    /// <summary><c>not_yet</c>: the tafs app on the phone doesn't draw this one yet, so it's done on the phone.</summary>
    NotYet,
    /// <summary><c>on_phone</c>: no computer asks for it, and it's done on the phone.</summary>
    OnPhone,
}

public static class GoOns
{
    /// <summary>KIFF's <c>go_on</c> beside a refusal. A body that isn't an object, or a word that isn't one of the five, says none.</summary>
    public static GoOn Of(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return Of(doc.RootElement);
        }
        catch (JsonException) { return GoOn.Unsaid; }
    }

    public static GoOn Of(JsonElement refused) => Lenient.Text(refused, "go_on") switch
    {
        "sign" => GoOn.Sign,
        "ask" => GoOn.Ask,
        "add_phone" => GoOn.AddPhone,
        "not_yet" => GoOn.NotYet,
        "on_phone" => GoOn.OnPhone,
        _ => GoOn.Unsaid,
    };
}
