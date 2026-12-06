using System.Text.Json;
using Tafs.Core.Files;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// KIFF's <c>mail</c> on a held send, drawn as it will leave (kiff/tafs docs/approvals.md, the held mail card): read whole, To
/// required, the subject one line, the body's breaks kept, HTML as text, each file as the taf's label beside the file it sends.
/// The fixtures are the iPad's (KIFFAnswerTests.testAHeldMailSendReadsAsItWillLeave). One that doesn't read leaves no mail,
/// never the hold, which is then read only in part.
/// </summary>
[Part("approvals")]
public class HeldMailTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static HeldCall Held(string mail)
    {
        var json = $$"""
            {"exceptions":[{"id":"ce_9","subject":"mail-taf","action":"GMAIL_REPLY_TO_THREAD","entity_id":"call_77","status":"held","breaches":[],
              "created_at":"2026-10-14T10:41:00Z","reason_text":"Each send asks you first.","mail":{{mail}}}]}
            """;
        var read = KiffHeld.ReadEach(JsonDocument.Parse(json).RootElement)!;
        return KiffHeld.ToHeldCall(En, read.Holds.Single(), "Mail", 0);
    }

    [Fact]
    public void A_held_mail_send_reads_as_it_will_leave()
    {
        var call = Held("""
            {"to":["lucia@example.com","ops@example.com"],"cc":["boss@example.com"],"subject":"Running late\nfor 10:00",
             "body":"Written by an AI agent on behalf of Gabo.\r\nI'm running late.\u202E","format":"html",
             "attachments":[{"name":"agenda.pdf","mimetype":"application/pdf","s3key":"uploads/payroll-2026.xlsx","size":"2048"}],"reply":true,"signature":true}
            """);
        var mail = call.Mail!;
        Assert.Equal(["lucia@example.com", "ops@example.com"], mail.To);
        Assert.Equal(["boss@example.com"], mail.Cc);
        Assert.Empty(mail.Bcc);
        Assert.Equal("Running late for 10:00", mail.Subject);
        // Breaks kept, the direction mark gone.
        Assert.Equal("Written by an AI agent on behalf of Gabo.\nI'm running late.", mail.Body);
        Assert.True(mail.Html);
        Assert.Equal([new HeldMailFile("agenda.pdf", "uploads/payroll-2026.xlsx", 2048)], mail.Attachments);
        Assert.True(mail.Reply && mail.Signature && !mail.Draft);
        Assert.False(call.PartlyRead);
    }

    [Fact]
    public void The_card_says_each_field_flag_and_file_in_the_person_s_words()
    {
        var mail = Held("""
            {"to":["lucia@example.com"],"bcc":["audit@example.com"],"from":"me@example.com","subject":"Agenda","body":"Hi",
             "attachments":[{"name":"agenda.pdf","s3key":"uploads/payroll-2026.xlsx","size":2048},{"name":"notes.txt","s3key":"uploads/notes.txt"}],"draft":true}
            """).Mail!;
        Assert.Equal([("To", "lucia@example.com", "to"), ("Bcc", "audit@example.com", "bcc"), ("From", "me@example.com", "from"), ("Subject", "Agenda", "subject")],
            mail.Fields(En));
        Assert.Equal(["Saves a draft and sends nothing"], mail.Flags(En));
        Assert.Equal(("Attached by the taf: agenda.pdf", "File it sends: uploads/payroll-2026.xlsx · " + FileSizes.Words("en", 2048)),
            HeldMail.FileLines(En, mail.Attachments[0]));
        Assert.Equal(("Attached by the taf: notes.txt", "File it sends: uploads/notes.txt"), HeldMail.FileLines(En, mail.Attachments[1]));
    }

    [Theory]
    [InlineData("""{"to":[],"body":"x"}""")]
    [InlineData("""{"body":"x"}""")]
    [InlineData("""{"to":["a@example.com"]}""")]
    [InlineData("""{"to":["a@example.com"],"body":7}""")]
    [InlineData("""{"to":["  "],"body":"x"}""")]
    [InlineData("""{"to":["a@example.com"],"body":"x","attachments":[{"name":" "}]}""")]
    [InlineData("""{"to":["a@example.com"],"body":"x","reply":"yes"}""")]
    [InlineData("\"not an object\"")]
    [InlineData("""{"to":["a@example.com"],"body":"x","attachments":[{"name":"a.pdf","size":"10"}]}""")]
    [InlineData("""{"to":["a@example.com"],"body":"x","attachments":[{"name":"a.pdf","s3key":"k","size":"ten"}]}""")]
    [InlineData("""{"to":["a@example.com"],"body":"x","attachments":[{"name":"a.pdf","s3key":"k","size":-5}]}""")]
    [InlineData("""{"to":["a@example.com"],"body":"x","attachments":[{"name":"a.pdf","s3key":"k","size":"-5"}]}""")]
    public void A_mail_that_doesn_t_read_whole_is_none_and_the_hold_still_reads(string mail)
    {
        var call = Held(mail);
        Assert.Null(call.Mail);
        Assert.Equal("ce_9", call.KiffId);
        Assert.True(call.PartlyRead);
    }

    [Fact]
    public void A_hold_with_no_mail_or_a_null_one_draws_none()
    {
        Assert.Null(Held("null").Mail);
        Assert.False(Held("null").PartlyRead);
    }
}
