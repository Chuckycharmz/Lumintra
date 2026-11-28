using System.Globalization;
using System.Text.Json;
using Lumintra.Core;
using Xunit;

namespace Lumintra.Tests;

public class BrightnessRangeTests
{
    [Theory]
    [InlineData(20, 220, 20, 0)]
    [InlineData(20, 220, 120, 50)]
    [InlineData(20, 220, 220, 100)]
    [InlineData(20, 220, 0, 0)]
    [InlineData(20, 220, 999, 100)]
    [InlineData(0, uint.MaxValue, uint.MaxValue, 100)]
    public void NormalizesHardwareBounds(uint minimum, uint maximum, uint value, int expected) =>
        Assert.Equal(expected, new BrightnessRange(minimum, maximum).ToPercent(value));

    [Theory]
    [InlineData(-10, 20)]
    [InlineData(0, 20)]
    [InlineData(50, 120)]
    [InlineData(100, 220)]
    [InlineData(120, 220)]
    public void ConvertsPercentBackToHardware(double percent, uint expected) =>
        Assert.Equal(expected, new BrightnessRange(20, 220).FromPercent(percent));

    [Fact]
    public void RejectsInvalidRangesAndNonFiniteInput()
    {
        Assert.Throws<InvalidOperationException>(() => new BrightnessRange(5, 5).ToPercent(5));
        Assert.Throws<InvalidOperationException>(() => new BrightnessRange(10, 5).FromPercent(50));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BrightnessRange(0, 100).FromPercent(double.NaN));
    }

    [Fact]
    public void SelectsSupportedInternalPanelLevel() =>
        Assert.Equal((byte)40, BrightnessRange.NearestLevel([0, 20, 40, 60, 100], 48));

    [Theory]
    [InlineData(98, 120, 100)]
    [InlineData(100, 120, 100)]
    [InlineData(90, 480, 100)]
    public void StepUpClampsAt100(int current, int wheelDelta, int expected) =>
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta));

    [Theory]
    [InlineData(3, -120, 0)]
    [InlineData(0, -120, 0)]
    [InlineData(10, -480, 0)]
    public void StepDownClampsAt0(int current, int wheelDelta, int expected) =>
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta));

    [Theory]
    [InlineData(50, 120, 55)]
    [InlineData(50, -120, 45)]
    [InlineData(50, 240, 60)]
    [InlineData(50, 30, 55)]
    [InlineData(50, -30, 45)]
    [InlineData(50, 0, 50)]
    public void StepUsesFivePercent(int current, int wheelDelta, int expected) =>
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta));

    [Theory]
    [InlineData(20, 120, 30)]
    [InlineData(30, -120, 20)]
    [InlineData(25, 120, 30)]
    [InlineData(100, 120, 100)]
    [InlineData(0, -120, 0)]
    public void StepMovesToTheNextLevelOnATenPercentPanel(int current, int wheelDelta, int expected) =>
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta, [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100]));

    [Theory]
    [InlineData(0, 120, 25)]
    [InlineData(25, 120, 50)]
    [InlineData(50, -120, 25)]
    [InlineData(25, -120, 0)]
    [InlineData(75, 240, 100)]
    [InlineData(100, 120, 100)]
    public void StepMovesOneLevelPerNotchOnAQuarterPanel(int current, int wheelDelta, int expected) =>
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta, [0, 25, 50, 75, 100]));

    [Theory]
    [InlineData(50, 120, 55)]
    [InlineData(50, -120, 45)]
    [InlineData(98, 120, 100)]
    public void ContinuousDisplaysKeepFivePercentSteps(int current, int wheelDelta, int expected)
    {
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta, null));
        Assert.Equal(expected, BrightnessRange.Step(current, wheelDelta, []));
    }

    [Theory]
    [InlineData("en", "The brightness range is invalid.")]
    [InlineData("fr", "La plage de luminosité est invalide.")]
    [InlineData("fr-CA", "La plage de luminosité est invalide.")]
    [InlineData("de", "The brightness range is invalid.")]
    public void LocalizesInvalidRange(string language, string expected)
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var exception = Assert.Throws<InvalidOperationException>(() =>
                new BrightnessRange(5, 5).ToPercent(5));
            Assert.Equal(expected, exception.Message);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    [Fact]
    public void SnapshotLevelsSurviveTheWorkerProtocol()
    {
        var json = JsonSerializer.Serialize(new HardwareResponse([new("panel", "Panel", "WMI", 20, null, Levels: [0, 50, 100])]));
        var monitor = Assert.Single(JsonSerializer.Deserialize<HardwareResponse>(json)!.Monitors!);
        Assert.Equal([0, 50, 100], monitor.Levels!);
        var legacy = JsonSerializer.Deserialize<MonitorSnapshot>("{\"Id\":\"a\",\"Name\":\"A\",\"Connection\":\"HDMI\",\"Brightness\":40}");
        Assert.Null(legacy!.Levels);
    }

    [Fact]
    public void LegacyHardwareRequestDefaultsToEnglish()
    {
        Assert.Equal("en", new HardwareRequest("detect").Language);
        var request = JsonSerializer.Deserialize<HardwareRequest>("{\"Command\":\"detect\"}");
        Assert.NotNull(request);
        Assert.Equal("en", request.Language);
    }
}