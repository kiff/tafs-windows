using System.Diagnostics;
using System.Runtime.Versioning;
using Xunit;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// The release run puts the version's notes (release-notes/v&lt;version&gt;.md) on the draft itself, above the lines it
/// writes, and a version with no notes makes no draft (docs/install.md, Releasing). The step's own script is run here
/// under bash, as GitHub runs it, with <c>gh</c> and <c>dotnet</c> stood in for, so what it would draft is read whole.
/// </summary>
[Part("ci")]
public class ReleaseNotesTests
{
    const string Step = "A draft, published once its install check passed";
    const string Version = "9.8.7";

    /// <summary>The step's <c>run: |</c> block, as written in ci.yml.</summary>
    static string StepScript()
    {
        var lines = RepoFiles.Read(".github/workflows/ci.yml").Replace("\r\n", "\n").Split('\n');
        var name = Array.FindIndex(lines, l => l.Trim() == $"- name: {Step}");
        Assert.True(name >= 0, $"ci.yml has no step named \"{Step}\"");
        var run = Array.FindIndex(lines, name, l => l.Trim() == "run: |");
        Assert.True(run > name, "the step has no run block");
        var indent = lines[run + 1].Length - lines[run + 1].TrimStart().Length;
        var body = lines.Skip(run + 1).TakeWhile(l => l.Trim().Length == 0 || l.Length - l.TrimStart().Length >= indent);
        return string.Join("\n", body.Select(l => l.Length >= indent ? l[indent..] : "")) + "\n";
    }

    /// <summary>Runs the step in a fresh workspace; returns its exit code, the notes gh was given (null when gh never
    /// ran) and gh's arguments.</summary>
    [UnsupportedOSPlatform("windows")]
    static (int Code, string? Notes, string? GhArgs, string Output) Run(string? notes, bool signed = true)
    {
        var root = Directory.CreateTempSubdirectory("release-step-").FullName;
        try
        {
            var ws = Path.Combine(root, "ws");
            var setup = Path.Combine(ws, "setup");
            var bin = Path.Combine(root, "bin");
            var temp = Path.Combine(root, "tmp");
            foreach (var d in new[] { setup, bin, temp, Path.Combine(ws, "release-notes") }) Directory.CreateDirectory(d);
            if (notes is not null) File.WriteAllText(Path.Combine(ws, "release-notes", $"v{Version}.md"), notes);
            File.WriteAllText(Path.Combine(setup, $"tafs-setup-{Version}-x64.exe"), "x64");
            File.WriteAllText(Path.Combine(setup, $"tafs-setup-{Version}-arm64.exe"), "arm64");
            File.WriteAllText(Path.Combine(bin, "dotnet"), "#!/bin/bash\necho '{\"signed\":true,\"signer\":\"Kiff Agents O\\u00DC\"}'\n");
            // gh: keeps its arguments and the notes file it was handed.
            File.WriteAllText(Path.Combine(bin, "gh"),
                "#!/bin/bash\necho \"$*\" > \"$CAPTURE/gh-args\"\n" +
                "while [ $# -gt 0 ]; do [ \"$1\" = --notes-file ] && cp \"$2\" \"$CAPTURE/notes\"; shift; done\n");
            File.WriteAllText(Path.Combine(root, "step.sh"), StepScript());
            foreach (var f in new[] { "dotnet", "gh" })
                File.SetUnixFileMode(Path.Combine(bin, f), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var psi = new ProcessStartInfo("bash", new[] { "--noprofile", "--norc", "-eo", "pipefail", Path.Combine(root, "step.sh") })
            {
                WorkingDirectory = setup,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Environment["PATH"] = bin + ":" + Environment.GetEnvironmentVariable("PATH");
            psi.Environment["GITHUB_WORKSPACE"] = ws;
            psi.Environment["RUNNER_TEMP"] = temp;
            psi.Environment["GITHUB_RUN_NUMBER"] = "1900";
            psi.Environment["GITHUB_SHA"] = "0123456789abcdef0123456789abcdef01234567";
            psi.Environment["GITHUB_REPOSITORY"] = "owner/repo";
            psi.Environment["GH_TOKEN"] = "unused";
            psi.Environment["RELEASE"] = Version;
            psi.Environment["SIGNED"] = signed ? "true" : "false";
            psi.Environment["CAPTURE"] = root;
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit();
            string? Read(string f) => File.Exists(Path.Combine(root, f)) ? File.ReadAllText(Path.Combine(root, f)) : null;
            return (p.ExitCode, Read("notes"), Read("gh-args"), output);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void The_draft_carries_the_versions_notes_above_the_runs_own_lines()
    {
        if (OperatingSystem.IsWindows()) return; // the step runs on ubuntu-latest; the CI tests do too
        const string notes = "### English\n**tafs for Windows v9.8.7 (beta)**\n\n**This version is signed with KIFF's certificate.**\n\n- A line.\n";
        var (code, drafted, gh, output) = Run(notes);
        Assert.True(code == 0, output);
        Assert.NotNull(drafted);
        Assert.StartsWith(notes + "\nSigned with KIFF's certificate.\n\nBuilt by CI run 1900 at 0123456789abcdef0123456789abcdef01234567.\n\nSHA-256:\n", drafted);
        Assert.Contains($"tafs-setup-{Version}-x64.exe", drafted![notes.Length..]);
        Assert.Contains($"tafs-setup-{Version}-arm64.exe", drafted[notes.Length..]);
        Assert.Contains($"release create v{Version}", gh);
        Assert.Contains("--draft", gh);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_version_with_no_notes_makes_no_draft(string? notes)
    {
        if (OperatingSystem.IsWindows()) return;
        var (code, drafted, gh, output) = Run(notes);
        Assert.NotEqual(0, code);
        Assert.Null(gh);
        Assert.Null(drafted);
        Assert.Contains($"release-notes/v{Version}.md is missing or empty", output);
    }

    [Fact]
    public void A_run_without_signing_drafts_notes_that_dont_say_signed()
    {
        if (OperatingSystem.IsWindows()) return;
        const string notes = "### English\n**tafs for Windows v9.8.7 (beta)**\n\n- A line.\n";
        var (code, drafted, _, output) = Run(notes, signed: false);
        Assert.True(code == 0, output);
        Assert.StartsWith(notes + "\nA beta that isn't signed yet:", drafted);
    }

    [Fact]
    public void A_run_without_signing_makes_no_draft_of_notes_that_say_signed()
    {
        if (OperatingSystem.IsWindows()) return;
        var (code, drafted, gh, output) = Run("### English\n**This version is signed with KIFF's certificate. Windows names its publisher as Kiff Agents O\u00dc.**\n", signed: false);
        Assert.NotEqual(0, code);
        Assert.Null(gh);
        Assert.Null(drafted);
        Assert.Contains("a run without signing whose notes say it's signed", output);
    }

    [Fact]
    public void A_signed_run_makes_no_draft_of_notes_that_say_not_signed()
    {
        if (OperatingSystem.IsWindows()) return;
        var (code, drafted, gh, output) = Run("### English\n**tafs for Windows v9.8.7 (beta, not signed yet)**\n\nThis version isn't signed yet.\n");
        Assert.NotEqual(0, code);
        Assert.Null(gh);
        Assert.Null(drafted);
        Assert.Contains("a signed run whose notes say it isn't signed", output);
    }
}
