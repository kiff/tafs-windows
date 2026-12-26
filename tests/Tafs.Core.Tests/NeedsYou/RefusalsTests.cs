using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// Needs you's refusal cards, as the phones' RefusalCardsTest reads them. The contract is tafs cloud's
/// <c>contracts/home-refusals.json</c>, copied byte for byte from tafs main at 05d2a46 into tests/fixtures/refusals/, because
/// this app's pin doesn't hold it yet: once the pin moves past it, this reads shared/contracts/ instead.
/// </summary>
[Part("approvals")]
public class RefusalsTests
{
    static readonly JsonElement HomeAnswer = JsonDocument.Parse(File.ReadAllText(
        Path.Combine(RepoFiles.Root, "tests", "fixtures", "refusals", "home-refusals.json"))).RootElement.GetProperty("answer").Clone();

    static IReadOnlyList<Refusal> Read(string refusals) =>
        Refusals.Read(JsonDocument.Parse("{\"refusals\":" + refusals + "}").RootElement.Clone());

    static string Sent => HomeAnswer.GetProperty("refusals")[0].GetRawText();

    /// <summary>The contract's one refusal, with one field changed (or taken out, with null).</summary>
    static string Changed(string path, string? value)
    {
        var item = System.Text.Json.Nodes.JsonNode.Parse(Sent)!.AsObject();
        var parts = path.Split('.');
        var at = item;
        foreach (var p in parts[..^1]) at = at[p]!.AsObject();
        if (value is null) at.Remove(parts[^1]); else at[parts[^1]] = value;
        return item.ToJsonString();
    }

    [Fact]
    public void Home_reads_the_contract_s_refusal_with_every_word_tafs_cloud_s()
    {
        var item = Assert.Single(Refusals.Read(HomeAnswer));
        var sent = HomeAnswer.GetProperty("refusals")[0];
        var words = sent.GetProperty("words");
        Assert.Equal(sent.GetProperty("id").GetString(), item.Id);
        Assert.Equal(sent.GetProperty("ask").GetProperty("taf").GetString(), item.AskTaf);
        Assert.Equal(sent.GetProperty("ask").GetProperty("message").GetString(), item.AskMessage);
        Assert.Equal(sent.GetProperty("taf").GetProperty("name").GetString(), item.TafName);
        Assert.Equal(new RefusalWords(words.GetProperty("title").GetString()!, words.GetProperty("body").GetString()!,
            words.GetProperty("add").GetString()!), item.Words);
        Assert.Equal("Add it to its Card", item.Words.Add);
    }

    [Theory]
    [InlineData("kind", "refusal_v2")]
    [InlineData("kind", null)]
    [InlineData("action", "open_settings")]
    [InlineData("action", null)]
    [InlineData("id", "  ")]
    [InlineData("ask.taf", "")]
    [InlineData("ask.message", " ")]
    [InlineData("words.title", null)]
    [InlineData("words.body", "")]
    [InlineData("words.add", "\u202E")]
    public void One_this_app_can_t_draw_or_act_on_is_left_out_never_the_rest(string path, string? value)
    {
        var items = Read("[" + Changed(path, value) + "," + Changed("id", "refusal:run3:browse_act") + "]");
        Assert.Equal("refusal:run3:browse_act", Assert.Single(items).Id);
    }

    [Fact]
    public void A_repeat_of_an_id_is_read_once_the_first()
    {
        var items = Read("[" + Sent + "," + Changed("words.title", "Another title") + "]");
        Assert.Equal("It needs to fill in and click on decathlon.fr", Assert.Single(items).Words.Title);
    }

    [Fact]
    public void A_list_that_doesn_t_read_is_none_and_a_wrong_entry_is_skipped()
    {
        Assert.Empty(Refusals.Read(JsonDocument.Parse("{\"refusals\":{}}").RootElement));
        Assert.Empty(Refusals.Read(JsonDocument.Parse("{}").RootElement));
        Assert.Single(Read("[1, \"x\", null, " + Sent + "]"));
    }

    [Fact]
    public void The_taf_s_name_names_Coach_only_when_it_s_the_taf_asked_about()
    {
        Assert.Null(Assert.Single(Read("[" + Changed("taf.id", "taf-bbbb0000000000000000") + "]")).TafName);
        Assert.Null(Assert.Single(Read("[" + Changed("taf", null) + "]")).TafName);
    }

    [Fact]
    public void Direction_characters_are_taken_out_of_the_words()
    {
        var item = Assert.Single(Read("[" + Changed("words.title", "\u202Edecathlon.fr") + "]"));
        Assert.Equal("decathlon.fr", item.Words.Title);
    }

    /// <summary>
    /// Attack: whoever manages a taf and may not use Coach has a refusal in Needs you's number, and no row for it. The row says what was
    /// refused to everybody it's counted for; its button, which opens Coach, is there only for someone who may use it.
    /// </summary>
    [Fact]
    public void Everybody_a_refusal_is_counted_for_has_its_row()
    {
        string App(string f) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", f)).ReplaceLineEndings("\n");
        Assert.Contains("page.ShowRefusals(sample ? [] : refusals, mayUseCoach);", App("MainWindow.Refusals.cs"));
        Assert.Contains("if (mayUseCoach)\n            {\n                var add = Button(refusal.Words.Add,", App("NeedsYouPage.xaml.cs"));
    }
}
