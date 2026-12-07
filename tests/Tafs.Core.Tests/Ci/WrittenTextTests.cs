using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// What a person wrote or will send (a knock's body, a case's sender, subject, messages and attachment names, a held draft)
/// is drawn with <c>Written</c>, in its own direction, never with <c>Words</c>, which takes the layout's: under Arabic, an
/// English draft would otherwise draw its full stop on the left, and a draft must read as it would go.
/// </summary>
[Part("ci")]
public class WrittenTextTests
{
    static readonly Regex WordsCall = new(@"\bWords\(\s*([^,]+),");

    [Theory]
    [InlineData("TafPage.Cases.cs", new[] { "row.Who", "subject", "c.Who", "m.Who", "text", "name", "draft.Subject", "draft.Text" })]
    [InlineData("TafPage.Doors.cs", new[] { "knock.Text" })]
    public void What_a_person_wrote_is_drawn_as_written(string file, string[] written)
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));
        var words = WordsCall.Matches(code).Select(m => m.Groups[1].Value.Trim()).ToHashSet();
        foreach (var value in written)
        {
            Assert.DoesNotContain(value, words);
            Assert.Contains($"Written({value},", code);
        }
    }

    /// <summary>The held mail above Approve once: each value, the body and a file's label as they leave.</summary>
    [Fact]
    public void The_held_mail_reads_as_it_will_leave()
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "NeedsYouPage.xaml.cs"));
        var start = code.IndexOf("static UIElement HeldMailBlock(", StringComparison.Ordinal);
        var block = code[start..code.IndexOf("return block;", start, StringComparison.Ordinal)];
        foreach (var sent in new[] { "Sent(value,", "Sent(mail.Body,", "Sent(label, 13," }) Assert.Contains(sent, block);
        foreach (var line in new[] { "Line(value,", "Line(mail.Body,", "Line(label, 13," }) Assert.DoesNotContain(line, block);
        Assert.Contains("TextReadingOrder = TextReadingOrder.DetectFromContent", block);
    }

    [Fact]
    public void The_draft_s_edit_box_reads_in_its_own_direction()
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "TafPage.Cases.cs"));
        var box = code[code.IndexOf("box = new TextBox", StringComparison.Ordinal)..];
        Assert.Contains("TextReadingOrder = TextReadingOrder.DetectFromContent", box[..box.IndexOf("};", StringComparison.Ordinal)]);
    }

    static readonly Regex Helper = new(@"TextBlock (Words|Line)\(string text[^)]*\)");

    /// <summary>
    /// Every one of the app's line helpers (<c>Words</c>, <c>Line</c>) lays its line out with <c>App.ReadingOrder</c>, or is
    /// built on one that does: in a right-to-left layout only a line with a bidi R or AL character takes the layout's
    /// direction, so a taf's English name drawn alone keeps its "?" at its end, as on Linux.
    /// </summary>
    [Fact]
    public void Every_line_helper_takes_its_direction_from_the_line()
    {
        var helpers = 0;
        foreach (var path in Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs"))
        {
            var code = File.ReadAllText(path);
            foreach (Match m in Helper.Matches(code))
            {
                helpers++;
                var body = code[m.Index..code.IndexOf(';', m.Index)];
                Assert.True(body.Contains("App.ReadingOrder(text)") || Regex.IsMatch(body, @"=\s*(Words|Line)\(text,"),
                    $"{Path.GetFileName(path)}: {m.Value} lays its line out without App.ReadingOrder");
            }
        }
        Assert.True(helpers >= 20, $"only {helpers} line helpers found");
    }

    static readonly Regex LaidOutLine = new(@"Text = (?<text>(?:(?!, TextReadingOrder).)+), TextReadingOrder = App\.ReadingOrder\(");

    /// <summary>
    /// Every line laid out with <c>App.ReadingOrder</c> draws its text through <c>App.Drawn</c> (or with no direction mark at
    /// all, <c>Locale.WithoutDirection</c>): a line that reads in its own direction would otherwise be turned right to left by
    /// a leading U+200F or U+061C, which the one right-to-left rule says never decides.
    /// </summary>
    [Fact]
    public void Every_line_in_its_own_direction_is_drawn_without_a_deciding_mark()
    {
        var lines = 0;
        foreach (var path in Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs"))
        {
            var code = File.ReadAllText(path);
            foreach (Match m in LaidOutLine.Matches(code))
            {
                lines++;
                var text = m.Groups["text"].Value;
                Assert.True(text.StartsWith("App.Drawn(", StringComparison.Ordinal) || text.StartsWith("Locale.WithoutDirection(", StringComparison.Ordinal),
                    $"{Path.GetFileName(path)}: \"{m.Value}\" draws its text without App.Drawn");
            }
        }
        Assert.True(lines >= 30, $"only {lines} lines laid out with App.ReadingOrder found");
        foreach (var (file, set) in new[] { ("TafPage.xaml.cs", "NameText.Text = App.Drawn(head.Name);"), ("HaltPage.xaml.cs", "TafName.Text = App.Drawn(") })
            Assert.Contains(set, File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)));
    }

    /// <summary>A taf's name drawn on its own (the taf's header, the list, Needs you, Halt) reads in its own direction.</summary>
    [Theory]
    [InlineData("TafPage.xaml.cs", "NameText.TextReadingOrder = App.ReadingOrder(head.Name);")]
    [InlineData("HaltPage.xaml.cs", "TafName.TextReadingOrder = App.ReadingOrder(TafName.Text);")]
    [InlineData("MainWindow.Order.cs", "Text = App.Drawn(taf.Name), TextReadingOrder = App.ReadingOrder(taf.Name),")]
    [InlineData("NeedsYouPage.xaml.cs", "Text = App.Drawn(taf.Name), TextReadingOrder = App.ReadingOrder(taf.Name),")]
    public void A_taf_s_name_reads_in_its_own_direction(string file, string line) =>
        Assert.Contains(line, File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)));

    /// <summary>
    /// A name drawn on its own outside the line helpers reads in its own direction too: a file's, a calendar event's, a
    /// device's and a passkey's, a Slack channel's, an app's, a group's and a member's, a taf's in the sidebar and a tool's
    /// vendor. Under Arabic an English "Q4 plan?" keeps its "?" at its end.
    /// </summary>
    [Theory]
    [InlineData("AttachTray.cs", "Text = App.Drawn(f.Name), TextReadingOrder = App.ReadingOrder(f.Name),")]
    [InlineData("ChatViews.cs", "Text = App.Drawn(file.Name), TextReadingOrder = App.ReadingOrder(file.Name),")]
    [InlineData("CalendarPage.xaml.cs", "Text = App.Drawn(said), TextReadingOrder = App.ReadingOrder(said),")]
    [InlineData("CalendarPage.xaml.cs", "Text = App.Drawn(e.Name), TextReadingOrder = App.ReadingOrder(e.Name),")]
    [InlineData("DevicesPage.xaml.cs", "var shown = Devices.Name(w, device);")]
    [InlineData("DevicesPage.xaml.cs", "var shown = Passkeys.Name(w, passkey);")]
    [InlineData("TafPage.SlackDoor.cs", "Text = App.Drawn(channelName), TextReadingOrder = App.ReadingOrder(channelName)")]
    [InlineData("TafPage.xaml.cs", "Text = App.Drawn(app.Name), TextReadingOrder = App.ReadingOrder(app.Name),")]
    [InlineData("PeoplePage.xaml.cs", "var shown = People.ShownName(w, group);")]
    [InlineData("PeoplePage.xaml.cs", "Text = App.Drawn(label), TextReadingOrder = App.ReadingOrder(label),")]
    [InlineData("MainWindow.xaml.cs", "Text = App.Drawn(taf.Taf), TextReadingOrder = App.ReadingOrder(taf.Taf),")]
    [InlineData("CoachPanel.Shape.cs", "Text = App.Drawn(tool.Vendor), TextReadingOrder = App.ReadingOrder(tool.Vendor),")]
    public void A_name_drawn_alone_reads_in_its_own_direction(string file, string line) =>
        Assert.Contains(line, File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)));

    /// <summary>Each name the Devices and People pages show is laid out from that name (<c>shown</c>), never the layout's.</summary>
    [Theory]
    [InlineData("DevicesPage.xaml.cs", 2)]
    [InlineData("PeoplePage.xaml.cs", 1)]
    public void A_shown_name_s_order_is_its_own(string file, int sites) =>
        Assert.Equal(sites, Regex.Matches(File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)),
            @"Text = App\.Drawn\(shown\), TextReadingOrder = App\.ReadingOrder\(shown\)").Count);

    /// <summary>What a person types into the Buying form (a name, an address, a VAT number) reads in its own direction.</summary>
    [Fact]
    public void The_buying_form_s_fields_read_as_typed()
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "BuyingPage.xaml.cs"));
        var field = code[code.IndexOf("static TextBox Field(", StringComparison.Ordinal)..];
        Assert.Contains("TextReadingOrder = TextReadingOrder.DetectFromContent", field[..field.IndexOf("return box;", StringComparison.Ordinal)]);
    }
}
