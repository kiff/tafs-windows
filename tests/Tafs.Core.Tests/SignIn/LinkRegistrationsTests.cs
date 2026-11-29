using Tafs.Core.SignIn;


namespace Tafs.Core.Tests.SignIn;

/// <summary>An earlier install's link registrations, found from their open commands as this PC had them on 29 Nov.</summary>
[Part("pairing")]
public class LinkRegistrationsTests
{
    const string Current = @"C:\Program Files\tafs\1.2.2.1257\Tafs.App.exe";

    static LinkRegistrations.Registration T(string command) => new("tafs", command);

    static readonly LinkRegistrations.Registration[] Commands =
    [
        T(@"C:\Program Files\tafs\1.2.1.1193\Tafs.App.exe ""----ms-protocol:%1"""),
        T(@"C:\Program Files\tafs\1.2.2.1257\Tafs.App.exe ""----ms-protocol:%1"""),
        T(@"C:\Program Files\tafs\Tafs.App.exe ""----ms-protocol:%1"""),
        T(@"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe ""----ms-protocol:%1"""),
        T(@"C:\Program Files\tafs\1.2.1.1250\Tafs.App.exe ""----ms-protocol:%1"""),
        T(@"""C:\Users\someone\AppData\Local\Other\Other.exe"" ""%1"""),
        T(@"C:\Users\someone\demo\DemoTape.exe ""----ms-protocol:%1"""),
    ];

    [Fact]
    public void EachGoneTafsIsFoundAndNothingElse()
    {
        var gone = LinkRegistrations.Gone(Commands, Current, path => string.Equals(path, Current, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(
            [@"C:\Program Files\tafs\1.2.1.1193\Tafs.App.exe", @"C:\Program Files\tafs\Tafs.App.exe", @"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe", @"C:\Program Files\tafs\1.2.1.1250\Tafs.App.exe"],
            gone);
    }

    [Fact]
    public void AnotherTafsStillOnDiskIsLeftAsItIs()
    {
        var gone = LinkRegistrations.Gone(Commands, Current, _ => true);
        Assert.Empty(gone);
    }

    [Fact]
    public void TheRunningOneIsNeverTakenBackEvenInAnotherCase()
    {
        var gone = LinkRegistrations.Gone([T(@"c:\program files\tafs\1.2.2.1257\TAFS.APP.EXE ""----ms-protocol:%1""")], Current, _ => false);
        Assert.Empty(gone);
    }

    /// <summary>Another app's class is never taken back, even one that runs a Tafs.App.exe that's gone.</summary>
    [Fact]
    public void AnotherAppsClassIsNeverTakenBack()
    {
        var gone = LinkRegistrations.Gone(
            [new("Other", @"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe ""----ms-protocol:%1"""), new(null, @"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe ""%1""")],
            Current, _ => false);
        Assert.Empty(gone);
    }

    /// <summary>A Windows path's file name, read the same on the Linux runner as on Windows.</summary>
    [Theory]
    [InlineData(@"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe", "Tafs.App.exe")]
    [InlineData("/opt/tafs/Tafs.App.exe", "Tafs.App.exe")]
    [InlineData("Tafs.App.exe", "Tafs.App.exe")]
    public void TheFileNameIsReadOnAnyMachine(string path, string name) => Assert.Equal(name, LinkRegistrations.FileName(path));

    [Theory]
    [InlineData(@"""C:\Program Files\tafs\Tafs.App.exe"" ""%1""", @"C:\Program Files\tafs\Tafs.App.exe")]
    [InlineData(@"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe ""----ms-protocol:%1""", @"C:\Program Files\tafs\1.2.0.1178\Tafs.App.exe")]
    [InlineData("", null)]
    [InlineData("\"", null)]
    [InlineData("rundll32 url.dll", null)]
    public void TheExeIsReadFromTheCommand(string command, string? exe) => Assert.Equal(exe, LinkRegistrations.ExeOf(command));
}
