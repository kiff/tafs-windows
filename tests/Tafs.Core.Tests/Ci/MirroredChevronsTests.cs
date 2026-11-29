using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// Right to left (Arabic, Hebrew, Urdu): every chevron and back arrow the app draws points the reading way, so a row's chevron
/// points left and Back points right. Each Segoe Fluent chevron (E76B, E76C) is a FontIcon with MirroredWhenRightToLeft, in
/// the markup and in code; a TextBlock holding one wouldn't mirror (Account's rows did, and the Overview's Needs you row).
/// </summary>
[Part("ci")]
public class MirroredChevronsTests
{
    static readonly Regex Chevron = new(@"E76[BC]", RegexOptions.IgnoreCase);

    [Fact]
    public void Every_chevron_mirrors_right_to_left()
    {
        var app = Path.Combine(RepoFiles.Root, "src", "Tafs.App");
        var unmirrored = new List<string>();
        foreach (var file in Directory.EnumerateFiles(app, "*.*", SearchOption.TopDirectoryOnly)
                     .Where(f => f.EndsWith(".xaml") || f.EndsWith(".cs")))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!Chevron.IsMatch(lines[i]) || lines[i].TrimStart().StartsWith("//")) continue;
                // The element or initializer it sits in: this line and the next, as the app writes them.
                var element = lines[i] + (i + 1 < lines.Length ? lines[i + 1] : "");
                var mirrored = element.Contains("MirroredWhenRightToLeft") && (element.Contains("FontIcon") || file.EndsWith(".xaml"));
                if (!mirrored) unmirrored.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
        }
        Assert.True(unmirrored.Count == 0, "chevrons that point the same way right to left: " + string.Join(", ", unmirrored));
    }
}
