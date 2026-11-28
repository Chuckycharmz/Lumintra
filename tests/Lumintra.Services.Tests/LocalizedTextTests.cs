using Lumintra.Core;
using Xunit;

namespace Lumintra.Services.Tests;

public sealed class LocalizedTextTests
{
    [Fact]
    public void DictionariesHaveSameKeys()
    {
        var english = LocalizedText.English.Keys.Order(StringComparer.Ordinal).ToArray();
        var french = LocalizedText.French.Keys.Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(english, french);
        Assert.All(LocalizedText.English.Values.Concat(LocalizedText.French.Values), value => Assert.False(string.IsNullOrWhiteSpace(value)));
    }

    [Theory]
    [InlineData("fr", 0, "Aucun écran")]
    [InlineData("fr", 1, "1 écran connecté")]
    [InlineData("fr", 2, "2 écrans connectés")]
    [InlineData("en", 0, "No display")]
    [InlineData("en", 1, "1 display connected")]
    [InlineData("en", 3, "3 displays connected")]
    public void CountTextIsLocalized(string language, int count, string expected) =>
        Assert.Equal(expected, LocalizedText.DisplayCount(language, count));

    [Theory]
    [InlineData("fr-CA", "fr")]
    [InlineData("fr-FR", "fr")]
    [InlineData("en-US", "en")]
    [InlineData("de-DE", "en")]
    public void DefaultLanguageFollowsWindows(string culture, string expected)
    {
        using var scope = new UiCultureScope(culture);
        Assert.Equal(expected, LocalizedText.DefaultLanguage);
    }
}
