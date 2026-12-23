using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// FR-31: Pozvanie VIP hosťa popri bežnej vlne.
//  - Hráč vidí ponuku 3 náhodných VIP hostí (losuje sa podľa vzácnosti, váhy sú vo VipCatalog.asset).
//  - Pozvať môže jedného, ak spĺňa podmienky (VipRequirements): zaplatí cenu v minciach.
//  - Pozvaný VIP patrí k ďalšej vlne. Keď hostia tejto vlny odplávajú (DepartureFinished),
//    návšteva sa skončí a vylosuje sa nová ponuka.
//  - Ponuka sa mení až po vlne (nie pri každom otvorení menu), aby sa nedala "pretáčať".
// Príchod VIP postavy na ostrov a použitie rewardMultiplier rieši ďalší tiket - stačí sa napojiť
// na udalosť VipInvited / vlastnosť InvitedVip.
// Objekt aj UI (tlačidlo VIP + okno) sa vytvoria automaticky na ostrove, v scéne netreba nič nastavovať.
public class VipInviteManager : MonoBehaviour
{
    public static VipInviteManager Instance { get; private set; }

    // Zmena ponuky alebo pozvania (UI sa prekreslí).
    public event Action Changed;
    // Hráč pozval VIP hosťa (zaplatené). Parameter = pozvaný VIP.
    public event Action<VipPersonality> VipInvited;
    // Návšteva pozvaného VIP sa skončila (jeho vlna odplávala).
    public event Action<VipPersonality> VipVisitFinished;

    readonly List<VipPersonality> offer = new List<VipPersonality>();

    public IReadOnlyList<VipPersonality> Offer => offer;

    // Pozvaný VIP (null = nikto). Naraz môže byť pozvaný len jeden.
    public VipPersonality InvitedVip { get; private set; }
    // Číslo vlny, s ktorou VIP príde (GuestWaveManager.WaveNumber).
    public int InvitedForWave { get; private set; }

    public bool HasInvitedVip => InvitedVip != null;

    // Každé rozrobené prianie drží jedno miesto konkrétneho zamestnanca.
    readonly List<StaffRoster.Employee>[] wishHold = new List<StaffRoster.Employee>[VipWishList.Count];
    readonly float[] wishLeft = new float[VipWishList.Count];
    bool wishHoldReady;

    // Kým zamestnanec prianie robí, neobsluhuje hostí. Dokončí sa samo, nedá sa len odkliknúť.
    public const float WishWorkSeconds = 20f;

    // NFR-34: odloženie ponuky. Nová ponuka príde, až keď číslo ďalšej vlny dosiahne túto hodnotu.
    public int PostponedUntilWave { get; private set; }

    // FR-35: priania pozvaného VIP. Plnia sa po jednom počas jeho vlny.
    public VipWishList Wishes { get; private set; }

    GuestWaveManager waves;
    VipCatalog catalog;

    // ------------------------------------------------------------------
    // Automatické vytvorenie na ostrove (rovnako ako ResourceHud)
    // ------------------------------------------------------------------

    static bool sceneHooked;

    // Projekt má vypnutý Domain Reload - statické hodnoty treba pri štarte Play módu vynulovať.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        if (sceneHooked) SceneManager.sceneLoaded -= OnSceneLoaded;
        sceneHooked = false;
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!sceneHooked)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            sceneHooked = true;
        }

        TryCreate(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryCreate(scene);
    }

    static void TryCreate(Scene scene)
    {
        if (Instance != null) return;

        bool onIsland = scene.IsValid() &&
            (scene.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0 ||
             FindAnyObjectByType<BuildPlot>() != null);
        if (!onIsland) return;

        // Bez katalógu VIP osobností nemá tlačidlo čo ponúknuť.
        if (VipCatalog.Load() == null) return;

        var go = new GameObject("VipInvite");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<VipInviteManager>();
    }

    // ------------------------------------------------------------------

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        catalog = VipCatalog.Load();
        RollOffer();

        // UI: tlačidlo VIP v HUD a okno s ponukou.
        var popup = VipInvitePopup.Create(transform, this);
        VipHudButton.Create(transform, popup);
    }

    void Start()
    {
        waves = FindAnyObjectByType<GuestWaveManager>();
        if (waves != null) waves.DepartureFinished += OnDepartureFinished;
        else Debug.LogWarning("VipInviteManager: GuestWaveManager sa nenašiel - ponuka VIP sa nebude obnovovať po vlne.");
    }

    void OnDestroy()
    {
        if (waves != null) waves.DepartureFinished -= OnDepartureFinished;
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------
    // Pozvanie
    // ------------------------------------------------------------------

    // Dá sa tohto VIP pozvať práve teraz? "reason" = prečo nie (pre UI), inak prázdne.
    public bool CanInvite(VipPersonality vip, out string reason)
    {
        reason = "";
        if (vip == null || !offer.Contains(vip))
        {
            reason = "Tento VIP host už nie je v ponuke";
            return false;
        }

        if (InvitedVip != null)
        {
            reason = InvitedVip == vip ? "Už je pozvaný" : "Naraz môžeš pozvať len jedného VIP hosťa";
            return false;
        }

        if (!VipRequirements.CanInvite(vip))
        {
            reason = "Nespĺňaš podmienky";
            return false;
        }

        return true;
    }

    public bool TryInvite(VipPersonality vip)
    {
        if (!CanInvite(vip, out string reason))
        {
            Debug.Log("FR-31 | VIP " + (vip != null ? vip.displayName : "?") + " sa nedá pozvať: " + reason);
            return false;
        }

        var res = ResortResources.Instance;
        if (res == null || !res.TrySpend(vip.inviteCost, 0))
        {
            Debug.Log("FR-31 | Nedostatok mincí na pozvanie " + vip.displayName);
            return false;
        }

        InvitedVip = vip;
        InvitedForWave = (waves != null ? waves.WaveNumber : 0) + 1;
        ReleaseAllWishes();
        Wishes = VipWishList.Create(vip.id);
        wishHoldReady = true;
        WishRewardPaid = false;

        Debug.Log("FR-31 | Pozvaný VIP: " + vip.displayName + " (" + vip.profession + ") za " + vip.inviteCost +
                  " mincí, príde s vlnou " + InvitedForWave + ", násobiteľ odmien x" + vip.rewardMultiplier);

        VipInvited?.Invoke(vip);
        Changed?.Invoke();
        return true;
    }

    // NFR-34: odmietnutie ponuky. Mince, energia, drahokamy ani hodnota rezortu sa nemenia.
    public bool DeclineOffer()
    {
        if (InvitedVip != null || offer.Count == 0)
            return false;

        int coins = WalletCoins();
        int energy = WalletEnergy();
        int gems = WalletGems();
        int value = WalletValue();

        offer.Clear();
        Changed?.Invoke();

        if (coins != WalletCoins() || energy != WalletEnergy() || gems != WalletGems() || value != WalletValue())
            Debug.LogError("NFR-34 | Odmietnutie VIP zmenilo ekonomiku. To sa nemá stať.");
        else
            Debug.Log("NFR-34 | Ponuka VIP odmietnutá. Ekonomika ostala rovnaká.");

        return true;
    }

    // NFR-34: odloženie. Ďalšia ponuka príde až o dve vlny a peňaženka sa nemení.
    public bool PostponeOffer()
    {
        if (InvitedVip != null || offer.Count == 0)
            return false;

        int coins = WalletCoins();
        int energy = WalletEnergy();
        int gems = WalletGems();
        int value = WalletValue();

        int current = waves != null ? waves.WaveNumber : 0;
        PostponedUntilWave = current + 2;
        offer.Clear();
        Changed?.Invoke();

        if (coins != WalletCoins() || energy != WalletEnergy() || gems != WalletGems() || value != WalletValue())
            Debug.LogError("NFR-34 | Odloženie VIP zmenilo ekonomiku. To sa nemá stať.");
        else
            Debug.Log("NFR-34 | Ponuka VIP odložená do vlny " + PostponedUntilWave + ". Ekonomika ostala rovnaká.");

        return true;
    }

    static int WalletCoins()
    {
        var resources = ResortResources.Instance;
        return resources != null ? resources.Coins : 0;
    }

    static int WalletEnergy()
    {
        var resources = ResortResources.Instance;
        return resources != null ? resources.Energy : 0;
    }

    static int WalletGems()
    {
        var resources = ResortResources.Instance;
        return resources != null ? resources.Gems : 0;
    }

    static int WalletValue()
    {
        var resources = ResortResources.Instance;
        return resources != null ? resources.ResortValue : 0;
    }

    // Vlna odplávala z ostrova.
    void OnDepartureFinished()
    {
        int finishedWave = waves != null ? waves.WaveNumber : 0;

        if (InvitedVip != null)
        {
            // VIP pozvaný počas prebiehajúcej vlny patrí až k ďalšej - ponuku zatiaľ nemeníme.
            if (finishedWave < InvitedForWave) return;

            var vip = InvitedVip;
            InvitedVip = null;
            InvitedForWave = 0;
            ReleaseAllWishes();
            Wishes = null;
            wishHoldReady = false;
            Debug.Log("FR-31 | Návšteva VIP " + vip.displayName + " sa skončila.");
            VipVisitFinished?.Invoke(vip);
        }

        RollOffer();
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------
    // FR-39: uloženie hry - vylosovaní VIP hostia aj pozvaný VIP ostanú po reštarte rovnakí
    // ------------------------------------------------------------------

    public void CaptureSave(VipSave save)
    {
        save.offerIds.Clear();
        foreach (var vip in offer)
            if (vip != null && !string.IsNullOrEmpty(vip.id)) save.offerIds.Add(vip.id);

        save.invitedId = InvitedVip != null ? InvitedVip.id : "";
        save.invitedForWave = InvitedVip != null ? InvitedForWave : 0;
        save.postponedUntilWave = PostponedUntilWave;
        if (save.wishKinds == null) save.wishKinds = new List<int>();
        if (save.wishStates == null) save.wishStates = new List<int>();
        if (save.wishWorkers == null) save.wishWorkers = new List<int>();
        if (save.wishSecondsLeft == null) save.wishSecondsLeft = new List<float>();
        save.wishKinds.Clear();
        save.wishStates.Clear();
        save.wishWorkers.Clear();
        save.wishSecondsLeft.Clear();
        if (Wishes != null)
        {
            for (int i = 0; i < Wishes.Kinds.Length; i++)
            {
                save.wishKinds.Add(Wishes.Kinds[i]);
                save.wishStates.Add((int)Wishes.States[i]);
                save.wishWorkers.Add(Wishes.Workers[i]);
                save.wishSecondsLeft.Add(i < wishLeft.Length ? Mathf.Max(0f, wishLeft[i]) : 0f);
            }
        }
        save.wishRewardPaid = WishRewardPaid;
    }

    // Splniť obsadí vybraného zamestnanca celého. Bez neho prianie nezačne.
    public bool BeginWish(int index, StaffRoster.Employee employee)
    {
        if (Wishes == null || employee == null)
            return false;
        if (index < 0 || index >= VipWishList.Count || index >= Wishes.Kinds.Length)
            return false;

        var roster = StaffRoster.Instance;
        if (roster == null)
            return false;

        int slots = Mathf.Max(1, employee.FreeSlots);
        var held = new List<StaffRoster.Employee>();
        if (!roster.TryReserve(VipWishList.Service(Wishes.Kinds[index]), employee, slots, held))
            return false;
        if (!Wishes.TryAssign(index, employee.id))
        {
            roster.Release(held);
            return false;
        }

        wishHold[index] = held;
        wishLeft[index] = WishWorkSeconds;
        Changed?.Invoke();
        return true;
    }

    public float WishSecondsLeft(int index)
    {
        if (index < 0 || index >= wishLeft.Length)
            return 0f;
        return Mathf.Max(0f, wishLeft[index]);
    }

    void Update()
    {
        RecoverWishStaff();
        if (Wishes != null && Wishes.AllDone && !WishRewardPaid)
            MarkWishesEarned();
        if (Wishes == null)
            return;

        for (int i = 0; i < wishHold.Length; i++)
        {
            if (wishHold[i] == null)
                continue;
            wishLeft[i] -= Time.deltaTime;
            if (wishLeft[i] <= 0f)
                FinishWish(i);
        }
    }

    public StaffRoster.Employee WishWorker(int index)
    {
        if (index < 0 || index >= wishHold.Length || wishHold[index] == null || wishHold[index].Count == 0)
            return null;
        return wishHold[index][0];
    }

    public bool FinishWish(int index)
    {
        if (Wishes == null || wishHold[index] == null)
            return false;
        if (Wishes.TryComplete(index) != VipWishResult.Finished)
            return false;
        ReleaseWish(index);
        MarkWishesEarned();
        SaveManager.RequestSave();
        Changed?.Invoke();
        return true;
    }

    public bool WishRewardPaid { get; private set; }

    // Hotové priania nepridávajú mince samy. Zapnú násobiteľ, ktorý výplata vlny už počíta.
    public bool WishesEarned => WishRewardPaid;

    void MarkWishesEarned()
    {
        if (WishRewardPaid || Wishes == null || !Wishes.AllDone)
            return;

        WishRewardPaid = true;
        Debug.Log("FR-35 | Priania sú hotové. Násobiteľ VIP sa pripočíta k výplate vlny.");
        Changed?.Invoke();
    }

    // Po načítaní hry znova obsadí uloženého zamestnanca. Keď už nie je voľný, prianie čaká.
    public void RecoverWishStaff()
    {
        if (wishHoldReady || Wishes == null)
            return;

        var roster = StaffRoster.Instance;
        if (roster == null || roster.Employees.Count == 0)
            return;

        for (int i = 0; i < VipWishList.Count; i++)
        {
            if (Wishes.States[i] != VipWishState.InProgress || wishHold[i] != null)
                continue;

            var employee = roster.FindEmployee(Wishes.Workers[i]);
            int slots = employee != null ? Mathf.Max(1, employee.FreeSlots) : 1;
            float left = i < wishLeft.Length && wishLeft[i] > 0.05f ? wishLeft[i] : WishWorkSeconds;
            var held = new List<StaffRoster.Employee>();
            if (employee != null && roster.TryReserve(VipWishList.Service(Wishes.Kinds[i]), employee, slots, held))
            {
                wishHold[i] = held;
                wishLeft[i] = left;
            }
            else
                Wishes.Abandon(i);
        }

        wishHoldReady = true;
    }

    public void ReleaseAllWishes()
    {
        for (int i = 0; i < wishHold.Length; i++)
            ReleaseWish(i);
    }

    void ReleaseWish(int index)
    {
        var roster = StaffRoster.Instance;
        if (roster != null && wishHold[index] != null)
            roster.Release(wishHold[index]);
        wishHold[index] = null;
        wishLeft[index] = 0f;
        if (Wishes != null)
            Wishes.ClearWorker(index);
    }

    public void RestoreSave(VipSave save)
    {
        if (save == null) return;
        if (catalog == null) catalog = VipCatalog.Load();
        if (catalog == null) return;

        var restored = new List<VipPersonality>();
        if (save.offerIds != null)
        {
            foreach (var id in save.offerIds)
            {
                var vip = catalog.Find(id);
                if (vip != null && !restored.Contains(vip)) restored.Add(vip);
            }
        }

        // Ak sa uložená ponuka nedá obnoviť (napr. zmenený katalóg), ostane nová vylosovaná.
        if (restored.Count > 0)
        {
            offer.Clear();
            offer.AddRange(restored);
        }

        InvitedVip = !string.IsNullOrEmpty(save.invitedId) ? catalog.Find(save.invitedId) : null;
        InvitedForWave = InvitedVip != null ? save.invitedForWave : 0;
        Wishes = InvitedVip != null ? VipWishList.Restore(save.wishKinds, save.wishStates, save.wishWorkers) : null;
        if (InvitedVip != null && Wishes == null)
            Wishes = VipWishList.Create(InvitedVip.id);
        for (int i = 0; i < wishLeft.Length; i++)
            wishLeft[i] = 0f;
        if (Wishes != null && save.wishSecondsLeft != null)
        {
            int n = Mathf.Min(wishLeft.Length, save.wishSecondsLeft.Count);
            for (int i = 0; i < n; i++)
                wishLeft[i] = Mathf.Max(0f, save.wishSecondsLeft[i]);
        }
        wishHoldReady = Wishes == null;
        WishRewardPaid = save.wishRewardPaid || (Wishes != null && Wishes.AllDone);
        PostponedUntilWave = Mathf.Max(0, save.postponedUntilWave);

        var names = new List<string>();
        foreach (var vip in offer) names.Add(vip.displayName);
        Debug.Log("FR-39 | Obnovená ponuka VIP: " + string.Join(", ", names) +
                  (InvitedVip != null ? " | pozvaný: " + InvitedVip.displayName + " (vlna " + InvitedForWave + ")" : ""));
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------
    // Losovanie ponuky podľa vzácnosti
    // ------------------------------------------------------------------

    // Najprv sa vylosuje vzácnosť (podľa váh), potom náhodný VIP tejto vzácnosti.
    // Každý VIP je v ponuke najviac raz. Ak niektorá vzácnosť už nemá voľných VIP, losuje sa z ostatných.
    public void RollOffer()
    {
        offer.Clear();
        int upcoming = (waves != null ? waves.WaveNumber : 0) + 1;
        if (upcoming < PostponedUntilWave)
        {
            Debug.Log("NFR-34 | Ponuka VIP je odložená do vlny " + PostponedUntilWave + ".");
            return;
        }

        if (catalog == null) catalog = VipCatalog.Load();
        if (catalog == null) return;

        var pool = new List<VipPersonality>();
        foreach (var vip in catalog.Personalities)
            if (vip != null) pool.Add(vip);

        int count = Mathf.Min(catalog.OfferSize, pool.Count);
        for (int i = 0; i < count; i++)
        {
            var pick = PickWeighted(pool);
            if (pick == null) break;
            offer.Add(pick);
            pool.Remove(pick);
        }

        // Zoradiť od najlacnejšieho, nech je menu prehľadné.
        offer.Sort((a, b) => a.rarity != b.rarity ? a.rarity.CompareTo(b.rarity) : a.inviteCost.CompareTo(b.inviteCost));

        var names = new List<string>();
        foreach (var vip in offer) names.Add(vip.displayName + " (" + VipPersonality.RarityName(vip.rarity) + ")");
        Debug.Log("FR-31 | Nová ponuka VIP: " + string.Join(", ", names));
    }

    VipPersonality PickWeighted(List<VipPersonality> pool)
    {
        if (pool.Count == 0) return null;

        // Váhy len tých vzácností, z ktorých ešte niekto zostal.
        var rarities = new List<VipRarity>();
        float total = 0f;
        foreach (VipRarity rarity in Enum.GetValues(typeof(VipRarity)))
        {
            if (!pool.Exists(v => v.rarity == rarity)) continue;
            float weight = catalog.RarityWeight(rarity);
            if (weight <= 0f) continue;
            rarities.Add(rarity);
            total += weight;
        }

        // Všetky váhy 0 -> úplne náhodne.
        if (rarities.Count == 0) return pool[UnityEngine.Random.Range(0, pool.Count)];

        float roll = UnityEngine.Random.value * total;
        var chosen = rarities[rarities.Count - 1];
        foreach (var rarity in rarities)
        {
            roll -= catalog.RarityWeight(rarity);
            if (roll <= 0f) { chosen = rarity; break; }
        }

        var candidates = pool.FindAll(v => v.rarity == chosen);
        return candidates[UnityEngine.Random.Range(0, candidates.Count)];
    }
}
