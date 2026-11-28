using System.Management;
using Lumintra.Core;

namespace Lumintra.Hardware;

internal sealed record WmiEndpoint(string InstanceName, IBrightnessControl? Control, string? UnavailableReason = null);
internal sealed record WmiMonitorName(string InstanceName, string Name);
internal sealed record WmiDiscovery(IReadOnlyList<WmiEndpoint> Endpoints,
    IReadOnlyList<WmiMonitorName> Names, string? Warning = null);

internal interface IWmiSource
{
    WmiDiscovery Read();
}

internal sealed class WmiSource : IWmiSource
{
    public WmiDiscovery Read()
    {
        var warnings = new List<string>();
        var methods = new List<(string Instance, string Path)>();
        var endpoints = new List<WmiEndpoint>();
        var names = new List<WmiMonitorName>();

        Query("WmiMonitorBrightnessMethods", warnings, item =>
        {
            if (item["Active"] is true && item["InstanceName"] is string instance)
                methods.Add((instance, item.Path.Path));
        });
        Query("WmiMonitorBrightness", warnings, item =>
        {
            if (item["Active"] is not true || item["InstanceName"] is not string instance)
                return;
            var matches = methods.Where(method => method.Instance.Equals(instance, StringComparison.OrdinalIgnoreCase)).ToArray();
            endpoints.Add(matches.Length == 1
                ? new(instance, new WmiBrightnessControl(instance, item.Path.Path, matches[0].Path))
                : new(instance, null, LocalizedText.Choose(
                    "No unique WMI method exactly matches the brightness instance.",
                    "Aucune methode WMI unique correspondant exactement à l'instance de luminosité.")));
        });
        Query("WmiMonitorID", warnings, item =>
        {
            if (item["Active"] is not true || item["InstanceName"] is not string instance)
                return;
            var name = DecodeName(item["UserFriendlyName"] as ushort[]);
            if (name.Length == 0)
                name = $"{DecodeName(item["ManufacturerName"] as ushort[])} {DecodeName(item["ProductCodeID"] as ushort[])}".Trim();
            if (name.Length > 0)
                names.Add(new(instance, name));
        });
        return new(endpoints, names, warnings.Count == 0 ? null : string.Join(" ", warnings));
    }

    internal static string DecodeName(ushort[]? characters) => characters is null ? ""
        : new string(characters.TakeWhile(character => character != 0).Select(character => (char)character).ToArray()).Trim();

    private static void Query(string className, List<string> warnings, Action<ManagementObject> consume)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", $"SELECT * FROM {className}");
            searcher.Options.Timeout = TimeSpan.FromSeconds(2);
            using var results = searcher.Get();
            foreach (ManagementObject item in results)
            {
                using (item)
                {
                    try
                    {
                        consume(item);
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        warnings.Add($"{className} : {exception.Message}");
                    }
                }
            }
        }
        catch (ManagementException exception) when (exception.ErrorCode is ManagementStatus.NotSupported or ManagementStatus.InvalidClass)
        {
            if (className == "WmiMonitorID")
                warnings.Add(LocalizedText.Choose(
                    "WMI names are unavailable; Windows names are used.",
                    "Les noms WMI ne sont pas disponibles; les noms Windows sont utilises."));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            warnings.Add(LocalizedText.Choose(
                $"{className} unavailable: {exception.Message}", $"{className} indisponible : {exception.Message}"));
        }
    }
}

internal sealed class WmiBrightnessControl(string instanceName, string brightnessPath,
    string methodsPath) : IBrightnessControl
{
    private byte[] levels = [];

    public IReadOnlyList<byte>? DiscreteLevels => levels.Length == 0 ? null : levels;

    public BrightnessReading Read()
    {
        using var item = new ManagementObject(brightnessPath);
        item.Get();
        ValidateInstance(item);
        if (item["Level"] is not byte[] supported || supported.Length == 0
            || supported.Any(level => level > 100) || item["CurrentBrightness"] is not byte current)
            throw new InvalidOperationException(LocalizedText.Choose(
                "Invalid or missing WMI brightness levels.", "Niveaux WMI de luminosité invalides ou absents."));

        var reading = new BrightnessReading(supported.Min(), current, supported.Max()).Validate();
        levels = supported;
        return reading;
    }

    public void Write(uint value)
    {
        if (levels.Length == 0)
            throw new InvalidOperationException(LocalizedText.Choose(
                "A valid WMI reading is required before writing.", "Une lecture WMI valide est requise avant l'écriture."));
        using var methods = new ManagementObject(methodsPath);
        methods.Get();
        ValidateInstance(methods);
        using var arguments = methods.GetMethodParameters("WmiSetBrightness");
        arguments["Timeout"] = 0u;
        arguments["Brightness"] = BrightnessRange.NearestLevel(levels, value);
        using var result = methods.InvokeMethod("WmiSetBrightness", arguments, null);
        if (result?["ReturnValue"] is not uint status || status != 0)
            throw new InvalidOperationException(LocalizedText.Choose(
                $"WmiSetBrightness failed: {result?["ReturnValue"] ?? "no status"}.",
                $"WmiSetBrightness a échoué : {result?["ReturnValue"] ?? "aucun statut"}."));
    }

    private void ValidateInstance(ManagementObject item)
    {
        if (item["Active"] is not true || item["InstanceName"] is not string actual
            || !actual.Equals(instanceName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(LocalizedText.Choose(
                "The WMI instance is no longer active or its identity has changed. Run detect again.",
                "L'instance WMI n'est plus active ou son identité a changé. Relancer detect."));
    }
}