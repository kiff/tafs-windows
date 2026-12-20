using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Shown = signed from this PC's own preview (<see cref="SignCheck"/>): a draft is signed only as KIFF words those exact bytes
/// for this PC, and every way tafs cloud could send more than KIFF worded signs nothing.
/// </summary>
[Part("coach")]
public class SignCheckTests
{
    const string Body = """{"agent_id":"setup","cards":[{"aggregates":[{"limit":20,"quantity":"count","window":"calendar_day"}],"domain":"gateway","grants":[{"action":"gmail_search"}],"id":"coach-reads","subject":"setup"}],"label":"Coach","openings_digest":"sha256:aa"}""";

    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    static JsonElement Preview(string json = """{"agent_id":"setup","card_title":"Coach","cards":[{"id":"coach-reads","title":"Coach's reads","lines":["Search your mail","20 calls a day"]}],"openings_digest":"sha256:aa"}""") =>
        JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void A_draft_KIFF_words_for_this_PC_is_signed_with_KIFF_s_lines()
    {
        var c = SignCheck.Draft(Bytes(Body), Preview(), "setup");
        Assert.NotNull(c);
        Assert.Equal(Bytes(Body), c!.Body);
        Assert.Equal("Coach", c.CardTitle);
        Assert.Equal(["Search your mail", "20 calls a day"], c.Cards.Single().Lines);
    }

    /// <summary>A title of only characters that draw nothing is none: the step is never headed blank (table B, B2g/B2h).</summary>
    [Fact]
    public void A_title_that_draws_nothing_is_none()
    {
        var json = Preview().GetRawText().Replace("\"card_title\":\"Coach\"", "\"card_title\":\"\\u200B\\u2060\"");
        Assert.Contains("\\u200B", json);
        var c = SignCheck.Draft(Bytes(Body), Preview(json), "setup");
        Assert.NotNull(c); // the draft still reads; only its title is none, and the app shows nothing with none
        Assert.Null(c!.CardTitle);
    }

    [Fact]
    public void KIFF_s_blank_lines_are_dropped_and_its_Cards_drawn_in_the_draft_s_order()
    {
        var c = SignCheck.Draft(Bytes(Body), Preview("""{"agent_id":"setup","cards":[{"id":"coach-reads","lines":[""," Search your mail","  "]}],"openings_digest":"sha256:aa"}"""), "setup");
        Assert.Equal([" Search your mail"], c!.Cards.Single().Lines);
        const string two = """{"agent_id":"setup","cards":[{"id":"a","subject":"setup"},{"id":"b","subject":"setup"}],"openings_digest":"sha256:aa"}""";
        var d = SignCheck.Draft(Bytes(two), Preview("""{"agent_id":"setup","cards":[{"id":"b","lines":["B"]},{"id":"a","lines":["A"]}],"openings_digest":"sha256:aa"}"""), "setup");
        Assert.Equal(["A", "B"], d!.Cards.Select(x => x.Lines.Single()));
    }

    /// <summary>
    /// A draft that replaces the one the card shows is signed only when <c>replaces</c> is exactly <c>{draft, version}</c>, both
    /// non-empty strings, naming the card's own draft at the version it showed; anything else refuses "replaces".
    /// </summary>
    [Fact]
    public void A_replace_is_signed_only_as_the_card_s_own_draft_at_the_version_shown()
    {
        Assert.EndsWith("}", Body);
        Assert.DoesNotContain("\"replaces\"", Body);
        // `replaces` sorts after every other key of a draft, so the body stays its own canonical JSON.
        SignCheck.Out With(string replaces, string? card = "drf_coach", string? version = "v3") =>
            SignCheck.Check(Bytes(Body[..^1] + ",\"replaces\":" + replaces + "}"), Preview(), "setup", card, version);
        const string mine = """{"draft":"drf_coach","version":"v3"}""";
        Assert.Null(With(mine).Why);
        Assert.Equal(["Search your mail", "20 calls a day"], With(mine).Signed!.Cards.Single().Lines);
        Assert.Equal("replaces", With("""{"draft":"drf_other","version":"v3"}""").Why);
        Assert.Equal("replaces", With("""{"draft":"drf_coach","version":"v2"}""").Why);
        Assert.Equal("replaces", With("""{"agent":"x","draft":"drf_coach","version":"v3"}""").Why);
        Assert.Equal("replaces", With("""{"draft":"drf_coach"}""").Why);
        Assert.Equal("replaces", With("""{"draft":"drf_coach","version":3}""").Why);
        Assert.Equal("replaces", With("""["drf_coach","v3"]""").Why);
        Assert.Equal("replaces", With("""{"draft":"","version":""}""", "", "").Why);
        Assert.Equal("replaces", With(mine, null, null).Why);
        Assert.Equal("replaces", With(mine, version: null).Why);
        // Without a replace, the card's draft changes nothing.
        Assert.Null(SignCheck.Check(Bytes(Body), Preview(), "setup", "drf_coach", "v3").Why);
    }

    [Fact]
    public void Coach_with_no_tools_is_signed_with_no_Card()
    {
        Assert.NotNull(SignCheck.Draft(Bytes("""{"agent_id":"setup","no_tools":true}"""), Preview("""{"agent_id":"setup","cards":[]}"""), "setup"));
        Assert.Null(SignCheck.Draft(Bytes("""{"agent_id":"setup"}"""), Preview("""{"agent_id":"setup","cards":[]}"""), "setup"));
    }

    // Each way a body holds more than KIFF worded for it, or other bytes: each signs nothing.
    [Theory]
    [InlineData("a digest tafs cloud put in that differs", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:bb"}""")]
    [InlineData("a digest the preview didn't give", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}]}""")]
    [InlineData("a digest the preview gave and the body lacks", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":"setup"}],"label":"Coach"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"contract_digest":"sha256:cc"}""")]
    [InlineData("an extra Card the preview didn't word", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":"setup"},{"id":"coach-sends","subject":"setup"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card the draft doesn't hold", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]},{"id":"coach-sends","lines":["y"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("another Card worded in its place", Body, """{"agent_id":"setup","cards":[{"id":"coach-sends","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card worded with no lines", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":[]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card worded only with blank lines", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":[""," "]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card worded only by a zero width", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["\u200B"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card worded only by characters that draw nothing", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["\u2060\uFEFF \u00AD\u200E","\uDB40\uDC02"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card worded with a line that isn't words", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x",7]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card KIFF words twice", Body, """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]},{"id":"coach-reads","lines":["y"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a key a draft doesn't carry", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":"setup"}],"notice":"n","openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("lines tafs cloud put in", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":"setup"}],"lines":["x"],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("another agent", """{"agent_id":"nora","cards":[{"id":"coach-reads","subject":"nora"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"nora","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card for another subject", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":"nora"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card with no subject", """{"agent_id":"setup","cards":[{"id":"coach-reads"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card whose subject isn't words", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":7}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a preview for another agent", Body, """{"agent_id":"nora","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a body that isn't its own canonical JSON", """{"label":"Coach","agent_id":"setup","cards":[{"id":"coach-reads","subject":"setup"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a body with spaces", """{"agent_id": "setup","cards":[{"id":"coach-reads","subject":"setup"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a Card id twice", """{"agent_id":"setup","cards":[{"id":"coach-reads","subject":"setup"},{"id":"coach-reads","subject":"setup"}],"openings_digest":"sha256:aa"}""", """{"agent_id":"setup","cards":[{"id":"coach-reads","lines":["x"]},{"id":"coach-reads","lines":["x"]}],"openings_digest":"sha256:aa"}""")]
    [InlineData("a preview that isn't an answer", Body, "[]")]
    [InlineData("a body that isn't JSON", "{", """{"agent_id":"setup","cards":[]}""")]
    public void What_KIFF_didn_t_word_for_these_bytes_signs_nothing(string what, string body, string preview)
    {
        Assert.True(SignCheck.Draft(Bytes(body), Preview(preview), "setup") is null, what);
    }

    [Fact]
    public void A_step_with_no_agent_signs_nothing() => Assert.Null(SignCheck.Draft(Bytes(Body), Preview(), ""));

    [Fact]
    public void A_draft_alone_is_previewed_by_KIFF_and_with_its_batch_by_the_gateway()
    {
        var draft = new StartRequest("draft", "POST", "/v1/me/agent-drafts", false, Bytes(Body), [], null, []);
        var alone = SignCheck.PreviewCall(draft, null)!.Value;
        Assert.Equal((false, SignCheck.DraftPreviewPath, Body), (alone.Gateway, alone.Path, Encoding.UTF8.GetString(alone.Body)));
        var connect = new StartRequest("connect", "POST", "/v1/connections/batch", true, Bytes("""{"connections":[{"name":"coach","url":"https://tafs.test/v1/mcp"}]}"""), [], null, []);
        var (gateway, path, body) = SignCheck.PreviewCall(draft, connect)!.Value;
        Assert.True(gateway);
        Assert.Equal(SignCheck.BatchPreviewPath, path);
        Assert.Equal("""{"connections":[{"name":"coach","url":"https://tafs.test/v1/mcp"}],"draft":""" + Body + "}", Encoding.UTF8.GetString(body));
        Assert.Null(SignCheck.PreviewCall(draft, connect with { Body = Bytes("""{"tools":[]}""") }));
    }

    [Fact]
    public async Task The_step_draws_KIFF_s_words_for_its_own_canonical_bytes_only()
    {
        var step = FirstStart.Read(Tafs.Core.Contracts.ContractFile.Answer(Tafs.Core.Tests.Strings.SharedFiles.Contract("setup-start-draft-alone.json")))!;
        byte[]? asked = null;
        var worded = await SignCheck.StepAsync(step, (d, c) =>
        {
            asked = d.Body;
            var ids = JsonDocument.Parse(d.Body).RootElement.GetProperty("cards").EnumerateArray().Select(x => x.GetProperty("id").GetString());
            var cards = string.Join(",", ids.Select(id => $$"""{"id":"{{id}}","title":"T","lines":["KIFF's line"]}"""));
            return Task.FromResult(Tafs.Core.Taf.CloudRead.Of(Preview($$"""{"agent_id":"setup","cards":[{{cards}}]}""")));
        });
        Assert.NotNull(worded);
        Assert.Equal(SignCheck.Canonical(step.Draft!.Body), asked);
        Assert.True(SignCheck.For(worded!, step));
        Assert.All(worded!.Cards, c => Assert.Equal(["KIFF's line"], c.Lines));
        // Another start's draft isn't what these words hold.
        var other = FirstStart.Read(Tafs.Core.Contracts.ContractFile.Answer(Tafs.Core.Tests.Strings.SharedFiles.Contract("setup-start.json")))!;
        Assert.False(SignCheck.For(worded, other));
        // A preview not answered, or one that words another Card: no words, so no signature is offered.
        Assert.Null(await SignCheck.StepAsync(step, (_, _) => Task.FromResult(new Tafs.Core.Taf.CloudRead(null, "offline"))));
        Assert.Null(await SignCheck.StepAsync(step, (_, _) => Task.FromResult(Tafs.Core.Taf.CloudRead.Of(Preview("""{"agent_id":"setup","cards":[{"id":"coach-sends","lines":["x"]}]}""")))));
    }

    /// <summary>
    /// Every row of the shared table every app's sign check reads (tafs's <c>vectors/sign-check.json</c>) comes out as it says:
    /// signed with KIFF's lines Card by Card in the draft's order, as its exact bytes, or refused for the one reason it names.
    /// </summary>
    [Fact]
    public void Every_row_of_the_shared_sign_check_table_comes_out_as_it_says()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "sign-check.json")));
        var rows = doc.RootElement.GetProperty("rows").EnumerateArray().ToList();
        Assert.True(rows.Count >= 30);
        foreach (var row in rows)
        {
            var name = row.GetProperty("name").GetString()!;
            var draft = Bytes(row.GetProperty("draft").GetString()!);
            var agent = row.GetProperty("agent").ValueKind == JsonValueKind.String ? row.GetProperty("agent").GetString()! : "";
            static string? Text(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var came = SignCheck.Check(draft, row.GetProperty("preview"), agent, Text(row, "card_draft"), Text(row, "card_version"));
            var outcome = row.GetProperty("out");
            if (outcome.TryGetProperty("sign", out var sign))
            {
                Assert.True(came.Signed is not null, $"{name}: refused {came.Why}");
                Assert.Equal(sign.EnumerateArray().Select(c => c.EnumerateArray().Select(l => l.GetString()!).ToList()).ToList(),
                    came.Signed!.Cards.Select(c => c.Lines.ToList()).ToList());
                Assert.Equal(draft, came.Signed.Body);
            }
            else Assert.True(outcome.GetProperty("refuse").GetString() == came.Why, $"{name}: {came.Why}");
        }
    }
}
