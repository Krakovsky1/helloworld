using System;
using System.Collections.Generic;

// FR-39: Obsah uloženej hry.
//
// NFR-17: kompatibilita so staršími uloženými hrami. Pravidlá pri zmene tejto štruktúry:
//   - polia NEPREMENOVÁVAŤ, NEMAZAŤ a NEMENIŤ ich typ (JsonUtility by starú hodnotu potichu zahodil),
//   - nové pole pridať s rozumnou počiatočnou hodnotou (staré súbory ho nemajú, ostane táto hodnota),
//   - ak sa význam alebo formát poľa predsa musí zmeniť: zvýšiť CurrentVersion a doplniť prevod do Migrate,
//   - po zmene spustiť Tools > Tropical Resort > Overiť kompatibilitu uložených hier.
[Serializable]
public class SaveData
{
    // 1 = FR-39 a všetky doterajšie rozšírenia (personál, stavby s platbou, VIP priania...) - len pridané polia.
    public const int CurrentVersion = 1;

    // Číslo verzie formátu súboru (všetky doterajšie uložené hry majú 1).
    public int version = CurrentVersion;

    public double savedAtUnix = -1;

    // NFR-19: podpis obsahu súboru (HMAC-SHA256, viď SaveIntegrity). Prázdny = starší súbor bez podpisu.
    public string signature = "";

    public ResourcesSave resources = new ResourcesSave();
    public List<BuildingSave> buildings = new List<BuildingSave>();
    public List<BuildingSave> buildSpots = new List<BuildingSave>();
    public StaffSave staff = new StaffSave();
    public WaveSave wave = new WaveSave();
    public VipSave vip = new VipSave();

    // Prevedie načítané dáta zo staršej verzie na aktuálnu. Volá SaveManager po načítaní súboru.
    public static void Migrate(SaveData data)
    {
        if (data == null) return;

        if (data.version > CurrentVersion)
        {
            UnityEngine.Debug.LogWarning("NFR-17 | Uložená hra je z novšej verzie hry (" + data.version +
                                         " > " + CurrentVersion + "). Načítajú sa známe údaje.");
            return;
        }

        // neplatné / chýbajúce číslo verzie - štruktúra je rovnaká ako verzia 1
        if (data.version < 1) data.version = 1;

        // Sem pribudnú ďalšie kroky, napr.:
        // if (data.version < 2) { ...prevod...; data.version = 2; }

        // Polia, ktoré v starých súboroch mohli chýbať úplne.
        if (data.resources == null) data.resources = new ResourcesSave();
        if (data.buildings == null) data.buildings = new List<BuildingSave>();
        if (data.buildSpots == null) data.buildSpots = new List<BuildingSave>();
        if (data.staff == null) data.staff = new StaffSave();
        if (data.wave == null) data.wave = new WaveSave();
        if (data.vip == null) data.vip = new VipSave();
        if (data.staff.employees == null) data.staff.employees = new List<EmployeeSave>();
        if (data.staff.initializedBuildings == null) data.staff.initializedBuildings = new List<string>();
        if (data.wave.guests == null) data.wave.guests = new List<GuestSave>();
        if (data.wave.ratings == null) data.wave.ratings = new int[6];
        else if (data.wave.ratings.Length < 6) Array.Resize(ref data.wave.ratings, 6);   // hodnoty ostanú
        if (data.vip.offerIds == null) data.vip.offerIds = new List<string>();
        if (data.vip.wishKinds == null) data.vip.wishKinds = new List<int>();
        if (data.vip.wishStates == null) data.vip.wishStates = new List<int>();
        if (data.vip.wishWorkers == null) data.vip.wishWorkers = new List<int>();
        if (data.vip.wishSecondsLeft == null) data.vip.wishSecondsLeft = new List<float>();

        data.version = CurrentVersion;
    }
}

[Serializable]
public class GuestSave
{
    public int modelIndex;
    public string vipId = "";
    public float nextNeedIn = -1f;
    public List<NeedSave> needs = new List<NeedSave>();
}

[Serializable]
public class NeedSave
{
    public int type;
    public bool completed;
    public float age;
    public bool assigned;
    public int stars;
    public float serviceRemaining;
    public int employeeId = -1;
}

[Serializable]
public class VipSave
{
    public List<string> offerIds = new List<string>();
    public string invitedId = "";
    public int invitedForWave;
    public int postponedUntilWave;
    public List<int> wishKinds = new List<int>();
    public List<int> wishStates = new List<int>();
    public List<int> wishWorkers = new List<int>();
    public List<float> wishSecondsLeft = new List<float>();
    public bool wishRewardPaid;
}

[Serializable]
public class ResourcesSave
{
    public int coins;
    public int gems;
    public int energy;
    public int resortValue;
}

[Serializable]
public class BuildingSave
{
    public string label;
    public int level;

    public int constructionTarget;
    public double constructionDuration;
    public double constructionEndUnix = -1;

    public int constructionPaidCoins;
    public int constructionPaidEnergy;
    public int constructionPaidGems;
}

[Serializable]
public class StaffSave
{
    public int totalStaff = -1;

    public List<EmployeeSave> employees = new List<EmployeeSave>();
    public List<string> initializedBuildings = new List<string>();
}

[Serializable]
public class EmployeeSave
{
    public int id;
    public string name;
    public int stars;
    public string building;
}

[Serializable]
public class WaveSave
{
    public int waveNumber;

    public bool active;
    public int guestCount;
    public int boatIndex;
    public bool decisionMade;
    public bool accepted;
    public bool departureDone;

    public double stayEndUnix = -1;
    public float stayRemaining = -1f;
    public double cooldownEndUnix = -1;
    public float cooldownRemaining = -1f;

    public int roomCount, relaxCount, foodCount, drinkCount;
    public int[] ratings = new int[6];

    public List<GuestSave> guests = new List<GuestSave>();

    public bool rewardsPending;
    public int pendingCoins, pendingEnergy, pendingResortValue;
    public int rewardGuestCount;
    public bool ratingPenaltyApplied;
    public int ratingsBelowFiveAtWaveEnd, totalRatingsAtWaveEnd;
}
