using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// FR-14 / FR-15: zoznam konkrétnych zamestnancov.
// StaffManager (FR-20/FR-36) pozná len počty (celkom / voľní). Tento skript ku každému zamestnancovi
// pridá meno, hodnotenie hviezdičkami (1 – 5) a dostupnosť a vie ho prideliť do budovy aj odobrať.
// Pridelený zamestnanec patrí budove a obsluhuje jej hostí (zo spoločného počtu StaffManager sa
// neodoberá, aby pridelenie hráča netrestalo). Ak je v projekte FR-16 (TryAssignToService),
// pridelenie navyše zvýši kapacitu služby budovy.
// Počet zamestnancov sa vždy drží rovnaký ako StaffManager.TotalStaff (aj po najatí nového).
//
// Dostupnosť zamestnanca:
//   Voľný                      – dá sa prideliť (PRIDELIŤ)
//   Pracuje v budove           – natrvalo pridelený hráčom; dá sa odobrať (ODOBRAŤ)
//   Pracuje v budove + busy    – v budove sa práve obsluhujú hostia; odobrať sa dá až po dokončení obsluhy
//   Obsluhuje hosťa (Serving)  – dočasne obsadený obsluhou požiadavky (tlačidlo ASSIGN v GuestServiceUI),
//                                po skončení sa vráti medzi voľných sám
public class StaffRoster : MonoBehaviour
{
    public enum Availability { Free, Assigned, Serving }

    public class Employee
    {
        public int id;
        public string name;
        public int stars;              // 1 – 5
        public string building;        // label budovy, kam je natrvalo pridelený (null = nikam)
        public bool viaService;        // pridelený cez FR-16 (k službe) – odoberá sa cez ReleaseFromService
        public bool busy;              // pridelený zamestnanec práve obsluhuje hosťa
        public Availability availability;
    }

    public static StaffRoster Instance { get; private set; }

    /// <summary>Volá sa pri každej zmene zoznamu (najatie, pridelenie, odobratie, obsluha hostí).</summary>
    public event Action Changed;

    static readonly string[] FirstNames =
    {
        "Jana", "Peter", "Lucia", "Martin", "Zuzana", "Tomáš", "Katarína", "Marek",
        "Eva", "Michal", "Simona", "Jakub", "Veronika", "Lukáš", "Monika", "Adam",
        "Petra", "Filip", "Barbora", "Samuel", "Nikola", "Daniel", "Kristína", "Patrik"
    };

    static readonly string[] LastInitials = { "K.", "H.", "M.", "S.", "B.", "N.", "V.", "T.", "P.", "D." };

    readonly List<Employee> employees = new List<Employee>();
    StaffManager staff;
    GuestServiceManager services;
    float nextBusyCheck;

    public IReadOnlyList<Employee> Employees => employees;
    public StaffManager Staff => staff;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void OnEnable()
    {
        if (staff == null) staff = FindAnyObjectByType<StaffManager>();
        if (staff != null) staff.OnStaffChanged += Sync;
        Sync();
    }

    void OnDisable()
    {
        if (staff != null) staff.OnStaffChanged -= Sync;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Obsluha hostí sa mení aj bez udalosti zo StaffManager -> 2x za sekundu skontrolujeme, kto je zaneprázdnený.
    void Update()
    {
        if (Time.unscaledTime < nextBusyCheck) return;
        nextBusyCheck = Time.unscaledTime + 0.5f;
        if (UpdateBusy()) Sync();
    }

    // ---------------- verejné API ----------------

    public int CountInBuilding(string buildingLabel)
    {
        int count = 0;
        foreach (var e in employees)
            if (e.building == buildingLabel) count++;
        return count;
    }

    public int FreeCount
    {
        get
        {
            int count = 0;
            foreach (var e in employees)
                if (e.availability == Availability.Free) count++;
            return count;
        }
    }

    /// <summary>FR-15: pridelí voľného zamestnanca vybranej budove. Vráti true, ak sa to podarilo.</summary>
    public bool Assign(Employee employee, string buildingLabel)
    {
        if (employee == null || string.IsNullOrEmpty(buildingLabel)) return false;
        if (employee.availability != Availability.Free)
        {
            Debug.Log("FR-15: " + employee.name + " nie je voľný.");
            return false;
        }
        if (staff == null)
        {
            Debug.LogWarning("FR-15: v scéne nie je StaffManager.");
            return false;
        }

        // Najprv si zamestnanca označíme, aby ho Sync() (volá sa z OnStaffChanged) nepovažoval
        // za dočasne obsadeného.
        employee.building = buildingLabel;
        bool ok = StaffAssignmentBridge.AssignToBuilding(staff, buildingLabel, out bool viaService);
        if (!ok)
        {
            employee.building = null;
            Sync();
            Debug.Log("FR-15: zamestnanca sa nepodarilo prideliť (žiadny voľný zamestnanec).");
            return false;
        }

        employee.viaService = viaService;
        Debug.Log("FR-15: " + employee.name + " (" + employee.stars + "★) pridelený do budovy " + buildingLabel +
                  (viaService ? " (FR-16: kapacita služby +1)." : "."));
        Sync();
        return true;
    }

    /// <summary>Či sa dá zamestnanec z budovy odobrať. Ak nie, reason povie prečo.</summary>
    public bool CanRemove(Employee employee, out string reason)
    {
        reason = null;
        if (employee == null || employee.building == null)
        {
            reason = StaffText.T("staff_not_assigned", "Zamestnanec nie je pridelený do budovy.", "This employee is not assigned to a building.");
            return false;
        }
        if (employee.busy)
        {
            reason = StaffText.T("staff_busy_remove", "{0} práve obsluhuje hosťa – odobrať sa dá až po dokončení obsluhy.",
                                 "{0} is serving a guest – you can remove them when the service is finished.", employee.name);
            return false;
        }
        if (employee.viaService && !StaffAssignmentBridge.CanReleaseFromService)
        {
            reason = StaffText.T("staff_remove_unavailable", "Odobratie zatiaľ nie je dostupné.", "Removing is not available yet.");
            return false;
        }
        return true;
    }

    /// <summary>Odoberie zamestnanca z budovy (stane sa voľným). Nedá sa, kým obsluhuje hosťa.</summary>
    public bool Remove(Employee employee)
    {
        if (!CanRemove(employee, out string reason))
        {
            Debug.Log("FR-15: " + reason);
            return false;
        }

        string building = employee.building;
        bool viaService = employee.viaService;

        // Najprv ho odznačíme, aby ho Sync() z OnStaffChanged rátal ako voľného.
        employee.building = null;
        employee.viaService = false;
        employee.busy = false;

        if (!StaffAssignmentBridge.Release(staff, building, viaService))
        {
            employee.building = building;
            employee.viaService = viaService;
            Sync();
            Debug.Log("FR-15: zamestnanca sa nepodarilo odobrať.");
            return false;
        }

        Debug.Log("FR-15: " + employee.name + " odobratý z budovy " + building + ".");
        Sync();
        return true;
    }

    // ---------------- synchronizácia so StaffManager ----------------

    void Sync()
    {
        int total = staff != null ? staff.TotalStaff : 0;

        // nový zamestnanec po najatí (TryHireStaff)
        while (employees.Count < total)
            employees.Add(CreateEmployee(employees.Count));

        // Zamestnanci pridelení cez FR-16 sú v StaffManager vedení ako obsadení.
        int dedicated = 0;
        foreach (var e in employees)
            if (e.building != null && e.viaService) dedicated++;

        int busyTotal = staff != null ? staff.AssignedStaff : 0;

        // StaffManager sám uvoľnil všetkých (napr. RestoreStaff po načítaní uloženej hry – FR-39 ukladá
        // len počet zamestnancov). FR-16 pridelenia musia s tým súhlasiť, inak by sedel zlý počet voľných.
        if (dedicated > busyTotal)
        {
            foreach (var e in employees)
            {
                if (!e.viaService) continue;
                e.building = null;
                e.viaService = false;
            }
            dedicated = 0;
            Debug.Log("FR-15: StaffManager obnovil personál – pridelenia so zvýšenou kapacitou sa vynulovali.");
        }

        // Kto z pridelených práve obsluhuje hostí vo svojej budove.
        UpdateBusy();
        int busyInBuildings = 0;
        foreach (var e in employees)
            if (e.building != null && !e.viaService && e.busy) busyInBuildings++;

        // Ostatné obsluhy (StaffManager vie len počet) pripíšeme zamestnancom bez budovy.
        int serving = Mathf.Max(0, busyTotal - dedicated - busyInBuildings);

        foreach (var e in employees)
        {
            if (e.building != null)
                e.availability = Availability.Assigned;
            else if (serving > 0)
            {
                e.availability = Availability.Serving;
                serving--;
            }
            else
                e.availability = Availability.Free;
        }

        Changed?.Invoke();
    }

    // Kto z pridelených práve obsluhuje hosťa: v budove (podľa jej služby) beží obsluha požiadavky
    // z GuestServiceManager. Toľko zamestnancov tejto budovy, koľko obslúh práve beží, je zaneprázdnených.
    // Vráti true, ak sa niečo zmenilo.
    bool UpdateBusy()
    {
        if (services == null) services = FindAnyObjectByType<GuestServiceManager>();

        var running = new Dictionary<GuestNeedType, int>();
        if (services != null)
        {
            foreach (var request in services.ActiveRequests)
            {
                if (request == null || !request.IsAssigned || request.Need == null) continue;
                if (request.ServiceEndsAt > 0f && Time.time >= request.ServiceEndsAt) continue;
                running.TryGetValue(request.Type, out int n);
                running[request.Type] = n + 1;
            }
        }

        bool changed = false;
        foreach (var e in employees)
        {
            bool busy = false;
            if (e.building != null)
            {
                var type = StaffAssignmentBridge.ServiceFor(e.building);
                if (running.TryGetValue(type, out int left) && left > 0)
                {
                    busy = true;
                    running[type] = left - 1;
                }
            }

            if (e.busy != busy)
            {
                e.busy = busy;
                changed = true;
            }
        }
        return changed;
    }

    static Employee CreateEmployee(int index)
    {
        // Pevné "náhodné" hodnoty podľa poradia – pri každom spustení hry rovnaké.
        var rng = new System.Random(7919 * (index + 1));
        int roll = rng.Next(100);
        int stars = roll < 10 ? 1 : roll < 30 ? 2 : roll < 60 ? 3 : roll < 85 ? 4 : 5;

        return new Employee
        {
            id = index,
            name = FirstNames[index % FirstNames.Length] + " " + LastInitials[rng.Next(LastInitials.Length)],
            stars = stars,
            building = null,
            availability = Availability.Free
        };
    }
}

// Spojenie so StaffManager.
// Ak je v projekte FR-16 (Sebastián: StaffManager.TryAssignToService), zamestnanec sa pridelí
// k službe budovy a zvýši jej kapacitu; odobratie potom cez ReleaseFromService(GuestNeedType).
// Bez FR-16 je pridelenie len priradenie k budove – počty v StaffManager sa nemenia.
// Reflexia je tu preto, aby sa kód skompiloval s FR-16 aj bez neho.
public static class StaffAssignmentBridge
{
    static MethodInfo assignToService;
    static MethodInfo releaseFromService;
    static bool looked;

    public static GuestNeedType ServiceFor(string buildingLabel)
    {
        switch (buildingLabel)
        {
            case "Restaurant": return GuestNeedType.Food;
            case "Bar": return GuestNeedType.Drink;
            case "Pool":
            case "Wellness": return GuestNeedType.Relax;
            default: return GuestNeedType.Room;   // Hotel
        }
    }

    public static bool CanReleaseFromService
    {
        get { Lookup(); return releaseFromService != null; }
    }

    static void Lookup()
    {
        if (looked) return;
        looked = true;
        var flags = BindingFlags.Public | BindingFlags.Instance;
        var args = new[] { typeof(GuestNeedType) };
        assignToService = typeof(StaffManager).GetMethod("TryAssignToService", flags, null, args, null);
        releaseFromService = typeof(StaffManager).GetMethod("ReleaseFromService", flags, null, args, null)
                          ?? typeof(StaffManager).GetMethod("TryReleaseFromService", flags, null, args, null);
    }

    public static bool AssignToBuilding(StaffManager staff, string buildingLabel, out bool viaService)
    {
        viaService = false;
        if (staff == null) return false;
        Lookup();

        if (assignToService != null)
        {
            object result = assignToService.Invoke(staff, new object[] { ServiceFor(buildingLabel) });
            if (result is bool ok && ok)
            {
                viaService = true;
                return true;
            }
            // FR-16 nepodporuje danú službu (napr. Hotel/Room) -> pridelenie bez zmeny kapacity
        }

        // Bez FR-16: zamestnanec patrí budove, ale zostáva v spoločnom počte StaffManager
        // (ďalej obsluhuje hostí), preto sa v StaffManager nič nemení.
        return true;
    }

    public static bool Release(StaffManager staff, string buildingLabel, bool viaService)
    {
        if (staff == null) return false;
        Lookup();

        if (viaService)
        {
            if (releaseFromService == null) return false;
            object result = releaseFromService.Invoke(staff, new object[] { ServiceFor(buildingLabel) });
            return !(result is bool ok) || ok;   // void metóda = úspech
        }

        return true;   // bez FR-16 sa v StaffManager pri pridelení nič nezmenilo, netreba nič vracať
    }
}
