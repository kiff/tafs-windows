using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Approvals;

/// <summary>
/// A re-ask's preview of Setup's read Card that KIFF wouldn't give says why on the card, as a draft read does, and is read
/// again only on Try again.
/// </summary>
[Part("approvals")]
public class SetupReadsPreviewsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    const string Preview = """
        {"id":"setup-reads-g1","subject":"setup","grants":[
          {"action":"stripe_get_balance","title":"Read the balance","tool_class":"irreversible","kind_floor":"read","kind_choices":["read","irreversible","delete"],"kind_unknown":true,"gate":"asks"}],
          "lines":["Setup may read Stripe: up to 50 reads a day"]}
        """;

    static readonly SetupReadsAsk Ask = new(["stripe_get_balance"], "sha256:ask1");

    static CloudRead Answer(string json) => new(JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void A_preview_kiff_would_not_give_says_why_and_is_read_again_only_on_try_again()
    {
        var p = new SetupReadsPreviews();
        Assert.True(p.Wants("g1", Ask));
        Assert.Null(p.WhyFor("g1", Ask));
        // Refused: tafs cloud's reason, kept for this re-ask; not read again on its own.
        p.Took("g1", Ask.Digest, SetupReadsPreviews.Read(En, new CloudRead(null, "Not found."), "g1"));
        Assert.Equal("Not found.", p.WhyFor("g1", Ask));
        Assert.Null(p.CardFor("g1", Ask));
        Assert.False(p.Wants("g1", Ask));
        // Try again: the reason goes and it's read.
        p.ReadAgain("g1");
        Assert.Null(p.WhyFor("g1", Ask));
        Assert.True(p.Wants("g1", Ask));
        // A reason kept for another re-ask is never said, and this one is read.
        p.Took("g1", "sha256:old", (null, "Offline."));
        Assert.Null(p.WhyFor("g1", Ask));
        Assert.True(p.Wants("g1", Ask));
        // Read at last: the Card, and the reason gone.
        p.Took("g1", Ask.Digest, (null, "Offline."));
        p.Took("g1", Ask.Digest, SetupReadsPreviews.Read(En, Answer(Preview), "g1"));
        Assert.Equal("setup-reads-g1", p.CardFor("g1", Ask)!.Id);
        Assert.Null(p.WhyFor("g1", Ask));
        Assert.False(p.Wants("g1", Ask));
        // Signed out: neither a Card nor a reason.
        p.Took("g2", Ask.Digest, (null, "Offline."));
        p.Clear();
        Assert.True(p.Wants("g1", Ask));
        Assert.Null(p.WhyFor("g2", Ask));
    }

    [Fact]
    public void An_answer_that_is_not_the_grants_card_says_kiffs_plain_words()
    {
        var expected = En.Get("kiff.kiff_did_not_answer_expected");
        Assert.Equal((null, expected), SetupReadsPreviews.Read(En, Answer(Preview), "g2"));
        Assert.Equal((null, expected), SetupReadsPreviews.Read(En, Answer("""{"cards":5}"""), "g1"));
        // An answer with a body is never mistaken for a reason, and a read with neither still says something.
        Assert.Equal((null, expected), SetupReadsPreviews.Read(En, new CloudRead(JsonDocument.Parse("{}").RootElement.Clone(), "x"), "g1"));
        Assert.Equal((null, expected), SetupReadsPreviews.Read(En, new CloudRead(null), "g1"));
        Assert.Equal("KIFF's draft of this Card couldn't be read. Not found.", En.Get("coach.card_draft_not_read", ("why", "Not found.")));
    }
}
