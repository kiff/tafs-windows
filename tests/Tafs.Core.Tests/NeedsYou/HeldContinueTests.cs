using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>The paused run asked to go on after a held call's answer: a refusal is said, never swallowed.</summary>
[Part("approvals")]
public class HeldContinueTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Fact]
    public void The_path_is_tafs_cloud_s_continue_for_the_taf_s_hold()
    {
        Assert.Equal("/v1/tafs/taf_1/holds/ce_9/continue", HeldContinue.Path("taf_1", "ce_9"));
        Assert.Equal("/v1/tafs/a%2Fb/holds/c%20d/continue", HeldContinue.Path("a/b", "c d"));
    }

    [Fact]
    public void Taken_says_nothing_and_a_refusal_says_tafs_cloud_s_words_else_what_didn_t_go_through()
    {
        Assert.Null(HeldContinue.Said(En, "Refund €150", CloudRead.Of(System.Text.Json.JsonDocument.Parse("""{"status":"running"}""").RootElement)));
        // The run had ended: tafs cloud's words, in the owner's language (kiff/tafs#1812).
        var ended = CloudRead.Refused(En, 404, """{"error":"run ended","code":"run_ended","words":" That run had already ended, so nothing ran. "}""");
        Assert.Equal("That run had already ended, so nothing ran.", HeldContinue.Said(En, "Refund €150", ended));
        // KIFF's alert continued it first (409 not_paused): it went on, so nothing is said, even with words.
        Assert.Null(HeldContinue.Said(En, "Refund €150", CloudRead.Refused(En, 409, """{"error":"not paused","code":"not_paused","words":"x"}""")));
        Assert.Null(HeldContinue.Said(En, "Refund €150", CloudRead.Refused(En, 409, "")));
        // Any other refusal, or one with no words: what didn't go through, and why.
        Assert.Equal("“Refund €150” didn't go through. It didn't reach the server. Try again once you're online.",
            HeldContinue.Said(En, "Refund €150", CloudRead.Unreached(En)));
        Assert.Equal("“Refund €150” didn't go through. nope", HeldContinue.Said(En, "Refund €150", CloudRead.Refused(En, 500, """{"error":"nope"}""")));
    }

    static CloudRead Went(string body, int status = 200) => CloudRead.Answered(En, status, body);

    [Fact]
    public void A_run_asked_in_the_person_s_own_chat_names_that_chat_to_go_back_to()
    {
        Assert.Equal(("depl_1", "s_9"), HeldContinue.AskingChat(Went("""{"run":"r1","status":"PAUSED","chat":{"taf":" depl_1 ","session":"s_9"}}""")));
        // A run with no chat of the person's (a job's, a door's, another member's): none, and Needs you stays.
        Assert.Null(HeldContinue.AskingChat(Went("""{"run":"r1","status":"PAUSED"}""")));
        Assert.Null(HeldContinue.AskingChat(Went("""{"chat":{"taf":"depl_1","session":" "}}""")));
        Assert.Null(HeldContinue.AskingChat(Went("""{"chat":{"taf":"","session":"s_9"}}""")));
        Assert.Null(HeldContinue.AskingChat(Went("""{"chat":{"session":"s_9"}}""")));
        Assert.Null(HeldContinue.AskingChat(Went("""{"chat":null}""")));
        Assert.Null(HeldContinue.AskingChat(Went("not json")));
        // Only a run that went on names it: a 409 (already gone on) or a run that had ended doesn't.
        Assert.Null(HeldContinue.AskingChat(Went("""{"code":"not_paused","chat":{"taf":"depl_1","session":"s_9"}}""", 409)));
        Assert.Null(HeldContinue.AskingChat(Went("""{"code":"run_ended","chat":{"taf":"depl_1","session":"s_9"}}""", 404)));
        Assert.Null(HeldContinue.AskingChat(CloudRead.Unreached(En)));
    }

    /// <summary>Back only to the held call's own taf: a chat named on another taf, or none, keeps Needs you.</summary>
    [Fact]
    public void Back_goes_only_to_the_call_s_own_taf()
    {
        var named = Went("""{"run":"r1","status":"PAUSED","chat":{"taf":"depl_1","session":"s_9"}}""");
        Assert.Equal("depl_1", HeldContinue.BackTo(named, "depl_1"));
        Assert.Null(HeldContinue.BackTo(named, "depl_2"));
        Assert.Null(HeldContinue.BackTo(named, ""));
        Assert.Null(HeldContinue.BackTo(Went("""{"run":"r1","status":"PAUSED"}"""), "depl_1"));
        Assert.Null(HeldContinue.BackTo(CloudRead.Refused(En, 409, """{"chat":{"taf":"depl_1","session":"s_9"}}"""), "depl_1"));
    }
}
