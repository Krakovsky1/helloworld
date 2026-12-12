using System;
using System.Collections.Generic;

// FR-39: Obsah uloženej hry.
[Serializable]
public class SaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public double savedAtUnix = -1;

    public ResourcesSave resources = new ResourcesSave();
    public List<BuildingSave> buildings = new List<BuildingSave>();
    public List<BuildingSave> buildSpots = new List<BuildingSave>();
    public StaffSave staff = new StaffSave();
    public WaveSave wave = new WaveSave();
    public VipSave vip = new VipSave();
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