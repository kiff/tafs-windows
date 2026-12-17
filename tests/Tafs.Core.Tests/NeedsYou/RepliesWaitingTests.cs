using System.Text.Json;
using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// Home's waiting questions (<c>replies_waiting</c>, tafs docs/api.md "A taf's question"), as Android's TafQuestionTest: every
/// word tafs cloud's, a row this app can't open left out, and a run listed once.
/// </summary>
[Part("approvals")]
public class RepliesWaitingTests
{
    static string Row(string run = "run_1", string session = "sess_1", string line = "Refunds asks: \\\"Which shop?\\\" (9 Dec)", string open = "Open",
        string taf = "taf-aaaa0000000000000000") =>
        $$$"""{"taf":{"id":"{{{taf}}}","name":"Refunds"},"run":"{{{run}}}","session":"{{{session}}}","card":"q1","question":"Which shop?","choices":["Decathlon","Fnac"],"since":"2026-12-09T09:00:00Z","until":"2026-12-10T09:00:00Z","words":{"line":"{{{line}}}","open":"{{{open}}}"}}""";

    static IReadOnlyList<ReplyWaiting> Read(string rows) =>
        RepliesWaiting.Read(JsonDocument.Parse("{\"tafs\":[],\"replies_waiting\":" + rows + "}").RootElement.Clone());

    [Fact]
    public void Home_lists_a_taf_s_question_in_tafs_cloud_s_words()
    {
        var item = Assert.Single(Read("[" + Row() + "]"));
        Assert.Equal(("taf-aaaa0000000000000000", "Refunds", "run_1", "sess_1", "Which shop?"), (item.TafId, item.TafName, item.Run, item.Session, item.Question));
        Assert.Equal(["Decathlon", "Fnac"], item.Choices);
        Assert.Equal(("Refunds asks: \"Which shop?\" (9 Dec)", "Open"), (item.Words.Line, item.Words.Open));
    }

    [Fact]
    public void A_row_it_can_t_open_is_left_out_and_a_run_is_listed_once()
    {
        string[] bad = [Row(run: "run_2", session: ""), Row(run: "run_3", line: ""), Row(run: "run_4", open: " "), Row(run: ""), Row(run: "run_5", taf: ""), "{}", "7"];
        var rows = "[" + string.Join(",", [Row(), .. bad, Row(line: "a second row for run_1")]) + "]";
        Assert.Equal(["run_1"], Read(rows).Select(r => r.Run));
    }

    [Fact]
    public void A_home_with_none_or_none_that_reads_lists_none()
    {
        Assert.Empty(Read("[]"));
        Assert.Empty(Read("{}"));
        Assert.Empty(RepliesWaiting.Read(JsonDocument.Parse("{}").RootElement));
    }
}
