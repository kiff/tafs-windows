using System.Text.RegularExpressions;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

/// <summary>
/// Windows Hello names what the person approves (<c>HelloAct.Naming</c>). Every app word that can reach that name is held
/// by the build's <c>held.json</c>, so a served line never changes the words a person signs under. tafs's own check of the
/// held list reads the iPhone's and Android's signing calls only, so the Windows calls are read here: each argument of
/// <c>HelloAct.Naming(…)</c> in the app's code, across lines, and every <c>Get("key"</c> inside it.
/// </summary>
[Part("strings")]
public class HelloNamesHeldTests
{
    static readonly Regex WordKey = new(@"\bGet\(\s*""([^""]+)""");

    /// <summary>The text of each <c>HelloAct.Naming(…)</c> argument in <paramref name="code"/>, up to its closing bracket.</summary>
    internal static IEnumerable<string> NamingArguments(string code)
    {
        const string call = "HelloAct.Naming(";
        for (var at = code.IndexOf(call, StringComparison.Ordinal); at >= 0; at = code.IndexOf(call, at + 1, StringComparison.Ordinal))
        {
            var start = at + call.Length;
            var depth = 1;
            var inString = false;
            var i = start;
            for (; i < code.Length && depth > 0; i++)
            {
                var c = code[i];
                if (inString) { if (c == '\\') i++; else if (c == '"') inString = false; continue; }
                if (c == '"') inString = true;
                else if (c == '(') depth++;
                else if (c == ')') depth--;
            }
            yield return code[start..Math.Max(start, i - 1)];
        }
    }

    internal static IEnumerable<string> Keys(string argument) => WordKey.Matches(argument).Select(m => m.Groups[1].Value);

    [Fact]
    public void Every_word_that_names_a_Windows_Hello_approval_is_held()
    {
        var held = ServedWords.HeldList.Read(SharedFiles.Strings);
        Assert.False(held.Holds("coach.title"), "the check needs the build's real held list, not one that holds everything");
        var app = Path.Combine(RepoFiles.Root, "src", "Tafs.App");
        var named = new List<string>();
        foreach (var file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
            foreach (var argument in NamingArguments(File.ReadAllText(file)))
                named.AddRange(Keys(argument).Select(k => $"{Path.GetFileName(file)}: {k}"));

        // Nine keys today; a scan that finds far fewer has stopped reading the calls.
        Assert.True(named.Count >= 9, $"found {named.Count} keys: {string.Join(", ", named)}");
        var unheld = named.Where(n => !held.Holds(n[(n.IndexOf(": ", StringComparison.Ordinal) + 2)..])).ToList();
        Assert.True(unheld.Count == 0, "not held: " + string.Join(", ", unheld));
    }

    [Fact]
    public void The_scan_reads_an_argument_across_lines_and_brackets()
    {
        const string code = """
            using var a = HelloAct.Naming(card.Title is { Length: > 0 } t ? t : w.Get("coach.title"));
            using var b = HelloAct.Naming(App.Words.Get("version.trial.prompt",
                ("n", n.ToString(Culture(w.Language))), ("taf", ")")));
            var c = w.Get("not.named");
            """;
        var keys = NamingArguments(code).SelectMany(Keys).ToList();
        Assert.Equal(["coach.title", "version.trial.prompt"], keys);
    }
}
