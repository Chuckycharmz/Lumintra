using System.Text.Json;
using Xunit;

namespace Lumintra.Services.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "Lumintra.Tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("en", "Unable to read settings; using defaults. Invalid settings.")]
    [InlineData("fr", "Impossible de lire les paramètres; valeurs par défaut utilisées. Paramètres invalides.")]
    public void InvalidSettingsWarningUsesCurrentCulture(string language, string expected)
    {
        using var culture = new UiCultureScope(language);
        Directory.CreateDirectory(directory);
        var store = new SettingsStore(directory);
        File.WriteAllText(store.FilePath, "null");
        Assert.Equal(new AppSettings(), store.Load());
        Assert.Equal(expected, store.Warning);
    }

    [Fact]
    public void IdentityAndDefaultLocationAreStable()
    {
        Assert.Equal("Lumintra", AppIdentity.DisplayName);
        Assert.Equal("Lumintra", AppIdentity.StableId);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lumintra", "settings.json"), new SettingsStore().FilePath);
    }

    [Fact]
    public void MissingSettingsReturnDefaultsWithoutCreatingFiles()
    {
        var store = new SettingsStore(directory);
        Assert.Equal(new AppSettings(), store.Load());
        Assert.Null(store.Warning);
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void SaveReplacesSettingsAndPersistsOnlyPreferences()
    {
        var store = new SettingsStore(directory);
        store.Save(new() { Theme = "Light" });
        var expected = new AppSettings { Theme = "Dark", Language = "fr", StartupInitialized = true };
        store.Save(expected);
        Assert.Equal(expected, store.Load());
        using var json = JsonDocument.Parse(File.ReadAllText(store.FilePath));
        Assert.Equal(new[] { "Theme", "Language", "StartupInitialized" }, json.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Theory]
    [InlineData("{\"Theme\":\"Light\",\"StartupInitialized\":true}")]
    [InlineData("{\"Theme\":\"Light\",\"StartupInitialized\":true,\"Language\":null}")]
    [InlineData("{\"Theme\":\"Light\",\"StartupInitialized\":true,\"Language\":\"de\"}")]
    public void MissingOrUnsupportedLanguageDefaultsToEnglishWithoutLosingPreferences(string contents)
    {
        using var culture = new UiCultureScope("de-DE");
        Directory.CreateDirectory(directory);
        var store = new SettingsStore(directory);
        File.WriteAllText(store.FilePath, contents);
        var settings = store.Load();
        Assert.Equal("en", settings.Language);
        Assert.Equal("Light", settings.Theme);
        Assert.True(settings.StartupInitialized);
    }

    [Theory]
    [InlineData("fr-CA", "fr")]
    [InlineData("en-US", "en")]
    [InlineData("es-ES", "en")]
    public void NewSettingsUseWindowsLanguage(string culture, string expected)
    {
        using var scope = new UiCultureScope(culture);
        var store = new SettingsStore(directory);
        Assert.Equal(expected, store.Load().Language);
        Assert.Equal(expected, new AppSettings().Language);
    }

    [Theory]
    [InlineData("en-US", "{\"Theme\":\"Light\",\"StartupInitialized\":true,\"Language\":\"fr\"}", "fr")]
    [InlineData("fr-CA", "{\"Theme\":\"Light\",\"StartupInitialized\":true,\"Language\":\"en\"}", "en")]
    [InlineData("fr-CA", "{\"Theme\":\"Light\",\"StartupInitialized\":true}", "fr")]
    [InlineData("fr-CA", "{\"Theme\":\"Light\",\"StartupInitialized\":true,\"Unknown\":42}", "fr")]
    public void LegacySettingsKeepLanguage(string culture, string contents, string expected)
    {
        using var scope = new UiCultureScope(culture);
        Directory.CreateDirectory(directory);
        var store = new SettingsStore(directory);
        File.WriteAllText(store.FilePath, contents);
        var settings = store.Load();
        Assert.Null(store.Warning);
        Assert.Equal(expected, settings.Language);
        Assert.Equal("Light", settings.Theme);
        Assert.True(settings.StartupInitialized);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"Theme\":null}")]
    [InlineData("{\"Theme\":\" \"}")]
    [InlineData("{\"StartupInitialized\":\"yes\"}")]
    public void CorruptionReturnsDefaultsWithWarningAndCanBeRepaired(string contents)
    {
        Directory.CreateDirectory(directory);
        var store = new SettingsStore(directory);
        File.WriteAllText(store.FilePath, contents);
        Assert.Equal(new AppSettings(), store.Load());
        Assert.NotNull(store.Warning);
        Assert.Equal(contents, File.ReadAllText(store.FilePath));
        store.Save(new() { Theme = "Light" });
        Assert.Null(store.Warning);
        Assert.Equal("Light", store.Load().Theme);
    }

    [Fact]
    public void FailedReplacementPreservesOldSettingsAndRemovesTemporaryFile()
    {
        var store = new SettingsStore(directory);
        store.Save(new());
        using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var exception = Record.Exception(() => store.Save(new() { Theme = "Light" }));
            Assert.True(exception is IOException or UnauthorizedAccessException);
        }
        Assert.Equal(new AppSettings(), store.Load());
        Assert.Single(Directory.GetFiles(directory));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}