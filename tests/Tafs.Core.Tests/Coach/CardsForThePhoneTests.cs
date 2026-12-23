using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// The shared table of which of Coach's cards a computer that can't sign hands to the phone (tafs's
/// <c>vectors/cards-for-the-phone.json</c>), row for row, as the Mac and Linux read it: a card asked of the phone on a null row
/// ends there at Decline only, and one not asked on another row is a card nobody can approve.
/// </summary>
[Part("coach")]
public class CardsForThePhoneTests
{
    static JsonElement Rows(string part) => JsonDocument.Parse(
        File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "cards-for-the-phone.json"))).RootElement.GetProperty(part);

    /// <summary>The row's cards, read as this PC's thread reads Coach's chat.</summary>
    static CoachThread Thread(JsonElement row) => CoachThread.Read(JsonDocument.Parse(new JsonObject
    {
        ["messages"] = new JsonArray(new JsonObject { ["at"] = "2026-12-23T09:00:00Z", ["from"] = "owner", ["text"] = "Set it up", ["session"] = "s1" }),
        ["components"] = JsonNode.Parse(row.GetProperty("thread").GetRawText()),
    }.ToJsonString()).RootElement)!;

    /// <summary>planque's request as this PC lists it, its digest checked against its own bytes.</summary>
    static PlanqueGrant? Grant(JsonElement row) => row.GetProperty("grant") is { ValueKind: not JsonValueKind.Null } g
        ? Assert.Single(PlanqueGrants.Read(Encoding.UTF8.GetBytes($$"""{"grants": [{{g.GetRawText()}}]}"""))!) : null;

    static AgentDraft? Draft(JsonElement row) => row.GetProperty("draft") is { ValueKind: not JsonValueKind.Null } d ? KiffDrafts.Read(d) : null;

    /// <summary>
    /// The rows this app doesn't follow yet, each with why. Each must still differ here, so the change that closes one also
    /// takes it off this list.
    /// </summary>
    static readonly Dictionary<string, string> Gaps = new()
    {
        ["N1"] = "a taf with no app: the phones people have draw no Approve for it yet, so it would end at Decline",
    };

    /// <summary>What the phone is asked for on the row's card, as this PC decides it.</summary>
    static string? Asks(JsonElement row, bool ownKey)
    {
        var thread = Thread(row);
        var card = thread.Shown.Single(s => s.Card.Id == row.GetProperty("card").GetString()).Card;
        var (grant, draft) = (Grant(row), Draft(row));
        // A PC with its own key signs every card but a whole job's, as the panel does.
        if (ownKey && !ApprovalCard.WholeJob(card, draft)) return null;
        // Signed already: the card keeps its Approve, which tells tafs cloud and asks no phone.
        return ApprovalCard.PhoneGrantAsk(thread, card, grant, "t_1") is not null ? "connection"
            : ApprovalCard.PhoneCardAsk(thread, card, grant, draft) ? (draft!.Signed ? "told" : "card") : null;
    }

    [Theory]
    [InlineData("cards", false, 32)]
    [InlineData("own_key", true, 3)]
    public void Every_card_of_the_shared_table_is_asked_of_the_phone_as_it_says(string part, bool ownKey, int atLeast)
    {
        var rows = Rows(part).EnumerateArray().ToList();
        Assert.True(rows.Count >= atLeast, $"{part}: {rows.Count} rows");
        var failed = new List<string>();
        var gaps = 0;
        foreach (var row in rows)
        {
            var name = row.GetProperty("name").GetString()!;
            var (asks, want) = (Asks(row, ownKey), row.GetProperty("asks").GetString());
            var gap = Gaps.ContainsKey(name.Split(' ')[0]);
            if (gap) gaps++;
            if (asks == want == gap)
                failed.Add(gap ? $"{name}: this gap is closed, take it off Gaps" : $"{name}: {asks ?? "nothing"} asked, the table says {want ?? "nothing"}");
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
        if (!ownKey) Assert.Equal(Gaps.Count, gaps);
        // The table holds every answer there is, so a rule that always says the same fails.
        foreach (var answer in ownKey ? new[] { "card", null } : ["connection", "card", "told", null])
            Assert.Contains(rows, r => r.GetProperty("asks").GetString() == answer);
    }

    /// <summary>
    /// What a card shows while a part of it isn't here, as the same table says (<c>late</c>): being read, then after a minute or once
    /// its read failed that it couldn't be, and never that this device can't approve.
    /// </summary>
    [Fact]
    public void A_card_with_a_part_missing_shows_what_the_shared_table_says()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "cards-for-the-phone.json")));
        var cards = JsonNode.Parse(file.RootElement.GetProperty("cards").GetRawText())!.AsArray();
        var rows = Rows("late").EnumerateArray().ToList();
        Assert.True(rows.Count >= 18, $"late: {rows.Count} rows");
        var failed = new List<string>();
        foreach (var late in rows)
        {
            var of = cards.Single(r => r!["name"]!.GetValue<string>().StartsWith(late.GetProperty("of").GetString() + " ", StringComparison.Ordinal))!.DeepClone();
            var id = of["card"]!.GetValue<string>();
            var missing = late.GetProperty("missing").GetString();
            if (missing == "mark") of["thread"]!.AsArray().Last(t => t!["component"]!["id"]!.GetValue<string>() == id)!["component"]!.AsObject().Remove("signs");
            else if (missing is not null) of[missing == "draft" ? "draft" : "grant"] = null;
            var row = JsonDocument.Parse(of.ToJsonString()).RootElement;
            var (thread, wasRead) = (Thread(row), !late.GetProperty("failed").GetBoolean());
            var card = thread.Shown.Last(s => s.Card.Id == id).Card;
            var shows = thread.AnswerTo(id) is { Failed: false } || card.Waits is not (null or "owner") ? "nothing"
                : ApprovalCard.Reading(card, Grant(row), Draft(row), !wasRead && missing == "connection", !wasRead && missing == "draft",
                    TimeSpan.FromSeconds(late.GetProperty("since").GetInt32())) switch
                {
                    CardRead.Read => "asks", CardRead.Reading => "reading", _ => "not_read",
                };
            if (shows != late.GetProperty("shows").GetString()) failed.Add($"{late.GetProperty("name").GetString()}: {shows}");
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }

    /// <summary>The held calls of the same table, as Needs you reads them from KIFF: asked where KIFF says so, and only there.</summary>
    [Fact]
    public void Every_held_call_of_the_shared_table_is_asked_of_the_phone_as_it_says()
    {
        var w = WordBook.Load(SharedFiles.Strings, "en");
        var rows = Rows("held").EnumerateArray().ToList();
        Assert.True(rows.Count >= 3, $"held: {rows.Count} rows");
        foreach (var row in rows)
        {
            var name = row.GetProperty("name").GetString()!;
            // KIFF sends every held call with its breaches, none or some; the table's rows leave them out.
            var call = JsonNode.Parse(row.GetProperty("held").GetRawText())!.AsObject();
            call["breaches"] ??= new JsonArray();
            using var list = JsonDocument.Parse(new JsonObject { ["exceptions"] = new JsonArray(call) }.ToJsonString());
            var held = KiffHeld.ToHeldCall(w, Assert.Single(KiffHeld.ReadEach(list.RootElement)!.Holds), "Refunds", 0);
            var asks = HeldAskScreen.Offers(held) ? "held" : null;
            Assert.True(asks == row.GetProperty("asks").GetString(), $"{name}: {asks ?? "nothing"} asked");
        }
        Assert.Contains(rows, r => r.GetProperty("asks").GetString() == "held");
        Assert.Contains(rows, r => r.GetProperty("asks").GetString() is null);
    }

    /// <summary>The cards that are over, and the ones that aren't, as the same table says: folded here on a true row, and only there.</summary>
    [Fact]
    public void A_card_is_history_where_the_shared_table_says_it_is()
    {
        var rows = Rows("history").EnumerateArray().ToList();
        Assert.True(rows.Count >= 9, $"history: {rows.Count} rows");
        var failed = rows.Where(r => ApprovalCard.Replaced(Thread(r), r.GetProperty("card").GetString()!) != r.GetProperty("history").GetBoolean())
            .Select(r => r.GetProperty("name").GetString());
        Assert.Empty(failed);
        Assert.Contains(rows, r => r.GetProperty("history").GetBoolean());
        Assert.Contains(rows, r => !r.GetProperty("history").GetBoolean());
    }
}
