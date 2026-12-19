using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// A held call is approved only when everything the person must see before saying yes reads: KIFF's line, the amount, every
/// argument (where a send's recipient is) and the mail. One that was sent and doesn't read is listed with Refuse only; the
/// taf's own words count neither way. The fixtures are the iPad's (KIFFTests.testAHeldCallReadOnlyInPartIsRefusedOnly) and
/// Android's (HeldPartlyReadTest), so every app holds the same list. A hold that doesn't decode at all is left out and
/// counted, never the list.
/// </summary>
[Part("approvals")]
public class HeldPartlyReadTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static string Call(string id, string extra) => $$"""
        {"id":"{{id}}","subject":"mail-taf","action":"OUTLOOK_REPLY","entity_id":"call_1","status":"held","accounting_version":3,
          "created_at":"2026-12-05T11:03:00Z","reason_text":"Over 10 sends a day",
          "breaches":[{"outcome":"limit_reached","quantity":"count","limit":10,"used":10,"draw":1,"window":"calendar_day"}],"allowable":true{{extra}}}
        """;

    const string Lines = ""","summary":"Reply to an email","details":["to: ana@example.com","subject: Re: invoice"]""";
    const string Arguments = ""","arguments":{"to":"ana@example.com","subject":"Re: invoice"}""";
    // KIFF's mail whole, as it sends it: every part or none.
    const string Mail = ""","mail":{"to":["ana@example.com"],"subject":"Re: invoice","body":"Hi","format":"text","signature":false,"reply":true,"draft":false}""";

    static HeldRead Read(params string[] calls) =>
        KiffHeld.ReadEach(JsonDocument.Parse("""{"exceptions":[""" + string.Join(",", calls) + "]}").RootElement)!;

    static IReadOnlyList<HeldCall> Shown(HeldRead read) => read.Holds.Select(h => KiffHeld.ToHeldCall(En, h, "Mail", 0)).ToList();

    [Fact]
    public void A_held_call_read_only_in_part_is_listed_with_Refuse_only()
    {
        var read = Read(
            Call("ce_whole", Lines + Arguments + Mail + ""","taf_about":7"""),
            Call("ce_no_args", Lines + ""","arguments":"to ana" """),
            Call("ce_details_only", Lines),
            Call("ce_unavailable", ""","summary":"Reply to an email","details":[],"arguments_unavailable":true"""),
            Call("ce_mail", Lines + Arguments + ""","mail":{"subject":"Re: invoice","body":"Hi","format":"text","signature":false,"reply":true,"draft":false}"""),
            Call("ce_amount", Lines + Arguments + ""","amount":"€5" """ + Mail),
            Call("ce_summary", ""","summary":["Reply"],"details":[]"""),
            Call("ce_detail_shape", ""","summary":"Reply to an email","details":["to: ana@example.com",{"to":"ana"}]""" + Arguments));
        Assert.Equal(0, read.Unread);
        var shown = Shown(read);
        var whole = shown[0];
        Assert.False(whole.PartlyRead);
        Assert.True(whole.ApprovableOnce);
        Assert.True(HoldAllow.Allowable(whole));
        foreach (var call in shown.Skip(1))
        {
            Assert.True(call.PartlyRead, call.KiffId);
            Assert.False(call.ApprovableOnce, call.KiffId);
            Assert.False(HoldAllow.Allowable(call), call.KiffId);
            // The card says why and has no gate: nothing here approves it.
            Assert.Equal(new HeldAnswerLines(En.Get("needs_you.held_unreadable"), false),
                NeedsYouScreen.Answers(En, call, mayAnswerHolds: true, managesCards: true, approves: true));
        }
    }

    /// <summary>
    /// A hold whose why the owner can't read is Refuse only, as on the iPhone (<c>kiffReason == nil</c>): no <c>reason_text</c>,
    /// or a null or blank one, with only the breach's machine <c>reason</c> beside it. One that isn't text doesn't decode at all:
    /// counted, never the list.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("\"reason_text\":null,")]
    [InlineData("\"reason_text\":\"  \",")]
    public void A_hold_whose_why_can_t_be_read_is_Refuse_only(string why)
    {
        var json = Call("ce_why", Lines + Arguments + Mail)
            .Replace("\"reason_text\":\"Over 10 sends a day\",", why)
            .Replace("\"used\":10,", "\"used\":10,\"reason\":\"count_exceeded\",");
        Assert.DoesNotContain("Over 10 sends a day", json);
        Assert.Contains("count_exceeded", json);
        var call = Shown(Read(json)).Single();
        Assert.True(call.PartlyRead);
        Assert.False(call.ApprovableOnce);
        Assert.False(HoldAllow.Allowable(call));
        Assert.Equal(new HeldAnswerLines(En.Get("needs_you.held_unreadable"), false),
            NeedsYouScreen.Answers(En, call, mayAnswerHolds: true, managesCards: true, approves: true));
    }

    [Fact]
    public void A_why_that_isn_t_text_is_counted_never_the_list()
    {
        var read = Read(Call("ce_why", Lines + Arguments + Mail).Replace("\"reason_text\":\"Over 10 sends a day\",", "\"reason_text\":7,"));
        Assert.Empty(read.Holds);
        Assert.Equal(1, read.Unread);
    }

    /// <summary>A send whose <c>to</c> is in <c>arguments</c>, with KIFF's lines for it that don't read, is never approved.</summary>
    [Fact]
    public void A_send_whose_recipient_line_doesn_t_read_is_never_approved()
    {
        var call = Shown(Read(Call("ce_to", ""","summary":"Reply to an email","details":{"to":"ana@example.com"}""" + Arguments))).Single();
        Assert.True(call.PartlyRead);
        Assert.False(call.ApprovableOnce);
    }

    /// <summary>A hold from a KIFF that sends none of these fields reads as before: the app draws its own lines from the call.</summary>
    [Fact]
    public void A_hold_with_no_held_words_reads_as_before()
    {
        var call = Shown(Read(Call("ce_old", Arguments))).Single();
        Assert.False(call.PartlyRead);
        Assert.True(call.ApprovableOnce);
        Assert.Equal(["subject: Re: invoice", "to: ana@example.com"], call.Details.Order(StringComparer.Ordinal));
    }

    /// <summary>An amount KIFF sends whole reads; a null field is no field.</summary>
    [Fact]
    public void An_amount_sent_whole_reads_and_a_null_field_is_none()
    {
        var call = Shown(Read(Call("ce_money", Lines + Arguments +
            ""","amount":{"minor":500,"unit":"EUR","scale":2},"amount_text":"€5.00","mail":null,"arguments_unavailable":false"""))).Single();
        Assert.False(call.PartlyRead);
    }

    /// <summary>A mail's files need their name and the file they send; a size is a count, written as a number or digits.</summary>
    [Theory]
    [InlineData(""","attachments":[{"name":"invoice.pdf","s3key":"k/1","size":"2048"}]""", false)]
    [InlineData(""","attachments":[{"name":"invoice.pdf","s3key":"k/1","size":2048}]""", false)]
    [InlineData(""","attachments":[{"name":"invoice.pdf"}]""", true)]
    [InlineData(""","attachments":[{"name":"invoice.pdf","s3key":"k/1","size":-1}]""", true)]
    [InlineData(""","attachments":[{"name":"invoice.pdf","s3key":"k/1","size":"big"}]""", true)]
    [InlineData(""","cc":["bo@example.com"],"bcc":[]""", false)]
    [InlineData(""","cc":"bo@example.com" """, true)]
    [InlineData(""","reply":"yes" """, true)]
    public void A_mail_reads_whole_or_not_at_all(string part, bool partly)
    {
        var mail = """{"to":["ana@example.com"],"subject":"Re: invoice","body":"Hi" """ + part + "}";
        var call = Shown(Read(Call("ce_mail", Lines + Arguments + ""","mail":""" + mail))).Single();
        Assert.Equal(partly, call.PartlyRead);
    }

    /// <summary>A mail with no To, an empty address, or no body doesn't read.</summary>
    [Theory]
    [InlineData("""{"subject":"Re: invoice","body":"Hi"}""")]
    [InlineData("""{"to":[],"body":"Hi"}""")]
    [InlineData("""{"to":["ana@example.com",""],"body":"Hi"}""")]
    [InlineData("""{"to":["ana@example.com"]}""")]
    [InlineData("""{"to":["ana@example.com"],"body":3}""")]
    [InlineData(""" "ana@example.com" """)]
    public void A_mail_without_its_parts_doesn_t_read(string mail) =>
        Assert.True(Shown(Read(Call("ce_mail", Lines + Arguments + ""","mail":""" + mail))).Single().PartlyRead);

    /// <summary>A hold that doesn't decode at all is left out and counted: the others still show.</summary>
    [Fact]
    public void A_hold_that_doesn_t_decode_is_counted_never_the_list()
    {
        var read = Read(Call("ce_ok", Arguments), """{"id":"ce_bad","subject":"mail-taf"}""", Call("ce_late", Arguments + ""","expires_at":"soon" """));
        Assert.Equal(["ce_ok"], read.Holds.Select(h => h.Id));
        Assert.Equal(2, read.Unread);
        Assert.Null(KiffHeld.ReadEach(JsonDocument.Parse("""{"exceptions":{}}""").RootElement));
    }

    /// <summary>Whatever the card shows, an answer read only in part goes through as a plain refusal and nothing else.</summary>
    [Fact]
    public async Task Only_a_refusal_is_sent_for_a_call_read_only_in_part()
    {
        var call = Shown(Read(Call("ce_no_args", Lines + ""","arguments":"to ana" """))).Single();
        var posted = 0;
        foreach (HeldAnswer answer in new HeldAnswer[] { new HeldAnswer.ApproveOnce(), new HeldAnswer.ExtraRoom(), new HeldAnswer.NextStep("return first") })
        {
            var answered = await HeldAnswers.AnswerAsync(En, call, answer, "t1", ApprovalMode.Passkey, "pk1",
                _ => Task.FromResult(StepConfirmed.Yes), _ => throw new InvalidOperationException("no passkey"),
                _ => throw new InvalidOperationException("no device key"), (_, _) => { posted++; return Task.FromResult((200, "{}")); },
                () => "2026-12-05T11:04:00.000Z", () => true);
            Assert.False(answered.Taken);
            Assert.Equal(En.Get("needs_you.held_unreadable"), answered.Why);
        }
        Assert.Equal(0, posted);
    }
}
