using System.Globalization;

namespace Lumintra.Core;

public static class LocalizedText
{
    public static string Choose(string english, string french) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? french : english;
}