using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.Missions;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>Needs you's signed-out apps (Home's <c>reconnects</c>), as the iPad's ReconnectsTests read them.</summary>
[Part("approvals")]
public class ReconnectsTests
{
    /// <summary>One as tafs cloud's reconnectsOf writes it (runtime/src/cloud/reconnects.ts).</summary>
    static string One(string taf, string grant = "\"grant\": \"grt_of\",") => $$$"""
        {"kind": "reconnect", "id": "connection:{{{taf}}}:Stripe", "taf": {"id": "{{{taf}}}", "name": "Rae"}, "vendor": "Stripe", "entry": "connector:stripe", {{{grant}}}
         "words": {"title": "Stripe needs you to sign in again", "line": "Rae can't reach Stripe until then.", "sign_in": "Sign in again"}}
        """;

    static IReadOnlyList<Reconnect> Read(params string[] rows) =>
        Reconnect.Read(JsonDocument.Parse("{\"reconnects\": [" + string.Join(',', rows) + "]}").RootElement);

    /// <summary>Two tafs signed out of one app are two rows, each with its own connection: signing one in never opens the other's.</summary>
    [Fact]
    public void Two_tafs_signed_out_of_one_app_are_two_rows_each_with_its_own_connection()
    {
        var rows = Read(One("taf_1", "\"grant\": \"grt_1\","), One("taf_2", "\"grant\": \"grt_2\","), One("taf_1", "\"grant\": \"grt_1\","));
        Assert.Equal(new[] { ("connection:taf_1:Stripe", "taf_1", "grt_1"), ("connection:taf_2:Stripe", "taf_2", "grt_2") },
            rows.Select(r => (r.Id, r.TafId, r.Grant!)).ToArray());
        Assert.Equal(("Stripe needs you to sign in again", "Rae can't reach Stripe until then.", "Sign in again"), (rows[0].Title, rows[0].Line, rows[0].SignIn));
    }

    /// <summary>
    /// tafs cloud's own answers for two tafs signed out of one app (<c>contracts/home-reconnects.json</c>): each decision of the brief opens the
    /// row of its own taf, and the one with no connection named has none to open.
    /// </summary>
    [Fact]
    public void Tafs_clouds_own_rows_and_the_briefs_decisions_name_one_another()
    {
        var answer = Tafs.Core.Contracts.ContractFile.Answer(Strings.SharedFiles.Contract("home-reconnects.json"));
        var rows = Reconnect.Read(answer);
        Assert.Equal(new[] { ("Rae", "grt_rae0000001"), ("Bo", null) }, rows.Select(r => (r.TafName, r.Grant)).ToArray());
        Assert.Equal(new[] { "Rae can't reach Outlook until then.", "Bo can't reach Outlook until then." }, rows.Select(r => r.Line).ToArray());
        var brief = Brief.Read(answer)!;
        Assert.Equal(rows.Select(r => new BriefDestination(BriefGoes.Reconnect, r.Id)).ToArray(), brief.Decisions.Select(Brief.Destination).ToArray());
    }

    [Fact]
    public void One_that_doesnt_read_whole_is_left_out_and_the_rest_stay()
    {
        var one = One("taf_1");
        var rows = Read(one.Replace("\"Stripe needs you to sign in again\"", "\" \""), one.Replace("\"reconnect\"", "\"sign_in_soon\""),
            one.Replace("\"taf\": {\"id\": \"taf_1\", \"name\": \"Rae\"},", ""), "7", One("taf_2", ""), One("taf_3", "\"grant\": \" \","));
        Assert.Equal(new[] { "taf_2", "taf_3" }, rows.Select(r => r.TafId).ToArray());
        // None named: Connect apps opens, and never another taf's connection.
        Assert.All(rows, r => Assert.Null(r.Grant));
        Assert.Empty(Reconnect.Read(JsonDocument.Parse("{}").RootElement));
    }

    /// <summary>
    /// The app asks Home for them, draws them, counts them against "Nothing is waiting", and forgets them at a sign-out; the brief's own
    /// decision opens that row's sign-in; and no press ends without a word: a sign-in, Connect apps, Home read again, or why not.
    /// </summary>
    [Fact]
    public void The_app_asks_for_them_draws_them_and_no_press_ends_without_a_word()
    {
        static string App(string file) => string.Join(' ', File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("/v1/home?can=reconnect,ran_out", HomeList.Path);
        var (window, page, brief, row) = (App("MainWindow.xaml.cs"), App("NeedsYouPage.xaml.cs"), App("MainWindow.Brief.cs"), App("MainWindow.Reconnects.cs"));
        Assert.Contains("ReadReconnects(answer);", window);
        Assert.Contains("ForgetReconnects();", window);
        Assert.Contains("NeedsYouPage.ReconnectChosen += r => _ = ReconnectAsync(r);", window);
        Assert.Contains("signInsShown + reconnectsShown + ranOutShown", page);
        Assert.Contains("ShowReconnects();", brief);
        // Counted by this app too, for when tafs cloud sends no count.
        Assert.Contains("+ reconnects.Count +", App("MainWindow.NeedsYouTotal.cs"));
        Assert.Contains("if (to.Goes == BriefGoes.Reconnect && to.Id is { } signedOut) OpenReconnect(signedOut);", brief);
        // A PC that can't approve says where it's done; on one that can, the button stands off only while a row is being signed in.
        Assert.Contains("else lines.Children.Add(Words(App.Words.Get(\"approval.device_can_not_approve_phone\"), 13, \"TafsSoft\"));", page);
        Assert.Contains("reconnecting, signsHere: ConnectingFor(again: true) is not null);", row);
        Assert.Contains("signIn.IsEnabled = busy is null;", page);
        Assert.Contains("if (reconnecting is not null || ConnectingFor(again: true) is not { } connecting) return;", row);
        // This taf's own connection, only while it still needs it.
        Assert.Contains("if (grant is null) reconnectProblem[r.Id] = why ?? w.Get(\"error.ours\");", row);
        Assert.Contains("else if (!grant.NeedsReconnect) home = true;", row);
        Assert.Contains("home = grant.TakesKey && connecting.GiveKey is not null ? await KeyDialog.ShowAsync(root, theme, app, id, connecting) : await ConnectDialog.ShowAsync(root, theme, app, id, connecting, again: true);", row);
    }
}
