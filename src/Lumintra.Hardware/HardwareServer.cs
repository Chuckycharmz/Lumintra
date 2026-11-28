using System.Globalization;
using System.Text.Json;
using Lumintra.Core;

namespace Lumintra.Hardware;

public static class HardwareServer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static void Run() => Run(new HardwareService(new WindowsMonitorApi(),
        new WindowsDisplaySource(), new WmiSource()), Console.In, Console.Out);

    internal static void Run(IHardwareService service, TextReader input, TextWriter output)
    {
        using (service)
        {
            while (input.ReadLine() is { } line)
            {
                HardwareResponse response;
                var previousCulture = CultureInfo.CurrentUICulture;
                try
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
                    var envelope = JsonSerializer.Deserialize<RequestLanguage>(line, JsonOptions);
                    var language = envelope is null ? "en" : envelope.Language;
                    if (language is not ("en" or "fr"))
                    {
                        response = new(Error: "Language must be en or fr.");
                    }
                    else
                    {
                        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                        var request = JsonSerializer.Deserialize<HardwareRequest>(line, JsonOptions);
                        response = request switch
                        {
                            { Command: "detect" } => service.Detect(),
                            { Command: "set", MonitorId: { Length: > 0 }, Percent: >= 0 and <= 100 }
                                => service.Set(request.MonitorId, request.Percent.Value),
                            { Command: "set" } => new(Error: LocalizedText.Choose(
                                "set requires MonitorId and Percent between 0 and 100.",
                                "set exige MonitorId et Percent entre 0 et 100.")),
                            _ => new(Error: LocalizedText.Choose(
                                "Unknown command. Allowed commands: detect, set.",
                                "Commande inconnue. Commandes permises : detect, set."))
                        };
                    }
                }
                catch (JsonException)
                {
                    response = new(Error: LocalizedText.Choose("Invalid JSON request.", "Requête JSON invalide."));
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    response = new(Error: exception.Message);
                }
                finally
                {
                    CultureInfo.CurrentUICulture = previousCulture;
                }

                output.WriteLine(JsonSerializer.Serialize(response));
                output.Flush();
            }
        }
    }

    private sealed record RequestLanguage(string Language = "en");
}

internal interface IHardwareService : IDisposable
{
    HardwareResponse Detect();
    HardwareResponse Set(string monitorId, int percent);
}