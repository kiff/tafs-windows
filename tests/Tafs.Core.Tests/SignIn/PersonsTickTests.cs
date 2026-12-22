using System.Text.RegularExpressions;
using Tafs.Core.SignIn;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The welcome's box is ticked by the person or not at all: a second person on a PC never finds it ticked for them.</summary>
[Part("pairing")]
public class PersonsTickTests
{
    static string Page(string file) => RepoFiles.Read($"src/Tafs.App/{file}");

    /// <summary>
    /// The box starts empty each time the window opens (nothing in its XAML ticks it, and the page is made anew), and the
    /// app's code only ever unticks it.
    /// </summary>
    [Fact]
    public void The_app_never_ticks_the_box()
    {
        var code = Page("SignedOutPage.xaml.cs");
        Assert.All(Regex.Matches(code, @"\bTick\.IsChecked\s*(?:\?\?)?=(?!=)\s*([^;]+);").ToList(), m => Assert.Equal("false", m.Groups[1].Value.Trim()));
        Assert.DoesNotMatch(@"\bTick\.(SetValue|SetBinding|ClearValue)|ToggleButton\.IsCheckedProperty|IToggleProvider|\.Toggle\(", code);
        var box = Assert.Single(Regex.Matches(Page("SignedOutPage.xaml"), @"<CheckBox\b[^>]*x:Name=""Tick""[^>]*>"));
        Assert.DoesNotContain("IsChecked=", box.Value);
        Assert.DoesNotContain("NavigationCacheMode", Page("SignedOutPage.xaml") + code);
    }

    /// <summary>With the box empty, Continue and Show the code ask for the tick and go no further.</summary>
    [Fact]
    public void With_the_box_empty_neither_way_in_starts() =>
        Assert.Equal(2, Regex.Matches(Page("SignedOutPage.xaml.cs"), @"if \(Tick\.IsChecked != true\) \{ AskTick\(\); return; \}").Count);

    /// <summary>No sign-in keeps a tick on this PC, and the file earlier versions left goes at start.</summary>
    [Fact]
    public void Nothing_keeps_a_tick_and_a_start_removes_the_old_file()
    {
        var app = Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]"));
        Assert.All(app, f => Assert.DoesNotContain(RetiredTick.FileName, File.ReadAllText(f)));
        Assert.Contains("RetiredTick.Remove(", Page("App.xaml.cs"));
    }

    [Fact]
    public void Only_the_old_tick_s_file_is_removed()
    {
        var folder = Directory.CreateTempSubdirectory("tafs-tick-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "terms-ticked"), "2026-12-03");
            File.WriteAllText(Path.Combine(folder, "session"), "kept");
            RetiredTick.Remove(folder);
            Assert.Equal(["session"], Directory.EnumerateFiles(folder).Select(Path.GetFileName));
            RetiredTick.Remove(folder);
            RetiredTick.Remove(Path.Combine(folder, "none"));
        }
        finally { Directory.Delete(folder, true); }
    }
}
