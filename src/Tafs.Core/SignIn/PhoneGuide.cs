using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.SignIn;

/// <summary>
/// The guide for somebody whose device can't take the yes that's wanted: it adds their phone, and what they were approving goes on. Its
/// steps, their order, words and ways out are the shared flow's (<c>contracts/flows/welcome.json</c>, <c>pages.guide</c>), carried in
/// this library: none is written here or in the app. It opens where a yes is wanted and never before.
/// </summary>
public static class PhoneGuide
{
    /// <summary>Who takes the yes: the person's phone, where this PC reads no finger; or this PC, with nothing set up on it yet.</summary>
    public enum Device { PhoneSigns, Here }

    /// <summary>Where a way out leads: the next step, where they were with nothing approved, or on to what they were approving.</summary>
    public const string Next = "next", Back = "back", Approve = "approve";

    /// <summary>A line of a step, by its key, with the app's own words it names (<c>{account}</c>) by theirs.</summary>
    public sealed record Line(string Words, IReadOnlyDictionary<string, string>? With = null)
    {
        public string Said(WordBook w) => w.Get(Words, [.. (With ?? new Dictionary<string, string>()).Select(p => (p.Key, w.Get(p.Value)))]);
    }

    /// <param name="Words">Its words' key; none where nothing is said.</param>
    public sealed record Way(string? Words, string To);

    /// <summary>The code both devices show, named by <paramref name="With"/>'s own words for them.</summary>
    public sealed record Checked(string Words, IReadOnlyList<string> With);

    public sealed record Goes(string Words, string With);

    /// <param name="Go">Its button; none on a step that waits for something to happen (<paramref name="Waits"/>).</param>
    /// <param name="OnlyWhen">A line of <paramref name="Body"/> that one kind of device alone shows.</param>
    public sealed record Step(string Id, string Picture, string Title, IReadOnlyList<string>? Body = null, IReadOnlyList<Line>? List = null,
        Checked? Check = null, string? Back = null, Way? Leave = null, Way? Go = null, Way? Waits = null, Goes? Waited = null,
        IReadOnlyDictionary<string, JsonElement>? OnlyWhen = null)
    {
        /// <summary>Its paragraphs on this device, by their keys.</summary>
        public IReadOnlyList<string> Lines(Device device) =>
            [.. (Body ?? []).Where(key => OnlyWhen?.GetValueOrDefault(key) is not { ValueKind: JsonValueKind.String } only || only.GetString() == Name(device))];
    }

    sealed record ReadJustNow(string LeavesOut);

    sealed record File(string OpenedBy, IReadOnlyDictionary<string, JsonElement> Device, ReadJustNow ReadJustNow, IReadOnlyList<Step> Steps);

    static readonly Lazy<File> Read = new(() =>
    {
        using var stream = typeof(PhoneGuide).Assembly.GetManifestResourceStream("welcome-flow.json")
            ?? throw new InvalidOperationException("the guide wasn't carried: sync shared/ and build again");
        using var file = JsonDocument.Parse(stream);
        return file.RootElement.GetProperty("pages").GetProperty("guide").Deserialize<File>(new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower })!;
    });

    static string Name(Device device) => device == Device.PhoneSigns ? "phone_signs" : "here";

    /// <summary>What opens it, by the flow's name for it.</summary>
    public static string OpenedBy => Read.Value.OpenedBy;

    /// <summary>Every step of the file, whatever the device.</summary>
    public static IReadOnlyList<Step> All => Read.Value.Steps;

    /// <summary>
    /// The steps this device shows, in order. <paramref name="yesReadJustNow"/>: they come from the page about the yes, which said a moment
    /// ago what the first step says, so the guide begins at the next.
    /// </summary>
    public static IReadOnlyList<Step> Steps(Device device, bool yesReadJustNow) =>
        [.. Read.Value.Device[Name(device)].EnumerateArray().Select(id => id.GetString()!)
            .Where(id => !yesReadJustNow || id != Read.Value.ReadJustNow.LeavesOut).Select(id => All.Single(s => s.Id == id))];
}
