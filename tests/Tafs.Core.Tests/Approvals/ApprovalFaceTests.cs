using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Approvals;

/// <summary>
/// A new taf's approval as one sentence and Approve (design/one-sentence-approval-mockup): the face is the job's sentence, where it
/// works, and what KIFF marks as staying in sight; the whole Card is behind "What it may do"; and a face that left out a mark is
/// never said yes to. Every line is KIFF's, as it marks it.
/// </summary>
[Part("approvals")]
public class ApprovalFaceTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>A buying taf's lines: its connections, a purchase whose terms KIFF marks in part, a marked send, an unmarked read, a refusal.</summary>
    const string Lines = """
        [{"group":"goes_ahead","category":"connection","words":"Connects Outlook (the shop's mailbox)"},
         {"group":"goes_ahead","category":"connection","words":"Connects the test shop (the company account)"},
         {"group":"goes_ahead","category":"money","words":"Buys up to €30 a week · at the test shop · with the card ending 4242 · delivers to the office",
          "in_sight":true,"terms":[
           {"kind":"total","words":"Buys up to €30 a week","in_sight":true},
           {"kind":"shop","words":"at the test shop","in_sight":true},
           {"kind":"pays_with","words":"with the card ending 4242","in_sight":true},
           {"kind":"address","words":"delivers to the office"}]},
         {"group":"goes_ahead","category":"send","words":"Sends the order's confirmation to you","in_sight":true},
         {"group":"goes_ahead","category":"read","words":"Reads your Outlook inbox"},
         {"group":"cant","category":"send","words":"It can't write to anyone else"}]
        """;

    static AgentDraft Draft(string lines, bool says = true) => KiffDrafts.Read(JsonDocument.Parse($$$"""
        {"id":"drf_1","agent_id":"a","status":"draft","version":"v1","label":"Office pens","card_title":"Buys the office's pens when Outlook asks for them",
         "cards":[{"id":"crd_1","lines":["Buy: up to €30 a week"],"grants":[{"action":"buy","title":"Buy","tool_class":"money","kind_choices":["money"]}]}],
         "category_lines":{{{lines}}}{{{(says ? ",\"says_in_sight\":true" : "")}}}}
        """).RootElement.Clone())!;

    [Fact]
    public void The_face_is_the_sentence_where_it_works_and_what_kiff_keeps_in_sight()
    {
        var face = ApprovalFace.Of(En, Draft(Lines), next: false)!;

        Assert.Equal("Buys the office's pens when Outlook asks for them", face.Sentence);
        Assert.Equal(["Connects Outlook (the shop's mailbox)", "Connects the test shop (the company account)"], face.WorksIn);
        // The purchase as its marked terms, in order, never its address; the marked send whole; no read, no refusal.
        Assert.Equal(["Buys up to €30 a week", "at the test shop", "with the card ending 4242", "Sends the order's confirmation to you"], face.ByItself);
        Assert.True(ApprovalFace.HoldsEveryMark(face, Draft(Lines)));
    }

    /// <summary>Without KIFF's word that its lines carry the marks, or on a Card approved next, there's no face: the whole card is drawn.</summary>
    [Fact]
    public void No_face_without_kiffs_word_or_on_a_card_approved_next()
    {
        Assert.Null(ApprovalFace.Of(En, Draft(Lines, says: false), next: false));
        Assert.Null(ApprovalFace.Of(En, Draft(Lines), next: true));
        // Only KIFF's own true marks: a string isn't one.
        var stringly = Draft(Lines.Replace("\"in_sight\":true", "\"in_sight\":\"true\""));
        Assert.Empty(ApprovalFace.Of(En, stringly, next: false)!.ByItself);
    }

    /// <summary>A face that left out a line or a term KIFF marks holds no yes.</summary>
    [Fact]
    public void A_face_that_left_out_a_mark_holds_no_yes()
    {
        var draft = Draft(Lines);
        var face = ApprovalFace.Of(En, draft, next: false)!;

        Assert.False(ApprovalFace.HoldsEveryMark(face with { ByItself = face.ByItself.Where(l => !l.StartsWith("Sends", StringComparison.Ordinal)).ToList() }, draft));
        Assert.False(ApprovalFace.HoldsEveryMark(face with { ByItself = face.ByItself.Where(l => !l.Contains("4242", StringComparison.Ordinal)).ToList() }, draft));
    }

    /// <summary>The panel draws the face with the whole Card under "What it may do", and Approve waits on the face holding every mark.</summary>
    [Fact]
    public void The_panel_folds_the_whole_card_and_approve_waits_on_every_mark()
    {
        var panel = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("ApprovalFace.Of(w, shownDraft, next)", panel);
        Assert.Contains("ChatViews.Fold(folds, \"may-do \" + draftId, w.Get(\"taf.app.what_it_may_do\"), wholeCard)", panel);
        Assert.Contains("(face is null || ApprovalFace.HoldsEveryMark(face,", panel);
        foreach (var key in new[] { "approval.read_then_approve", "approval.works_in", "approval.change_or_stop" })
            Assert.Contains($"w.Get(\"{key}\")", panel);
    }
}
