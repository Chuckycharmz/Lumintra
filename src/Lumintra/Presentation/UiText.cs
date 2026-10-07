using System.Globalization;

namespace Lumintra.Presentation;

internal static class UiText
{
    private static string Choose(string english, string french) => Language == "fr" ? french : english;
    public static string Language { get; private set; } = "en";
    public static void Apply(string language)
    {
        Language = language == "fr" ? "fr" : "en";
        var culture = CultureInfo.GetCultureInfo(Language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    public static string Open => Choose("Open Lumintra", "Ouvrir Lumintra");
    public static string Detect => Choose("Detect displays", "D\u00e9tecter les \u00e9crans");
    public static string Startup => Choose("Start with Windows", "D\u00e9marrer avec Windows");
    public static string Dark => Choose("Dark theme", "Th\u00e8me sombre");
    public static string Light => Choose("Light theme", "Th\u00e8me clair");
    public static string Restart => Choose("Restart", "Red\u00e9marrer");
    public static string Quit => Choose("Quit", "Quitter");
    public static string Detecting => Choose("Detecting displays...", "D\u00e9tection des \u00e9crans...");
    public static string Unavailable => Choose("Unavailable", "Indisponible");
    public static string Retry => Choose("Run display detection again.", "Relancez la d\u00e9tection des \u00e9crans.");
    public static string RecoveryScheduled => Choose("Automatic display detection will retry shortly.",
        "La d\u00e9tection automatique sera retent\u00e9e sous peu.");
    public static string Empty => Choose("No active displays found. Check the connections and Windows display settings.",
        "Aucun \u00e9cran actif trouv\u00e9. V\u00e9rifiez les branchements et les param\u00e8tres d'affichage Windows.");
    public static string Detected(int count, int controlled) => Choose(
        $"Detection complete: {count} display(s), {controlled} adjustable.",
        $"D\u00e9tection termin\u00e9e : {count} \u00e9cran(s), {controlled} r\u00e9glable(s).");
    public static string DetectionFailed(string error) => Choose($"Display detection failed: {error}", $"D\u00e9tection impossible : {error}");
    public static string SaveFailed(string error) => Choose($"Settings could not be saved: {error}", $"Param\u00e8tres non enregistr\u00e9s : {error}");
    public static string StartupResult(bool enabled) => enabled
        ? Choose("Start with Windows enabled.", "D\u00e9marrage avec Windows activ\u00e9.")
        : Choose("Start with Windows disabled.", "D\u00e9marrage avec Windows d\u00e9sactiv\u00e9.");
}