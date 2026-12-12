using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// This repository is public: its code, tests, docs and workflows state each rule itself, never who asked for it, when, or
/// where it was discussed. A link to the private coordination issues, a credit to the project's manager, a rule dated by
/// when the owner set it, a coding session's link, or a team's own name for one of its lanes fails here, so it never rests
/// on a reviewer noticing.
/// The names are matched by the first 16 hex digits of their SHA-256, so this file never spells one out.
/// <c>.github/CODEOWNERS</c> is read for everything but names: it works by GitHub logins.
/// </summary>
[Part("ci")]
public partial class PublicTextTests
{
    /// <summary>The folders and files read, and the kinds of file in them that are text.</summary>
    static readonly string[] Places = ["src", "tests", "docs", "tools", "installer", ".github", "README.md"];
    static readonly string[] TextKinds = [".cs", ".xaml", ".md", ".yml", ".yaml", ".ps1", ".wxs", ".wxl", ".json", ".xml", ".txt", ".csproj", ".props", ".targets", ".manifest", ".appxmanifest", ""];
    const string Owners = ".github/CODEOWNERS";
    /// <summary>This file: its patterns and examples say what's caught, so it's the one place they may be written.</summary>
    const string Self = "tests/Tafs.Core.Tests/Ci/PublicTextTests.cs";

    /// <summary>
    /// The names, as the first 16 hex digits of each one's SHA-256: the shared list, the same in every public repository,
    /// pinned below by its digest. To add one: <c>printf %s NAME | sha256sum | cut -c1-16</c>, in every repository at once.
    /// The reviewers' own logins are in it: GitHub reads them in CODEOWNERS, which isn't checked for names.
    /// </summary>
    static readonly HashSet<string> Names =
    [
        "018a7f9527b114ab", "0344d07edb285217", "20cca48ece26c362", "21f4f8f2bc86bc89", "2ad06b22b301f873", "3726111e555e250c",
        "3c00d0a9d4c2eb08", "3c32e58c6fc3cf62", "4a25962615e31ac6", "50077b782480811e", "53dd1be914bd441c", "6ce2da740ecd217f",
        "94c6cdf43ac3f929", "a74b534355e685fc", "ab63a9b276c86bec", "afb42e3f1a4bce7e", "b19bcb7210dc28b5", "bd184cdc7aea9ef8",
        "be896ac583d76627", "cb722454717333e5", "d184eb5cf606a3eb", "d1cac6ef5a9ddbd1", "d419916f176e52d3", "ea0edce134693c74",
        "f5068c4b858ead38", "f66e74c6b8883a1f", "f7e70b38b6f58885", "fd4341df4c430ac6", "fe9c6bd7a66301f4",
    ];

    /// <summary>
    /// The shared list's one name checked in a pull request's text only elsewhere, where it's also an infrastructure id;
    /// here no file uses it, so it's checked everywhere, as <see cref="Names"/>.
    /// </summary>
    static readonly HashSet<string> TextNames = ["6661e32e60209123"];

    /// <summary>
    /// What a line may never say, names aside: the private issues, a manager's credit, a rule dated by its day, or a status
    /// line's own words (the all-caps hand-off word with an arrow, a board's line), or a coding session's own link: private, and
    /// it names the session that wrote the change.
    /// </summary>
    [GeneratedRegex(@"kiff/work|\b(?i:the) PM\b|\bPM's\b|\(PM[ ,):]|\bPM,? [0-9]{1,2}:[0-9]{2}|(?<![0-9] )\bPM:|\b(review|probe|ask|point|negatives|read) (on|of)( #[0-9]+)?\)|\bowner(?:'s|,) [0-9]{1,2} (Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\b|\bREADY\s*(?:→|->)|\bBOARD:|claude\.ai/code/session_")]
    private static partial Regex Said();

    /// <summary>
    /// A word as a name would be written: lowercase letters and digits, joined by hyphens, not part of a longer one. An
    /// <c>@</c> before it doesn't hide it: an @-mention names someone as much as their name does (CODEOWNERS, where logins
    /// belong, isn't read for names at all).
    /// </summary>
    [GeneratedRegex(@"(?<![\w-])[a-z0-9]+(?:-[a-z0-9]+)*(?![\w-])")]
    private static partial Regex Word();

    static string Hash(string word) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(word)))[..16].ToLowerInvariant();

    /// <summary>Why a line can't stay, or null.</summary>
    static string? Problem(string line, bool names = true)
    {
        if (Said().IsMatch(line)) return "a thread, a manager's credit, a dated rule, a status line or a coding session's link";
        // Lowercased first, so a name that starts a sentence, or is written with capitals, is still a name.
        // Every run of a word's "-"-joined parts counts, so a name inside a longer hyphenated word ("<name>-like",
        // "pre-<name>") is still that name, as the merge's own check and tafs' public_text.py read it.
        if (names && Word().Matches(line.ToLowerInvariant()).SelectMany(m => Runs(m.Value))
                .Any(r => Names.Contains(Hash(r)) || TextNames.Contains(Hash(r)))) return "a team's name for one of its lanes";
        return null;
    }

    /// <summary>
    /// A name has at most this many "-"-joined parts, so runs are tried only that long: a word anyone can write, of
    /// thousands of parts, costs a few times its length, never its square.
    /// </summary>
    const int RunParts = 8;

    /// <summary>Each run of a hyphenated word's parts, up to <see cref="RunParts"/>: "a-b-c" gives a, a-b, a-b-c, b, b-c and c.</summary>
    static IEnumerable<string> Runs(string word)
    {
        var parts = word.Split('-');
        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j <= Math.Min(parts.Length, i + RunParts); j++)
                yield return string.Join('-', parts[i..j]);
    }

    [Fact]
    public void The_repository_names_no_lane_thread_manager_or_dated_rule()
    {
        var root = RepoFiles.Root;
        var found = new List<string>();
        foreach (var file in Files(root))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
                if (Problem(lines[i], names: rel != Owners) is { } why)
                    found.Add($"{rel}:{i + 1}: {why}: {lines[i].Trim()}");
        }
        Assert.True(found.Count == 0, "State the rule itself instead:\n" + string.Join("\n", found));
    }

    [Theory]
    [InlineData("see kiff/work#20")]
    [InlineData("as the PM's ruling")]
    [InlineData("pricing (PM)")]
    [InlineData("the owner's 22 Nov rule")]
    [InlineData("the owner, 3 December")]
    [InlineData("as the PM 20:12 said")]
    [InlineData("(a review on)")]
    [InlineData("per the read of)")]
    [InlineData("(a read on #12)")]
    [InlineData("READY → merge")]
    [InlineData("READY->merge")]
    [InlineData("BOARD: two open")]
    [InlineData("The PM said so")]
    [InlineData("PM: merge it")]
    [InlineData("PM, 16:03 Paris")]
    [InlineData("https://claude.ai/code/" + "session_0123abc")]
    [InlineData("see <https://claude.ai/code/" + "session_0123abc> for how")]
    public void A_thread_a_credit_or_a_date_is_caught(string line) => Assert.NotNull(Problem(line));

    [Fact]
    public void A_name_is_caught_by_its_hash_and_never_written_here()
    {
        // The names themselves never appear in this file, so a name is checked through a word whose hash is added for the test.
        var made = "a-made-up-name";
        Names.Add(Hash(made));
        try
        {
            Assert.NotNull(Problem($"as {made}'s table has it"));
            // At the start of a sentence, or in capitals: still the name.
            Assert.NotNull(Problem($"{char.ToUpperInvariant(made[0])}{made[1..]}'s table has it."));
            Assert.NotNull(Problem($"as {made.ToUpperInvariant()} wrote"));
            // Inside a longer hyphenated word, still the name; a word that only shares some parts, or a longer last part, isn't.
            Assert.NotNull(Problem($"as {made}-plus has it"));
            Assert.NotNull(Problem($"a pre-{made} table"));
            Assert.NotNull(Problem($"an x-{made}-y table"));
            Assert.Null(Problem("a made-up-name table"));
            Assert.Null(Problem($"as {made}s have it"));
            // An @-mention is still the name, in any case.
            Assert.NotNull(Problem($"// thanks @{made}"));
            Assert.NotNull(Problem($"cc @{made.ToUpperInvariant()}"));
            // In CODEOWNERS, where GitHub reads logins, names aren't checked.
            Assert.Null(Problem($"*    @{made}", names: false));
        }
        finally { Names.Remove(Hash(made)); }
        Assert.All(Names, n => Assert.Matches("^[0-9a-f]{16}$", n));
        // A name in TextNames is matched too, not only listed: the same made-up word, there alone.
        Assert.Null(Problem($"as {made}'s table has it"));
        TextNames.Add(Hash(made));
        try { Assert.NotNull(Problem($"as {made}'s table has it")); }
        finally { TextNames.Remove(Hash(made)); }
        Assert.All(TextNames, n => Assert.Matches("^[0-9a-f]{16}$", n));
    }

    [Fact]
    public void A_word_of_many_parts_is_read_quickly_and_a_name_deep_in_it_is_found()
    {
        // 20,000 parts, as anyone could write in a review: read in well under the check's time, name or no name.
        var made = "a-made-up-name";
        var many = string.Join('-', Enumerable.Repeat("x", 20000));
        var deep = string.Join('-', Enumerable.Repeat("x", 10000).Append(made).Concat(Enumerable.Repeat("x", 10000)));
        Names.Add(Hash(made));
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Null(Problem($"a {many} table"));
            Assert.NotNull(Problem($"a {deep} table"));
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"read in {watch.Elapsed}");
        }
        finally { Names.Remove(Hash(made)); }
    }

    /// <summary>
    /// The list is the shared one, as it is: its count and the SHA-256 of its names sorted, one per line, so a name dropped
    /// or changed here, or one repository's list drifting from the others, fails.
    /// </summary>
    [Fact]
    public void The_names_are_the_shared_list()
    {
        Assert.Equal(29, Names.Count);
        var sorted = string.Concat(Names.Order(StringComparer.Ordinal).Select(n => n + "\n"));
        Assert.Equal("9d1998ed546a9365", Hash(sorted));
        Assert.Equal(new[] { "6661e32e60209123" }, TextNames.ToArray());
    }

    [Theory]
    [InlineData("the owner's rule: approve on your phone")]
    [InlineData("kiff/cloud#23 and kiff/planque#23 are public issues")]
    [InlineData("tafs-linux's table, the same as Windows'")]
    [InlineData("3 PM in the afternoon")]
    [InlineData("tafs cloud's words, read at 4:30 PM")]
    [InlineData("The page is ready to merge.")]
    [InlineData("doors open at 4:30 PM: bring a badge")]
    [InlineData("🤖 Generated with [Claude Code](https://claude.com/claude-code)")]
    [InlineData("_Generated by [Claude Code](https://claude.ai/code)_")]
    [InlineData("var session_id = 3;")]
    public void Plain_text_passes(string line) => Assert.Null(Problem(line));

    /// <summary>The variable a pull request's text comes in by (.github/workflows/public-text-pr.yml).</summary>
    const string PullRequestText = "TAFS_PUBLIC_TEXT";

    /// <summary>
    /// A pull request's title, body and reviews are public too. The pull request job passes them in through
    /// <see cref="PullRequestText"/> and runs only this test; anywhere else the variable is unset and there's nothing to read.
    /// </summary>
    [Fact]
    public void A_pull_requests_text_names_no_lane_thread_manager_or_dated_rule()
    {
        var text = Environment.GetEnvironmentVariable(PullRequestText);
        if (string.IsNullOrEmpty(text)) return;
        var found = TextProblems(text);
        Assert.True(found.Count == 0, "This pull request's text needs saying again, as what changed and why:\n" + string.Join("\n", found));
    }

    static List<string> TextProblems(string text) =>
        text.Split('\n').Select((line, i) => (line, i)).Where(l => Problem(l.line) is not null)
            .Select(l => $"line {l.i + 1}: {Problem(l.line)}: {l.line.Trim()}").ToList();

    [Fact]
    public void A_pull_requests_text_is_read_line_by_line_and_its_footer_passes()
    {
        Assert.Empty(TextProblems("Fix the gate\r\nThe gate now waits.\n\n🤖 Generated with [Claude Code](https://claude.com/claude-code)\n"));
        var found = TextProblems("Fix the gate\nREADY → merge\n");
        Assert.Equal("line 2", Assert.Single(found)[..6]);
    }

    /// <summary>
    /// A direction mark (U+202A to U+202E, U+2066 to U+2069) can make code read other than it runs, so in code it's written as
    /// an escape (<c>\u2068</c>) and never as itself. Words files, where the marks are the words' own, aren't code.
    /// </summary>
    static bool IsDirectionMark(char c) => c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    static string? DirectionMarkAt(string line)
    {
        for (var i = 0; i < line.Length; i++)
            if (IsDirectionMark(line[i])) return $"column {i + 1}: U+{(int)line[i]:X4}";
        return null;
    }

    [Fact]
    public void Code_writes_each_direction_mark_as_an_escape()
    {
        var root = RepoFiles.Root;
        var found = new List<string>();
        foreach (var file in Files(root))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!rel.StartsWith("src/") && !rel.StartsWith("tests/")) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
                if (DirectionMarkAt(lines[i]) is { } mark)
                    found.Add($"{rel}:{i + 1}: {mark}");
        }
        // This file is read too: its own marks are escapes.
        foreach (var (line, i) in File.ReadAllLines(Path.Combine(root, Self)).Select((l, i) => (l, i)))
            if (DirectionMarkAt(line) is { } mark) found.Add($"{Self}:{i + 1}: {mark}");
        Assert.True(found.Count == 0, "Write each direction mark as an escape, such as \\u2068:\n" + string.Join("\n", found));
    }

    [Theory]
    [InlineData("var s = \"a\u202Eb\";", "column 11: U+202E")]
    [InlineData("\u2066x", "column 1: U+2066")]
    [InlineData("x\u2069", "column 2: U+2069")]
    public void A_direction_mark_is_caught(string line, string mark) => Assert.Equal(mark, DirectionMarkAt(line));

    [Theory]
    [InlineData("var s = \"a\\u202Eb\";")]
    [InlineData("plain text, an LRM \u200E and an ALM \u061C")]
    [InlineData("")]
    public void An_escape_or_another_mark_passes(string line) => Assert.Null(DirectionMarkAt(line));

    static IEnumerable<string> Files(string root)
    {
        foreach (var place in Places)
        {
            var path = Path.Combine(root, place);
            if (File.Exists(path)) { yield return path; continue; }
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (rel.Contains("/bin/") || rel.Contains("/obj/") || rel == Self) continue;
                if (TextKinds.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) yield return file;
            }
        }
    }
}
