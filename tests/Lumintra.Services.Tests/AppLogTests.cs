using Xunit;

namespace Lumintra.Services.Tests;

public sealed class AppLogTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "Lumintra.Tests", Guid.NewGuid().ToString("N"));
    private readonly string previous = AppLog.DirectoryPath;

    [Fact]
    public void ExceptionDetailsGoToTheLocalLog()
    {
        AppLog.DirectoryPath = directory;
        AppLog.Write("Display detection", new IOException("raw technical detail"));
        var contents = File.ReadAllText(AppLog.FilePath);
        Assert.Contains("Display detection", contents);
        Assert.Contains("System.IO.IOException: raw technical detail", contents);
    }

    public void Dispose()
    {
        AppLog.DirectoryPath = previous;
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
