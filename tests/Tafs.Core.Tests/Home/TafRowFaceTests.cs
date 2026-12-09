using System.Text.RegularExpressions;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.Home;

/// <summary>
/// A taf's row draws its state's mascot still bare, as the validated "Home, ten tafs" frame: the cut-out fills its square,
/// with nothing behind it. The app builds on CI only, so this reads its code (comments left out) the way the app's other
/// source checks do.
/// </summary>
[Part("home")]
public class TafRowFaceTests
{
    static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));

    /// <summary>The file's code, without its comments: what's drawn, not what's said about it.</summary>
    static string Code(string source) =>
        string.Join('\n', source.Split('\n').Select(l => Regex.Replace(l, @"//.*$", "")));

    /// <summary>The body of the method that starts at <paramref name="signature"/>, up to the next method at its level.</summary>
    static string Method(string code, string signature)
    {
        var start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {signature}");
        var next = Regex.Match(code[(start + signature.Length)..], @"\n    [A-Za-z][A-Za-z<>\[\]?, ]* [A-Za-z]+\(");
        return next.Success ? code.Substring(start, signature.Length + next.Index) : code[start..];
    }

    [Fact]
    public void A_tafs_row_draws_its_still_bare()
    {
        var face = Code(App("TafRowFace.cs"));
        // The still fills its square (drawn = frame), and never moves in a list.
        Assert.Matches(@"new MascotView\(size, size, face\)", face);
        Assert.Contains("SetMotion(Motion.Still)", face);
        // Nothing behind it: no panel, tile, corner or line.
        foreach (var behind in new[] { "Border", "CornerRadius", "TafsPanel", "TafsLine", "Background", "BorderBrush" })
            Assert.DoesNotContain(behind, face);
    }

    [Fact]
    public void A_screenshots_frozen_clock_draws_a_row_still()
    {
        // The frozen clock (TAFS_MASCOT_AT_MS) decides by the mascot's own motion, so a row's still stays still in the shots.
        var view = Code(App("MascotView.cs"));
        Assert.Contains("FrozenAtMs is null ? motion.Shown(AnimationsOn) : motion.ShownFrozen()", view);
    }

    [Fact]
    public void Every_taf_row_leads_with_the_still()
    {
        Assert.Contains("TafRowFace.Of(taf.Face, 34)", Method(Code(App("MainWindow.xaml.cs")), "void AddYourTafs("));
        Assert.Contains("TafRowFace.Of(Tafs.Core.Voice.MascotState.Idle, 34)", Method(Code(App("MainWindow.Order.cs")), "void AddSettingUp("));
        Assert.Contains("TafRowFace.Of(row.Face, 30)", Method(Code(App("OverviewPage.xaml.cs")), "void DrawRows("));
    }
}
