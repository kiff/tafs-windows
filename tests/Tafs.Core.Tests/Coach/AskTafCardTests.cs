using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Coach handing the person to a taf's own chat with their words ready (<c>ask_taf {taf_id, text}</c>), as Android's
/// <c>AskTafCard</c>: a kind this app knows, so it's never said as a card to answer on another device; read with its taf and the
/// person's words; and the words go in that chat's box ahead of what's typed there, once, with nothing sent.
/// </summary>
[Part("coach")]
public class AskTafCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CoachThread Thread(string card) => CoachThread.Read(JsonDocument.Parse($$"""
        {"messages": [{"at": "2026-12-30T10:00:00Z", "from": "coach", "text": "Your bookings taf does that.", "session": "s1"}],
         "components": [{"at": "2026-12-30T10:00:05Z", "session": "s1", "run": "r1", "component": {{card}}}]}
        """).RootElement)!;

    const string AskTaf = """{"type": "ask_taf", "id": "a1", "taf_id": "taf_bookings", "text": "Move Friday's lesson to Monday."}""";

    [Fact]
    public void It_is_read_with_its_taf_and_the_persons_words()
    {
        var shown = Assert.Single(Thread(AskTaf).Shown);
        Assert.Equal("ask_taf", shown.Card.Kind);
        Assert.Equal("taf_bookings", shown.Card.TafId);
        Assert.Equal("Move Friday's lesson to Monday.", shown.Card.Text);
        Assert.True(shown.Card.Known);
    }

    [Fact]
    public void Unanswered_it_is_never_said_as_a_card_to_answer_on_another_device()
    {
        var thread = Thread(AskTaf);
        var shown = Assert.Single(thread.Shown);
        Assert.Null(OtherDeviceCard.Of(En, thread, shown, TimeZoneInfo.Utc));
        // A kind this app doesn't know still is, so nothing else changed.
        var unknown = Thread("""{"type": "ask_mars", "id": "a2", "text": "x"}""");
        Assert.NotNull(OtherDeviceCard.Of(En, unknown, Assert.Single(unknown.Shown), TimeZoneInfo.Utc));
    }

    [Fact]
    public void Its_words_go_ahead_of_what_is_typed_once_and_nothing_else_moves()
    {
        var boxes = new ChatBoxes();
        var box = boxes.Open(ChatPlace.WithTaf("taf_bookings", trial: false));
        box.Words = "and tell them I'm sorry";
        box.PutAhead("Move Friday's lesson to Monday.");
        Assert.Equal("Move Friday's lesson to Monday.\nand tell them I'm sorry", box.Words);
        // A second tap puts nothing twice.
        box.PutAhead("  Move Friday's lesson to Monday.  ");
        Assert.Equal("Move Friday's lesson to Monday.\nand tell them I'm sorry", box.Words);
        // Into an empty box, the words alone; no words, nothing.
        var other = boxes.Open(ChatPlace.WithTaf("taf_other", trial: false));
        other.PutAhead("Hello");
        Assert.Equal("Hello", other.Words);
        other.PutAhead("   ");
        Assert.Equal("Hello", other.Words);
        // Nothing waits or is queued: the person sends them.
        Assert.Empty(box.Waiting);
        Assert.Null(box.Queued);
    }

    [Fact]
    public void The_words_it_draws_are_in_the_shared_strings()
    {
        Assert.False(string.IsNullOrWhiteSpace(En.Get("record.open_taf_chat")));
        Assert.False(string.IsNullOrWhiteSpace(En.Get("taf.gone")));
    }

    /// <summary>
    /// Attack: the person's words dropped from the card once its taf is gone, which Linux and the Mac keep above "gone"; or an
    /// account with no taf at all never told the taf is gone, read as Home not read yet. The words are drawn first, whatever
    /// became of the taf, and "gone" under them goes by whether Home was read, not by whether its list has anything.
    /// </summary>
    [Fact]
    public void Its_words_stay_when_the_taf_is_gone_and_gone_goes_by_home_being_read()
    {
        var code = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.AskTaf.cs")).Replace("\r\n", "\n");
        var card = code[code.IndexOf("UIElement AskTafCard(", StringComparison.Ordinal)..];
        card = card[..card.IndexOf("\n    }\n", StringComparison.Ordinal)];
        var words = card.IndexOf("panel.Children.Add(said);", StringComparison.Ordinal);
        var gone = card.IndexOf("w.Get(\"taf.gone\")", StringComparison.Ordinal);
        Assert.True(words >= 0 && gone > words, card);
        Assert.Contains("HomeRead?.Invoke() == true", card);
        Assert.DoesNotContain("tafs.Count > 0", card);
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("CoachMode.HomeRead = () => home is not null;", window);
    }

    /// <summary>
    /// Attack: somebody handed into a chat where tafs cloud refuses their message ("isn't shared with you to use"), or kept out
    /// of one that's theirs, because this app worked out who may ask by itself and got it wrong. Who may ask is tafs cloud's
    /// one answer on Home (<c>may_ask</c>), read from the same KIFF answer its check reads; the card draws by it alone, and
    /// none from an older tafs cloud draws no button.
    /// </summary>
    [Fact]
    public void Its_button_goes_by_tafs_clouds_may_ask_alone()
    {
        var home = Tafs.Core.Home.HomeList.Read(En, JsonDocument.Parse("""
            {"tafs":[
              {"id":"t_yes","name":"Bookings","state":"idle","may_ask":true},
              {"id":"t_no","name":"Refunds","state":"idle","may_ask":false},
              {"id":"t_old","name":"Invoices","state":"idle"},
              {"id":"t_odd","name":"Leads","state":"idle","may_ask":"true"}]}
            """).RootElement, TimeZoneInfo.Utc);
        Assert.Equal([true, false, false, false], home.Tafs.Select(t => t.MayAsk));
        var code = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.AskTaf.cs"));
        Assert.Contains("&& listed.MayAsk)", code);
        foreach (var own in new[] { "UsesTaf", "ManagesTaf", "CoachAccess" }) Assert.DoesNotContain(own, code);
        Assert.DoesNotContain("Uses(", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.Core", "Coach", "CoachAccess.cs")));
    }
}
