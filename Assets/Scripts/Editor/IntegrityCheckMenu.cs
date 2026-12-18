using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// NFR-19: Overenie ochrany herných hodnôt (výsledok sa hodí ako dôkaz do PR).
// Tools > Tropical Resort > Otestovať ochranu herných hodnôt
//   1. podpísaná uložená hra prejde kontrolou,
//   2. uložená hra so zvýšenými mincami / energiou / hodnotou rezortu sa odhalí,
//   3. uložená hra so zmazaným podpisom sa odhalí,
//   4. starší súbor bez podpisu (pred NFR-19) sa načíta,
//   5. hodnota v pamäti nie je čitateľná a jej prepísanie zvonka sa odhalí.
// Skutočný save.json sa nemení.
public static class IntegrityCheckMenu
{
    const string Sample = "Assets/Scripts/Editor/SaveFixtures/v1_2026-12-12_aktualny.json";

    [MenuItem("Tools/Tropical Resort/Otestovať ochranu herných hodnôt")]
    static void Run()
    {
        bool hadSigned = SaveIntegrity.HasSignedBefore;
        var report = new StringBuilder();
        int failed = 0;

        try
        {
            string source = File.Exists(SaveManager.SavePath) ? SaveManager.SavePath : Sample;
            var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(source));
            SaveData.Migrate(data);
            data.signature = "";
            string signed = SaveIntegrity.Sign(JsonUtility.ToJson(data, true));
            report.AppendLine("Zdroj: " + source);

            failed += Check(report, "Podpísaná uložená hra je platná",
                SaveIntegrity.Verify(signed, out _) == SaveIntegrity.Result.Valid);

            failed += Check(report, "Konce riadkov Windows (CRLF) podpis nerozbijú",
                SaveIntegrity.Verify(signed.Replace("\n", "\r\n"), out _) == SaveIntegrity.Result.Valid);

            foreach (var field in new[] { "coins", "energy", "resortValue", "gems" })
            {
                string edited = Regex.Replace(signed, "(\"" + field + "\"\\s*:\\s*)(\\d+)",
                    m => m.Groups[1].Value + (long.Parse(m.Groups[2].Value) + 100000), RegexOptions.None);
                failed += Check(report, "Ručne zvýšené '" + field + "' sa odhalí",
                    SaveIntegrity.Verify(edited, out _) == SaveIntegrity.Result.Tampered);
            }

            string edBuilding = Regex.Replace(signed, "(\"level\"\\s*:\\s*)(\\d+)",
                m => m.Groups[1].Value + (int.Parse(m.Groups[2].Value) + 1));
            failed += Check(report, "Ručne zvýšená úroveň budovy sa odhalí",
                SaveIntegrity.Verify(edBuilding, out _) == SaveIntegrity.Result.Tampered);

            string stripped = Regex.Replace(signed, "(\"signature\"\\s*:\\s*)\"[0-9a-f]*\"", "$1\"\"");
            failed += Check(report, "Zmazaný podpis sa odhalí (zariadenie už ukladalo podpísané hry)",
                SaveIntegrity.Verify(stripped, out _) == SaveIntegrity.Result.Tampered);

            SaveIntegrity.ForgetSignedFlag();
            failed += Check(report, "Starší súbor bez podpisu (pred NFR-19) sa načíta",
                SaveIntegrity.Verify(stripped, out _) == SaveIntegrity.Result.Unsigned);

            // Pamäť
            var p = new ProtectedInt(1130);
            failed += Check(report, "Hodnota 1130 v pamäti sa číta správne", p.TryGet(out int v) && v == 1130);

            object boxed = p;
            var fa = typeof(ProtectedInt).GetField("a", BindingFlags.NonPublic | BindingFlags.Instance);
            var fb = typeof(ProtectedInt).GetField("b", BindingFlags.NonPublic | BindingFlags.Instance);
            int rawA = (int)fa.GetValue(boxed), rawB = (int)fb.GetValue(boxed);
            failed += Check(report, "Číslo 1130 sa v pamäti priamo nenachádza (Cheat Engine ho nenájde)",
                rawA != 1130 && rawB != 1130);

            fa.SetValue(boxed, rawA ^ 0x7FFF);   // simulácia prepísania pamäte zvonka
            var tampered = (ProtectedInt)boxed;
            bool detected = !tampered.TryGet(out int restored);
            failed += Check(report, "Prepísanie hodnoty v pamäti sa odhalí (vráti sa " + restored + ")", detected);
        }
        catch (Exception e)
        {
            failed++;
            report.AppendLine("✗ Test zlyhal výnimkou: " + e.Message);
        }
        finally
        {
            // obnov pôvodný stav príznaku podpisu
            if (hadSigned)
            {
                PlayerPrefs.SetInt(SaveIntegrity.SignedFlagKey, 1);
                PlayerPrefs.Save();
            }
            else SaveIntegrity.ForgetSignedFlag();
        }

        string summary = failed == 0 ? "NFR-19 | OK: všetky kontroly ochrany prešli." :
                                       "NFR-19 | CHYBA: " + failed + " kontrol zlyhalo.";
        if (failed == 0) Debug.Log(summary + "\n" + report);
        else Debug.LogError(summary + "\n" + report);
        EditorUtility.DisplayDialog("Ochrana herných hodnôt", summary.Replace("NFR-19 | ", "") +
                                    "\n\nPodrobnosti sú v Console.", "OK");
    }

    static int Check(StringBuilder report, string what, bool ok)
    {
        report.AppendLine((ok ? "✓ " : "✗ ") + what);
        return ok ? 0 : 1;
    }
}
