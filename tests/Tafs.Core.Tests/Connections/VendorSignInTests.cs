using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>An app's own page, closed halfway: the person can still say no, or open it again, and no other card waits for it.</summary>
[Part("connections")]
public class VendorSignInTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly TimeSpan Long = TimeSpan.FromMinutes(15);
    static VendorSignIn Page() => new(new Uri("https://dashboard.stripe.com/login"), "grt_1");

    [Fact]
    public async Task A_page_that_comes_back_gives_its_code_and_takes_no_no_after_it()
    {
        var page = Page();
        var code = page.CodeAsync(Long);
        page.Came("grt_2", "another's");
        Assert.True(page.Open);
        page.Came("grt_1", "c_42");
        Assert.False(page.Open);
        Assert.False(page.End("declined"));
        Assert.Null(page.Instead);
        Assert.Equal("c_42", await code);
    }

    [Fact]
    public async Task A_no_ends_the_wait_and_a_code_after_it_is_nothing()
    {
        var page = Page();
        var code = page.CodeAsync(Long);
        Assert.True(page.End("declined"));
        page.Came("grt_1", "c_42");
        Assert.False(page.End("not now"));
        Assert.Equal("declined", page.Instead);
        // Not a TaskCanceledException, which reads as no internet.
        Assert.Equal(typeof(OperationCanceledException), (await Xunit.Record.ExceptionAsync(() => code))!.GetType());
    }

    [Fact]
    public async Task A_page_nobody_comes_back_from_ends_by_itself()
    {
        var page = Page();
        Assert.Null(await page.CodeAsync(TimeSpan.Zero));
        Assert.False(page.Open);
        Assert.False(page.End("declined"));
    }

    /// <summary>
    /// The no goes to tafs cloud as the card's answer. A sign-in reported as closed would answer Coach "failed" before it, so ending
    /// the wait confirms nothing and leaves nothing to report, by the person's session and in KIFF's window alike.
    /// </summary>
    [Fact]
    public async Task A_no_confirms_nothing_and_comes_to_nothing_to_report()
    {
        var page = Page();
        var sent = new List<string>();
        Task<(int, string)> Send(string path)
        {
            sent.Add(path.Split('/')[^1]);
            return Task.FromResult((200, """{"status": "approved", "sign_in_url": "https://dashboard.stripe.com/login"}"""));
        }
        var calls = new ConnectCalls(() => Task.FromResult<IReadOnlyList<PlanqueGrant>?>([]),
            () => Task.FromResult<OpenWindow?>(new("win_abcdefghijklmnopqrstuvwxyz", DateTimeOffset.UtcNow.AddMinutes(5), true, "device", null)),
            () => throw new InvalidOperationException(), (_, path, _) => Send(path),
            (_, _) => { page.End("declined"); return page.CodeAsync(Long); }, () => true, e => e.Message) { SessionTap = (path, _) => Send(path) };
        var planque = new ApprovalPlanque("grt_1", "d1", JsonDocument.Parse("{}").RootElement);
        await Assert.ThrowsAsync<OperationCanceledException>(() => ConnectFlow.AskedByTapAsync(En, "t_1", planque, Encoding.UTF8.GetBytes("{}"), calls));
        Assert.Single(sent);
        page = Page();
        await Assert.ThrowsAsync<OperationCanceledException>(() => ConnectFlow.AskedAsync(En, "t_1", planque, Encoding.UTF8.GetBytes("{}"), calls));
        Assert.Equal(2, sent.Count);
        Assert.DoesNotContain("confirm", sent);
    }

    [Fact]
    public void An_open_page_holds_its_own_card_alone()
    {
        var under = new ApprovalsUnderWay();
        Assert.True(under.Begin("a"));
        // Before the page is open, as Windows Hello is up: one at a time.
        Assert.True(under.Holds("b"));
        Assert.False(under.Begin("b"));
        Assert.Null(under.Page("a"));

        var page = Page();
        under.Opened("b", Page());
        Assert.Null(under.Page("b"));
        under.Opened("a", page);
        Assert.Same(page, under.Page("a"));
        Assert.True(under.Holds("a"));
        Assert.False(under.Holds("b"));
        Assert.False(under.Begin("a"));
        Assert.True(under.Begin("b"));
        Assert.Null(under.Over("b"));

        // Back with its code: no page to answer any more, and its card waits until the connection is made.
        page.Came("grt_1", "c_42");
        Assert.Null(under.Page("a"));
        Assert.True(under.Its("a"));
        Assert.Null(under.Over("a"));
        Assert.False(under.Holds("a"));
    }

    [Fact]
    public void What_the_person_said_instead_is_told_once_the_approval_is_over()
    {
        var under = new ApprovalsUnderWay();
        under.Begin("a");
        var page = Page();
        under.Opened("a", page);
        page.End("declined");
        Assert.Equal("declined", under.Over("a"));
        Assert.Null(under.Over("a"));
        Assert.True(under.Begin("a"));
        under.Clear();
        Assert.False(under.Holds("a"));
    }

    [Fact]
    public void The_card_names_the_app_whose_page_is_open()
    {
        var card = new CoachCard("sign_in", "c_1", "Sign in") { Service = "Stripe" };
        Assert.Equal(("If Stripe's sign-in page opened, finish it there and come back.", "Open Stripe's sign-in again"), SignInCard.Waits(En, card, null));
        Assert.Equal(("If the vendor's sign-in page opened, finish it there and come back.", "Open the sign-in again"), SignInCard.Waits(En, card with { Service = null }, null));
    }

    /// <summary>Both cards draw it, before anything that's off while an approval goes through, and each says its own no.</summary>
    [Fact]
    public void Both_cards_draw_the_open_page_and_every_way_to_it_tells_them()
    {
        string Source(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).Replace("\r\n", "\n");
        var panel = Source("CoachPanel.xaml.cs");
        Assert.Equal(2, panel.Split("if (approving.Page(thread.CardRef(c.Id)) is { } page)\n").Length - 1);
        Assert.Contains("\"not now\");\n            return Framed(box, failed);", panel);
        Assert.Contains("\"declined\");\n            return Framed(box, failed);", panel);
        Assert.Equal(2, panel.Split("if (instead is not null").Length - 1);
        Assert.Equal(3, (Source("MainWindow.xaml.cs") + Source("MainWindow.Connect.cs")).Split("page => CoachMode.SignInOpened(card.Id, page)").Length - 1);
    }
}
