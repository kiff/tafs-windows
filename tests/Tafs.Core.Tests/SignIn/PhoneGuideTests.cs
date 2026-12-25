using System.Text.Json;
using Tafs.Core.SignIn;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The guide that adds a phone, held to the shared flow (contracts/flows/welcome.json, pages.guide).</summary>
[Part("pairing")]
public class PhoneGuideTests
{
    static JsonElement Flow() => JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract(Path.Combine("flows", "welcome.json")))).RootElement.GetProperty("pages").GetProperty("guide");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Theory]
    [InlineData(PhoneGuide.Device.PhoneSigns, "phone_signs")]
    [InlineData(PhoneGuide.Device.Here, "here")]
    public void Each_device_shows_the_files_steps_in_its_order(PhoneGuide.Device device, string name)
    {
        var said = Flow().GetProperty("device").GetProperty(name).EnumerateArray().Select(s => s.GetString()!).ToList();
        Assert.Equal(said, PhoneGuide.Steps(device, yesReadJustNow: false).Select(s => s.Id));
        // From the page about the yes, the step that says the same again is left out, and no other.
        var leftOut = Flow().GetProperty("read_just_now").GetProperty("leaves_out").GetString();
        Assert.Equal(said.Where(s => s != leftOut), PhoneGuide.Steps(device, yesReadJustNow: true).Select(s => s.Id));
    }

    [Fact]
    public void It_opens_where_the_first_pages_say_it_does() => Assert.Equal("cant_sign.none", PhoneGuide.OpenedBy);

    [Fact]
    public void Later_is_on_every_step_but_the_last_and_approves_nothing()
    {
        foreach (var device in Enum.GetValues<PhoneGuide.Device>())
        {
            var steps = PhoneGuide.Steps(device, yesReadJustNow: false);
            Assert.All(steps.SkipLast(1), s => Assert.Equal(new PhoneGuide.Way("guide.later", PhoneGuide.Back), s.Leave));
            // One way on from each: its button, or what it waits for. Only the last goes on to what they were approving.
            Assert.All(steps.SkipLast(1), s => Assert.Equal(PhoneGuide.Next, (s.Go ?? s.Waits)!.To));
            Assert.Null(steps[^1].Leave);
            Assert.Equal(PhoneGuide.Approve, steps[^1].Go!.To);
            Assert.NotNull(steps[^1].Waited);
        }
    }

    [Fact]
    public void Only_where_a_phone_signs_does_the_end_speak_of_one()
    {
        var done = PhoneGuide.All.Single(s => s.Id == "done");
        Assert.Contains("guide.done_body", done.Lines(PhoneGuide.Device.PhoneSigns));
        Assert.DoesNotContain("guide.done_body", done.Lines(PhoneGuide.Device.Here));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_step_reads_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var said = PhoneGuide.All.SelectMany(s => new[] { w.Get(s.Title) }.Concat((s.Body ?? []).Select(k => w.Get(k))).Concat((s.List ?? []).Select(l => l.Said(w)))
            .Concat(new[] { s.Leave, s.Go, s.Waits }.Where(b => b?.Words is not null).Select(b => w.Get(b!.Words!)))
            .Concat(s.Waited is { } on ? [w.Get(on.Words, (on.With, "Office paper"))] : [])
            .Concat(s.Check is { } code ? [w.Get(code.Words, [.. code.With.Select(d => (d, w.Get("device.windows")))])] : []));
        Assert.All(said, line => { Assert.NotEmpty(line); Assert.DoesNotContain("{", line); });
    }
}
