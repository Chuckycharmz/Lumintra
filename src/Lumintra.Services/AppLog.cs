namespace Lumintra.Services;

public static class AppLog
{
    private const long MaximumLength = 512 * 1024;
    private static readonly Lock Gate = new();

    public static string DirectoryPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppIdentity.StableId);

    public static string FilePath => Path.Combine(DirectoryPath, "lumintra.log");

    public static void Write(string context, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > MaximumLength)
                    File.Move(FilePath, Path.Combine(DirectoryPath, "lumintra.old.log"), overwrite: true);
                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:O} {context}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // The log is a diagnostic aid only; the user already sees a localized message.
            }
        }
    }
}
