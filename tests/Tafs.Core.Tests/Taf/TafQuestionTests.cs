using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// A taf's own question (kiff/agents' <c>ask_owner</c>, tafs docs/chat.md "A taf's question"), as Android's TafQuestionCardTest:
/// read from the taf's chat with its words and choices, a choice answered on the taf's route with the question's own chat, and
/// nothing to send once it's answered.
/// </summary>
[Part("record")]
public class TafQuestionTests
{
    const string Ask = """{"at":"2026-12-09T09:00:00Z","session":"sess_1","run":"run_1","component":{"type":"ask_owner","id":"q1","text":"Which shop?","options":[{"value":"decathlon","label":"Decathlon"},{"value":"fnac","label":"Fnac"}]}}""";
    const string Loop = """{"at":"2026-12-09T09:01:00Z","session":"sess_1","run":"run_1","component":{"type":"confirm","id":"tafs-loop-1","loop":{"tool":"list","pages":5},"title":"Still reading","options":[{"value":"tafs_loop_continue","label":"Read on"}]}}""";

    static CoachThread Thread(params string[] components) => CoachThread.Read(JsonDocument.Parse(
        """{"messages":[{"at":"2026-12-09T08:59:00Z","from":"owner","kind":"message","text":"Order the shoes","session":"sess_1"}],"components":[""" +
        string.Join(",", components) + "]}").RootElement, spoken: true)!;

    [Fact]
    public void A_taf_s_question_is_read_with_its_words_and_choices_and_no_other_card_is_one()
    {
        var thread = Thread(Ask, Loop);
        var q = Assert.Single(TafQuestion.Of(thread));
        Assert.Equal(("q1", "sess_1", "Which shop?"), (q.Card.Id, q.Session, q.Card.Text));
        Assert.Equal(["Decathlon", "Fnac"], TafQuestion.Choices(q).Select(c => c.Label));
        Assert.Null(TafQuestion.Answered(q));
        Assert.Single(thread.LoopCards);
    }

    [Fact]
    public void A_choice_is_its_value_on_the_taf_s_route_with_the_question_s_own_chat()
    {
        var q = TafQuestion.Of(Thread(Ask))[0];
        var (path, body) = TafQuestion.Answer("taf/1", q, "fnac")!.Value;
        Assert.Equal("/v1/tafs/taf%2F1/components/q1/answer", path);
        Assert.Equal("""{"answer":"fnac","session":"sess_1"}""", Encoding.UTF8.GetString(body));
        Assert.Null(TafQuestion.Answer("taf/1", q, "amazon"));
        // kiff/agents takes it only from its own chat: with none, nothing is sent.
        Assert.Null(TafQuestion.Answer("taf/1", q with { Session = "" }, "fnac"));
    }

    [Fact]
    public void An_answered_question_says_how_and_offers_nothing_to_send()
    {
        var q = TafQuestion.Of(Thread(Ask.Replace("\"component\":", "\"answer\":{\"state\":\"answered\",\"words\":\" Fnac \"},\"component\":")))[0];
        Assert.Equal("Fnac", TafQuestion.Answered(q));
        Assert.Null(TafQuestion.Answer("taf_1", q, "fnac"));
    }

    [Fact]
    public void A_question_with_no_choices_is_its_words_alone_answered_by_a_message()
    {
        var q = TafQuestion.Of(Thread(Ask.Replace(""","options":[{"value":"decathlon","label":"Decathlon"},{"value":"fnac","label":"Fnac"}]""", "")))[0];
        Assert.Empty(TafQuestion.Choices(q));
        Assert.Null(TafQuestion.Answer("taf_1", q, "fnac"));
    }

    [Fact]
    public void A_choice_with_no_label_or_no_value_is_no_button()
    {
        var q = TafQuestion.Of(Thread(Ask.Replace("\"label\":\"Fnac\"", "\"label\":\" \"").Replace("\"value\":\"decathlon\"", "\"value\":\"\"")))[0];
        Assert.Empty(TafQuestion.Choices(q));
        // A label that draws nothing is no label (table B, B2g/B2h).
        var unseen = TafQuestion.Of(Thread(Ask.Replace("\"label\":\"Fnac\"", "\"label\":\"\\u200B\"")))[0];
        Assert.Equal(["Decathlon"], TafQuestion.Choices(unseen).Select(c => c.Label));
    }
}
