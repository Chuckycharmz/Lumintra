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

    public const int WheelNotch = 120;

    // One wheel notch (120) moves by one step; partial deltas from precision touchpads still move by one step.
    public static int Step(int current, int wheelDelta, int step = 5)
    {
        var notches = wheelDelta / WheelNotch;
        if (notches == 0) notches = Math.Sign(wheelDelta);
        return (int)Math.Clamp((long)current + (long)notches * step, 0, 100);
    }

    // Panels with coarse WMI levels (e.g. every 10 or 25 %) would round a 5 % request back to the current level;
    // move to the next supported level in the wheel's direction instead.
    public static int Step(int current, int wheelDelta, IReadOnlyList<int>? levels, int step = 5)
    {
        var target = Step(current, wheelDelta, step);
        if (levels is null || levels.Count == 0 || wheelDelta == 0) return target;
        if (wheelDelta > 0)
        {
            var above = levels.Where(level => level > current && level >= target).DefaultIfEmpty(-1).Min();
            return above >= 0 ? Math.Clamp(above, 0, 100) : current;
        }
        var below = levels.Where(level => level < current && level <= target).DefaultIfEmpty(-1).Max();
        return below >= 0 ? Math.Clamp(below, 0, 100) : current;
    }

    private void EnsureValid()
    {
        if (!IsValid)
            throw new InvalidOperationException(LocalizedText.Choose(
                "The brightness range is invalid.", "La plage de luminosité est invalide."));
    }
}