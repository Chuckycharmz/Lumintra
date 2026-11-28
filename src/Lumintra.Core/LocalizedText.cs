using System.Globalization;

namespace Lumintra.Core;

public static class LocalizedText
{
    public static string Choose(string english, string french) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? french : english;

    public static string DefaultLanguage =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";

    public static string? Supported(string? language) => language is "fr" or "en" ? language : null;

    public static IReadOnlyDictionary<string, string> English { get; } = new Dictionary<string, string>
    {
        ["Open"] = "Open Lumintra",
        ["Detect"] = "Detect displays",
        ["Startup"] = "Start with Windows",
        ["Dark"] = "Dark theme",
        ["Light"] = "Light theme",
        ["Restart"] = "Restart",
        ["Quit"] = "Quit",
        ["Detecting"] = "Detecting displays...",
        ["Unavailable"] = "Unavailable",
        ["Retry"] = "Run display detection again.",
        ["RecoveryScheduled"] = "Automatic display detection will retry shortly.",
        ["Empty"] = "No active displays found. Check the connections and Windows display settings.",
        ["Detected"] = "Detection complete: {0} display(s), {1} adjustable.",
        ["SeeLog"] = "Details were written to the Lumintra log.",
        ["DetectionFailed"] = "Display detection failed.",
        ["AdjustFailed"] = "The adjustment could not be applied.",
        ["SaveFailed"] = "Settings could not be saved.",
        ["StartupFailed"] = "Start with Windows could not be changed.",
        ["RestartFailed"] = "Lumintra could not restart.",
        ["LaunchFailed"] = "Lumintra could not start.",
        ["StartupOn"] = "Start with Windows enabled.",
        ["StartupOff"] = "Start with Windows disabled.",
        ["CountNone"] = "No display",
        ["CountOne"] = "1 display connected",
        ["CountMany"] = "{0} displays connected",
        ["TrayBrightness"] = "Lumintra — brightness {0} %",
        ["TrayNoAdjustable"] = "Lumintra — no adjustable display",
        ["AllDisplays"] = "All displays",
        ["Presets"] = "Presets",
        ["PresetDay"] = "Day",
        ["PresetEvening"] = "Evening",
        ["PresetNight"] = "Night",
        ["PresetItem"] = "{0} — {1} %",
        ["SavePresetAs"] = "Save current values as…",
    };

    public static IReadOnlyDictionary<string, string> French { get; } = new Dictionary<string, string>
    {
        ["Open"] = "Ouvrir Lumintra",
        ["Detect"] = "Détecter les écrans",
        ["Startup"] = "Démarrer avec Windows",
        ["Dark"] = "Thème sombre",
        ["Light"] = "Thème clair",
        ["Restart"] = "Redémarrer",
        ["Quit"] = "Quitter",
        ["Detecting"] = "Détection des écrans...",
        ["Unavailable"] = "Indisponible",
        ["Retry"] = "Relancez la détection des écrans.",
        ["RecoveryScheduled"] = "La détection automatique sera retentée sous peu.",
        ["Empty"] = "Aucun écran actif trouvé. Vérifiez les branchements et les paramètres d'affichage Windows.",
        ["Detected"] = "Détection terminée : {0} écran(s), {1} réglable(s).",
        ["SeeLog"] = "Les détails sont dans le journal de Lumintra.",
        ["DetectionFailed"] = "Détection des écrans impossible.",
        ["AdjustFailed"] = "Le réglage n'a pas pu être appliqué.",
        ["SaveFailed"] = "Paramètres non enregistrés.",
        ["StartupFailed"] = "Impossible de modifier le démarrage avec Windows.",
        ["RestartFailed"] = "Lumintra n'a pas pu redémarrer.",
        ["LaunchFailed"] = "Lumintra n'a pas pu démarrer.",
        ["StartupOn"] = "Démarrage avec Windows activé.",
        ["StartupOff"] = "Démarrage avec Windows désactivé.",
        ["CountNone"] = "Aucun écran",
        ["CountOne"] = "1 écran connecté",
        ["CountMany"] = "{0} écrans connectés",
        ["TrayBrightness"] = "Lumintra — luminosité {0} %",
        ["TrayNoAdjustable"] = "Lumintra — aucun écran réglable",
        ["AllDisplays"] = "Tous les écrans",
        ["Presets"] = "Préréglages",
        ["PresetDay"] = "Jour",
        ["PresetEvening"] = "Soir",
        ["PresetNight"] = "Nuit",
        ["PresetItem"] = "{0} — {1} %",
        ["SavePresetAs"] = "Enregistrer les valeurs actuelles comme…",
    };

    public static string Get(string language, string key) => (language == "fr" ? French : English)[key];

    public static string Format(string language, string key, params object[] values) =>
        string.Format(CultureInfo.GetCultureInfo(language == "fr" ? "fr" : "en"), Get(language, key), values);

    public static string DisplayCount(string language, int count) => count switch
    {
        <= 0 => Get(language, "CountNone"),
        1 => Get(language, "CountOne"),
        _ => Format(language, "CountMany", count)
    };
}
