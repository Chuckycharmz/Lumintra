namespace Lumintra.Core;

public readonly record struct BrightnessRange(uint Minimum, uint Maximum)
{
    public bool IsValid => Maximum > Minimum;

    public int ToPercent(uint value)
    {
        EnsureValid();
        return (int)Math.Round((Math.Clamp(value, Minimum, Maximum) - (double)Minimum)
            * 100 / (Maximum - (double)Minimum), MidpointRounding.AwayFromZero);
    }

    public uint FromPercent(double percent)
    {
        EnsureValid();
        if (!double.IsFinite(percent))
            throw new ArgumentOutOfRangeException(nameof(percent));
        return (uint)Math.Round(Minimum + Math.Clamp(percent, 0, 100)
            * (Maximum - (double)Minimum) / 100, MidpointRounding.AwayFromZero);
    }

    public static byte NearestLevel(IEnumerable<byte> levels, uint value) =>
        levels.OrderBy(level => Math.Abs((long)level - value)).ThenBy(level => level).First();

    private void EnsureValid()
    {
        if (!IsValid)
            throw new InvalidOperationException(LocalizedText.Choose(
                "The brightness range is invalid.", "La plage de luminosité est invalide."));
    }
}