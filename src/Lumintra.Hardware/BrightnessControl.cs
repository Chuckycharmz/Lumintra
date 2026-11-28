using Lumintra.Core;

namespace Lumintra.Hardware;

internal readonly record struct BrightnessReading(uint Minimum, uint Current, uint Maximum)
{
    internal BrightnessRange Range => new(Minimum, Maximum);

    internal BrightnessReading Validate()
    {
        if (!Range.IsValid || Current < Minimum || Current > Maximum)
            throw new InvalidOperationException(LocalizedText.Choose(
                "The monitor reported an invalid brightness range or value.",
                "Plage ou valeur de luminosité invalide rapportée par le moniteur."));
        return this;
    }
}

internal interface IBrightnessControl
{
    BrightnessReading Read();
    BrightnessReading ReadAfterWrite() => Read();
    // Supported raw levels when the panel only accepts discrete values (WMI); null for continuous controls.
    IReadOnlyList<byte>? DiscreteLevels => null;
    void Write(uint value);
}

internal sealed class DdcBrightnessControl(IMonitorApi api, SafePhysicalMonitorHandle handle,
    bool useVcp, Action<int>? readbackDelay = null) : IBrightnessControl
{
    private readonly Action<int> waitBetweenReads = readbackDelay ?? Thread.Sleep;

    // Some monitors stay busy briefly after a change and reject the next DDC/CI read.
    public BrightnessReading Read() => ReadWithRetries([0, 100, 250, 500]);

    public BrightnessReading ReadAfterWrite() => ReadWithRetries([100, 150, 300]);

    private BrightnessReading ReadWithRetries(int[] delays)
    {
        string? error = null;
        foreach (var milliseconds in delays)
        {
            if (milliseconds > 0)
                waitBetweenReads(milliseconds);
            if (api.TryRead(handle, useVcp, out var reading, out error))
                return reading.Validate();
        }
        throw new InvalidOperationException(error);
    }

    public void Write(uint value) => api.Write(handle, useVcp, value);
}