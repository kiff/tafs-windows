using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

/// <summary>A failed KIFF read in the iPad's plain words: KIFFError.errorDescription and PlainError.words(status:).</summary>
[Part("pairing")]
public class KiffErrorsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Theory]
    [InlineData(401, "error.signed_out")]
    [InlineData(0, "error.offline")]
    [InlineData(403, "error.not_allowed")]
    [InlineData(409, "error.changed")]
    [InlineData(429, "error.busy")]
    [InlineData(500, "error.down")]
    [InlineData(503, "error.down")]
    [InlineData(599, "error.down")]
    [InlineData(404, "error.ours")]
    [InlineData(400, "error.ours")]
    [InlineData(200, "error.ours")]
    public void Each_status_in_the_app_s_words(int status, string key) => Assert.Equal(En.Get(key), KiffErrors.Words(En, status));

    /// <summary>A refusal says the server's words for the person when it sends some that show, else the line; never its error or message.</summary>
    [Theory]
    [InlineData("""{"error": "conflict", "words": " Bitte neu versuchen. "}""", "Bitte neu versuchen.")]
    [InlineData("""{"error": "conflict", "message": "it moved"}""", null)]
    [InlineData("""{"error": "conflict", "words": "\u200B"}""", null)]
    [InlineData("""{"error": "conflict", "words": 3}""", null)]
    [InlineData("""["conflict"]""", null)]
    [InlineData("no JSON", null)]
    [InlineData("", null)]
    public void A_refusal_says_the_server_s_words_or_the_line(string body, string? words) =>
        Assert.Equal(words ?? En.Get("error.changed"), KiffErrors.Words(En, 409, body));

    [Fact]
    public void KIFF_s_reason_never_shows() =>
        Assert.Equal("Signed out of KIFF. Sign in again.", KiffErrors.Words(En, 401));
}
