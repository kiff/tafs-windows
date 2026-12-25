using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Tafs.Core.Tests.Strings;

/// <summary>What of the shared words' folder goes into the app: each language, and the lists beside them that the app reads.</summary>
[Part("strings")]
public class ShippedWordsTests
{
    const string Root = @"..\..\shared\app\strings\";

    /// <summary>
    /// Attack: the shared repository adds a list for its own tests (what a language still waits for), and it ships in every setup; or the
    /// app begins to read one that the setup leaves out, and it's missing on the first PC it's installed on.
    /// </summary>
    [Fact]
    public void Beside_the_languages_only_the_lists_the_app_reads_are_shipped()
    {
        var words = XDocument.Load(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "Tafs.App.csproj")).Descendants("Content")
            .Where(c => ((string?)c.Attribute("Include"))?.StartsWith(Root, StringComparison.Ordinal) == true).ToList();
        Assert.Equal(2, words.Count);
        Assert.Equal((Root + @"**\*.json", Root + "*.json"), ((string?)words[0].Attribute("Include"), (string?)words[0].Attribute("Exclude")));
        var shipped = ((string)words[1].Attribute("Include")!).Split(';').Select(p => p[Root.Length..]).Order().ToList();

        var lists = Directory.GetFiles(SharedFiles.Strings, "*.json").Select(p => Path.GetFileName(p)!).ToList();
        var source = string.Concat(new[] { "Tafs.Core", "Tafs.App" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(Ci.RepoFiles.Root, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]")).Select(File.ReadAllText));
        Assert.Equal(lists.Where(l => source.Contains($"\"{l}\"", StringComparison.Ordinal)).Order(), shipped);
    }
}
