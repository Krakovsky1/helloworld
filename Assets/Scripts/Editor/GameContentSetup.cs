using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// NFR-28: Konfigurácia obsahu hry v editore (Tools > Tropical Resort > Obsah hry).
//  - Vytvoriť konfiguráciu zo scény  - Assets/Resources/Config/GameContent.asset s hosťami a budovami,
//                                      ktoré sú teraz nastavené v scéne (hra sa tým nezmení).
//  - Otvoriť konfiguráciu             - označí súbor, aby sa dal upravovať v Inspectore.
//  - Skontrolovať obsah               - vypíše chyby a upozornenia (chýbajúci model, cena, portrét, VIP ...).
public static class GameContentSetup
{
    const string AssetPath = "Assets/Resources/Config/GameContent.asset";
    static readonly string[] RequiredBuildings = { "Hotel", "Restaurant", "Bar" };

    [MenuItem("Tools/Tropical Resort/Obsah hry/Vytvoriť konfiguráciu zo scény")]
    static void CreateFromScene()
    {
        var waves = Object.FindAnyObjectByType<GuestWaveManager>();
        var upgrades = Object.FindAnyObjectByType<BuildingUpgradeManager>();
        if (waves == null || upgrades == null)
        {
            EditorUtility.DisplayDialog("Obsah hry", "Otvor scénu StarterIsland (musí v nej byť GuestWaveManager aj BuildingUpgradeManager).", "OK");
            return;
        }

        var existing = AssetDatabase.LoadAssetAtPath<GameContentConfig>(AssetPath);
        if (existing != null && !EditorUtility.DisplayDialog("Obsah hry",
                "Konfigurácia už existuje. Prepísať ju hodnotami zo scény?", "Prepísať", "Zrušiť")) return;

        var guests = new List<GameContentConfig.GuestType>();
        var sceneGuests = Field<GuestWaveManager.GuestModel[]>(waves, "guestModels");
        if (sceneGuests != null)
            foreach (var gm in sceneGuests)
                if (gm != null && gm.model != null)
                    guests.Add(new GameContentConfig.GuestType { id = gm.model.name, model = gm.model, rig = gm.rig, weight = 1f });

        var buildings = new List<GameContentConfig.BuildingEntry>();
        var sceneTypes = Field<BuildingUpgradeManager.BuildingType[]>(upgrades, "types");
        if (sceneTypes != null)
            foreach (var t in sceneTypes)
                if (t != null)
                    buildings.Add(new GameContentConfig.BuildingEntry
                    {
                        label = t.label,
                        nameSk = NameSk(t.label, false),
                        nameSkAccusative = NameSk(t.label, true),
                        nameEn = NameEn(t.label),
                        iconResource = t.iconResource,
                        levels = t.levels,
                        upgradeCoins = t.upgradeCoins,
                        upgradeEnergy = t.upgradeEnergy,
                    });

        var config = existing;
        if (config == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            config = ScriptableObject.CreateInstance<GameContentConfig>();
            AssetDatabase.CreateAsset(config, AssetPath);
        }

        Undo.RecordObject(config, "Game Content zo scény");
        config.SetContent(guests, buildings);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        Selection.activeObject = config;
        Debug.Log("NFR-28 | Konfigurácia obsahu: " + guests.Count + " hostí, " + buildings.Count + " budov -> " + AssetPath);
    }

    [MenuItem("Tools/Tropical Resort/Obsah hry/Otvoriť konfiguráciu")]
    static void Open()
    {
        var config = AssetDatabase.LoadAssetAtPath<GameContentConfig>(AssetPath);
        if (config == null)
        {
            Debug.LogWarning("NFR-28 | " + AssetPath + " neexistuje - použi Obsah hry > Vytvoriť konfiguráciu zo scény.");
            return;
        }
        Selection.activeObject = config;
        EditorGUIUtility.PingObject(config);
    }

    [MenuItem("Tools/Tropical Resort/Obsah hry/Skontrolovať obsah")]
    static void Validate()
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var config = AssetDatabase.LoadAssetAtPath<GameContentConfig>(AssetPath);

        if (config == null)
        {
            warnings.Add("Konfigurácia " + AssetPath + " neexistuje - hra používa hostí a budovy zo scény.");
        }
        else
        {
            CheckGuests(config, errors, warnings);
            CheckBuildings(config, errors, warnings);
        }
        CheckVip(errors, warnings);
        CheckBuildSpots(config, errors, warnings);

        var sb = new StringBuilder();
        sb.AppendLine("NFR-28 | Kontrola obsahu: " + errors.Count + " chýb, " + warnings.Count + " upozornení");
        foreach (var e in errors) sb.AppendLine("  CHYBA: " + e);
        foreach (var w in warnings) sb.AppendLine("  pozor: " + w);
        if (errors.Count > 0) Debug.LogError(sb.ToString());
        else if (warnings.Count > 0) Debug.LogWarning(sb.ToString());
        else Debug.Log(sb.ToString() + "  Všetko je v poriadku.");
    }

    // ------------------------------------------------------------------ kontroly

    static void CheckGuests(GameContentConfig config, List<string> errors, List<string> warnings)
    {
        var ids = new HashSet<string>();
        int valid = 0;
        for (int i = 0; i < config.Guests.Count; i++)
        {
            var g = config.Guests[i];
            string name = "Hosť #" + (i + 1) + (g != null && !string.IsNullOrEmpty(g.id) ? " (" + g.id + ")" : "");
            if (g == null) continue;
            if (g.model == null) { errors.Add(name + ": chýba model."); continue; }
            if (g.rig == null) warnings.Add(name + ": chýba rig - hosť sa nebude hýbať prirodzene.");
            if (g.weight <= 0f) warnings.Add(name + ": váha je 0 - hosť nikdy nepríde.");
            if (!ids.Add(g.id)) warnings.Add(name + ": rovnaké id má aj iný hosť.");
            if (Resources.Load<Sprite>("UI/Guests/guest_" + g.model.name) == null)
                warnings.Add(name + ": chýba portrét Resources/UI/Guests/guest_" + g.model.name + ".png (ukáže sa ikonka).");
            if (g.weight > 0f) valid++;
        }
        if (valid == 0) warnings.Add("Konfigurácia nemá žiadneho platného hosťa - použijú sa hostia zo scény.");
    }

    static void CheckBuildings(GameContentConfig config, List<string> errors, List<string> warnings)
    {
        var labels = new HashSet<string>();
        var rootNames = new List<string>();
        var scene = SceneManager.GetActiveScene();
        if (scene.IsValid())
            foreach (var root in scene.GetRootGameObjects()) rootNames.Add(root.name);

        foreach (var b in config.Buildings)
        {
            if (b == null) continue;
            string name = "Budova " + (string.IsNullOrEmpty(b.label) ? "(bez label)" : b.label);
            if (string.IsNullOrEmpty(b.label)) { errors.Add(name + ": chýba label."); continue; }
            if (!labels.Add(b.label)) errors.Add(name + ": label je v zozname dvakrát.");
            if (!b.IsValid) { errors.Add(name + ": chýba model úrovne L1 (Levels)."); continue; }

            int upgrades = b.levels.Length - 1;
            for (int i = 0; i < b.levels.Length; i++)
                if (b.levels[i] == null) errors.Add(name + ": chýba model úrovne L" + (i + 1) + ".");
            if ((b.upgradeCoins == null ? 0 : b.upgradeCoins.Length) < upgrades)
                warnings.Add(name + ": málo cien v minciach (" + upgrades + " vylepšení) - chýbajúca cena = zadarmo.");
            if ((b.upgradeEnergy == null ? 0 : b.upgradeEnergy.Length) < upgrades)
                warnings.Add(name + ": málo cien v energii (" + upgrades + " vylepšení).");
            if (!string.IsNullOrEmpty(b.iconResource) && Resources.Load<Sprite>(b.iconResource) == null)
                warnings.Add(name + ": ikonka Resources/" + b.iconResource + " neexistuje.");
            if (System.Array.IndexOf(RequiredBuildings, b.label) < 0 && string.IsNullOrEmpty(b.nameSk))
                warnings.Add(name + ": chýba názov pre hráča (nameSk / nameEn).");

            if (scene.IsValid() && !InScene(b, rootNames))
                warnings.Add(name + ": v otvorenej scéne nie je objekt s menom modelu " + b.levels[0].name +
                             " (ani vyššej úrovne) - budova sa na ostrove neukáže.");
        }

        foreach (string required in RequiredBuildings)
            if (!labels.Contains(required))
                errors.Add("Chýba budova " + required + " - podľa nej sa počíta úroveň rezortu a personál.");
    }

    static void CheckVip(List<string> errors, List<string> warnings)
    {
        var catalog = VipCatalog.Load();
        if (catalog == null)
        {
            errors.Add("Chýba VIP katalóg Resources/" + VipCatalog.ResourcePath + ".asset (Tools > Tropical Resort > Setup VIP Catalog).");
            return;
        }
        var ids = new HashSet<string>();
        foreach (var vip in catalog.Personalities)
        {
            if (vip == null) continue;
            string name = "VIP " + (string.IsNullOrEmpty(vip.id) ? vip.displayName : vip.id);
            if (string.IsNullOrEmpty(vip.id)) errors.Add(name + ": chýba id.");
            else if (!ids.Add(vip.id)) errors.Add(name + ": id je v katalógu dvakrát.");
            if (vip.model == null) errors.Add(name + ": chýba model.");
            if (vip.portrait == null) warnings.Add(name + ": chýba portrét.");
            if (string.IsNullOrEmpty(vip.displayName)) warnings.Add(name + ": chýba meno.");
        }
    }

    static void CheckBuildSpots(GameContentConfig config, List<string> errors, List<string> warnings)
    {
        var labels = new HashSet<string>();
        if (config != null)
            foreach (var b in config.Buildings)
                if (b != null && !string.IsNullOrEmpty(b.label)) labels.Add(b.label);

        foreach (var spot in Object.FindObjectsByType<BuildSpot>(FindObjectsSortMode.None))
            if (!labels.Add(spot.Label))
                errors.Add("Miesto stavby " + spot.name + ": label " + spot.Label + " už používa iná budova (uloženie hry by ich pomiešalo).");
    }

    // ------------------------------------------------------------------ pomocné

    static bool InScene(GameContentConfig.BuildingEntry b, List<string> rootNames)
    {
        foreach (var model in b.levels)
        {
            if (model == null) continue;
            foreach (var root in rootNames)
                if (root == model.name || root.StartsWith(model.name + " (")) return true;
        }
        return false;
    }

    static T Field<T>(object target, string name) where T : class
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return field != null ? field.GetValue(target) as T : null;
    }

    static string NameSk(string label, bool accusative)
    {
        switch (label)
        {
            case "Restaurant": return accusative ? "Reštauráciu" : "Reštaurácia";
            case "Bar": return "Plážový bar";
            default: return label;
        }
    }

    static string NameEn(string label)
    {
        switch (label)
        {
            case "Restaurant": return "Restaurant";
            case "Bar": return "Beach bar";
            default: return label;
        }
    }
}
