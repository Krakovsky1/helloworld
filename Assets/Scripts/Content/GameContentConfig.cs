using System;
using System.Collections.Generic;
using UnityEngine;

// NFR-28: Dátovo konfigurovateľný obsah hry - hostia, budovy a VIP sa dopĺňajú úpravou dát, nie kódu.
//
// Súbor: Assets/Resources/Config/GameContent.asset  (v kóde: GameContentConfig.Load())
//   Hostia  - model, rig a váha (ako často hosť prichádza). Nový hosť = nový riadok v zozname Guests.
//             Portrét v zozname požiadaviek: Resources/UI/Guests/guest_<meno modelu>.png (ak chýba, ukáže sa ikonka).
//   Budovy  - vylepšovateľné budovy na ostrove (BuildingUpgradeManager): label, názov SK/EN, ikonka,
//             modely úrovní L1, L2, ... a ceny vylepšení. Nová budova = nový riadok v Buildings
//             + model jej 1. úrovne položený v scéne (budova sa v scéne hľadá podľa mena modelu).
//   VIP     - zoznam VIP osobností je vo vlastnom súbore Assets/Resources/VIP/VipCatalog.asset (FR-37).
//   Budovy, ktoré sa na ostrove najprv postavia (ako bazén / wellness), sa pridajú komponentom
//   CustomBuildSpot v scéne - všetky hodnoty sa nastavujú v Inspectore.
//
// Ak súbor chýba alebo je zoznam prázdny, platia pôvodné hodnoty zo scény (nič sa nepokazí).
// Znova vytvoriť zo scény / skontrolovať: Tools > Tropical Resort > Obsah hry.
[CreateAssetMenu(fileName = "GameContent", menuName = "Tropical Resort/Game Content")]
public class GameContentConfig : ScriptableObject
{
    public const string ResourcePath = "Config/GameContent";

    [Serializable]
    public class GuestType
    {
        [Tooltip("Krátky názov hosťa (pre prehľad a záznam udalostí)")]
        public string id = "Guest";
        [Tooltip("3D model hosťa (napr. TropicalResort_Characters/Guests/Guest_Father.obj)")]
        public GameObject model;
        [Tooltip("Rigs/<Meno>.rig.txt - polohy kĺbov pre animáciu chôdze")]
        public TextAsset rig;
        [Tooltip("Ako často hosť prichádza v porovnaní s ostatnými (1 = bežne, 2 = dvakrát častejšie, 0 = nikdy)")]
        [Min(0f)] public float weight = 1f;
    }

    [Serializable]
    public class BuildingEntry
    {
        [Tooltip("Interný názov budovy (Hotel, Restaurant, Bar, ...). Používa sa v kóde a v uložení hry - po vydaní nemeniť.")]
        public string label = "Hotel";
        [Tooltip("Názov pre hráča po slovensky (prázdne = label)")]
        public string nameSk;
        [Tooltip("Slovenský názov v 4. páde - \"Vylepšiť ...\" (prázdne = rovnaký ako nameSk)")]
        public string nameSkAccusative;
        [Tooltip("Názov pre hráča po anglicky (prázdne = label)")]
        public string nameEn;
        [Tooltip("Ikonka nad budovou: cesta v priečinku Resources bez prípony, napr. UI/Icons/building_hotel")]
        public string iconResource;
        [Tooltip("Modely úrovní od L1. Meno modelu L1 musí mať objekt budovy v scéne.")]
        public GameObject[] levels;
        [Tooltip("Cena vylepšenia v minciach: index 0 = z úrovne 1 na 2, index 1 = z 2 na 3, ...")]
        public int[] upgradeCoins;
        [Tooltip("Cena vylepšenia v energii (rovnaké indexovanie ako mince)")]
        public int[] upgradeEnergy;

        public bool IsValid => !string.IsNullOrEmpty(label) && levels != null && levels.Length > 0 && levels[0] != null;

        public BuildingUpgradeManager.BuildingType ToBuildingType()
        {
            return new BuildingUpgradeManager.BuildingType
            {
                label = label,
                iconResource = iconResource,
                levels = levels,
                upgradeCoins = upgradeCoins,
                upgradeEnergy = upgradeEnergy,
            };
        }
    }

    [Header("Hostia (bežní hostia vĺn)")]
    [SerializeField] List<GuestType> guests = new List<GuestType>();

    [Header("Vylepšovateľné budovy (ikonky H / R / B ...)")]
    [SerializeField] List<BuildingEntry> buildings = new List<BuildingEntry>();

    public IReadOnlyList<GuestType> Guests => guests;
    public IReadOnlyList<BuildingEntry> Buildings => buildings;

    // ------------------------------------------------------------------ načítanie

    static GameContentConfig cached;
    static bool searched;

    // Projekt má vypnutý Domain Reload - po každom spustení hry načítať znova.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        cached = null;
        searched = false;
    }

    /// <summary>Konfigurácia obsahu, alebo null (súbor neexistuje - platia hodnoty zo scény).</summary>
    public static GameContentConfig Load()
    {
        if (cached == null && !searched)
        {
            searched = true;
            cached = Resources.Load<GameContentConfig>(ResourcePath);
        }
        return cached;
    }

    // ------------------------------------------------------------------ hostia

    /// <summary>Platní hostia (s modelom a váhou > 0). Prázdne = použije sa zoznam zo scény.</summary>
    public List<GuestType> ValidGuests()
    {
        var list = new List<GuestType>();
        foreach (var g in guests)
            if (g != null && g.model != null && g.weight > 0f) list.Add(g);
        return list;
    }

    // ------------------------------------------------------------------ budovy

    /// <summary>Platné typy budov pre BuildingUpgradeManager (null = použije sa zoznam zo scény).</summary>
    public BuildingUpgradeManager.BuildingType[] BuildingTypes()
    {
        var list = new List<BuildingUpgradeManager.BuildingType>();
        foreach (var b in buildings)
            if (b != null && b.IsValid) list.Add(b.ToBuildingType());
        return list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>Názov budovy pre hráča v aktuálnom jazyku, alebo null (budova nemá v konfigurácii názov).</summary>
    public string BuildingName(string label, bool accusative)
    {
        foreach (var b in buildings)
        {
            if (b == null || b.label != label) continue;
            if (UiText.IsEnglish) return string.IsNullOrEmpty(b.nameEn) ? null : b.nameEn;
            if (accusative && !string.IsNullOrEmpty(b.nameSkAccusative)) return b.nameSkAccusative;
            return string.IsNullOrEmpty(b.nameSk) ? null : b.nameSk;
        }
        return null;
    }

#if UNITY_EDITOR
    // Používa len editorový skript GameContentSetup (vytvorenie zo scény).
    public void SetContent(List<GuestType> newGuests, List<BuildingEntry> newBuildings)
    {
        guests = newGuests ?? new List<GuestType>();
        buildings = newBuildings ?? new List<BuildingEntry>();
    }
#endif
}
