using System.Text.RegularExpressions;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

/// <summary>A word the app asks for by a key that isn't in its words throws where it's drawn, and the page stops there.</summary>
[Part("strings")]
public class AskedWordsTests
{
    static readonly Regex Asked = new("""\.(Get|Count)\("([a-z0-9_]+(?:\.[a-z0-9_]+)+)"[,)]""");

    [Fact]
    public void Every_word_the_app_asks_for_is_in_its_words()
    {
        var words = WordBook.Load(SharedFiles.Strings, "en");
        var (read, missing) = (0, new List<string>());
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(RepoFiles.Root, file).Replace('\\', '/');
            if (name.Contains("/obj/") || name.Contains("/bin/")) continue;
            var code = File.ReadAllText(file);
            foreach (Match m in Asked.Matches(code))
            {
                read++;
                var key = m.Groups[2].Value;
                // One the code looks for first may be missing.
                if (!words.Has(key) && !code.Contains($".Has(\"{key}\")")) missing.Add($"{name}: {key}");
            }
        }
        Assert.True(read > 500, $"only {read} were read");
        Assert.Empty(missing);
    }
}
