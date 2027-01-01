using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tafs.Core.SignIn;

/// <summary>
/// The first screens, "First you understand. Then you're asked.": their pages, order, words and where each button leads,
/// read from the shared flow (<c>contracts/flows/welcome.json</c>, <c>pages</c>), carried in this library. No page's words
/// or order are written here or in the app. Which of them show is tafs cloud's to say (<see cref="Welcome"/>).
/// </summary>
public static class FirstPages
{
    /// <summary>
    /// When a page shows: right after a sign-in; as the Card of their first taf is about to be approved; before the first
    /// fingerprint, passkey or key asked for.
    /// </summary>
    public enum When { SignedIn, FirstCard, FirstYes }

    /// <summary>What signs a yes given from this PC: the person's phone, Windows Hello here, or a security key.</summary>
    public enum Signer { Phone, Computer, Key }

    /// <summary>Where a button leads when it isn't to another page: Coach's box, what they were about to approve, or where they were.</summary>
    public const string Coach = "coach", Approve = "approve", Back = "back";

    /// <param name="Words">Its words' key; none where the sheet it goes on to has its own.</param>
    /// <param name="To">A page's id, or <see cref="Coach"/>, <see cref="Approve"/> or <see cref="Back"/>.</param>
    /// <param name="Read">Where it leads instead once the page about the yes is read.</param>
    public sealed record Button(string? Words, string To, string? Read = null)
    {
        public string Leads(bool yesRead) => yesRead && Read is not null ? Read : To;
    }

    /// <summary>A line of the example chat, and who says it: <c>person</c> or <c>coach</c>.</summary>
    public sealed record Said(string From, string Words);

    public sealed record Note(string Title, string Body);

    /// <summary>A page's words, by their keys.</summary>
    public sealed record PageWords(string Title, IReadOnlyList<string> Body, Note? Note = null);

    /// <param name="On">The words by what signs, on the page about the yes alone; <paramref name="Title"/> and <paramref name="Body"/> on the others.</param>
    public sealed record Page(string Id, When When, string Picture, Button Leave, Button Go, Button? Other = null, string? Back = null,
        IReadOnlyList<Said>? Chat = null, string? Title = null, IReadOnlyList<string>? Body = null, IReadOnlyDictionary<Signer, PageWords>? On = null)
    {
        public PageWords Words(Signer signer) => On is not null ? On[signer] : new(Title!, Body ?? []);

        /// <summary>Its buttons, the way out first.</summary>
        public IEnumerable<Button> Buttons => Other is null ? [Leave, Go] : [Leave, Go, Other];
    }

    static readonly Lazy<IReadOnlyList<Page>> Read = new(() =>
    {
        using var stream = typeof(FirstPages).Assembly.GetManifestResourceStream("welcome-flow.json")
            ?? throw new InvalidOperationException("the first pages weren't carried: sync shared/ and build again");
        using var file = JsonDocument.Parse(stream);
        return file.RootElement.GetProperty("pages").GetProperty("order").Deserialize<List<Page>>(new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        })!;
    });

    /// <summary>Every page, in the file's order.</summary>
    public static IReadOnlyList<Page> All => Read.Value;

    /// <summary>The pages of one moment, in order.</summary>
    public static IReadOnlyList<Page> At(When when) => All.Where(p => p.When == when).ToList();

    /// <summary>A page by its id; none for <see cref="Coach"/>, <see cref="Approve"/> and <see cref="Back"/>.</summary>
    public static Page? Of(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>
    /// Where "Looks right" leads on a taf's own Card, when that page shows: for the first taf they approve alone, whatever
    /// they've read before it. None for a later one, whose Card is approved with no page before it.
    /// </summary>
    /// <param name="tafsApproved">How many of their tafs they've approved already, as the app's own list says.</param>
    /// <param name="noCard">A draft KIFF reads with no Card to issue (its <c>no_tools</c>, a taf with no app): no page.</param>
    public static string? CardGoes(int tafsApproved, bool yesRead, bool noCard = false) => Card(tafsApproved, yesRead, noCard) is (true, var to) ? to : null;

    /// <summary>
    /// Whether a taf's own Card gets its page, and where Approve goes (the shared flow's <c>first_card</c>): for a draft with no
    /// Card to issue, no page, and Approve goes straight to the approval, whose own words say it has none.
    /// </summary>
    public static (bool Shows, string? GoesTo) Card(int tafsApproved, bool yesRead, bool noCard = false) =>
        noCard ? (false, Approve)
        : tafsApproved == 0 && At(When.FirstCard).Select(p => p.Go.Leads(yesRead)).FirstOrDefault() is { } to ? (true, to)
        : (false, null);
}
