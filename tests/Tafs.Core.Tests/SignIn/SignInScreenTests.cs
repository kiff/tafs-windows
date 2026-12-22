using Tafs.Core.SignIn;

namespace Tafs.Core.Tests.SignIn;

[Part("pairing")]
public class SignInScreenTests
{
    [Theory]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("nl")]
    [InlineData("pl")]
    [InlineData("pt")]
    [InlineData("tk")]
    [InlineData("hi")]
    [InlineData("ur")]
    public void The_legal_pages_open_in_the_app_s_language(string language)
    {
        Assert.Equal($"https://kiff.dev/{language}/tafs/terms", SignInScreen.Terms(language).AbsoluteUri);
        Assert.Equal($"https://kiff.dev/{language}/tafs/privacy", SignInScreen.Privacy(language).AbsoluteUri);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("xx")]
    [InlineData("")]
    public void English_and_any_language_kiff_dev_lacks_open_the_English_pages(string language)
    {
        Assert.Equal("https://kiff.dev/tafs/terms", SignInScreen.Terms(language).AbsoluteUri);
        Assert.Equal("https://kiff.dev/tafs/privacy", SignInScreen.Privacy(language).AbsoluteUri);
    }
}

[Part("pairing")]
public class LegalCodeTests
{
    [Theory]
    [InlineData("ja", "https://kiff.dev/ja/tafs/terms")]
    [InlineData("ar", "https://kiff.dev/ar/tafs/terms")]
    [InlineData("he", "https://kiff.dev/he/tafs/terms")]
    [InlineData("zh-Hant", "https://kiff.dev/zh/tafs/terms")]
    [InlineData("sr-Latn", "https://kiff.dev/sr/tafs/terms")]
    [InlineData("pt-BR", "https://kiff.dev/pt-br/tafs/terms")]
    [InlineData("pt", "https://kiff.dev/pt/tafs/terms")]
    public void Each_language_opens_kiff_dev_s_page_under_KIFF_s_code(string language, string terms) =>
        Assert.Equal(terms, SignInScreen.Terms(language).AbsoluteUri);

    /// <summary>Brazilian Portuguese opens its own pages, KIFF's and tafs's, at the lower-case path kiff.dev serves.</summary>
    [Fact]
    public void Brazilian_Portuguese_opens_its_own_pages()
    {
        Assert.Equal("https://kiff.dev/pt-br/tafs/privacy", SignInScreen.Privacy("pt-BR").AbsoluteUri);
        Assert.Equal("https://kiff.dev/pt-br/privacy", Onboarding.KiffPage("pt-BR", "privacy").AbsoluteUri);
        Assert.Equal("https://kiff.dev/pt/privacy", Onboarding.KiffPage("pt", "privacy").AbsoluteUri);
    }
}
