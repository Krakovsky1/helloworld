using System;
using System.Collections.Generic;
using UnityEngine;

// FR-13 / FR-14 / FR-15: Personál po budovách.
//
// Každý zamestnanec pracuje v jednej budove (Hotel, Reštaurácia, Bar, Bazén, Wellness).
// Hráč ho môže kedykoľvek presunúť do inej postavenej budovy (TryMove) - aj počas vlny, ak práve
// nikoho neobsluhuje. Počet zamestnancov v budove nie je obmedzený (pokojne 8 na bare).
// Hostí obsluhujú automaticky voľní zamestnanci budovy, ktorá danú službu poskytuje (GuestServiceManager) -
// hráč už nevyberá zamestnanca ku každej požiadavke, len rozdeľuje personál medzi budovy.
// Zamestnanec má hodnotenie 1 – 3 hviezdičky:
//   - kapacita: 1★ a 2★ obslúžia naraz jedného hosťa, len 3★ zvládne dvoch (CapacityByStars),
//   - lepšia obsluha: hosť dá za obsluhu o (hviezdičky - 1) hviezdičky viac (najviac 5) -
//     2★ teda obsluhuje kvalitnejšie, ale nie viac hostí naraz.
//
// Na začiatku má každá budova 2 zamestnancov s 1★ (bazén / wellness až keď je postavený).
// Najímanie (StaffRoster.HireLimits / HireCosts) - limit je spoločný pre celý rezort a rastie s počtom
// postavených budov: za každú budovu 1 zamestnanec 1★ (50 mincí), 2 s 2★ (po 120) a 2 s 3★ (po 250).
// Najatý zamestnanec začne pracovať v budove, ktorej personál má hráč práve otvorený.
//
// Kto obsluhuje hostí: Room -> Hotel, Food -> Reštaurácia, Drink -> Bar, Relax -> Bazén aj Wellness.
// GuestServiceManager si u voľného zamestnanca rezervuje miesto (slot) a po skončení obsluhy ho uvoľní.
// Vytvára sa automaticky (StaffBuildingButtons), v scéne netreba nič nastavovať.
public class StaffRoster : MonoBehaviour
{
    public class Employee
    {
        public int id;
        public string name;
        public int stars;            // 1 – 3
        public string building;      // label budovy: Hotel, Restaurant, Bar, Pool, Wellness
        public int usedSlots;        // koľkých hostí práve obsluhuje

        public int Capacity => LiveRules.StaffCapacity(stars);
        public int FreeSlots => Mathf.Max(0, Capacity - usedSlots);
        public bool IsBusy => usedSlots > 0;
    }

    public const int MaxStars = 3;
    public const int StartingStaffPerBuilding = 2;   // všetci 1★

    // Index = hviezdičky. Koľko hostí zamestnanec obslúži naraz.
    public static readonly int[] CapacityByStars = { 0, 1, 1, 2 };

    // Index = hviezdičky. Koľko zamestnancov danej úrovne sa dá NAJAŤ (navyše k štartovým) za každú postavenú budovu.
    public static readonly int[] HireLimits = { 0, 1, 2, 2 };
    // Index = hviezdičky. Cena najatia v minciach.
    public static readonly int[] HireCosts = { 0, 50, 120, 250 };

    public static readonly string[] AllBuildings = { "Hotel", "Restaurant", "Bar", "Pool", "Wellness" };

    /// <summary>Písmeno budovy ako na ikonkách nad budovami (H, R, B, P, W).</summary>
    public static string Initial(string label)
    {
        switch (label)
        {
            case "Restaurant": return "R";
            case "Bar": return "B";
            case "Pool": return "P";
            case "Wellness": return "W";
            default: return "H";
        }
    }

    public static StaffRoster Instance { get; private set; }

    /// <summary>Zmena personálu: najatie, presun, obsadenie / uvoľnenie zamestnanca, obnova zo save.</summary>
    public event Action Changed;

    static readonly string[] FirstNames =
    {
        "Jana", "Peter", "Lucia", "Martin", "Zuzana", "Tomáš", "Katarína", "Marek",
        "Eva", "Michal", "Simona", "Jakub", "Veronika", "Lukáš", "Monika", "Adam",
        "Petra", "Filip", "Barbora", "Samuel", "Nikola", "Daniel", "Kristína", "Patrik",
        "Ivana", "Richard", "Lenka", "Roman", "Alžbeta", "Dominik", "Natália", "Oliver",
        "Tereza", "Matúš", "Dominika", "Erik"
    };

    static readonly string[] LastInitials = { "K.", "H.", "M.", "S.", "B.", "N.", "V.", "T.", "P.", "D." };

    readonly List<Employee> employees = new List<Employee>();
    // Budovy, ktoré už dostali štartovných zamestnancov (aby sa po načítaní hry nepridali znova).
    readonly HashSet<string> initialized = new HashSet<string>();
    int nextId;
    float nextScan;
    BuildingUpgradeManager upgrades;

    public IReadOnlyList<Employee> Employees => employees;

    public Employee FindEmployee(int id)
    {
        foreach (var employee in employees)
            if (employee.id == id)
                return employee;
        return null;
    }

    // Spätná kompatibilita (StaffManager už počty nevedie, ale niektoré skripty ho hľadajú).
    public StaffManager Staff => FindAnyObjectByType<StaffManager>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        EnsureStartingStaff();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Bazén / wellness môžu byť postavené neskôr -> raz za sekundu skontrolujeme, či nedostali personál.
    void Update()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 1f;
        EnsureStartingStaff();
    }

    // ------------------------------------------------------------------ budovy

    /// <summary>Je budova postavená (a má teda personál)?</summary>
    public bool IsBuildingAvailable(string label)
    {
        switch (label)
        {
            case "Pool":
            case "Wellness":
                foreach (var spot in FindObjectsByType<BuildSpot>(FindObjectsSortMode.None))
                    if (spot.Label == label) return spot.IsBuilt;
                return false;
            default:
                if (upgrades == null) upgrades = FindAnyObjectByType<BuildingUpgradeManager>();
                return upgrades == null || upgrades.GetBuilding(label) != null;
        }
    }

    /// <summary>Postavené budovy v poradí Hotel, Reštaurácia, Bar, Bazén, Wellness.</summary>
    public List<string> AvailableBuildings()
    {
        var list = new List<string>();
        foreach (var label in AllBuildings)
            if (IsBuildingAvailable(label)) list.Add(label);
        return list;
    }

    void EnsureStartingStaff()
    {
        bool changed = false;
        foreach (var label in AllBuildings)
        {
            if (initialized.Contains(label) || !IsBuildingAvailable(label)) continue;

            initialized.Add(label);
            for (int i = 0; i < StartingStaffPerBuilding; i++)
                employees.Add(CreateEmployee(label, 1));
            changed = true;
            Debug.Log("FR-14: " + label + " dostal " + StartingStaffPerBuilding + " zamestnancov (1★).");
        }

        if (changed) NotifyChanged();
    }

    // ------------------------------------------------------------------ prehľad

    public List<Employee> InBuilding(string label)
    {
        var list = new List<Employee>();
        foreach (var e in employees)
            if (e.building == label) list.Add(e);
        return list;
    }

    public int CountInBuilding(string label)
    {
        int n = 0;
        foreach (var e in employees)
            if (e.building == label) n++;
        return n;
    }

    public int CountInBuilding(string label, int stars)
    {
        int n = 0;
        foreach (var e in employees)
            if (e.building == label && e.stars == stars) n++;
        return n;
    }

    public int FreeSlotsInBuilding(string label)
    {
        int n = 0;
        foreach (var e in employees)
            if (e.building == label) n += e.FreeSlots;
        return n;
    }

    public int CapacityInBuilding(string label)
    {
        int n = 0;
        foreach (var e in employees)
            if (e.building == label) n += e.Capacity;
        return n;
    }

    /// <summary>Koľko zamestnancov je voľných (majú aspoň jedno voľné miesto).</summary>
    public int FreeCount
    {
        get
        {
            int n = 0;
            foreach (var e in employees)
                if (e.FreeSlots > 0) n++;
            return n;
        }
    }

    public int TotalFreeSlots
    {
        get
        {
            int n = 0;
            foreach (var e in employees) n += e.FreeSlots;
            return n;
        }
    }

    public Employee FindById(int id)
    {
        foreach (var e in employees)
            if (e.id == id) return e;
        return null;
    }

    // ------------------------------------------------------------------ najímanie

    /// <summary>Koľko zamestnancov s danými hviezdičkami sa ešte dá najať (spoločne pre celý rezort).</summary>
    public int HiresLeft(int stars)
    {
        if (stars < 1 || stars > MaxStars) return 0;
        int have = 0;
        foreach (var e in employees)
            if (e.stars == stars) have++;
        int buildings = Mathf.Max(1, initialized.Count);
        int baseCount = stars == 1 ? StartingStaffPerBuilding * buildings : 0;
        return Mathf.Max(0, HireLimits[stars] * buildings - Mathf.Max(0, have - baseCount));
    }

    // Spätná kompatibilita: limit už nie je po budovách.
    public int HiresLeft(string label, int stars) => HiresLeft(stars);

    // "1 hviezdička", "2 hviezdičky", "3 hviezdičky" (písmo v hre nemusí mať znak ★)
    public static string StarsWord(int stars)
    {
        return stars == 1
            ? StaffText.T("staff_star_1", "1 hviezdička", "1 star")
            : StaffText.T("staff_star_n", "{0} hviezdičky", "{0} stars", stars);
    }

    public static int HireCost(int stars)
    {
        return stars >= 1 && stars <= MaxStars ? HireCosts[stars] : 0;
    }

    public bool CanHire(string label, int stars, out string reason)
    {
        reason = GuestWaveManager.HireLockReason();   // počas vlny sa najímať nedá
        if (reason != null) return false;

        if (!IsBuildingAvailable(label))
        {
            reason = StaffText.T("staff_building_missing", "Budova ešte nie je postavená.", "The building is not built yet.");
            return false;
        }
        if (HiresLeft(stars) <= 0)
        {
            reason = StaffText.T("staff_hire_limit3", "Viac zamestnancov s hodnotením {0} sa teraz najať nedá. Limit stúpne s ďalšou postavenou budovou.",
                                 "You can't hire more employees rated {0} right now. The limit grows with every new building.", StarsWord(stars));
            return false;
        }
        var res = ResortResources.Instance;
        if (res == null || res.Coins < HireCost(stars))
        {
            int missing = HireCost(stars) - (res != null ? res.Coins : 0);
            reason = StaffText.T("staff_hire_no_coins", "Nedostatok mincí – chýba ti {0}.", "Not enough coins – you need {0} more.", missing);
            return false;
        }
        return true;
    }

    /// <summary>Najme zamestnanca s danými hviezdičkami do budovy (zaplatí mincami).</summary>
    public Employee TryHire(string label, int stars)
    {
        if (!CanHire(label, stars, out string reason))
        {
            Debug.Log("FR-14: " + reason);
            return null;
        }

        var res = ResortResources.Instance;
        if (res == null || !res.TrySpend(HireCost(stars), 0)) return null;

        var e = CreateEmployee(label, stars);
        employees.Add(e);
        Debug.Log("FR-14: najatý " + e.name + " (" + stars + "★) do budovy " + label + " za " + HireCost(stars) + " mincí.");
        NotifyChanged();
        SaveManager.RequestSave();
        return e;
    }

    // ------------------------------------------------------------------ presun medzi budovami

    /// <summary>Dá sa zamestnanec presunúť do budovy? (len postavená budova a zamestnanec práve nikoho neobsluhuje)</summary>
    public bool CanMove(Employee e, string label, out string reason)
    {
        reason = null;
        if (e == null || !employees.Contains(e))
        {
            reason = StaffText.T("staff_move_missing", "Zamestnanec už nepracuje v rezorte.", "This employee no longer works here.");
            return false;
        }
        if (e.building == label) return true;
        if (!IsBuildingAvailable(label))
        {
            reason = StaffText.T("staff_building_missing", "Budova ešte nie je postavená.", "The building is not built yet.");
            return false;
        }
        if (e.IsBusy)
        {
            reason = StaffText.T("staff_move_busy", "{0} práve obsluhuje hosťa – presunúť ho môžeš, keď skončí.",
                                 "{0} is serving a guest – you can move them when they finish.", e.name);
            return false;
        }
        return true;
    }

    /// <summary>Presunie zamestnanca do inej budovy. Hneď začne obsluhovať hostí tejto budovy.</summary>
    public bool TryMove(Employee e, string label)
    {
        if (!CanMove(e, label, out string reason))
        {
            Debug.Log("FR-14: " + reason);
            return false;
        }
        if (e.building == label) return true;

        string from = e.building;
        e.building = label;
        Debug.Log("FR-14: " + e.name + " presunutý z budovy " + from + " do " + label + ".");
        NotifyChanged();
        SaveManager.RequestSave();
        return true;
    }

    // ------------------------------------------------------------------ obsluha hostí

    /// <summary>Ktoré budovy obsluhujú daný typ požiadavky.</summary>
    public static string[] BuildingsFor(GuestNeedType type)
    {
        switch (type)
        {
            case GuestNeedType.Food: return new[] { "Restaurant" };
            case GuestNeedType.Drink: return new[] { "Bar" };
            case GuestNeedType.Relax: return new[] { "Pool", "Wellness" };
            default: return new[] { "Hotel" };
        }
    }

    /// <summary>Zamestnanci, ktorí môžu obslúžiť daný typ požiadavky (personál majú len postavené budovy).</summary>
    public List<Employee> EmployeesFor(GuestNeedType type)
    {
        var list = new List<Employee>();
        foreach (var label in BuildingsFor(type))
            foreach (var e in employees)
                if (e.building == label) list.Add(e);
        return list;
    }

    public int FreeSlotsFor(GuestNeedType type)
    {
        int n = 0;
        foreach (var e in EmployeesFor(type)) n += e.FreeSlots;
        return n;
    }

    /// <summary>Najlepší voľný zamestnanec pre typ požiadavky (najviac hviezdičiek), alebo null.</summary>
    public Employee BestFreeFor(GuestNeedType type)
    {
        Employee best = null;
        foreach (var e in EmployeesFor(type))
        {
            if (e.FreeSlots <= 0) continue;
            if (best == null || e.stars > best.stars || (e.stars == best.stars && e.FreeSlots > best.FreeSlots)) best = e;
        }
        return best;
    }

    /// <summary>
    /// Rezervuje "slots" miest na obsluhu (VIP hosť = 2). Najprv u vybraného zamestnanca, zvyšok
    /// u ostatných z tej istej služby (od najlepšieho). Buď všetko, alebo nič.
    /// Do "servers" pridá jednu položku za každé obsadené miesto.
    /// </summary>
    /// onlyBuilding = len zamestnanci tejto budovy (SCRUM-102: hosťa obsluhuje budova, v ktorej je).
    public bool TryReserve(GuestNeedType type, Employee preferred, int slots, List<Employee> servers, string onlyBuilding = null)
    {
        slots = Mathf.Max(1, slots);

        var group = EmployeesFor(type);
        if (!string.IsNullOrEmpty(onlyBuilding))
            group.RemoveAll(e => e.building != onlyBuilding);

        int free = 0;
        foreach (var e in group) free += e.FreeSlots;
        if (free < slots) return false;

        if (preferred != null && !group.Contains(preferred)) return false;
        if (preferred != null && preferred.FreeSlots <= 0) return false;

        var taken = new List<Employee>();
        if (preferred != null)
        {
            while (slots > 0 && preferred.FreeSlots > 0)
            {
                preferred.usedSlots++;
                taken.Add(preferred);
                slots--;
            }
        }

        group.Sort((a, b) => b.stars != a.stars ? b.stars.CompareTo(a.stars) : b.FreeSlots.CompareTo(a.FreeSlots));
        foreach (var e in group)
        {
            while (slots > 0 && e.FreeSlots > 0)
            {
                e.usedSlots++;
                taken.Add(e);
                slots--;
            }
            if (slots == 0) break;
        }

        if (slots > 0)
        {
            foreach (var e in taken) e.usedSlots = Mathf.Max(0, e.usedSlots - 1);
            return false;
        }

        servers.AddRange(taken);
        NotifyChanged();
        return true;
    }

    /// <summary>Uvoľní miesta po skončení obsluhy.</summary>
    public void Release(List<Employee> servers)
    {
        if (servers == null || servers.Count == 0) return;
        foreach (var e in servers)
            if (e != null) e.usedSlots = Mathf.Max(0, e.usedSlots - 1);
        servers.Clear();
        NotifyChanged();
    }

    /// <summary>Bonus k hodnoteniu hosťa podľa najlepšieho obsluhujúceho zamestnanca (1★ +0, 2★ +1, 3★ +2).</summary>
    public static int RatingBonus(List<Employee> servers)
    {
        int best = 1;
        if (servers != null)
            foreach (var e in servers)
                if (e != null && e.stars > best) best = e.stars;
        return best - 1;
    }

    // ------------------------------------------------------------------ uloženie hry (FR-39)

    public void CaptureSave(StaffSave save)
    {
        save.employees.Clear();
        foreach (var e in employees)
            save.employees.Add(new EmployeeSave { id = e.id, name = e.name, stars = e.stars, building = e.building });
        save.initializedBuildings.Clear();
        save.initializedBuildings.AddRange(initialized);
        save.totalStaff = employees.Count;
    }

    public void RestoreSave(StaffSave save)
    {
        if (save == null || save.employees == null || save.employees.Count == 0) return;   // starý save -> štartový personál

        employees.Clear();
        initialized.Clear();
        nextId = 0;
        foreach (var s in save.employees)
        {
            if (string.IsNullOrEmpty(s.building)) continue;
            employees.Add(new Employee
            {
                id = s.id,
                name = s.name,
                stars = Mathf.Clamp(s.stars, 1, MaxStars),
                building = s.building,
                usedSlots = 0,
            });
            nextId = Mathf.Max(nextId, s.id + 1);
            initialized.Add(s.building);
        }

        if (save.initializedBuildings != null)
            foreach (var label in save.initializedBuildings) initialized.Add(label);

        Debug.Log("FR-39 | Obnovený personál: " + employees.Count + " zamestnancov.");
        NotifyChanged();
    }

    // ------------------------------------------------------------------

    void NotifyChanged()
    {
        Changed?.Invoke();
    }

    Employee CreateEmployee(string building, int stars)
    {
        int id = nextId++;
        // Pevné "náhodné" meno podľa poradia - pri každej hre rovnaké.
        var rng = new System.Random(7919 * (id + 1));
        return new Employee
        {
            id = id,
            name = FirstNames[(id * 7 + rng.Next(FirstNames.Length)) % FirstNames.Length] + " " +
                   LastInitials[rng.Next(LastInitials.Length)],
            stars = Mathf.Clamp(stars, 1, MaxStars),
            building = building,
            usedSlots = 0,
        };
    }
}
