using System.Globalization;
using StandFlow.Application.Localization;

namespace StandFlow.Tests.Application;

public class LocalizationServiceTests
{
    private static CultureInfo C(string name) => CultureInfo.GetCultureInfo(name);

    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("de-AT", "de")]
    [InlineData("es-CL", "es")]
    [InlineData("es-ES", "es")]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("ja-JP", "en")]
    [InlineData("", "en")]
    public void Automatic_follows_windows_ui_language(string os, string expected) =>
        Assert.Equal(expected, LocalizationService.Resolve("", C(os)));

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("pt-BR")]
    public void Manual_setting_wins_over_windows(string code) =>
        Assert.Equal(code, LocalizationService.Resolve(code, C("ja-JP")));

    [Fact]
    public void Invalid_setting_is_treated_as_automatic() =>
        Assert.Equal("de", LocalizationService.Resolve("xx", C("de-DE")));

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData("xx", "")]
    [InlineData("pt-br", "pt-BR")]
    [InlineData("DE", "de")]
    [InlineData(" fr ", "fr")]
    public void Normalize_returns_supported_code_or_automatic(string? input, string expected) =>
        Assert.Equal(expected, LocalizationService.Normalize(input));

    [Theory]
    [InlineData("es", "es-CL", "es-CL")]
    [InlineData("es", "en-US", "es-ES")]
    [InlineData("pt-BR", "pt-PT", "pt-PT")]
    [InlineData("en", "", "en-US")]
    [InlineData("de", "de", "de-DE")]
    [InlineData("fr", "fr-CH", "fr-CH")]
    public void Format_culture_keeps_windows_region_only_when_language_matches(string code, string os, string expected) =>
        Assert.Equal(expected, LocalizationService.FormatCulture(code, C(os)).Name);

    [Fact]
    public void Supported_codes_are_the_five_languages() =>
        Assert.Equal(["en", "de", "es", "fr", "pt-BR"], LocalizationService.SupportedCodes);
}
