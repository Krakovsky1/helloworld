using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// FR-41: Záznam kľúčových herných udalostí (na vyhodnotenie MVP).
//
// Každá udalosť = jeden riadok v CSV súbore (oddeľovač ";" - slovenský Excel ho otvorí rovno do stĺpcov):
//   <Application.persistentDataPath>/analytics/game_events.csv
//   (Windows: %USERPROFILE%/AppData/LocalLow/<Company>/<Product>/analytics/game_events.csv)
// V Unity: Tools > Tropical Resort > Záznam udalostí (otvoriť priečinok, súhrn do Console, vymazať).
//
// Stĺpce: time_utc; session; seq; play_s; event; wave; subject; level; coins; energy; gems; detail
//   time_utc  čas udalosti (UTC, ISO 8601)        session  id jedného spustenia hry
//   seq       poradie udalosti v relácii          play_s   sekundy od spustenia hry
//   event     typ udalosti (zoznam nižšie)        wave     číslo vlny (0 = pred prvou vlnou)
//   subject   čoho sa udalosť týka (budova, VIP, prijatá/odmietnutá vlna ...)
//   level     úroveň (cieľová úroveň stavby, úroveň rezortu ...)
//   coins / energy / gems  zaplatené, vrátené alebo získané zdroje
//   detail    ďalšie údaje vo formáte kľúč=hodnota, oddelené čiarkou
//
// Udalosti:
//   session_start / session_pause / session_resume / session_end
//   wave_start, wave_accept, wave_reject, wave_end (koniec vlny = hostia odplávali, odmena je pripravená)
//   vip_invite, vip_visit_end
//   upgrade_start, upgrade_speedup, upgrade_done, upgrade_cancel  (level 1 = postavenie novej budovy)
//
// Zapisuje sa hneď (udalostí je málo), chyba zápisu hru nikdy nezastaví.
public static class GameEventLog
{
    public const string FolderName = "analytics";
    public const string FileName = "game_events.csv";
    const string OldFileName = "game_events_old.csv";
    const long MaxFileBytes = 2 * 1024 * 1024;   // pri 2 MB sa starý záznam odloží do game_events_old.csv
    const char Sep = ';';

    public const string Header = "time_utc;session;seq;play_s;event;wave;subject;level;coins;energy;gems;detail";

    // Vypnúť zápis (napr. v testoch). Výpis do Console sa dá vypnúť zvlášť.
    public static bool Enabled = true;
    public static bool LogToConsole = true;

    // Aktuálne číslo vlny - priebežne ho nastavuje GameEventRecorder.
    public static int CurrentWave;

    static string session;
    static int seq;
    static float sessionStart;
    static bool writeFailed;

    // Projekt má vypnutý Domain Reload - statické polia treba vynulovať pri každom spustení hry.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        session = null;
        seq = 0;
        sessionStart = 0f;
        writeFailed = false;
        CurrentWave = 0;
        Enabled = true;
        LogToConsole = true;
    }

    public static string FolderPath => Path.Combine(Application.persistentDataPath, FolderName);
    public static string FilePath => Path.Combine(FolderPath, FileName);

    public static string SessionId
    {
        get
        {
            if (session == null)
            {
                session = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" +
                          UnityEngine.Random.Range(1000, 10000).ToString(CultureInfo.InvariantCulture);
                sessionStart = Time.realtimeSinceStartup;
            }
            return session;
        }
    }

    public static float PlaySeconds => Time.realtimeSinceStartup - sessionStart;

    // ------------------------------------------------------------------ zápis

    // wave < 0 = použije sa aktuálna vlna (CurrentWave), level < 0 = prázdny stĺpec.
    public static void Record(string eventName, string subject = "", int level = -1,
                              int coins = 0, int energy = 0, int gems = 0, string detail = "", int wave = -1)
    {
        if (!Enabled || string.IsNullOrEmpty(eventName)) return;

        string sessionId = SessionId;
        seq++;
        var line = new StringBuilder(160);
        line.Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(sessionId).Append(Sep);
        line.Append(seq.ToString(CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(PlaySeconds.ToString("0.0", CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(Field(eventName)).Append(Sep);
        line.Append((wave >= 0 ? wave : CurrentWave).ToString(CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(Field(subject)).Append(Sep);
        line.Append(level >= 0 ? level.ToString(CultureInfo.InvariantCulture) : "").Append(Sep);
        line.Append(coins.ToString(CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(energy.ToString(CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(gems.ToString(CultureInfo.InvariantCulture)).Append(Sep);
        line.Append(Field(detail));

        string text = line.ToString();
        if (LogToConsole) Debug.Log("FR-41 | " + text);
        Append(text);
    }

    // Pomocník pre stĺpec detail: Pairs("guests", 3, "vip", "Ava") -> "guests=3, vip=Ava"
    public static string Pairs(params object[] keyValues)
    {
        if (keyValues == null || keyValues.Length == 0) return "";
        var sb = new StringBuilder();
        for (int i = 0; i + 1 < keyValues.Length; i += 2)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(keyValues[i]).Append('=').Append(Value(keyValues[i + 1]));
        }
        return sb.ToString();
    }

    static string Value(object value)
    {
        switch (value)
        {
            case null: return "";
            case float f: return f.ToString("0.##", CultureInfo.InvariantCulture);
            case double d: return d.ToString("0.##", CultureInfo.InvariantCulture);
            case bool b: return b ? "true" : "false";
            case IFormattable formattable: return formattable.ToString(null, CultureInfo.InvariantCulture);
            default: return value.ToString().Replace(",", " ").Replace("=", " ");
        }
    }

    // CSV: hodnotu s oddeľovačom, úvodzovkami alebo novým riadkom treba dať do úvodzoviek.
    static string Field(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        value = value.Replace("\r", " ").Replace("\n", " ");
        if (value.IndexOf(Sep) >= 0 || value.IndexOf('"') >= 0)
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    static void Append(string line)
    {
        if (writeFailed) return;
        try
        {
            string folder = FolderPath;
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

            string path = FilePath;
            var info = new FileInfo(path);
            if (info.Exists && info.Length > MaxFileBytes)
            {
                string old = Path.Combine(folder, OldFileName);
                if (File.Exists(old)) File.Delete(old);
                File.Move(path, old);
                info.Refresh();
            }

            if (!info.Exists) File.WriteAllText(path, Header + "\n", Encoding.UTF8);
            File.AppendAllText(path, line + "\n", Encoding.UTF8);
        }
        catch (Exception e)
        {
            writeFailed = true;   // ďalšie pokusy by len zahlcovali Console
            Debug.LogWarning("FR-41 | Záznam udalostí sa nedá zapísať (" + e.Message + "), ďalej sa zapisuje len do Console.");
        }
    }

    // ------------------------------------------------------------------ stavby (volajú budovy)

    // Začiatok stavby / vylepšenia: zaplatená cena a dĺžka stavby.
    public static void UpgradeStarted(string building, int targetLevel, int coins, int energy, int gems, int seconds)
    {
        Record("upgrade_start", building, targetLevel, coins, energy, gems,
               Pairs("type", targetLevel <= 1 ? "build" : "upgrade", "paid_with", gems > 0 ? "gems" : "coins",
                     "duration_s", seconds));
    }

    // Okamžité dokončenie za drahokamy.
    public static void UpgradeSpedUp(string building, int targetLevel, int gems)
    {
        Record("upgrade_speedup", building, targetLevel, 0, 0, gems);
    }

    // Stavba dokončená - budova má novú úroveň.
    public static void UpgradeDone(string building, int newLevel, int maxLevel)
    {
        Record("upgrade_done", building, newLevel, 0, 0, 0,
               Pairs("type", newLevel <= 1 ? "build" : "upgrade", "max_level", maxLevel));
    }

    // FR-23: stavba zrušená - vrátené zdroje.
    public static void UpgradeCancelled(string building, int targetLevel, int coins, int energy, int gems)
    {
        Record("upgrade_cancel", building, targetLevel, coins, energy, gems,
               Pairs("type", targetLevel <= 1 ? "build" : "upgrade"));
    }
}
