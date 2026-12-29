using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

[Part("record")]
public class CloudReadTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Theory]
    [InlineData("""{"error": "busy", "words": "tafs cloud is busy. Try again in a minute."}""", 503, "tafs cloud is busy. Try again in a minute.")]
    [InlineData("""{"error": "taf not found"}""", 404, "taf not found")]
    [InlineData("not json", 502, "tafs cloud answered 502")]
    [InlineData("", 500, "tafs cloud answered 500")]
    public void A_refusal_says_tafs_cloud_s_words_else_its_error_else_its_status(string body, int status, string why) =>
        Assert.Equal(why, CloudRead.Refused(En, status, body).Why);

    [Fact]
    public void One_that_did_not_reach_says_so() => Assert.Equal("It didn't reach the server. Try again once you're online.", CloudRead.Unreached(En).Why);
}
