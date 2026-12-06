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
}
