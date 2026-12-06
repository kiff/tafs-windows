using System.Text.Json;
using Tafs.Core.Contracts;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The first-run welcome, once per person, as tafs cloud pins it in contracts/welcome.json.</summary>
[Part("pairing")]
public class WelcomeTests
{
    static CloudRead Read(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void It_shows_until_the_person_s_first_Let_s_go_and_never_on_a_later_sign_in()
    {
        var cases = ContractFile.Cases(SharedFiles.Contract("welcome.json"));
        Assert.All(cases, c => Assert.Equal(Welcome.Path, c.Path));
        var asked = cases.Where(c => c.Method == "GET").ToList();
        Assert.Equal(2, asked.Count);
        // A person who hasn't seen it, then a later sign-in on any device, after Let's go.
        Assert.True(Welcome.Shows(CloudRead.Of(asked[0].Body)));
        Assert.False(Welcome.Shows(CloudRead.Of(asked[1].Body)));
        Assert.False(Welcome.Shows(CloudRead.Of(cases.Single(c => c.Method == "POST").Body)));
    }

    [Fact]
    public void Anything_but_show_true_draws_no_welcome()
    {
        // An older tafs cloud (404), a read that failed, and the store missing (show false) all draw none.
        Assert.False(Welcome.Shows(new CloudRead(null, "tafs cloud answered 404", 404)));
        Assert.False(Welcome.Shows(new CloudRead(null, "unreached")));
        Assert.False(Welcome.Shows(Read("""{"welcome":{"show":false}}""")));
        Assert.False(Welcome.Shows(Read("""{"welcome":{}}""")));
        Assert.False(Welcome.Shows(Read("""{"welcome":{"show":"true"}}""")));
        Assert.False(Welcome.Shows(Read("""{"show":true}""")));
        Assert.False(Welcome.Shows(Read("[]")));
        Assert.True(Welcome.Shows(Read("""{"welcome":{"show":true,"later":1}}""")));
        Assert.Equal("{}", System.Text.Encoding.UTF8.GetString(Welcome.SeenBody));
    }
}
