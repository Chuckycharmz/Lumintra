using System.Globalization;
using Lumintra.Core;
using Lumintra.Services;

namespace Lumintra.Presentation;

internal static class UiText
{
    private static string Text(string key) => LocalizedText.Get(Language, key);
    private static string WithLog(string key) => Text(key) + " " + Text("SeeLog");
    public static string Language { get; private set; } = LocalizedText.DefaultLanguage;
    public static void Apply(string language)
    {
        Language = language == "fr" ? "fr" : "en";
        var culture = CultureInfo.GetCultureInfo(Language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    public static string Open => Text("Open");
    public static string Detect => Text("Detect");
    public static string Startup => Text("Startup");
    public static string Dark => Text("Dark");
    public static string Light => Text("Light");
    public static string Restart => Text("Restart");
    public static string Quit => Text("Quit");
    public static string Detecting => Text("Detecting");
    public static string Unavailable => Text("Unavailable");
    public static string Retry => Text("Retry");
    public static string RecoveryScheduled => Text("RecoveryScheduled");
    public static string Empty => Text("Empty");
    public static string Detected(int count, int controlled) => LocalizedText.Format(Language, "Detected", count, controlled);
    public static string DisplayCount(int count) => LocalizedText.DisplayCount(Language, count);
    public static string DetectionFailed => WithLog("DetectionFailed");
    public static string AdjustFailed => WithLog("AdjustFailed");
    public static string SaveFailed => WithLog("SaveFailed");
    public static string StartupFailed => WithLog("StartupFailed");
    public static string RestartFailed => WithLog("RestartFailed");
    public static string LaunchFailed => WithLog("LaunchFailed");
    public static string StartupResult(bool enabled) => Text(enabled ? "StartupOn" : "StartupOff");
    public static string TrayBrightness(int percent) => LocalizedText.Format(Language, "TrayBrightness", percent);
    public static string TrayNoAdjustable => Text("TrayNoAdjustable");
    public static string AllDisplays => Text("AllDisplays");
    public static string Presets => Text("Presets");
    public static string SavePresetAs => Text("SavePresetAs");
    public static string PresetName(BrightnessPreset preset) => Text("Preset" + preset);
    public static string PresetItem(BrightnessPreset preset, int percent) =>
        LocalizedText.Format(Language, "PresetItem", PresetName(preset), percent);
}
