using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Coach;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// What a taf is handling (<c>handling_count</c> on its conversation, the running list): tafs cloud writes the chat's line whole,
/// "Handling 11 · 2 need you", and the app draws it as it is, with a mark only while something needs the person. Read from
/// contracts/conversation-failed.json's conversation, with <c>handling_count</c> set.
/// </summary>
[Part("coach")]
public class HandlingCountTests
{
    static CoachThread With(JsonNode? handling)
    {
        var answer = (JsonObject)JsonNode.Parse(JsonSerializer.Serialize(ContractFile.Answer(SharedFiles.Contract("conversation-failed.json"))))!;
        answer["handling_count"] = handling;
        return CoachThread.Read(JsonDocument.Parse(answer.ToJsonString()).RootElement)!;
    }

    [Fact]
    public void The_line_is_tafs_cloud_s_drawn_as_it_is()
    {
        var h = With(JsonNode.Parse("""{"open": 11, "need_you": 2, "line": " Handling 11 · 2 need you\n"}""")).Handling!;
        Assert.Equal(new HandlingCount(11, 2, "Handling 11 · 2 need you"), h);
        Assert.True(h.NeedsYou);
    }

    [Fact]
    public void Nothing_needing_the_person_draws_no_mark()
    {
        var h = With(JsonNode.Parse("""{"open": 3, "need_you": 0, "line": "Handling 3"}""")).Handling!;
        Assert.Equal(("Handling 3", false), (h.Line, h.NeedsYou));
        // All of them may need the person.
        Assert.True(With(JsonNode.Parse("""{"open": 2, "need_you": 2, "line": "Handling 2 · 2 need you"}""")).Handling!.NeedsYou);
    }

    /// <summary>
    /// A count that can't be true draws nothing, neither its line nor its mark, as the phones and the Mac read it: more needing
    /// the person than are open, or a need-you that isn't a whole number from 0 (missing, negative, a fraction or text).
    /// </summary>
    [Theory]
    [InlineData("""{"open": 1, "need_you": 5, "line": "Handling 1 · 5 need you"}""")]
    [InlineData("""{"open": 3, "need_you": 4, "line": "Handling 3 · 4 need you"}""")]
    [InlineData("""{"open": 3, "need_you": -1, "line": "Handling 3"}""")]
    [InlineData("""{"open": 3, "need_you": 1.5, "line": "Handling 3"}""")]
    [InlineData("""{"open": 3, "need_you": "2", "line": "Handling 3"}""")]
    [InlineData("""{"open": 3, "line": "Handling 3"}""")]
    public void A_count_that_can_t_be_true_draws_none(string handling)
    {
        var thread = With(JsonNode.Parse(handling));
        Assert.Null(thread.Handling);
        Assert.NotEmpty(thread.Messages);
    }

    /// <summary>Nothing open, no line, or a field of another type: no line, and the rest of the chat read as ever.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("""{"open": 0, "need_you": 0, "line": "Handling 0"}""")]
    [InlineData("""{"open": 2, "need_you": 1}""")]
    [InlineData("""{"open": 2, "need_you": 1, "line": "   "}""")]
    [InlineData("""{"open": 2, "need_you": 1, "line": 3}""")]
    [InlineData("""{"open": "2", "need_you": 1, "line": "Handling 2 · 1 needs you"}""")]
    [InlineData("""{"open": 2.5, "line": "Handling 2"}""")]
    [InlineData("\"Handling 2\"")]
    [InlineData("[]")]
    public void No_count_or_no_line_draws_none(string? handling)
    {
        var thread = With(handling is null ? null : JsonNode.Parse(handling));
        Assert.Null(thread.Handling);
        Assert.NotEmpty(thread.Messages);
    }

    [Fact]
    public void A_conversation_without_it_has_none() =>
        Assert.Null(CoachThread.Read(ContractFile.Answer(SharedFiles.Contract("conversation-failed.json")))!.Handling);
}
