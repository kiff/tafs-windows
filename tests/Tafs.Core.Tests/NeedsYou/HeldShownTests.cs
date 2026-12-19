using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// A hold is approved only as it's shown: every row of tafs's shared held-shown table (<c>vectors/held-shown.json</c>), the
/// one the Mac, the iPhone and Android read, comes out here as it says. KIFF's words on one line in the list and with their
/// breaks on the card, else the outcome's shared words, and Approve once only where KIFF allows it and everything was read.
/// </summary>
[Part("approvals")]
public class HeldShownTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Fact]
    public void Every_row_of_the_shared_held_shown_table_draws_as_it_says()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "held-shown.json")));
        var rows = doc.RootElement.GetProperty("rows").EnumerateArray().ToList();
        Assert.True(rows.Count >= 13, "the table holds every row");
        foreach (var row in rows)
        {
            var id = row.GetProperty("id").GetString()!;
            var read = KiffHeld.ReadEach(JsonDocument.Parse("{\"exceptions\":[" + Served(row.GetProperty("hold")) + "]}").RootElement)!;
            Assert.True(read.Unread == 0 && read.Holds.Count == 1, $"{id}: the hold reads");
            var hold = read.Holds[0];
            var call = KiffHeld.ToHeldCall(En, hold, "Acme", 0);
            var expect = row.GetProperty("expect");
            string? Text(string name) => expect.TryGetProperty(name, out var v) ? v.GetString() : null;
            // The card's lines record, as Needs you draws the card.
            var card = NeedsYouScreen.Card(En, call, DateTimeOffset.Parse("2026-10-30T22:51:00Z"));
            if (Text("reason") is { } reason)
            {
                Assert.True(reason == call.Reason, $"{id}: one line [{call.Reason}]");
                var line = NeedsYouScreen.SidebarRow(En, call, TimeZoneInfo.Utc, DateTimeOffset.Parse("2026-10-30T22:51:00Z")).Line;
                Assert.True(line.StartsWith(reason + " "), $"{id}: the list row [{line}]");
            }
            if ((Text("reason_lines") ?? Text("reason")) is { } lines)
                Assert.True(lines == card.Reason, $"{id}: the card [{card.Reason}]");
            if (Text("outcome") is { } outcome)
            {
                // No words of KIFF's to draw: the outcome's shared words, "Outside the Card" for none.
                Assert.True(hold.ReasonText is null, $"{id}: no reason of KIFF's read");
                Assert.Equal(outcome, KiffHeld.ReasonBreach(hold)?.Outcome ?? "");
                var words = KiffHeld.OutcomeText(En, outcome.Length == 0 ? null : outcome);
                Assert.True(words == call.Reason && words == card.Reason, $"{id}: drawn in the shared words");
            }
            Assert.True(expect.GetProperty("approve_once").GetBoolean() == call.ApprovableOnce, $"{id}: approve once");
        }
    }

    /// <summary>
    /// The row's hold as KIFF's list serves it: KIFF always sends what the hold is on (<c>entity_id</c>) and its state
    /// (<c>status</c>), which this PC reads as required, so a row that leaves them out gets them; nothing the row says changes.
    /// </summary>
    static string Served(JsonElement hold)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(hold.GetRawText())!.AsObject();
        if (!node.ContainsKey("entity_id")) node["entity_id"] = "call_1";
        if (!node.ContainsKey("status")) node["status"] = "held";
        return node.ToJsonString();
    }
}
