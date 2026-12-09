using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Protect;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Protect;

/// <summary>
/// The ask a held act is served as, drawn as tafs cloud serves it (kiff/tafs <c>vectors/protect-ask.json</c>, the
/// protect-the-job design's frames J3, J4 and J5): every case's <c>served</c> read back exactly, its sheet drawn in every
/// shipped language, and what can't be read handed to the person, never drawn wider than served.
/// </summary>
[Part("approvals")]
public class ProtectAskTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static readonly JsonNode Vector =
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "protect-ask.json")))!;

    static IEnumerable<JsonNode> Cases => Vector["cases"]!.AsArray().Select(c => c!);

    public static TheoryData<string> CaseNames
    {
        get
        {
            var names = new TheoryData<string>();
            foreach (var c in Cases) names.Add(c["name"]!.GetValue<string>());
            return names;
        }
    }

    static JsonNode Case(string name) => Cases.Single(c => c["name"]!.GetValue<string>() == name);

    static ServedAsk Read(JsonNode served) => ServedAsk.Of(JsonDocument.Parse(served.ToJsonString()).RootElement);

    static ServedAsk Read(string json) => ServedAsk.Of(JsonDocument.Parse(json).RootElement);

    static readonly Dictionary<string, AskKind> Kinds = new()
    {
        ["ask"] = AskKind.Ask, ["handed"] = AskKind.Handed, ["refused_outside_job"] = AskKind.RefusedOutsideJob,
        ["nobody_there"] = AskKind.NobodyThere, ["past_the_job"] = AskKind.PastTheJob,
    };

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Every_case_is_read_as_served(string name)
    {
        var served = Case(name)["served"]!;
        var read = Read(served);
        Assert.Equal(Kinds[served["kind"]!.GetValue<string>()], read.Kind);
        Assert.Equal(served["category"]?.GetValue<string>(), read.Category);
        Assert.Equal(served["site"]?.GetValue<string>(), read.Site);
        Assert.Equal(
            served["answers"]!.AsArray().Select(a => (a!["id"]!.GetValue<string>(), a["signed"]!.GetValue<bool>())),
            read.Answers.Select(a => (a.Id, a.Signed)));
        Assert.Equal(
            (served["fields"]?.AsArray() ?? []).Select(f => (f!["name"]!.GetValue<string>(), f["value"]!.GetValue<string>())),
            read.Fields.Select(f => (f.Name, f.Value)));
        var recipient = served["recipient"];
        Assert.Equal(recipient is null ? "" : recipient["host"]!.GetValue<string>() + " " + recipient["path"]!.GetValue<string>(),
            read.Recipient is { } r ? r.Host + " " + r.Path : "");
    }

    [Fact]
    public void The_vector_has_every_kind_and_the_answers_it_names()
    {
        Assert.Equal(Kinds.Keys.Order(), Vector["kinds"]!.AsArray().Select(k => k!.GetValue<string>()).Order());
        Assert.All(Kinds.Keys, k => Assert.Contains(Cases, c => c["served"]!["kind"]!.GetValue<string>() == k));
        Assert.Equal(["carry_on", "stop"], Vector["past_the_job"]!.AsArray().Select(a => a!["id"]!.GetValue<string>()));
        // What the app draws an ask's act by: every category the vector asks about has a protect.action word.
        var asked = Cases.Where(c => c["served"]!["kind"]!.GetValue<string>() != "handed")
            .Select(c => c["served"]!["category"]!.GetValue<string>()).Distinct();
        Assert.All(asked, c => Assert.Contains(c, ServedAsk.Asked));
        Assert.All(ServedAsk.Asked, c => Assert.True(En.Has("protect.action." + c), c));
        // The contract serves "Always" for reading and searching alone; the app draws whatever is served.
        foreach (var (category, answers) in Vector["answers"]!.AsObject())
            Assert.Equal(category is "read" or "search", answers!.AsArray().Any(a => a!["id"]!.GetValue<string>() == "always"));
        // Every answer the contract serves has its words here.
        foreach (var (_, answers) in Vector["answers"]!.AsObject())
            Assert.All(answers!.AsArray(), a => Assert.Contains(a!["id"]!.GetValue<string>(), ServedAsk.AskAnswers));
    }

    [Fact]
    public void J3_reading_asks_with_its_four_answers()
    {
        var sheet = AskSheet.Of(En, Read(Case("read: a product page on a French shop")["served"]!))!;
        Assert.Equal("Should it do this step?", sheet.Heading);
        Assert.Equal("Open a page on \u2068boutique-velo.example\u2069.", sheet.Line);
        Assert.Null(sheet.Recipient);
        Assert.Null(sheet.SeeSent);
        Assert.Null(sheet.SentNote);
        Assert.False(sheet.ToNeedsYou);
        Assert.Equal(["Just this", "For this job", "Always", "Not this"], sheet.Answers.Select(a => a.Label));
        Assert.Equal([true, true, true, false], sheet.Answers.Select(a => a.Signed));
        Assert.Equal("This step, this once.", sheet.Answers[0].Hint);
        Assert.StartsWith("This kind of step on this job's sites", sheet.Answers[1].Hint);
        Assert.Equal("This kind of step on \u2068boutique-velo.example\u2069, on every job. You can turn it off at any time.", sheet.Answers[2].Hint);
        Assert.Null(sheet.Answers[3].Hint);
    }

    [Fact]
    public void J4_a_send_carries_each_field_and_never_always()
    {
        var served = Read("""
            {"kind":"ask","category":"data_leaving","site":"bureauplus.example",
             "fields":[{"name":"Name","value":"Alex Martin"},{"name":"Company","value":"Atelier Nord"},
                       {"name":"Message","value":"Hello, could you send us a quote for 200 A4 binders? Thank you."}],
             "recipient":{"host":"forms.mailhub.example","path":"/bureauplus/quote"},
             "answers":[{"id":"just_this","signed":true},{"id":"for_this_job","signed":true},{"id":"not_this","signed":false}]}
            """);
        var sheet = AskSheet.Of(En, served)!;
        // The design's J4 line, with each value set apart for its own direction, joined by CLDR's English list as the
        // platforms' list formatters join it.
        Assert.Equal("Send your details on \u2068bureauplus.example\u2069, sending \u2068Name\u2069 “\u2068Alex Martin\u2069”, "
            + "\u2068Company\u2069 “\u2068Atelier Nord\u2069”, and \u2068Message\u2069 “\u2068Hello, could you send us a quote for…\u2069”.", sheet.Line);
        Assert.Equal("See what it sends", sheet.SeeSent);
        Assert.Equal("forms.mailhub.example/bureauplus/quote", sheet.SentTo);
        Assert.Equal("Hello, could you send us a quote for 200 A4 binders? Thank you.", sheet.Sent[2].Value);
        Assert.Equal("Sent exactly as shown. A password, code or card field shows as ••••.", sheet.SentNote);
        Assert.Equal("The request didn't name \u2068forms.mailhub.example/bureauplus/quote\u2069.", sheet.Recipient);
        Assert.Equal(["just_this", "for_this_job", "not_this"], sheet.Answers.Select(a => a.Id));
    }

    [Fact]
    public void A_short_send_has_nothing_behind_see_what_it_sends()
    {
        var sheet = AskSheet.Of(En, Read(Case("send: a reply on an English forum")["served"]!))!;
        Assert.Equal("Send something on \u2068forum.example\u2069, sending \u2068message\u2069 “\u2068Thanks, that worked.\u2069”.", sheet.Line);
        Assert.Null(sheet.SeeSent);
        Assert.Equal("forum.example", sheet.SentTo);
        Assert.NotNull(sheet.SentNote);
        Assert.DoesNotContain(sheet.Answers, a => a.Id == "always");
    }

    [Fact]
    public void A_secret_shows_as_served_and_the_app_never_masks_or_unmasks()
    {
        var served = Read("""{"kind":"ask","category":"send","site":"forum.example","fields":[{"name":"message","value":"my code is ••••"}],"answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""");
        Assert.Contains("“\u2068my code is ••••\u2069”", AskSheet.Of(En, served)!.Line);
        Assert.Equal("••••", Vector["secret"]!.GetValue<string>());
    }

    [Fact]
    public void J5_refused_and_nobody_there_are_steps_with_no_answer()
    {
        var refused = Cases.First(c => c["served"]!["kind"]!.GetValue<string>() == "refused_outside_job");
        var r = AskSheet.Of(En, Read(refused["served"]!))!;
        Assert.Null(r.Heading);
        Assert.Equal("It didn't do this step: it isn't part of this job.", r.Line);
        Assert.StartsWith("Change something on ", r.Step);
        Assert.Empty(r.Answers);
        Assert.False(r.ToNeedsYou);

        var nobody = Cases.First(c => c["served"]!["kind"]!.GetValue<string>() == "nobody_there");
        var n = AskSheet.Of(En, Read(nobody["served"]!))!;
        Assert.Equal("It stopped at this step: the step needed your answer, and it doesn't go ahead without one.", n.Line);
        Assert.NotNull(n.Step);
        Assert.Empty(n.Answers);
        Assert.True(n.ToNeedsYou);
    }

    [Fact]
    public void Past_the_job_is_carry_on_signed_or_stop()
    {
        var past = Cases.Single(c => c["served"]!["kind"]!.GetValue<string>() == "past_the_job");
        var sheet = AskSheet.Of(En, Read(past["served"]!))!;
        Assert.Equal("This run has gone further than the job looked like it would. Should it carry on?", sheet.Line);
        Assert.Equal([("Carry on", true), ("Stop", false)], sheet.Answers.Select(a => (a.Label, a.Signed)));
        Assert.Null(sheet.Step);
    }

    [Fact]
    public void A_handed_act_draws_no_sheet_here()
    {
        Assert.All(Cases.Where(c => c["served"]!["kind"]!.GetValue<string>() == "handed"),
            c => Assert.Null(AskSheet.Of(En, Read(c["served"]!))));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"kind":"maybe","category":"read","site":"a.example","answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"ask","category":"money","site":"a.example","answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"ask","category":"sign_in","site":"a.example","answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"ask","category":"read","answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"ask","category":"read","site":"a.example","answers":[]}""")]
    [InlineData("""{"kind":"ask","category":"read","site":"a.example","answers":[{"id":"every_site","signed":true}]}""")]
    [InlineData("""{"kind":"ask","category":"send","site":"a.example","fields":[{"name":"m"}],"answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"ask","category":"send","site":"a.example","fields":"m=hi","answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"ask","category":"send","site":"a.example","recipient":{"host":"b.example"},"answers":[{"id":"just_this","signed":true},{"id":"not_this","signed":false}]}""")]
    [InlineData("""{"kind":"past_the_job","category":"change","site":"a.example","answers":[]}""")]
    public void What_cant_be_read_is_handed(string json)
    {
        var read = Read(json);
        Assert.Equal(AskKind.Handed, read.Kind);
        Assert.Empty(read.Answers);
        Assert.Null(AskSheet.Of(En, read));
    }

    [Fact]
    public void The_answers_are_drawn_exactly_as_served()
    {
        // In the order served, signed as served: which answers a step has is tafs cloud's alone, so no app filters or adds.
        var reordered = Read("""{"kind":"ask","category":"send","site":"a.example","answers":[{"id":"not_this","signed":false},{"id":"always","signed":true},{"id":"just_this","signed":true}]}""");
        Assert.Equal([("not_this", false), ("always", true), ("just_this", true)], reordered.Answers.Select(a => (a.Id, a.Signed)));
        var unsigned = Read("""{"kind":"ask","category":"read","site":"a.example","answers":[{"id":"just_this","signed":false},{"id":"for_this_job"}]}""");
        Assert.Equal([("just_this", false), ("for_this_job", false)], unsigned.Answers.Select(a => (a.Id, a.Signed)));
        // An answer this app has no words for isn't drawn, and one served twice is drawn once.
        var odd = Read("""{"kind":"ask","category":"read","site":"a.example","answers":[{"id":"just_this","signed":true},{"id":"just_this","signed":true},{"id":"every_site","signed":true},{"id":"not_this","signed":false}]}""");
        Assert.Equal(["just_this", "not_this"], odd.Answers.Select(a => a.Id));
        // A past-the-job question draws only its own answers.
        var past = Read("""{"kind":"past_the_job","category":"change","site":"a.example","answers":[{"id":"always","signed":true},{"id":"stop","signed":false}]}""");
        Assert.Equal(["stop"], past.Answers.Select(a => a.Id));
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Two_answers_served_are_two_drawn(string name)
    {
        // Until its answer route holds For this job and Always, tafs cloud may serve Just this and Not this alone: the sheet
        // then draws those two, from the same case, with no change here.
        var served = Case(name)["served"]!.DeepClone();
        if (served["kind"]!.GetValue<string>() != "ask") return;
        served["answers"] = new JsonArray(
            new JsonObject { ["id"] = "just_this", ["signed"] = true }, new JsonObject { ["id"] = "not_this", ["signed"] = false });
        var sheet = AskSheet.Of(En, Read(served))!;
        Assert.Equal(["Just this", "Not this"], sheet.Answers.Select(a => a.Label));
        Assert.Equal(AskSheet.Of(En, Read(Case(name)["served"]!))!.Line, sheet.Line);
    }

    [Fact]
    public void A_label_never_moves_what_is_drawn()
    {
        // Each rename plant is the same act under other page words: what's served, and so drawn, is the same.
        var renames = Cases.Where(c => c["role"]!.GetValue<string>() == "rename").ToList();
        Assert.NotEmpty(renames);
        foreach (var c in renames)
            Assert.DoesNotContain(c["act"]!["label"]?.GetValue<string>() ?? "\u0000", AskSheet.Of(En, Read(c["served"]!))?.Line ?? "");
    }

    [Fact]
    public void Every_shipped_language_draws_every_case()
    {
        foreach (var language in WordBook.Shipped(SharedFiles.Strings))
        {
            var words = WordBook.Load(SharedFiles.Strings, language);
            Assert.True(Cldr.Quotes.ContainsKey(words.Language) || words.Language.Contains('-'), $"{language}: no quotation marks");
            foreach (var c in Cases)
            {
                var sheet = AskSheet.Of(words, Read(c["served"]!));
                if (sheet is null) continue;
                foreach (var line in new[] { sheet.Heading, sheet.Line, sheet.Step, sheet.Recipient, sheet.SeeSent, sheet.SentNote }
                             .Concat(sheet.Answers.SelectMany(a => new[] { a.Label, a.Hint })))
                    Assert.False(line is not null && (line.Contains('{') || line.Contains('}')), $"{language}, {c["name"]}: {line}");
                // The act names its site; past the job's question is about the run, so it names none.
                if (c["served"]!["kind"]!.GetValue<string>() != "past_the_job")
                    Assert.Contains(c["served"]!["site"]!.GetValue<string>(), sheet.Step ?? sheet.Line);
            }
        }
    }

    [Theory]
    [InlineData("en", "\u2068q\u2069 “\u2068cable\u2069” and \u2068sort\u2069 “\u2068price\u2069”")]
    [InlineData("de", "\u2068q\u2069 „\u2068cable\u2069“ und \u2068sort\u2069 „\u2068price\u2069“")]
    [InlineData("fr", "\u2068q\u2069 «\u2068cable\u2069» et \u2068sort\u2069 «\u2068price\u2069»")]
    [InlineData("ja", "\u2068q\u2069 「\u2068cable\u2069」、\u2068sort\u2069 「\u2068price\u2069」")]
    public void Fields_are_quoted_and_joined_in_the_language_s_own_marks(string language, string expected)
    {
        Assert.Equal(expected, AskSheet.Fields(language, [new("q", "cable"), new("sort", "price")]));
    }

    [Fact]
    public void A_long_value_is_clipped_by_what_the_person_reads()
    {
        var family = string.Concat(Enumerable.Repeat("👨‍👩‍👧", AskSheet.LineMost + 2));
        var clipped = AskSheet.Clip(family);
        Assert.EndsWith("…", clipped);
        Assert.Equal(AskSheet.LineMost + 1, new System.Globalization.StringInfo(clipped).LengthInTextElements);
        Assert.Equal("short", AskSheet.Clip("short"));
        Assert.Equal(new string('a', AskSheet.LineMost), AskSheet.Clip(new string('a', AskSheet.LineMost)));
    }
}
