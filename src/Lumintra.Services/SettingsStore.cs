using System.Text.Json;
using Lumintra.Core;

namespace Lumintra.Services;

public static class AppIdentity
{
    public const string DisplayName = "Lumintra";
    public const string StableId = "Lumintra";
}

public record AppSettings
{
    public string Theme { get; init; } = "Dark";
    public string Language { get; init; } = LocalizedText.DefaultLanguage;
    public bool StartupInitialized { get; init; }
}

public sealed class SettingsStore(string? directory = null)
{
    internal string FilePath { get; } = Path.Combine(directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppIdentity.StableId),
        "settings.json");

    public string? Warning { get; private set; }

    public AppSettings Load()
    {
        Warning = null;
        try
        {
            using var stream = File.OpenRead(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(stream);
            if (settings is null || string.IsNullOrWhiteSpace(settings.Theme))
                throw new JsonException(LocalizedText.Choose("Invalid settings.", "Paramètres invalides."));
            return settings with { Language = LocalizedText.Supported(settings.Language) ?? LocalizedText.DefaultLanguage };
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            Warning = LocalizedText.Choose(
                $"Unable to read settings; using defaults. {exception.Message}",
                $"Impossible de lire les paramètres; valeurs par défaut utilisées. {exception.Message}");
            return new();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.Theme);
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $"settings.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new AppSettings
                {
                    Theme = settings.Theme,
                    Language = LocalizedText.Supported(settings.Language) ?? LocalizedText.DefaultLanguage,
                    StartupInitialized = settings.StartupInitialized
                });
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, FilePath, overwrite: true);
            Warning = null;
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}