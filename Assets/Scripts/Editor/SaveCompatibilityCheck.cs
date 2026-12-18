using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// NFR-17: Overenie, že aktuálna verzia hry načíta staršie uložené hry bez straty postupu.
//
// Tools > Tropical Resort > Overiť kompatibilitu uložených hier
//   Každú vzorku z Assets/Scripts/Editor/SaveFixtures (*.json) a aktuálnu uloženú hru (ak existuje)
//   načíta rovnako ako hra (JsonUtility + SaveData.Migrate), znova uloží a porovná s pôvodným súborom.
//   Každá hodnota zo starého súboru (mince, budovy, personál, vlna, VIP...) musí v novom ostať rovnaká.
//   Ak niekto pole premenuje, zmaže alebo zmení jeho typ, kontrola ukáže presne ktoré.
//
// Tools > Tropical Resort > Uložiť aktuálnu uloženú hru ako vzorku
//   Skopíruje save.json do SaveFixtures - pred vydaním novej verzie tak pribudne vzorka aktuálneho formátu.
//
// Tools > Tropical Resort > Načítať vzorku do hry...
//   Nahradí save.json vybranou vzorkou (aktuálny sa odloží) - po stlačení Play sa dá skontrolovať v hre.
public static class SaveCompatibilityCheck
{
    const string FixtureFolder = "Assets/Scripts/Editor/SaveFixtures";

    [MenuItem("Tools/Tropical Resort/Overiť kompatibilitu uložených hier")]
    static void RunFromMenu()
    {
        var report = new StringBuilder();
        int files = 0, failed = 0;

        if (Directory.Exists(FixtureFolder))
        {
            foreach (var path in Directory.GetFiles(FixtureFolder, "*.json"))
            {
                files++;
                if (!CheckFile(path, report)) failed++;
            }
        }

        if (File.Exists(SaveManager.SavePath))
        {
            files++;
            if (!CheckFile(SaveManager.SavePath, report)) failed++;
        }

        if (files == 0)
        {
            EditorUtility.DisplayDialog("Kompatibilita uložených hier",
                "Nenašla sa žiadna vzorka ani uložená hra.\n" + FixtureFolder, "OK");
            return;
        }

        string summary = failed == 0
            ? "NFR-17 | OK: všetkých " + files + " uložených hier sa načíta bez straty údajov."
            : "NFR-17 | CHYBA: " + failed + " z " + files + " uložených hier stráca údaje.";

        if (failed == 0) Debug.Log(summary + "\n" + report);
        else Debug.LogError(summary + "\n" + report);

        EditorUtility.DisplayDialog("Kompatibilita uložených hier",
            summary.Replace("NFR-17 | ", "") + (failed > 0 ? "\n\nPodrobnosti sú v Console." : ""), "OK");
    }

    // true = súbor sa načíta a všetky jeho hodnoty ostanú zachované.
    public static bool CheckFile(string path, StringBuilder report)
    {
        string name = Path.GetFileName(path);
        string original;
        try { original = File.ReadAllText(path); }
        catch (Exception e)
        {
            report.AppendLine("✗ " + name + ": súbor sa nedá prečítať (" + e.Message + ")");
            return false;
        }

        SaveData data;
        try
        {
            data = JsonUtility.FromJson<SaveData>(original);
            if (data == null) throw new Exception("prázdny súbor");
            SaveData.Migrate(data);
        }
        catch (Exception e)
        {
            report.AppendLine("✗ " + name + ": hra ho nevie načítať (" + e.Message + ")");
            return false;
        }

        object before, after;
        try
        {
            before = MiniJson.Parse(original);
            after = MiniJson.Parse(JsonUtility.ToJson(data));
        }
        catch (Exception e)
        {
            report.AppendLine("✗ " + name + ": neplatný JSON (" + e.Message + ")");
            return false;
        }

        var problems = new List<string>();
        Compare("", before, after, problems);

        if (problems.Count == 0)
        {
            report.AppendLine("✓ " + name + " (verzia " + data.version + "): mince " + data.resources.coins +
                              ", drahokamy " + data.resources.gems + ", energia " + data.resources.energy +
                              ", hodnota rezortu " + data.resources.resortValue + ", budovy " + data.buildings.Count +
                              " + " + data.buildSpots.Count + ", personál " + data.staff.employees.Count +
                              ", vlna " + data.wave.waveNumber);
            return true;
        }

        report.AppendLine("✗ " + name + ": stratilo by sa " + problems.Count + " údajov:");
        for (int i = 0; i < problems.Count && i < 30; i++) report.AppendLine("    " + problems[i]);
        if (problems.Count > 30) report.AppendLine("    ...");
        return false;
    }

    // Každá hodnota zo starého súboru musí byť aj v novom (nové polia navyše nevadia).
    static void Compare(string path, object a, object b, List<string> problems)
    {
        if (path == "version") return;   // číslo verzie sa pri prevode môže zvýšiť

        if (a is Dictionary<string, object> da)
        {
            if (!(b is Dictionary<string, object> db))
            {
                problems.Add(Label(path) + ": zmenil sa typ (bol objekt)");
                return;
            }
            foreach (var kv in da)
            {
                string child = path.Length == 0 ? kv.Key : path + "." + kv.Key;
                if (!db.TryGetValue(kv.Key, out var value))
                    problems.Add(Label(child) + ": pole v aktuálnej verzii chýba (premenované alebo zmazané)");
                else
                    Compare(child, kv.Value, value, problems);
            }
            return;
        }

        if (a is List<object> la)
        {
            if (!(b is List<object> lb))
            {
                problems.Add(Label(path) + ": zmenil sa typ (bol zoznam)");
                return;
            }
            if (la.Count != lb.Count)
                problems.Add(Label(path) + ": počet položiek " + la.Count + " -> " + lb.Count);
            for (int i = 0; i < la.Count && i < lb.Count; i++)
                Compare(path + "[" + i + "]", la[i], lb[i], problems);
            return;
        }

        if (a is double na)
        {
            if (!(b is double nb) || Math.Abs(na - nb) > 1e-3 * Math.Max(1.0, Math.Abs(na)))
                problems.Add(Label(path) + ": " + Show(a) + " -> " + Show(b));
            return;
        }

        if (!Equals(a, b))
            problems.Add(Label(path) + ": " + Show(a) + " -> " + Show(b));
    }

    static string Label(string path) => path.Length == 0 ? "(celý súbor)" : path;

    static string Show(object v) =>
        v == null ? "null" :
        v is double d ? d.ToString(CultureInfo.InvariantCulture) :
        v is string s ? "\"" + s + "\"" :
        v is bool b ? (b ? "true" : "false") :
        v is List<object> ? "[...]" : "{...}";

    // ------------------------------------------------------------------
    // Vzorky
    // ------------------------------------------------------------------

    [MenuItem("Tools/Tropical Resort/Uložiť aktuálnu uloženú hru ako vzorku")]
    static void AddCurrentSave()
    {
        if (!File.Exists(SaveManager.SavePath))
        {
            EditorUtility.DisplayDialog("Uložiť vzorku", "Uložená hra neexistuje:\n" + SaveManager.SavePath, "OK");
            return;
        }

        Directory.CreateDirectory(FixtureFolder);
        string target = Path.Combine(FixtureFolder,
            "save_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture) + "_" +
            PlayerSettings.bundleVersion.Replace('.', '-') + ".json");
        File.Copy(SaveManager.SavePath, target, true);
        AssetDatabase.Refresh();
        Debug.Log("NFR-17 | Vzorka uloženej hry pridaná: " + target);
        EditorUtility.RevealInFinder(target);
    }

    [MenuItem("Tools/Tropical Resort/Načítať vzorku do hry...")]
    static void LoadFixtureIntoGame()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Načítať vzorku", "Najprv zastav Play mód.", "OK");
            return;
        }

        string path = EditorUtility.OpenFilePanel("Vyber vzorku uloženej hry", FixtureFolder, "json");
        if (string.IsNullOrEmpty(path)) return;

        string save = SaveManager.SavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(save));
        if (File.Exists(save))
        {
            string keep = save + ".pred-vzorkou";
            File.Copy(save, keep, true);
            Debug.Log("NFR-17 | Pôvodná uložená hra odložená: " + keep);
        }
        if (File.Exists(save + SaveManager.BackupSuffix)) File.Delete(save + SaveManager.BackupSuffix);
        File.Copy(path, save, true);
        // NFR-19: vzorky sú zo starších verzií bez podpisu - zariadenie sa správa ako po aktualizácii hry.
        SaveIntegrity.ForgetSignedFlag();

        Debug.Log("NFR-17 | Vzorka " + Path.GetFileName(path) + " nahraná ako uložená hra. Stlač Play a skontroluj " +
                  "mince, drahokamy, energiu, hodnotu rezortu, úrovne budov, personál a číslo vlny.");
    }

    // ------------------------------------------------------------------
    // Malý JSON parser (JsonUtility nevie čítať JSON bez známej triedy)
    // ------------------------------------------------------------------

    static class MiniJson
    {
        public static object Parse(string json)
        {
            int i = 0;
            var value = Value(json, ref i);
            Skip(json, ref i);
            if (i != json.Length) throw new FormatException("nečakaný znak na pozícii " + i);
            return value;
        }

        static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw new FormatException("neúplný JSON");
            char c = s[i];
            if (c == '{') return Obj(s, ref i);
            if (c == '[') return Arr(s, ref i);
            if (c == '"') return Str(s, ref i);
            if (Starts(s, i, "true")) { i += 4; return true; }
            if (Starts(s, i, "false")) { i += 5; return false; }
            if (Starts(s, i, "null")) { i += 4; return null; }
            return Num(s, ref i);
        }

        static bool Starts(string s, int i, string word) =>
            string.CompareOrdinal(s, i, word, 0, word.Length) == 0;

        static Dictionary<string, object> Obj(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++;
            Skip(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                Skip(s, ref i);
                string key = Str(s, ref i);
                Skip(s, ref i);
                if (s[i] != ':') throw new FormatException("chýba ':' na pozícii " + i);
                i++;
                d[key] = Value(s, ref i);
                Skip(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return d; }
                throw new FormatException("chýba ',' alebo '}' na pozícii " + i);
            }
        }

        static List<object> Arr(string s, ref int i)
        {
            var l = new List<object>();
            i++;
            Skip(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Value(s, ref i));
                Skip(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
                throw new FormatException("chýba ',' alebo ']' na pozícii " + i);
            }
        }

        static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("očakávaný reťazec na pozícii " + i);
            i++;
            var sb = new StringBuilder();
            while (s[i] != '"')
            {
                char c = s[i++];
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            i++;
            return sb.ToString();
        }

        static double Num(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("neplatná hodnota na pozícii " + i);
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
