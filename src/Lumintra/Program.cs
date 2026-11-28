using System.Diagnostics;
using System.Windows;
using Lumintra.Hardware;
using Lumintra.Services;
using Lumintra.Presentation;

namespace Lumintra;

public static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        if (arguments.Length == 2 && arguments[0] == "--export-licenses")
        {
            try
            {
                using var notices = typeof(Program).Assembly.GetManifestResourceStream("Lumintra.Notices.zip")
                    ?? throw new InvalidOperationException("The license archive is available in the portable release produced by build.ps1.");
                System.IO.Compression.ZipFile.ExtractToDirectory(notices, Path.GetFullPath(arguments[1]), overwriteFiles: false);
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        if (arguments.Length == 2 && arguments[0] == "--startup-diagnostics")
        {
            try
            {
                File.WriteAllText(Path.GetFullPath(arguments[1]), $"portable={AppBuild.IsPortable.ToString().ToLowerInvariant()}\n");
                return 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return 1;
            }
        }

        if (arguments.Contains("--hardware-worker"))
        {
            Console.InputEncoding = System.Text.Encoding.UTF8;
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            HardwareServer.Run();
            return 0;
        }

        if (arguments.Length >= 2 && arguments[0] == "--wait-for-exit"
            && int.TryParse(arguments[1], out var processId))
        {
            try { using var parent = Process.GetProcessById(processId); if (!parent.WaitForExit(10000)) return 1; }
            catch (ArgumentException) { }
            arguments = arguments.Skip(2).ToArray();
        }

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Apply(false);
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("/Lumintra;component/Presentation/Controls.xaml", UriKind.Relative) });
        if (arguments.Length == 2 && arguments[0] is "--visual-check" or "--smoke-test" or "--restart-check")
            AppLog.DirectoryPath = Path.Combine(Path.GetFullPath(arguments[1]), "logs");
        if (arguments.Length == 2 && arguments[0] == "--visual-check")
        {
            application.Startup += async (_, _) =>
            {
                try { await VisualCheck.RunAsync(arguments[1]); application.Shutdown(); }
                catch (Exception exception) { Directory.CreateDirectory(arguments[1]); File.WriteAllText(Path.Combine(arguments[1], "error.txt"), exception.ToString()); application.Shutdown(1); }
            };
            return application.Run();
        }
        using var instance = new SingleInstance();
        if (!instance.TryAcquire()) return 0;
        application.Startup += async (_, _) =>
        {
            try
            {
                var testMode = arguments.Length == 2 && arguments[0] is "--smoke-test" or "--restart-check";
                var host = new ApplicationHost(application, testMode
                    ? new SettingsStore(Path.Combine(arguments[1], "test-settings", Guid.NewGuid().ToString("N"))) : null);
                if (arguments.Length == 2 && arguments[0] == "--restart-check")
                {
                    await host.StartAsync(true, initializeStartup: false);
                    await host.ExitAsync(true, Path.GetFullPath(arguments[1]));
                    return;
                }
                if (arguments.Length == 2 && arguments[0] == "--smoke-test")
                {
                    await host.SmokeTestAsync(arguments[1]);
                    return;
                }
                await host.StartAsync(arguments.Contains("--startup"));
            }
            catch (Exception exception)
            {
                if (arguments.Length == 2 && arguments[0] is "--smoke-test" or "--restart-check")
                {
                    Directory.CreateDirectory(arguments[1]);
                    File.WriteAllText(Path.Combine(arguments[1], "error.txt"), exception.ToString());
                    application.Shutdown(1);
                    return;
                }
                AppLog.Write("Startup", exception);
                MessageBox.Show(UiText.LaunchFailed, AppIdentity.DisplayName, MessageBoxButton.OK, MessageBoxImage.Error);
                application.Shutdown(1);
            }
        };
        return application.Run();
    }
}