using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// FR-41: Práca so záznamom herných udalostí v editore (Tools > Tropical Resort > Záznam udalostí).
//  - Otvoriť priečinok so záznamom   - priečinok so súborom game_events.csv (otvorí sa v Excel-i)
//  - Vypísať súhrn do Console        - počty vĺn, prijatie/odmietnutie, hodnotenie, VIP, stavby
//  - Vymazať záznam                  - začne sa nový záznam (napr. pred testovaním MVP)
public static class GameEventLogMenu
{
    [MenuItem("Tools/Tropical Resort/Záznam udalostí/Otvoriť priečinok so záznamom")]
    static void OpenFolder()
    {
        string folder = GameEventLog.FolderPath;
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
        string file = GameEventLog.FilePath;
        EditorUtility.RevealInFinder(File.Exists(file) ? file : folder);
    }

    [MenuItem("Tools/Tropical Resort/Záznam udalostí/Vymazať záznam")]
    static void Clear()
    {
        string file = GameEventLog.FilePath;
        if (!File.Exists(file))
        {
            Debug.Log("FR-41 | Záznam udalostí je prázdny.");
            return;
        }
        if (!EditorUtility.DisplayDialog("Vymazať záznam udalostí?",
                "Súbor " + file + " sa zmaže. Pokračovať?", "Vymazať", "Zrušiť")) return;
        File.Delete(file);
        PlayerPrefs.DeleteKey("RRH.EventLog.LastWaveEnd");
        Debug.Log("FR-41 | Záznam udalostí vymazaný.");
    }

    [MenuItem("Tools/Tropical Resort/Záznam udalostí/Vypísať súhrn do Console")]
    static void PrintSummary()
    {
        string file = GameEventLog.FilePath;
        if (!File.Exists(file))
        {
            Debug.Log("FR-41 | Záznam udalostí zatiaľ neexistuje (" + file + "). Zahraj aspoň jednu vlnu.");
            return;
        }

        var counts = new SortedDictionary<string, int>();
        var upgradesByBuilding = new SortedDictionary<string, int>();
        var sessions = new HashSet<string>();
        int ratedWaves = 0;
        float ratingSum = 0f;
        int rewardCoins = 0;

        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            if (string.IsNullOrEmpty(line) || line.StartsWith("time_utc")) continue;
            var cols = SplitCsv(line);
            if (cols.Count < 12) continue;

            string ev = cols[4];
            sessions.Add(cols[1]);
            counts[ev] = counts.TryGetValue(ev, out int c) ? c + 1 : 1;

            if (ev == "upgrade_done")
                upgradesByBuilding[cols[6]] = upgradesByBuilding.TryGetValue(cols[6], out int u) ? u + 1 : 1;

            if (ev == "wave_end")
            {
                if (int.TryParse(cols[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int coins))
                    rewardCoins += coins;
                string avg = DetailValue(cols[11], "avg_rating");
                if (cols[6] == "accepted" &&
                    float.TryParse(avg, NumberStyles.Float, CultureInfo.InvariantCulture, out float rating) && rating > 0f)
                {
                    ratedWaves++;
                    ratingSum += rating;
                }
            }
        }

        int started = Count(counts, "wave_start");
        int accepted = Count(counts, "wave_accept");
        int rejected = Count(counts, "wave_reject");
        int decided = accepted + rejected;

        var sb = new StringBuilder();
        sb.AppendLine("FR-41 | Súhrn záznamu udalostí (" + file + ")");
        sb.AppendLine("Relácie (spustenia hry): " + sessions.Count);
        sb.AppendLine("Vlny: spustené " + started + ", dokončené " + Count(counts, "wave_end") +
                      ", prijaté " + accepted + ", odmietnuté " + rejected +
                      (decided > 0 ? " (prijatie " + (accepted * 100f / decided).ToString("0", CultureInfo.InvariantCulture) + " %)" : ""));
        sb.AppendLine("Priemerné hodnotenie prijatých vĺn: " +
                      (ratedWaves > 0 ? (ratingSum / ratedWaves).ToString("0.00", CultureInfo.InvariantCulture) + " ★" : "-"));
        sb.AppendLine("Odmeny za vlny spolu: " + rewardCoins + " mincí");
        sb.AppendLine("VIP: pozvaní " + Count(counts, "vip_invite") + ", dokončené návštevy " + Count(counts, "vip_visit_end"));
        sb.AppendLine("Stavby: začaté " + Count(counts, "upgrade_start") + ", dokončené " + Count(counts, "upgrade_done") +
                      ", urýchlené " + Count(counts, "upgrade_speedup") + ", zrušené " + Count(counts, "upgrade_cancel"));
        foreach (var kv in upgradesByBuilding)
            sb.AppendLine("   " + kv.Key + ": " + kv.Value + "x dokončená stavba / vylepšenie");
        sb.AppendLine("Všetky udalosti:");
        foreach (var kv in counts)
            sb.AppendLine("   " + kv.Key + ": " + kv.Value);
        Debug.Log(sb.ToString());
    }

    static int Count(SortedDictionary<string, int> counts, string ev) => counts.TryGetValue(ev, out int n) ? n : 0;

    // "guests=3, avg_rating=4.5" -> hodnota kľúča (alebo "")
    static string DetailValue(string detail, string key)
    {
        foreach (string part in detail.Split(','))
        {
            string p = part.Trim();
            if (p.StartsWith(key + "=")) return p.Substring(key.Length + 1);
        }
        return "";
    }

    // Rozdelí riadok CSV (oddeľovač ";", hodnoty môžu byť v úvodzovkách).
    static List<string> SplitCsv(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ';') { result.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        result.Add(sb.ToString());
        return result;
    }
}
