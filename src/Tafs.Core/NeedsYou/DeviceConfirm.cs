namespace Tafs.Core.NeedsYou;

/// <summary>
/// The person's confirmation of an act that this PC's device key signs by itself. That key asks nobody, so the person is asked first:
/// by Windows Hello wherever this PC has it, and always on a session that approves here, whose yes is never less than Hello's. On a
/// session with no passkey, on a PC with no Windows Hello, there's nothing to ask it of: the act's own words are asked in the app.
/// </summary>
public static class DeviceConfirm
{
    public static Task<StepConfirmed> AskAsync(bool approvesHere, HelloReadiness hello, string prompt,
        Func<string, Task<StepConfirmed>> askHello, Func<string, Task<StepConfirmed>> askInWords) =>
        !approvesHere && hello is (HelloReadiness.NotSetUp or HelloReadiness.Unsupported) ? askInWords(prompt) : askHello(prompt);
}
