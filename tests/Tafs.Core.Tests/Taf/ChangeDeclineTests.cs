using System.Text.Json;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Home;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>A no to a change: kept only where tafs cloud says that this version ended, and then said on its card and in the list.</summary>
[Part("record")]
public class ChangeDeclineTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CloudRead Said(int status, string body) => CloudRead.Answered(En, status, body);

    /// <summary>What tafs cloud really answers, as its own tests write it.</summary>
    static JsonElement Real(string file) => ContractFile.Answer(SharedFiles.Contract(file + ".json"));

    [Fact]
    public void What_tafs_cloud_really_answers_is_a_no_that_is_kept_and_a_yes_after_it_says_so()
    {
        Assert.Equal(new ChangeDeclined("Declined"), ChangeDecline.Of(En, 2, Said(200, Real("version-declined").GetRawText())));
        var late = Said(409, Real("version-declined-yes").GetRawText());
        Assert.Null(late.Answer);
        Assert.Equal("You said no to this one, so it can't be approved any more. Ask Coach for a new one.", late.Words);
        var list = TafVersions.Read(Real("taf-versions-declined"))!;
        Assert.Equal([false, true], list.Versions.Select(v => v.Declined));
        Assert.Equal("Declined", list.DeclinedOf(En, 2));
    }

    [Fact]
    public void It_goes_to_that_version_of_that_taf() =>
        Assert.Equal("/v1/tafs/taf-rae/versions/2/decline", ChangeDecline.Path("taf-rae", 2));

    [Theory]
    [InlineData("""{"declined":[2,3],"words":"Abgelehnt"}""", 3, "Abgelehnt")]
    [InlineData("""{"declined":[2],"newer":3,"words":"Declined"}""", 2, "Declined")]
    [InlineData("""{"declined":[2]}""", 2, "Declined")]
    public void A_no_that_is_kept_says_so_in_tafs_clouds_word(string body, int n, string words) =>
        Assert.Equal(new ChangeDeclined(words), ChangeDecline.Of(En, n, Said(200, body)));

    /// <summary>Attack: an answer that isn't a no to this version is drawn as one, and what can still be installed reads "Declined".</summary>
    [Theory]
    [InlineData("""{"declined":[2],"words":"Declined"}""")]
    [InlineData("""{"declined":[],"words":"Declined"}""")]
    [InlineData("""{"declined":3,"words":"Declined"}""")]
    [InlineData("""{"words":"Declined"}""")]
    [InlineData("""[]""")]
    public void An_answer_that_names_another_version_or_none_keeps_nothing(string body)
    {
        var said = ChangeDecline.Of(En, 3, Said(200, body));
        Assert.Null(said.Words);
        Assert.NotNull(said.Why);
    }

    [Theory]
    [InlineData(409, """{"error":"approved already","code":"already_approved","words":"Already approved"}""", "Already approved")]
    [InlineData(503, """{"error":"not kept","code":"no_not_kept","words":"Your no isn't kept yet, so this could still be approved. Try again in a moment."}""", "Your no isn't kept yet, so this could still be approved. Try again in a moment.")]
    public void A_no_that_is_not_kept_says_why(int status, string body, string why) =>
        Assert.Equal(new ChangeDeclined(null, why), ChangeDecline.Of(En, 3, Said(status, body)));

    [Fact]
    public void Turned_down_and_replaced_are_two_ends()
    {
        var list = TafVersions.Read(JsonDocument.Parse("""
            {"versions":[
              {"n":1,"created":"2026-12-20T08:00:00Z","live":true},
              {"n":2,"created":"2026-12-26T08:00:00Z","declined":true,"declined_words":"Abgelehnt"},
              {"n":3,"created":"2026-12-26T09:00:00Z","declined":true},
              {"n":4,"created":"2026-12-26T10:00:00Z"}]}
            """).RootElement)!;
        Assert.Equal("Abgelehnt", list.DeclinedOf(En, 2));
        Assert.Equal("Declined", list.DeclinedOf(En, 3));
        Assert.Null(list.DeclinedOf(En, 4));
        Assert.Null(list.DeclinedOf(En, 9));
        Assert.Equal([false, true, true, false], list.Versions.Select(v => v.Declined));
    }

    /// <summary>One that was turned down has neither Install nor Try it, and its card says which end it was before it says "replaced".</summary>
    [Fact]
    public void Nothing_is_offered_for_one_that_was_turned_down()
    {
        static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        Assert.Contains("if (v.Live || v.Declined || opening?.Installing is null) return null;", App("TafPage.Install.cs"));
        Assert.Contains("if (v.Live || v.Declined || opening?.Trying is not { } trying) return null;", App("TafPage.Trial.cs"));
        Assert.Contains("versions?.DeclinedOf(w, v.N) is { } declined", App("TafPage.Versions.cs"));
        Assert.Contains("list.DeclinedOf(w, over) is { } said ?", App("CoachPanel.Knob.cs"));
    }
}
