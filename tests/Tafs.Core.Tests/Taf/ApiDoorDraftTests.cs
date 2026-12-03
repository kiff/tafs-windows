using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>Coach's drafted door (the iPad's DoorDraftCard), read from tafs cloud's pinned draft: drawn from the body it signs.</summary>
[Part("record")]
public class ApiDoorDraftTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static JsonElement Pinned() => ContractFile.Answer(SharedFiles.Contract("doors-api-draft.json"));

    [Fact]
    public void The_pinned_draft_is_drawn_from_its_body()
    {
        var d = ApiDoorDrafts.Read(Pinned())!;
        Assert.Equal(("draft-0123456789abcdef", "Order system", "Check the return and refund it if the Card allows"), (d.Id, d.Name, d.Job));
        Assert.Equal(new[] { "order · string", "reason · damaged | late | wrong_item" }, d.Fields.Select(ApiDoorDrafts.Field));
        Assert.Equal("It gets back one of: refunded, refused, and needs_review, and how many calls were made.", ApiDoorDrafts.OutcomesLine(En, d));
        Assert.False(d.Text);
    }

    [Fact]
    public void What_is_signed_is_the_body_in_its_canonical_form()
    {
        var d = ApiDoorDrafts.Read(Pinned())!;
        var body = Pinned().GetProperty("body").GetRawText();
        Assert.Equal(Tafs.Core.Kiff.Jcs.Canonical(Encoding.UTF8.GetBytes(body)), d.Body);
        var text = Encoding.UTF8.GetString(d.Body);
        Assert.StartsWith("{\"draft\":", text);
        Assert.DoesNotContain(" ", text.Replace("Order system", "").Replace("Check the return and refund it if the Card allows", ""));
    }

    [Theory]
    [InlineData("""{"draft_id":"d1","body":{"kind":"email","draft":{"name":"x","job":"y"}}}""")]
    [InlineData("""{"draft_id":"d1","body":{"kind":"api","draft":{"name":" ","job":"y"}}}""")]
    [InlineData("""{"draft_id":"d1","body":{"kind":"api","draft":{"name":"x"}}}""")]
    [InlineData("""{"body":{"kind":"api","draft":{"name":"x","job":"y"}}}""")]
    public void A_draft_that_is_not_an_api_door_s_or_lacks_its_name_or_job_is_none(string json) =>
        Assert.Null(ApiDoorDrafts.Read(JsonDocument.Parse(json).RootElement));

    /// <summary>
    /// A lone surrogate anywhere in the answer, not only in what the card draws: in <c>kind</c>, the draft's id, a field's type or a
    /// key's name. .NET can't read it as a string, so the draft is none, never an error out of the read.
    /// </summary>
    [Theory]
    [InlineData("/body/kind")]
    [InlineData("/draft_id")]
    [InlineData("/body/draft_id")]
    [InlineData("/body/draft/fields/0/type")]
    [InlineData("key")]
    public void A_lone_surrogate_anywhere_is_none_not_an_error(string where)
    {
        var answer = JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("doors-api-draft.json")).GetRawText())!;
        string text;
        if (where == "key")
        {
            answer["body"]!["draft"]!["@@key@@"] = true;
            text = answer.ToJsonString().Replace("\"@@key@@\"", "\"text\\ud800\"", StringComparison.Ordinal);
        }
        else
        {
            Set(answer, where, JsonValue.Create("@@lone@@"));
            text = answer.ToJsonString().Replace("\"@@lone@@\"", "\"api\\ud800\"", StringComparison.Ordinal);
        }
        using var sent = JsonDocument.Parse(text);
        Assert.Null(ApiDoorDrafts.Read(sent.RootElement));
    }

    [Fact]
    public void The_approval_answers_the_door_and_its_first_key()
    {
        var door = ContractFile.Answer(SharedFiles.Contract("doors-api.json")).GetProperty("doors")[0].GetRawText();
        var added = ApiDoorDrafts.ReadAdded(JsonDocument.Parse(
            "{\"door\":" + door + ",\"key\":{\"id\":\"key_9\",\"key\":\"tafs_live_x\",\"last4\":\"_x\",\"made_at\":\"2026-11-19T10:00:00Z\"}}").RootElement)!;
        Assert.Equal(("door_ord7", "tafs_live_x"), (added.Door.Id, added.Key.Key));
        Assert.Null(ApiDoorDrafts.ReadAdded(JsonDocument.Parse("{\"door\":" + door + "}").RootElement));
    }

    [Fact]
    public void A_used_draft_is_told_apart() =>
        Assert.True(ApiDoorDrafts.Used(new CloudRead(null, "This draft was used", 410, "draft_used")));

    /// <summary>
    /// The shared vector for Coach's drafted door (<c>shared/vectors/door-draft-keys.json</c>), every case: each sets JSON pointers on
    /// the pinned draft, and the card is drawn (and Approve may sign) exactly where the case says <c>ok</c>, always from the body. The
    /// keys and types this PC allows are the vector's.
    /// </summary>
    [Fact]
    public void Every_case_of_the_door_keys_vector_is_drawn_or_refused_as_it_says()
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "door-draft-keys.json")))!;
        foreach (var (kind, keys) in vector["keys"]!.AsObject())
            Assert.Equal(keys!.AsArray().Select(k => (string)k!), ApiDoorDrafts.Keys[kind]);
        Assert.Equal(ApiDoorDrafts.Keys.Count, vector["keys"]!.AsObject().Count);
        Assert.Equal(vector["field_types"]!.AsArray().Select(k => (string)k!), ApiDoorDrafts.FieldTypes);
        // The cases' values are spliced in as their raw JSON text: a lone surrogate (\ud800) can't live in a JsonNode's string, and
        // the case is that it reaches the reader as tafs cloud would send it.
        using var raw = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "door-draft-keys.json")));
        var ran = 0;
        foreach (var c in raw.RootElement.GetProperty("cases").EnumerateArray())
        {
            var name = c.GetProperty("name").GetString()!;
            var answer = JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract(Path.GetFileName((string)vector["contract"]!))).GetRawText())!;
            var spliced = new List<string>();
            foreach (var set in c.GetProperty("set").EnumerateObject())
            {
                Set(answer, set.Name, JsonValue.Create("@@set" + spliced.Count + "@@"));
                spliced.Add(set.Value.GetRawText());
            }
            var text = answer.ToJsonString();
            for (var i = 0; i < spliced.Count; i++) text = text.Replace("\"@@set" + i + "@@\"", spliced[i], StringComparison.Ordinal);
            using var sent = JsonDocument.Parse(text);
            var read = ApiDoorDrafts.Read(sent.RootElement);
            Assert.True(c.GetProperty("ok").GetBoolean() == read is not null, name);
            if (read is not null)
            {
                var body = sent.RootElement.GetProperty("body");
                Assert.Equal(body.GetProperty("draft").GetProperty("name").GetString(), read.Name);
                Assert.Equal(Tafs.Core.Kiff.Jcs.Canonical(Encoding.UTF8.GetBytes(body.GetRawText())), read.Body);
            }
            ran++;
        }
        // 43 cases at the pin: a lost one fails here.
        Assert.True(ran >= 43, $"{ran} cases ran");
    }

    /// <summary>Sets an RFC 6901 pointer; on a list, its length appends, and past it is an error.</summary>
    static void Set(JsonNode doc, string pointer, JsonNode? value)
    {
        var path = pointer.Split('/').Skip(1).Select(t => t.Replace("~1", "/").Replace("~0", "~")).ToArray();
        var at = doc;
        foreach (var t in path[..^1])
            at = (at is JsonArray a ? a[int.Parse(t, System.Globalization.CultureInfo.InvariantCulture)] : at[t]) ?? throw new InvalidOperationException($"no {pointer}");
        if (at is JsonArray list)
        {
            var i = int.Parse(path[^1], System.Globalization.CultureInfo.InvariantCulture);
            if (i == list.Count) list.Add(value);
            else if (i < list.Count) list[i] = value;
            else throw new InvalidOperationException($"no {pointer}");
        }
        else at[path[^1]] = value;
    }
}
