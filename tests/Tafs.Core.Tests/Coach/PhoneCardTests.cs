using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>A taf's own Card where this PC can't sign: tafs cloud's checks here, KIFF's confirm on the phone, tafs cloud's answer.</summary>
[Part("coach")]
public class PhoneCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly CoachCard Card = new("approval", "a1") { Grant = "g_01", Draft = "d_01" };
    const string Sign = """{"outcome":"sign","ask":{"id":"ask_2","step":"cards","message":"tafs.cards.v1|t_01|d_01|v3","reason":"r","kiff":{"draft":"d_01","version":"v3"}}}""";
    const string Answered = """{"outcome":"answered","answer":"already approved","note":"Already approved"}""";

    readonly List<string> sent = [];
    bool current = true;

    Task<ApproveResult> Approve(PhoneAskEnd end, string first = Sign, string? shownDraft = "v3", Tafs.Core.Approvals.KindsPicked? kinds = null,
        Action? onPhone = null)
    {
        var answers = new Queue<string>([first, Answered]);
        var calls = ApproveCalls.OnPhone(() => Task.FromResult<string?>("proof"),
            (_, body, _) => { sent.Add("tafs " + Encoding.UTF8.GetString(body)); return Task.FromResult(CloudRead.Of(JsonDocument.Parse(answers.Dequeue()).RootElement)); },
            () => current, e => e.Message,
            (path, body) => { sent.Add($"phone {path} {Encoding.UTF8.GetString(body)}"); onPhone?.Invoke(); return Task.FromResult(end); });
        return CoachApproval.ApproveAsync(En, "taf_coach", Card, "t_01", "s1", "digest", shownDraft, calls, kinds: kinds);
    }

    const string Tapped = """tafs {"grant":"g_01","shown_digest":"digest","draft":"d_01","shown_draft":"v3","session":"s1"}""";

    /// <summary>Signed there, tafs cloud is told of the same tap again and answers Coach: this PC never says it's approved.</summary>
    [Fact]
    public async Task The_Card_is_signed_on_the_phone_and_tafs_cloud_answers()
    {
        Assert.Equal(new ApproveResult("Already approved", ReadAgain: true), await Approve(PhoneAskEnd.Approved));
        Assert.Equal([Tapped, """phone /v1/me/agent-drafts/d_01/confirm {"version":"v3"}""", Tapped], sent);
    }

    /// <summary>Refused there, or left with Not now on the page before it, which asked no phone: tafs cloud hears of no yes.</summary>
    [Theory]
    [InlineData(PhoneAskEnd.NotApproved)]
    [InlineData(PhoneAskEnd.Dropped)]
    public async Task Not_signed_on_the_phone_nothing_more_is_sent(PhoneAskEnd end)
    {
        Assert.Equal(new ApproveResult(null), await Approve(end));
        Assert.Equal(2, sent.Count);
    }

    /// <summary>Signed, and nobody can say whether it was done: tafs cloud isn't told of a yes, and the thread is read for what's true.</summary>
    [Fact]
    public async Task A_yes_whose_act_isnt_known_is_read_again_and_not_passed_on()
    {
        Assert.Equal(new ApproveResult(null, ReadAgain: true), await Approve(PhoneAskEnd.Unclear));
        Assert.Equal(2, sent.Count);
    }

    /// <summary>The phone is asked for the version shown here, or for nothing.</summary>
    [Fact]
    public async Task A_Card_changed_since_it_was_shown_is_never_asked()
    {
        Assert.Equal(En.Get("coach.ask_not_this_cards"), (await Approve(PhoneAskEnd.Approved, shownDraft: "v2")).Note);
        Assert.DoesNotContain(sent, s => s.StartsWith("phone", StringComparison.Ordinal));
    }

    /// <summary>The phone confirms a Card as it stands, so the person's own kinds would be lost: it isn't asked.</summary>
    [Fact]
    public async Task A_Card_with_the_persons_kinds_is_not_asked()
    {
        var kinds = new Tafs.Core.Approvals.KindsPicked(new Dictionary<string, string> { ["a"] = "read" }, new Dictionary<string, string> { ["c"] = "k" });
        Assert.Equal(En.Get("approval.device_can_not_approve_approve"), (await Approve(PhoneAskEnd.Approved, kinds: kinds)).Note);
        Assert.DoesNotContain(sent, s => s.StartsWith("phone", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_sign_out_while_the_phone_is_asked_stops_there()
    {
        Assert.Equal(ApproveResult.Stopped, await Approve(PhoneAskEnd.Approved, onPhone: () => current = false));
        Assert.Equal(2, sent.Count);
    }

    /// <summary>
    /// A whole job's yes on a PC with its own passkey: tafs cloud's own answer, from its contract, says the yes is the phone's, so the phone is
    /// asked for the version shown here. Any other reason to read again asks nothing.
    /// </summary>
    [Fact]
    public async Task A_whole_jobs_yes_goes_to_the_phone_when_tafs_cloud_says_its_the_phones()
    {
        var phoneOnly = ContractFile.Answer(SharedFiles.Contract("approval-on-the-phone.json")).GetRawText();
        Assert.Equal(new ApproveResult("Already approved", ReadAgain: true), await Approve(PhoneAskEnd.Approved, phoneOnly));
        Assert.Equal([Tapped, """phone /v1/me/agent-drafts/d_01/confirm {"version":"v3"}""", Tapped], sent);
        sent.Clear();
        Assert.Equal("Approve this one in tafs on your phone.", (await Approve(PhoneAskEnd.Approved, phoneOnly, shownDraft: null)).Note);
        foreach (var code in new[] { "\"out_of_date\"", "\"connecting\"", "null" })
            Assert.Equal(new ApproveResult("n", ReadAgain: true), await Approve(PhoneAskEnd.Approved, $$"""{"outcome":"read_again","note":"n","code":{{code}}}"""));
        Assert.DoesNotContain(sent, s => s.StartsWith("phone", StringComparison.Ordinal));
    }

    /// <summary>A step that isn't the Card alone is never signed with this PC's keys on the way: it's another device's.</summary>
    [Fact]
    public async Task A_step_with_more_than_the_Card_is_another_devices()
    {
        var both = """{"outcome":"sign","ask":{"id":"ask_2","step":"key_and_cards","message":"m","reason":"r"}}""";
        Assert.Equal(En.Get("approval.device_can_not_approve_approve"), (await Approve(PhoneAskEnd.Approved, both)).Note);
        Assert.Single(sent);
    }
}
