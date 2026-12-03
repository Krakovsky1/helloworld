using UnityEngine;
using UnityEngine.Localization.Settings;

// FR-13 / FR-14 / FR-15: texty panelu personálu v slovenčine a angličtine (NFR-24).
// Najprv sa skúsi prekladová tabuľka GameTexts (GameText.GetOr). Ak tam kľúč zatiaľ nie je,
// použije sa slovenský alebo anglický text priamo z kódu podľa zvoleného jazyka.
// Tabuľky tak netreba meniť – keď do nich niekto kľúč doplní, automaticky sa použije.
public static class StaffText
{
    public static string T(string key, string sk, string en, params object[] args)
    {
        string fallback = IsEnglish ? en : sk;
        if (args != null && args.Length > 0) fallback = string.Format(fallback, args);
        return GameText.GetOr(key, fallback, args);
    }

    public static bool IsEnglish
    {
        get
        {
            // SelectedLocale čítame až po inicializácii lokalizácie (inak by sa čakalo na načítanie).
            var init = LocalizationSettings.InitializationOperation;
            if (init.IsValid() && init.IsDone)
            {
                var locale = LocalizationSettings.SelectedLocale;
                if (locale != null) return locale.Identifier.Code.StartsWith("en");
            }
            return PlayerPrefs.GetString(GameText.PreferenceKey, "sk") == "en";
        }
    }

    /// <summary>Názov budovy v aktuálnom jazyku (Hotel, Reštaurácia / Restaurant, Plážový bar / Beach bar...).</summary>
    public static string Building(string label)
    {
        switch (label)
        {
            case "Restaurant": return GameText.GetOr("restaurant", IsEnglish ? "Restaurant" : "Reštaurácia");
            case "Bar": return GameText.GetOr("beach_bar", IsEnglish ? "Beach bar" : "Plážový bar");
            case "Pool": return GameText.GetOr("pool", IsEnglish ? "Pool" : "Bazén");
            case "Wellness": return GameText.GetOr("wellness", "Wellness");
            case "Hotel": return GameText.GetOr("hotel", "Hotel");
            default: return label;
        }
    }
}
