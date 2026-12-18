using System;
using UnityEngine;

// Mince, drahokamy, energia a hodnota rezortu. HUD ich len zobrazuje.
// FR-29: drahokamy sú prémiová mena - dajú sa použiť na urýchlenie stavby (okamžité dokončenie)
// alebo na zaplatenie stavby / vylepšenia namiesto mincí a energie (BuildTimers.GemPrice).
//
// NFR-19: počas hry sú hodnoty uložené ako ProtectedInt (zakódované, dve kópie) - úprava pamäte
// (Cheat Engine a pod.) sa odhalí, hodnota sa vráti na menšiu z kópií a zapíše sa udalosť integrity_fail.
// Polia v Inspectore sú len počiatočné hodnoty novej hry. V editore počas Play módu ukazujú aktuálny stav
// a dajú sa aj meniť (na testovanie) - v builde sa aktuálne hodnoty v nich nenachádzajú.
public class ResortResources : MonoBehaviour
{
    public static ResortResources Instance { get; private set; }

    public event Action Changed;

    // Horná hranica zdrojov - ochrana pred pretečením a nezmyselnými hodnotami z uloženej hry.
    public const int MaxAmount = 99_999_999;

    [SerializeField] int coins = 1000;
    [Tooltip("FR-29: prémiová mena (drahokamy) na začiatku hry")]
    [SerializeField] int gems = 999;
    [SerializeField] int energy = 50;
    [Tooltip("Najviac energie, ktorú môže hráč mať (HUD ukazuje napr. 45/50)")]
    [SerializeField] int maxEnergy = 50;
    [SerializeField] int resortValue = 55;

    ProtectedInt pCoins, pGems, pEnergy, pResortValue;

    public int Coins => Read(ref pCoins, "coins");
    public int Gems => Read(ref pGems, "gems");
    public int Energy => Read(ref pEnergy, "energy");
    public int MaxEnergy => Mathf.Max(1, maxEnergy);
    public int ResortValue => Read(ref pResortValue, "resortValue");

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        InitFromStartValues();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void InitFromStartValues()
    {
        if (!pCoins.IsInitialized) pCoins.Set(Clamp(coins));
        if (!pGems.IsInitialized) pGems.Set(Clamp(gems));
        if (!pEnergy.IsInitialized) pEnergy.Set(Mathf.Clamp(energy, 0, MaxEnergy));
        if (!pResortValue.IsInitialized) pResortValue.Set(Clamp(resortValue));
        SyncInspector();
    }

    // FR-39: obnova z uloženej hry (jedna udalosť Changed na konci).
    public void Restore(int savedCoins, int savedGems, int savedEnergy, int savedResortValue)
    {
        pCoins.Set(Clamp(savedCoins));
        pGems.Set(Clamp(savedGems));
        pEnergy.Set(Mathf.Clamp(savedEnergy, 0, MaxEnergy));
        pResortValue.Set(Clamp(savedResortValue));
        SyncInspector();
        Changed?.Invoke();
    }

    public void SetCoins(int value) => Set(ref pCoins, value);
    public void SetGems(int value) => Set(ref pGems, value);
    public void SetEnergy(int value) => Set(ref pEnergy, Mathf.Min(value, MaxEnergy));
    public void SetResortValue(int value) => Set(ref pResortValue, value);

    public void AddCoins(int amount) => SetCoins(Sum(Coins, amount));
    public void AddGems(int amount) => SetGems(Sum(Gems, amount));
    public void AddEnergy(int amount) => SetEnergy(Sum(Energy, amount));
    public void AddResortValue(int amount) => SetResortValue(Sum(ResortValue, amount));

    public bool CanAfford(int coinCost, int energyCost)
    {
        return Coins >= Mathf.Max(0, coinCost) && Energy >= Mathf.Max(0, energyCost);
    }

    public bool CanAffordGems(int gemCost, int energyCost = 0)
    {
        return Gems >= Mathf.Max(0, gemCost) && Energy >= Mathf.Max(0, energyCost);
    }

    // Odpočíta mince aj energiu naraz, alebo nič. Vráti false, ak nie je dosť zdrojov.
    public bool TrySpend(int coinCost, int energyCost)
    {
        coinCost = Mathf.Max(0, coinCost);
        energyCost = Mathf.Max(0, energyCost);
        int c = Coins, e = Energy;
        if (c < coinCost || e < energyCost) return false;
        if (coinCost == 0 && energyCost == 0) return true;

        pCoins.Set(c - coinCost);
        pEnergy.Set(e - energyCost);
        SyncInspector();
        Changed?.Invoke();
        return true;
    }

    // FR-29: Odpočíta drahokamy (a prípadne energiu) naraz, alebo nič.
    public bool TrySpendGems(int gemCost, int energyCost = 0)
    {
        gemCost = Mathf.Max(0, gemCost);
        energyCost = Mathf.Max(0, energyCost);
        int g = Gems, e = Energy;
        if (g < gemCost || e < energyCost) return false;
        if (gemCost == 0 && energyCost == 0) return true;

        pGems.Set(g - gemCost);
        pEnergy.Set(e - energyCost);
        SyncInspector();
        Changed?.Invoke();
        return true;
    }

    void Set(ref ProtectedInt field, int value)
    {
        if (!field.IsInitialized) InitFromStartValues();

        int next = Clamp(value);
        field.TryGet(out int current);
        if (current == next) return;
        field.Set(next);
        SyncInspector();
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------
    // NFR-19: kontrola integrity
    // ------------------------------------------------------------------

    int Read(ref ProtectedInt field, string what)
    {
        if (!field.IsInitialized) InitFromStartValues();
        if (field.TryGet(out int value)) return value;

        // Pamäť bola zmenená zvonka: ponecháme menšiu z kópií a opravíme ju.
        value = Clamp(value);
        field.Set(value);
        Debug.LogWarning("NFR-19 | Zistená zmena hodnoty '" + what + "' mimo hry - hodnota vrátená na " + value + ".");
        GameEventLog.Record("integrity_fail", "memory", -1, 0, 0, 0, GameEventLog.Pairs("value", what, "restored", value));
        SyncInspector();
        Changed?.Invoke();
        return value;
    }

    static int Clamp(int value) => Mathf.Clamp(value, 0, MaxAmount);

    static int Sum(int a, int b)
    {
        long s = (long)a + b;
        return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, s));
    }

    // V editore ukazuje aktuálne hodnoty v Inspectore. V builde sa nerobí nič.
    void SyncInspector()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return;
        pCoins.TryGet(out coins);
        pGems.TryGet(out gems);
        pEnergy.TryGet(out energy);
        pResortValue.TryGet(out resortValue);
        snapCoins = coins; snapGems = gems; snapEnergy = energy; snapValue = resortValue;
#endif
    }

#if UNITY_EDITOR
    int snapCoins, snapGems, snapEnergy, snapValue;

    // Testovanie: zmena hodnoty v Inspectore počas Play módu sa prenesie do hry.
    void OnValidate()
    {
        if (!Application.isPlaying || !pCoins.IsInitialized) return;
        if (coins == snapCoins && gems == snapGems && energy == snapEnergy && resortValue == snapValue) return;

        pCoins.Set(Clamp(coins));
        pGems.Set(Clamp(gems));
        pEnergy.Set(Mathf.Clamp(energy, 0, MaxEnergy));
        pResortValue.Set(Clamp(resortValue));
        SyncInspector();
        Changed?.Invoke();
    }
#endif
}
