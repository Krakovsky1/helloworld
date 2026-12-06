using UnityEngine;
using UnityEngine.Localization.Settings;

// Texty nových panelov v slovenčine a angličtine, rovnako ako personál (NFR-24).
// Najprv sa skúsi tabuľka GameTexts. Kým v nej kľúč nie je, použije sa text podľa zvoleného jazyka.
public static class UiText
{
    public static string T(string key, string sk, string en, params object[] args)
    {
        string fallback = IsEnglish ? en : sk;
        if (args != null && args.Length > 0)
            fallback = string.Format(fallback, args);
        return GameText.GetOr(key, fallback, args);
    }

    public static bool IsEnglish
    {
        get
        {
            var init = LocalizationSettings.InitializationOperation;
            if (init.IsValid() && init.IsDone)
            {
                var locale = LocalizationSettings.SelectedLocale;
                if (locale != null)
                    return locale.Identifier.Code.StartsWith("en");
            }

            return PlayerPrefs.GetString(GameText.PreferenceKey, "sk") == "en";
        }
    }
}
