using System.Text.Json;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The first screens, as the shared flow has them (contracts/flows/welcome.json).</summary>
[Part("pairing")]
public class FirstPagesTests
{
    static JsonElement Flow()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/welcome.json")));
        return file.RootElement.Clone();
    }

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Fact]
    public void Two_pages_after_a_sign_in_then_Coach()
    {
        var first = FirstPages.At(FirstPages.When.SignedIn);
        Assert.Equal(["taf", "coach_page"], first.Select(p => p.Id));
        // Each leads to the next, and the last, like Skip on either, to Coach's box.
        Assert.Equal("coach_page", first[0].Go.To);
        Assert.Equal(FirstPages.Coach, first[1].Go.To);
        Assert.All(first, p => Assert.Equal(FirstPages.Coach, p.Leave.To));
        Assert.Equal("taf", first[1].Back);
        Assert.Equal(["person", "coach", "person"], first[1].Chat!.Select(c => c.From));
        Assert.Equal(["card"], FirstPages.At(FirstPages.When.FirstCard).Select(p => p.Id));
        Assert.Equal(["yes"], FirstPages.At(FirstPages.When.FirstYes).Select(p => p.Id));
    }

    /// <summary>The pages this library carries are the file's at the pin, none left out.</summary>
    [Fact]
    public void Every_page_of_the_file_is_carried_in_its_order() =>
        Assert.Equal(Flow().GetProperty("pages").GetProperty("order").EnumerateArray().Select(p => p.GetProperty("id").GetString()), FirstPages.All.Select(p => p.Id));

    [Fact]
    public void Every_button_leads_somewhere_that_is_there()
    {
        string[] ends = [FirstPages.Coach, FirstPages.Approve, FirstPages.Back];
        foreach (var p in FirstPages.All)
        {
            foreach (var to in p.Buttons.SelectMany(b => new[] { b.To, b.Read ?? b.To }))
                Assert.True(ends.Contains(to) || FirstPages.Of(to) is not null, $"{p.Id} leads to {to}");
            Assert.True(p.Back is null || FirstPages.Of(p.Back) is not null, p.Id);
        }
        Assert.All(ends, e => Assert.Null(FirstPages.Of(e)));
    }

    /// <summary>
    /// Attack: somebody new is asked for a fingerprint before they've been told what it is. No page but the one about the yes
    /// goes on to an approval, unless that one is read already.
    /// </summary>
    [Fact]
    public void Only_the_page_about_the_yes_goes_on_to_approve() =>
        Assert.All(FirstPages.All, p => Assert.Equal(p.When == FirstPages.When.FirstYes, p.Buttons.Any(b => b.Leads(yesRead: false) == FirstPages.Approve)));

    [Theory, MemberData(nameof(Shipped))]
    public void Every_page_reads_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        foreach (var p in FirstPages.All)
            foreach (var signer in Enum.GetValues<FirstPages.Signer>())
            {
                var words = p.Words(signer);
                Assert.NotEmpty(words.Body);
                var keys = new List<string?> { words.Title, words.Note?.Title, words.Note?.Body };
                keys.AddRange(words.Body);
                keys.AddRange(p.Chat?.Select(c => c.Words) ?? []);
                keys.AddRange(p.Buttons.Select(b => b.Words));
                Assert.All(keys.OfType<string>(), k => Assert.NotEmpty(w.Get(k)));
            }
    }

    [Fact]
    public void A_first_tafs_Card_has_its_page_as_the_file_says()
    {
        var cases = Flow().GetProperty("first_card").EnumerateArray().ToList();
        Assert.True(cases.Count >= 4);
        foreach (var c in cases)
        {
            var (given, expect) = (c.GetProperty("given"), c.GetProperty("expect"));
            var noCard = given.TryGetProperty("no_card", out var nc) && nc.GetBoolean();
            var (shows, goes) = FirstPages.Card(given.GetProperty("tafs_approved").GetInt32(), given.GetProperty("yes_read").GetBoolean(), noCard);
            Assert.Equal(expect.GetProperty("shows").GetBoolean(), shows);
            Assert.Equal(expect.TryGetProperty("goes_to", out var to) ? to.GetString() : null, goes);
            // The page's own way in agrees: it shows only where the file says so.
            Assert.Equal(shows, FirstPages.CardGoes(given.GetProperty("tafs_approved").GetInt32(), given.GetProperty("yes_read").GetBoolean(), noCard) is not null);
        }
    }

    /// <summary>
    /// The page about the yes shows unless tafs cloud says, whole, that it's read; its button alone says so, never Not now or
    /// a look at it by "Why?".
    /// </summary>
    [Fact]
    public void The_page_about_the_yes_shows_unless_tafs_cloud_says_its_read()
    {
        var w = WordBook.Load(SharedFiles.Strings, "en");
        var (reads, taps) = (0, 0);
        foreach (var c in Flow().GetProperty("yes").EnumerateArray())
        {
            var (id, given, expect) = (c.GetProperty("id").GetString(), c.GetProperty("given"), c.GetProperty("expect"));
            if (given.TryGetProperty("tapped", out var tapped))
            {
                taps++;
                if (tapped.GetString() != "go") { Assert.True(expect.GetProperty("sends").ValueKind == JsonValueKind.Null, id); continue; }
                Assert.Equal(Welcome.Path, expect.GetProperty("sends").GetProperty("path").GetString());
                using var body = JsonDocument.Parse(Welcome.YesSeenBody);
                Assert.Equal(JsonSerializer.Serialize(expect.GetProperty("sends").GetProperty("body")), JsonSerializer.Serialize(body.RootElement));
                continue;
            }
            reads++;
            var answer = given.GetProperty("answer");
            var read = answer.ValueKind == JsonValueKind.String ? CloudRead.Unreached(w)
                : CloudRead.Answered(w, answer.GetProperty("status").GetInt32(), answer.GetProperty("body").GetRawText());
            Assert.True(expect.GetProperty("shows").GetBoolean() == Welcome.YesShows(read), id);
        }
        Assert.True(reads >= 6 && taps >= 3, $"{reads} reads, {taps} taps");
        // No read at all is no answer, and an answer that isn't one reads as none.
        Assert.True(Welcome.YesShows(null));
        Assert.True(Welcome.YesShows(CloudRead.Answered(w, 200, """{"yes":false}""")));
    }

    /// <summary>
    /// Whether a first Card's page shows is tafs cloud's word where it says it (<c>first_card: {show}</c>), the same on every
    /// device; where it doesn't, an older tafs cloud, a read that failed or no read, none, and the app's own list decides.
    /// </summary>
    [Fact]
    public void A_first_cards_page_is_tafs_clouds_word_where_it_says_it()
    {
        var w = WordBook.Load(SharedFiles.Strings, "en");
        Assert.True(Welcome.FirstCardShows(CloudRead.Answered(w, 200, """{"welcome":{"show":false},"first_card":{"show":true}}""")));
        Assert.False(Welcome.FirstCardShows(CloudRead.Answered(w, 200, """{"first_card":{"show":false,"approved_at":"2026-12-30T10:00:00Z"}}""")));
        foreach (var none in new[]
        {
            CloudRead.Answered(w, 200, """{"welcome":{"show":false}}"""), CloudRead.Answered(w, 200, """{"first_card":true}"""),
            CloudRead.Answered(w, 200, """{"first_card":{"show":"yes"}}"""), CloudRead.Answered(w, 404, "{}"),
            CloudRead.Answered(w, 500, """{"first_card":{"show":true}}"""), CloudRead.Unreached(w),
        })
            Assert.Null(Welcome.FirstCardShows(none));
        Assert.Null(Welcome.FirstCardShows(null));
    }

    /// <summary>
    /// Attack: the first Card's page skipped for a person whose account lists someone else's approved taf, since the list is the
    /// account's and tafs cloud's word is the person's. Windows asks tafs cloud first; it goes on with nothing read only once
    /// tafs cloud has said, in this session, that they've approved a Card, and counts the list only where it said nothing.
    /// </summary>
    [Fact]
    public void A_first_cards_page_asks_tafs_cloud_before_the_accounts_list()
    {
        var code = App().Single(f => f.Name == "MainWindow.FirstYes.cs").Code;
        var body = code[code.IndexOf("Task<FirstPagesView.Left> FirstCardAsync(", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("\n    }\n", StringComparison.Ordinal)];
        var skip = body.IndexOf("if (firstCardDoneIn == sessions) return FirstPagesView.Left.Approve;", StringComparison.Ordinal);
        var read = body.IndexOf("await WelcomeReadAsync()", StringComparison.Ordinal);
        var list = body.IndexOf("home?.Tafs", StringComparison.Ordinal);
        Assert.True(skip >= 0 && read > skip && list > read, body);
        Assert.Contains("if (shows == false) firstCardDoneIn = reading;", body);
        Assert.DoesNotContain("return FirstPagesView.Left.Approve;", body[(skip + 70)..read]);
    }

    static IEnumerable<(string Name, string Code)> App() =>
        Directory.EnumerateFiles(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f)));

    /// <summary>
    /// Attack: a yes asked for with no word of what it does. Windows is asked in two places, and the phone in one, and in each the
    /// page comes before it. A new place that asks fails here until it does too. Pairing's own is this PC being added, before
    /// anybody is signed in.
    /// </summary>
    [Theory]
    [InlineData(@"new WindowsHello\(|\bWindowsHello \w+ = new\(", new[] { "NamedHello.cs", "PairingRun.cs" })]
    [InlineData(@"RequestVerificationForWindowAsync\(|RequestVerificationAsync\(", new[] { "MainWindow.xaml.cs" })]
    [InlineData(@"AskFlow\.AskAsync\(", new[] { "MainWindow.Asks.cs" })]
    [InlineData(": IPasskeyAuthenticator", new[] { "NamedHello.cs" })]
    public void A_yes_is_asked_for_only_where_the_page_comes_first(string asks, string[] places) =>
        Assert.Equal(places, App().SelectMany(f => Enumerable.Repeat(f.Name, System.Text.RegularExpressions.Regex.Count(f.Code, asks))).Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("NamedHello.cs", "Task<PasskeyAssertion> GetAssertionAsync(", "!await first()) throw new OperationCanceledException()", "inner.GetAssertionAsync(")]
    [InlineData("MainWindow.xaml.cs", "Task<StepConfirmed> ConfirmStepAsync(", "!await first()) return StepConfirmed.Cancelled", "RequestVerificationForWindowAsync(")]
    [InlineData("MainWindow.Asks.cs", "PhoneAskCalls AskCalls(", "!await YesFirstAsync(FirstPages.Signer.Phone)) return new Sent(SentKind.NotNow)", "AskFlow.AskAsync(")]
    public void The_page_comes_before_the_yes_is_asked_for(string file, string method, string page, string asks)
    {
        var code = App().Single(f => f.Name == file).Code;
        var start = code.IndexOf(method, StringComparison.Ordinal);
        var first = code.IndexOf(page, start, StringComparison.Ordinal);
        Assert.True(start > 0 && first > start && code.IndexOf(asks, start, StringComparison.Ordinal) > first, $"{file}: {method}");
    }

    /// <summary>
    /// Left for Coach, right after a sign-in or opened again from Account, the keyboard goes to Coach's box: once it's there, since
    /// it shows only when the chat is read, and from Back alone.
    /// </summary>
    [Fact]
    public void The_pages_lead_into_Coachs_box()
    {
        var window = App().Single(f => f.Name == "MainWindow.xaml.cs").Code;
        Assert.Contains("FirstPagesView.CoachChosen += () => CoachMode.Open(toBox: true);", window);
        Assert.Matches(@"FirstPagesView\.Whole\([^;]*;[^}]*CoachMode\.Open\(toBox: true\);", window);
        Assert.Contains("boxNext = toBox;", App().Single(f => f.Name == "CoachPanel.xaml.cs").Code);
        Assert.Matches(@"CoachComposer\.Visibility = [^;]*;\s*if \(boxNext && CoachComposer\.Visibility == Visibility\.Visible\)\s*\{\s*boxNext = false;[^}]*Back\.FocusState != FocusState\.Unfocused\) CoachDraft\.Focus\(",
            App().Single(f => f.Name == "CoachPanel.Chats.cs").Code);
    }

    /// <summary>
    /// Change something leads to Coach's box: the page puts the keyboard back where it was, on Approve, before it answers, and never
    /// after. The other way round, a space typed for Coach pressed Approve.
    /// </summary>
    [Fact]
    public void The_page_gives_the_keyboard_back_before_it_answers()
    {
        var view = App().Single(f => f.Name == "FirstPagesView.cs").Code;
        Assert.Matches(@"if \(over\?\.Close\(\) == true\) ended\.SetResult\(left\);", view);
        Assert.Matches(@"public bool Close\(\)\s*\{[^}]*popup\.IsOpen = false;[^}]*before\?\.Focus\([^}]*return true;\s*\}", App().Single(f => f.Name == "OverWindow.cs").Code);
        Assert.DoesNotContain("ended.TrySetResult", view);
    }

    /// <summary>Attack: a first taf's Card approved from Coach without its own page. Every Approve there starts in one method, and the page comes before anything of it.</summary>
    [Fact]
    public void A_first_tafs_Card_is_approved_only_after_its_own_page()
    {
        var code = App().Single(f => f.Name == "CoachPanel.xaml.cs").Code;
        var start = code.IndexOf("async Task ApproveAsync(CoachCard c", StringComparison.Ordinal);
        var page = code.IndexOf("await first(signer,", start, StringComparison.Ordinal);
        Assert.True(start > 0 && page > start);
        var stops = code.IndexOf("if (left != FirstPagesView.Left.Approve) return;", page, StringComparison.Ordinal);
        Assert.InRange(stops, page, code.IndexOf("await ApprovingAsync(", start, StringComparison.Ordinal));
        // For a taf with no app too, and for a Card KIFF gave no categories of: whatever has a line to read.
        Assert.Contains("OwnCard(noAppDraft ?? drafts.GetValueOrDefault(own), c.CoachTools(noAppDraft))", code);
        Assert.Contains("if (mayDo is null && lines.Count == 0) return null;", code);
        // A draft with no Card to issue gets no page, by the shared flow's no_card, read from KIFF's no_tools.
        Assert.Contains("is { NoTools: true };", code);
        Assert.Contains("FirstPages.Card(0, yesRead: false, noCard).Shows", code);
        // What a window hands Coach to approve with is called there alone.
        Assert.Equal(1, code.Split("=> approve(c, ").Length - 1);
    }

    /// <summary>What a page asks of the app beside its own pages: "Why?" by its words, and a PC that can't sign says the phone's.</summary>
    [Fact]
    public void Why_and_a_PC_that_cant_sign_are_as_the_file_says()
    {
        var pages = Flow().GetProperty("pages");
        Assert.Equal(("welcome.why", "yes"), (pages.GetProperty("why").GetProperty("words").GetString(), pages.GetProperty("why").GetProperty("opens").GetString()));
        Assert.Equal(("phone", "approve"), (pages.GetProperty("cant_sign").GetProperty("words").GetString(), pages.GetProperty("cant_sign").GetProperty("phone_added").GetString()));
        Assert.Contains("App.Words.Get(\"welcome.why\")", App().Single(f => f.Name == "ApprovalGate.cs").Code);
        Assert.Contains("FirstPages.Signer.Phone", App().Single(f => f.Name == "MainWindow.Asks.cs").Code);
    }

    /// <summary>What covers the whole app takes it away: Narrator read Home out before somebody had signed in, and behind the first pages.</summary>
    [Fact]
    public void The_app_isnt_there_behind_the_sign_in_or_the_first_pages()
    {
        var window = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs")).ReplaceLineEndings("\n");
        Assert.Contains("        Gate.Visibility = up ? Visibility.Visible : Visibility.Collapsed;\n        Nav.Visibility = up ? Visibility.Collapsed : Visibility.Visible;\n", window);
        // Shown and hidden in that one place, so neither page can go up with the app left behind it.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(window, @"Gate\.Visibility\s*="));
        Assert.Contains("                Gated(true);\n                Gate.Content = FirstPagesView.Whole(", window);
    }
}
