using System.Text;
using System.Text.Json;
using Tafs.Core.Account;
using ContractFile = Tafs.Core.Contracts.ContractFile;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Account;

/// <summary>Account's AI-data consent and Coach's "Show suggestions", as tafs cloud sends them.</summary>
[Part("account")]
public class AccountSettingsTests
{
    static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void The_consent_reads_with_its_words_and_allows_its_version()
    {
        var c = AiConsent.Read(J("""{"consent":{"given":false,"version":"2026-11","words":{"title":"Your data and the AI","lines":["Coach reads your chats."," ",3],"allow":"Allow","not_now":"Not now","withdraw":"Withdraw","given":"AI use allowed"}}}"""))!;
        Assert.Equal((false, "2026-11", "Your data and the AI", "Allow"), (c.Given, c.Version, c.Words.Title, c.Words.Allow));
        Assert.Equal(["Coach reads your chats."], c.Words.Lines);
        Assert.True(c.Drawable);
        Assert.Equal("""{"version":"2026-11"}""", Encoding.UTF8.GetString(c.AllowBody()));

        var given = AiConsent.Read(J("""{"consent":{"given":true,"version":"2026-11","words":{"given":"AI use allowed","withdraw":"Withdraw"}}}"""))!;
        Assert.True(given is { Given: true, Drawable: true });
        // Nothing to draw without its words or version; another shape is none.
        Assert.False(AiConsent.Read(J("""{"consent":{"given":true,"version":"v"}}"""))!.Drawable);
        Assert.False(AiConsent.Read(J("""{"consent":{"given":false,"words":{"title":"t","allow":"a"}}}"""))!.Drawable);
        Assert.Null(AiConsent.Read(J("""{"consent":"yes"}""")));
    }

    /// <summary>
    /// A yes still counted at an earlier version is asked again once, as Android's <c>upgradeDrawable</c>, read on tafs cloud's own
    /// cases: what's new and the current lines; Not now posts its version to upgrade-seen, and then no upgrade is served, so nothing
    /// asks again; a yes at the current version, or none, has nothing to show.
    /// </summary>
    [Fact]
    public void A_yes_at_an_earlier_version_is_asked_again_once_with_whats_new()
    {
        var cases = ContractFile.Cases(SharedFiles.Contract("ai-consent.json"));
        AiConsent Case(string name) => AiConsent.Read(cases.Single(c => c.Name == name).Body)!;

        var earlier = Case("an earlier yes, with what's new");
        var version = earlier.Version;
        Assert.True(earlier is { Given: true, UpgradeDrawable: true });
        Assert.Equal("4", earlier.GivenVersion);
        Assert.StartsWith("Said more clearly:", earlier.Upgrade!.WhatsNew);
        Assert.Equal(7, earlier.Upgrade.Lines.Count);
        Assert.Equal($$"""{"version":"{{version}}"}""", Encoding.UTF8.GetString(earlier.UpgradeSeenBody()));
        Assert.Equal("/v1/me/ai-consent/upgrade-seen", AiConsent.UpgradeSeenPath);

        // Not now kept: the yes stands, at its version, and nothing is served to show again.
        var seen = Case("an earlier yes, Not now on what's new");
        Assert.True(seen is { Given: true, GivenVersion: "4", Upgrade: null, UpgradeDrawable: false });
        // A yes at the current version, and no yes at all, have no what's new.
        Assert.False(Case("given").UpgradeDrawable);
        Assert.False(Case("not given yet").UpgradeDrawable);
        // What's new that draws nothing, or no line, is no screen.
        Assert.False(AiConsent.Read(J("""{"consent":{"given":true,"version":"5","given_version":"4","words":{"given":"g","allow":"Allow"},"upgrade":{"whats_new":" ","lines":["l"]}}}"""))!.UpgradeDrawable);
        Assert.False(AiConsent.Read(J("""{"consent":{"given":true,"version":"5","given_version":"4","words":{"given":"g","allow":"Allow"},"upgrade":{"whats_new":"New","lines":[]}}}"""))!.UpgradeDrawable);
        Assert.True(AiConsent.Read(J("""{"consent":{"given":true,"version":"5","given_version":"4","words":{"title":"t","given":"g","allow":"Allow","not_now":"Not now"},"upgrade":{"whats_new":"New","lines":["l"]}}}"""))!.UpgradeDrawable);
        // A whole screen, as Android's: no title, or no Not now, is none (Cancel never stands for Not now).
        Assert.False(AiConsent.Read(J("""{"consent":{"given":true,"version":"5","given_version":"4","words":{"given":"g","allow":"Allow","not_now":"Not now"},"upgrade":{"whats_new":"New","lines":["l"]}}}"""))!.UpgradeDrawable);
        Assert.False(AiConsent.Read(J("""{"consent":{"given":true,"version":"5","given_version":"4","words":{"title":"t","given":"g","allow":"Allow"},"upgrade":{"whats_new":"New","lines":["l"]}}}"""))!.UpgradeDrawable);
    }

    /// <summary>
    /// As the iPad's <c>TafsCloud.refusal</c>: a turn refused for want of the consent carries its screen and says so once, for
    /// the window to put it up; an older screen's refused yes carries the new words, with no screen of its own.
    /// </summary>
    [Fact]
    public void A_turn_refused_for_the_consent_asks_for_it_once()
    {
        var en = WordBook.Load(SharedFiles.Strings, "en");
        var cases = ContractFile.Cases(SharedFiles.Contract("ai-consent.json"));
        var asked = new List<AiConsent>();
        void Ask(AiConsent c) => asked.Add(c);
        CloudRead.ConsentRequired += Ask;
        try
        {
            var turn = cases.First(c => c.Status == 403);
            // The version tafs cloud serves today, read from the contract rather than written here.
            var version = turn.Body.GetProperty("consent").GetProperty("version").GetString();
            var refused = CloudRead.Refused(en, turn.Status, turn.Body.GetRawText());
            Assert.True(refused.AsksConsent);
            Assert.Equal((version, "Your data and the AI"), (refused.Consent!.Version, refused.Consent.Words.Title));
            Assert.Equal("Allow AI use first: Coach and your tafs need it to answer.", refused.Why);
            Assert.Equal(new Refusal(refused.Why!, null, Consent: true, Status: 403), Refusal.Of(refused, "x"));
            Assert.Equal(version, Assert.Single(asked, c => c == refused.Consent).Version);

            var older = cases.First(c => c.Status == 409);
            var newer = CloudRead.Refused(en, older.Status, older.Body.GetRawText());
            Assert.Equal(version, newer.Consent?.Version);
            Assert.False(newer.AsksConsent);
            Assert.DoesNotContain(newer.Consent, asked);

            // A consent it can't draw, or none, asks nothing.
            Assert.False(CloudRead.Refused(en, 403, """{"code":"ai_consent_required","consent":{"given":false}}""").AsksConsent);
            Assert.False(Refusal.Of(CloudRead.Refused(en, 403, """{"code":"ai_consent_required"}"""), "x").Consent);
        }
        finally { CloudRead.ConsentRequired -= Ask; }
    }

    [Fact]
    public void Suggestions_read_on_unless_tafs_cloud_says_off()
    {
        Assert.Equal(new Suggestions(false, "Coach won't offer recipes."), Suggestions.Read(J("""{"suggestions":{"show":false,"reason":"off","words":"Coach won't offer recipes."}}""")));
        Assert.True(Suggestions.Read(J("""{"suggestions":{"reason":"on"}}"""))!.Show);
        Assert.Null(Suggestions.Read(J("[]")));
        Assert.Equal("""{"show":true}""", Encoding.UTF8.GetString(Suggestions.Body(true)));
    }

    /// <summary>Words that draw nothing are none (table B, B2g/B2h): no consent screen, so no Allow under blank words.</summary>
    [Fact]
    public void Consent_words_that_draw_nothing_are_no_screen()
    {
        static AiConsent Of(bool given, string title, string allow = "Allow", string givenWords = "AI use: allowed", string line = "L") =>
            new(given, "1", new AiConsentWords(title, [line], allow, "Not now", "", givenWords));
        Assert.True(Of(false, "T").Drawable);
        Assert.False(Of(false, "\u200B").Drawable);
        Assert.False(Of(false, "T", allow: "\u2060\uFEFF \u200E").Drawable);
        Assert.False(Of(true, "T", givenWords: "\u200B").Drawable);
        // No line that says what's allowed: no Allow above it.
        Assert.False(Of(false, "T", line: "\u200B").Drawable);
        Assert.False(new AiConsent(false, "1", new AiConsentWords("T", [], "Allow", "Not now", "", "")).Drawable);
        // A line of only characters that draw nothing isn't kept as a row.
        var read = AiConsent.Read(J("""{"consent":{"given":false,"version":"v","words":{"title":"T","lines":["What it keeps","\u200B"],"allow":"Allow","not_now":"Not now"}}}"""))!;
        Assert.Equal(["What it keeps"], read.Words.Lines);
    }
}
