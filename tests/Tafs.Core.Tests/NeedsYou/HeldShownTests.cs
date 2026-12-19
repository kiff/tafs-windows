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
        foreach (var row in rows) Check(row);
    }

    /// <summary>
    /// The two rows the table takes next (B1g and B2g, written to tafs's table and read here until the pin has them): U+2028
    /// and U+2029 are one break on the card and a space on one line, and words made only of characters that draw nothing
    /// (the iPhone's <c>Handling.hidden</c>: U+00AD, U+180E, U+200B to U+200D, U+2060 to U+2064, U+FEFF, U+206A to U+206F,
    /// U+E0000 to U+E007F), alone or with spaces, direction marks or controls, are no words, so Refuse only. One inside real
    /// words is drawn as sent.
    /// </summary>
    [Fact]
    public void Line_separators_break_the_card_and_invisible_words_are_no_words()
    {
        static string Row(string id, string why, string expect) => $$"""
            {"id":"{{id}}","hold":{"id":"ce_{{id}}","subject":"setup-acme","action":"taf_results","created_at":"2026-10-30T22:50:00Z",
              "can_approve_once":true,"breaches":[{"outcome":"limit_reached","quantity":"count","limit":20,"used":20,"draw":1,"window":"calendar_day"}],
              "reason_text":{{why}}},"expect":{{expect}}}
            """;
        const string none = """{"outcome":"limit_reached","approve_once":false}""";
        foreach (var row in new[]
        {
            Row("b1g", "\"Sends to:\u2028shop A\u2029shop B\"", """{"reason":"Sends to: shop A shop B","reason_lines":"Sends to:\nshop A\nshop B","approve_once":true}"""),
            Row("b2g1", "\"\u200B\"", none),
            Row("b2g2", "\"\u2060 \uFEFF\"", none),
            Row("b2g3", "\"\u200E\u200B\\u0007  \uFEFF\"", none),
            Row("b2g4", "\"Over\u200Bthe limit\"", """{"reason":"Over\u200Bthe limit","approve_once":true}"""),
            // None of the first three: the rest of the set, every range at its ends.
            Row("b2g5", "\"\u00AD\u180E\u200C\u200D \u2061\u2064\u206A\u206F\U000E0000\U000E007F\"", none),
            Row("b2g6", "\"Soft\u00ADware\"", """{"reason":"Soft\u00ADware","approve_once":true}"""),
        })
            Check(JsonDocument.Parse(row).RootElement);
    }

    static void Check(JsonElement row)
    {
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
