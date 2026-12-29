
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Požiadavky hostí a ich obsluha.
// FR-14 (zjednodušené): hráč už nepriraďuje zamestnanca ku každej požiadavke. Požiadavku automaticky
// prevezme voľný zamestnanec budovy, ktorá službu poskytuje (izba -> hotel, jedlo -> reštaurácia,
// nápoj -> bar, relax -> bazén / wellness). Hráč ovplyvňuje obsluhu tým, koľko zamestnancov má v ktorej
// budove (presun v paneli personálu). Hodnotenie hosťa stále závisí od času čakania na voľného zamestnanca.
public class GuestServiceManager : MonoBehaviour
{
    [Header("Nastavenie obsluhy")]
    [SerializeField] private float serviceDuration = 15f;

    [Header("Obmedzenie poziadaviek")]
    // Zoznam poziadaviek sa da skrolovat, preto limit predvolene neplati - vsetky poziadavky sa ukazu hned
    // (cas cakania bezi od vzniku poziadavky, takze skryta poziadavka by hraca zbytocne penalizovala).
    [SerializeField] private bool limitActiveRequests = false;
    [SerializeField, Range(1, 20)] private int maxActiveRequests = 7;

    private int ActiveRequestLimit => limitActiveRequests ? Mathf.Max(1, maxActiveRequests) : int.MaxValue;

    // FR-14: poziadavky Room (izba) obsluhuje personal hotela. Vypnute = izby riesi hotel sam ako predtym.
    [Header("FR-14 Personal po budovach")]
    [SerializeField] private bool serveRoomRequests = true;

    [Header("Manaér zamestnancov")]
    [SerializeField] private StaffManager staffManager;

    public class ServiceRequest
    {
        public GuestNeeds Guest { get; private set; }
        public GuestNeed Need { get; private set; }
        public float CreatedAt { get; private set; }

        // Čakanie sa počíta až od štartu vlny (prijatia) - požiadavky vzniknuté počas rozhodovania začnú od nuly.
        public void ResetWaitStart()
        {
            CreatedAt = Time.time;
            if (Need != null) Need.CreatedAt = Time.time;
        }
        public int Stars { get; set; }
        public bool IsAssigned { get; set; }
        public int StaffRequired { get; private set; }
        public float ServiceEndsAt { get; set; }   // FR-39: kedy obsluha skončí (Time.time)

        // FR-14: zamestnanci budovy, ktorí hosťa obsluhujú (jedna položka = jedno obsadené miesto).
        public readonly List<StaffRoster.Employee> Servers = new List<StaffRoster.Employee>();
        public StaffRoster.Employee MainServer => Servers.Count > 0 ? Servers[0] : null;

        public GuestNeedType Type => Need.Type;

        public string GuestName =>
            Guest != null ? Guest.gameObject.name : "Neznámy hos";

        public ServiceRequest(GuestNeeds guest, GuestNeed need)
        {
            Guest = guest;
            Need = need;
            CreatedAt = need.CreatedAt;
            IsAssigned = false;
            Stars = 0;
            StaffRequired = IsVipGuest(guest) ? 2 : 1;
        }
    }

    private readonly List<ServiceRequest> activeRequests =
        new List<ServiceRequest>();

    // Dalsie poziadavky cakaju, kym sa uvolni miesto v zozname.
    private readonly Queue<ServiceRequest> pendingRequests =
        new Queue<ServiceRequest>();

    private struct PendingAssignment
    {
        public int Stars;
        public float Remaining;
        public int EmployeeId;

        public PendingAssignment(int stars, float remaining, int employeeId = -1)
        {
            Stars = stars;
            Remaining = remaining;
            EmployeeId = employeeId;
        }
    }

    // Obnovy priradenych poziadaviek, ktore pri nacitani cakaju vo fronte.
    private readonly Dictionary<ServiceRequest, PendingAssignment> pendingAssignments =
        new Dictionary<ServiceRequest, PendingAssignment>();

    // Per-wave counts for ratings from 1 to 5 stars.
    private readonly int[] ratingCounts = new int[6];

    private readonly Dictionary<ServiceRequest, Coroutine> runningServices =
        new Dictionary<ServiceRequest, Coroutine>();

    private readonly Dictionary<GuestNeeds, Action<GuestNeed>> guestHandlers =
        new Dictionary<GuestNeeds, Action<GuestNeed>>();

    public IReadOnlyList<ServiceRequest> ActiveRequests => activeRequests;
    public int PendingRequestCount => pendingRequests.Count;

    public int GetRatingCount(int stars)
    {
        if (stars < 1 || stars > 5)
            return 0;
        return ratingCounts[stars];
    }

    public int RatingsBelowFive =>
        ratingCounts[1] + ratingCounts[2] + ratingCounts[3] + ratingCounts[4];

    public float RatingsBelowFivePercentage =>
        TotalRatings == 0 ? 0f : (float)RatingsBelowFive / TotalRatings * 100f;

    public bool MoreThanHalfRatingsBelowFive =>
        TotalRatings > 0 && RatingsBelowFive * 2 > TotalRatings;

    public int TotalRatings
    {
        get
        {
            int total = 0;
            for (int stars = 1; stars <= 5; stars++)
                total += ratingCounts[stars];
            return total;
        }
    }

    // FR-39: uloženie a obnova hodnotení aktuálnej vlny (index 1..5 = počet hviezdičiek).
    public int[] CaptureRatings()
    {
        return (int[])ratingCounts.Clone();
    }

    public void RestoreRatings(int[] saved)
    {
        if (saved == null)
            return;

        for (int stars = 1; stars <= 5 && stars < saved.Length; stars++)
            ratingCounts[stars] = Mathf.Max(0, saved[stars]);
    }

    public void ResetWaveRatings()
    {
        for (int stars = 1; stars <= 5; stars++)
            ratingCounts[stars] = 0;
    }

    public event Action OnRequestsChanged;
    public event Action<int> OnRatingRecorded;
    // NFR-10: hodnotená požiadavka a čas čakania (s) - pre vysvetlenie výsledku vlny (WaveReport).
    public event Action<ServiceRequest, float> OnRequestRated;

    private void Awake()
    {
        maxActiveRequests = Mathf.Max(1, maxActiveRequests);

        if (staffManager == null)
            staffManager = FindAnyObjectByType<StaffManager>();

        if (staffManager == null)
            Debug.LogError("GuestServiceManager: StaffManager sa nenaiel.");

        if (staffManager != null)
            staffManager.OnStaffChanged += HandleStaffChanged;

        OnRequestsChanged += ReportServiceQueues;
    }

    // FR-14: personál po budovách (StaffRoster vzniká pri štarte scény).
    private StaffRoster subscribedRoster;

    private StaffRoster Roster
    {
        get
        {
            StaffRoster roster = StaffRoster.Instance;
            if (roster != subscribedRoster)
            {
                if (subscribedRoster != null)
                    subscribedRoster.Changed -= HandleStaffChanged;
                subscribedRoster = roster;
                if (subscribedRoster != null)
                    subscribedRoster.Changed += HandleStaffChanged;
            }
            return roster;
        }
    }

    private void Start()
    {
        _ = Roster;   // prihlásenie na zmeny personálu
        HookWaves();
        ReportServiceQueues();
        RequestAutoAssign();
    }

    // ------------------------------------------------------------------
    // Oprava: požiadavky hostí, ktorí už z rezortu odišli, sa mažú.
    // Predtým ostávali v zozname aj počas ďalších vĺn (čakali stovky sekúnd a nedali sa obslúžiť).
    // Koniec pobytu alebo odmietnutá vlna -> nevybavené požiadavky týchto hostí zmiznú a hosť
    // už nové nepridáva. Obsluha, ktorá práve beží, sa normálne dokončí a uvoľní personál.
    // ------------------------------------------------------------------

    private GuestWaveManager waveManager;
    private float nextCleanup;

    private void HookWaves()
    {
        if (waveManager != null)
            return;

        waveManager = FindAnyObjectByType<GuestWaveManager>();
        if (waveManager == null)
            return;

        waveManager.GuestStayFinished += OnGuestsLeaving;
        waveManager.WaveRejected += OnGuestsLeaving;
        waveManager.WaveAccepted += OnWaveAccepted;
    }

    // Obsluha, čakanie a spokojnosť bežia až po prijatí vlny. Požiadavky môžu vznikať už skôr
    // (hostia ich majú hneď po príchode), ale kým sa hráč rozhoduje, nikto ich neobsluhuje a nečakajú.
    public bool ServingActive
    {
        get
        {
            HookWaves();
            return waveManager == null || (waveManager.WaveDecisionMade && waveManager.IsWaveAccepted);
        }
    }

    private void OnWaveAccepted(IReadOnlyList<GameObject> guests)
    {
        int reset = 0;
        foreach (ServiceRequest request in activeRequests)
        {
            if (request != null && !request.IsAssigned)
            {
                request.ResetWaitStart();
                reset++;
            }
        }
        foreach (ServiceRequest request in pendingRequests)
        {
            if (request != null && !request.IsAssigned)
            {
                request.ResetWaitStart();
                reset++;
            }
        }

        if (reset > 0)
            Debug.Log("Vlna prijatá: čakanie " + reset + " požiadaviek sa počíta od teraz.");

        RequestAutoAssign();
        ReportServiceQueues();
        OnRequestsChanged?.Invoke();
    }

    private void OnGuestsLeaving(IReadOnlyList<GameObject> guests)
    {
        if (guests == null)
            return;

        int removed = 0;
        var leaving = new HashSet<GuestNeeds>();
        foreach (GameObject guest in guests)
        {
            if (guest == null)
                continue;

            GuestNeeds needs = guest.GetComponent<GuestNeeds>();
            if (needs == null)
                needs = guest.GetComponentInChildren<GuestNeeds>(true);
            if (needs != null)
                leaving.Add(needs);
        }

        // Rozbehnutá obsluha odchádzajúcich hostí sa dokončí hneď - personál je voľný ešte pred
        // odchodom na loď (tabuľka kapacity vpravo hore už neukazuje vyťaženosť).
        int finished = FinishRunningServices(request => request.Guest == null || leaving.Contains(request.Guest));
        if (finished > 0)
            Debug.Log("Hostia odchádzajú: dokončená rozbehnutá obsluha: " + finished + ".");

        foreach (GuestNeeds needs in leaving)
            removed += RemoveGuestRequests(needs);

        removed += RemoveRequestsOfMissingGuests();

        if (removed > 0)
            Debug.Log("Hostia odchádzajú: odstránené nevybavené požiadavky: " + removed + ".");

        PromotePendingRequests();
        OnRequestsChanged?.Invoke();
    }

    // Odhlási hosťa a zmaže jeho nevybavené požiadavky (aj z frontu). Vráti počet zmazaných.
    private int RemoveGuestRequests(GuestNeeds guest)
    {
        if (guest == null)
            return 0;

        UnregisterGuest(guest);
        return RemoveUnassigned(request => request.Guest == guest);
    }

    // Poistka: hosť bol zničený (odplával), ale jeho požiadavka v zozname ostala.
    private int RemoveRequestsOfMissingGuests()
    {
        // Unity "== null" spozná aj zničený objekt.
        return RemoveUnassigned(request => request.Guest == null);
    }

    private int RemoveUnassigned(Predicate<ServiceRequest> match)
    {
        int removed = activeRequests.RemoveAll(request =>
            request == null || (!request.IsAssigned && match(request)));

        int count = pendingRequests.Count;
        for (int i = 0; i < count; i++)
        {
            ServiceRequest request = pendingRequests.Dequeue();
            if (request == null || match(request))
            {
                if (request != null)
                    pendingAssignments.Remove(request);
                removed++;
                continue;
            }
            pendingRequests.Enqueue(request);
        }

        return removed;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextCleanup)
            return;
        nextCleanup = Time.unscaledTime + 1f;

        HookWaves();

        if (RemoveRequestsOfMissingGuests() > 0)
        {
            PromotePendingRequests();
            OnRequestsChanged?.Invoke();
        }

        RequestAutoAssign();   // poistka - napr. po obnove uloženej hry
        ReportServiceQueues();
    }

    // Koľko požiadaviek tohto typu ešte čaká na obsluhu (nie sú priradené zamestnancovi).
    public int WaitingCount(GuestNeedType type)
    {
        int count = 0;
        foreach (ServiceRequest request in activeRequests)
        {
            if (request != null && !request.IsAssigned && request.Type == type)
                count++;
        }

        foreach (ServiceRequest request in pendingRequests)
        {
            if (request != null && !request.IsAssigned && request.Type == type)
                count++;
        }

        return count;
    }

    public bool IsNeedAssigned(GuestNeed need)
    {
        if (need == null)
            return false;

        foreach (ServiceRequest request in activeRequests)
        {
            if (request != null && request.Need == need && request.IsAssigned)
                return true;
        }

        return false;
    }

    // FR-09 / FR-10: rad pri službe ide do varovania. Bez tohto hlásenia sa bublina ani 15 % nikdy nezapnú.
    void ReportServiceQueues()
    {
        BottleneckMonitor monitor = BottleneckMonitor.Instance;
        if (monitor == null)
            return;

        // Pred prijatím vlny sa nečaká - rad (a varovania o úzkom mieste) sa ešte nehlási.
        bool serving = ServingActive;
        monitor.ReportQueue(BottleneckService.Rooms, serving ? WaitingCount(GuestNeedType.Room) : 0);
        monitor.ReportQueue(BottleneckService.Drinks, serving ? WaitingCount(GuestNeedType.Drink) : 0);
        monitor.ReportQueue(BottleneckService.Food, serving ? WaitingCount(GuestNeedType.Food) : 0);
        monitor.ReportQueue(BottleneckService.Relax, serving ? WaitingCount(GuestNeedType.Relax) : 0);
        monitor.ReportQueue(BottleneckService.OceanView, 0);
        ReportSeats(monitor, BottleneckService.Rooms, GuestNeedType.Room);
        ReportSeats(monitor, BottleneckService.Drinks, GuestNeedType.Drink);
        ReportSeats(monitor, BottleneckService.Food, GuestNeedType.Food);
        ReportSeats(monitor, BottleneckService.Relax, GuestNeedType.Relax);
    }

    static void ReportSeats(BottleneckMonitor monitor, BottleneckService service, GuestNeedType type)
    {
        StaffRoster roster = StaffRoster.Instance;
        if (roster == null)
            return;

        int capacity = 0;
        int free = 0;
        foreach (string label in StaffRoster.BuildingsFor(type))
        {
            capacity += roster.CapacityInBuilding(label);
            free += roster.FreeSlotsInBuilding(label);
        }

        monitor.ReportSeats(service, Mathf.Max(0, capacity - free), capacity);
    }

    // Voľné miesta na obsluhu (všetky budovy) - pre zobrazenie ďalších požiadaviek.
    private int AvailableServiceSlots()
    {
        StaffRoster roster = Roster;
        if (roster != null)
            return roster.TotalFreeSlots;
        return staffManager != null ? staffManager.AvailableStaff : 0;
    }

    // Obsadí zamestnanca (alebo viacerých pri VIP) pre požiadavku. preferred = vybraný hráčom.
    private bool ReserveStaff(ServiceRequest request, StaffRoster.Employee preferred)
    {
        StaffRoster roster = Roster;
        if (roster != null)
        {
            // SCRUM-102: hosťa obsluhuje personál budovy, v ktorej je (napr. Relax v bazéne = personál bazéna).
            string building = preferred == null ? GuestBuilding(request) : null;
            if (building == Unavailable) return false;
            return roster.TryReserve(request.Type, preferred, request.StaffRequired, request.Servers, building);
        }

        return staffManager != null && staffManager.TryAssignStaff(request.StaffRequired);
    }

    private void ReleaseStaff(ServiceRequest request)
    {
        StaffRoster roster = Roster;
        if (roster != null)
        {
            roster.Release(request.Servers);
            return;
        }

        if (staffManager != null)
            staffManager.ReleaseStaff(request.StaffRequired);
    }

    const string Unavailable = "\u0000";

    // SCRUM-102: budova, v ktorej hosť je a ktorá jeho požiadavku obsluhuje (null = ktorákoľvek budova danej služby,
    // Unavailable = hosť práve prechádza medzi budovami - obsluha počká, kým dôjde).
    static string GuestBuilding(ServiceRequest request)
    {
        var visit = request != null && request.Guest != null ? request.Guest.GetComponent<GuestVisit>() : null;
        if (visit == null) return null;
        if (visit.Heading != null && visit.Heading != visit.Building) return Unavailable;
        if (string.IsNullOrEmpty(visit.Building)) return null;
        return Array.IndexOf(StaffRoster.BuildingsFor(request.Type), visit.Building) >= 0 ? visit.Building : null;
    }

    /// <summary>FR-14: dá sa požiadavka obslúžiť (má budova dosť voľných miest)?</summary>
    public bool CanAssign(ServiceRequest request)
    {
        if (request == null || request.IsAssigned) return false;
        StaffRoster roster = Roster;
        if (roster != null)
        {
            string building = GuestBuilding(request);
            if (building == Unavailable) return false;
            if (building != null) return roster.FreeSlotsInBuilding(building) >= request.StaffRequired;
            return roster.FreeSlotsFor(request.Type) >= request.StaffRequired;
        }
        return staffManager != null && staffManager.AvailableStaff >= request.StaffRequired;
    }

    private int CountUnassignedActiveRequests()
    {
        int count = 0;
        foreach (ServiceRequest request in activeRequests)
        {
            if (request != null && !request.IsAssigned)
                count++;
        }
        return count;
    }

    private void HandleStaffChanged()
    {
        PromotePendingRequests();
        RequestAutoAssign();
        ReportServiceQueues();
    }

    // ------------------------------------------------------------------
    // Automatická obsluha: čakajúce požiadavky (od najstaršej) prevezmú voľní zamestnanci.
    // Beží na konci snímku (LateUpdate), aby obnova uloženej hry (FR-39) stihla najprv vrátiť
    // rozbehnutú obsluhu a požiadavky sa nepriradili druhýkrát.
    // ------------------------------------------------------------------

    private bool autoAssignPending;
    private bool autoAssigning;

    private void RequestAutoAssign()
    {
        autoAssignPending = true;
    }

    private void LateUpdate()
    {
        if (!autoAssignPending)
            return;

        autoAssignPending = false;
        AutoAssignWaiting();
    }

    /// <summary>Priradí voľných zamestnancov čakajúcim požiadavkám. Vráti počet priradených.</summary>
    public int AutoAssignWaiting()
    {
        if (autoAssigning || (Roster == null && staffManager == null) || !ServingActive)
            return 0;

        autoAssigning = true;
        int assigned = 0;
        try
        {
            bool progress = true;
            while (progress)
            {
                progress = false;

                var waiting = new List<ServiceRequest>();
                foreach (ServiceRequest request in activeRequests)
                {
                    if (request != null && !request.IsAssigned && request.Guest != null &&
                        request.Need != null && !request.Need.IsCompleted)
                        waiting.Add(request);
                }
                waiting.Sort((a, b) => a.CreatedAt.CompareTo(b.CreatedAt));   // kto čaká dlhšie, ide prvý

                foreach (ServiceRequest request in waiting)
                {
                    if (!CanAssign(request))
                        continue;
                    if (AssignRequest(request, null))
                    {
                        assigned++;
                        progress = true;   // priradenie mohlo zobraziť ďalšie požiadavky z frontu
                    }
                }
            }
        }
        finally
        {
            autoAssigning = false;
        }

        return assigned;
    }

    public void RegisterGuest(GuestNeeds guest)
    {
        if (guest == null || guestHandlers.ContainsKey(guest))
            return;

        Action<GuestNeed> handler = need =>
        {
            AddRequest(guest, need);
        };

        guestHandlers.Add(guest, handler);
        guest.NeedAdded += handler;

        // Zaregistruje aj u existujúce aktívne potreby.
        foreach (GuestNeed need in guest.Needs)
        {
            AddRequest(guest, need);
        }

        Debug.Log("Hos zaregistrovaný do systému sluieb: " +
                  guest.gameObject.name);
    }

    public void UnregisterGuest(GuestNeeds guest)
    {
        if (guest == null)
            return;

        if (guestHandlers.TryGetValue(guest, out Action<GuestNeed> handler))
        {
            guest.NeedAdded -= handler;
            guestHandlers.Remove(guest);
        }
    }

    public void AddRequest(GuestNeeds guest, GuestNeed need)
    {
        if (guest == null || need == null || need.IsCompleted)
            return;

        // Izby obsluhuje personal hotela (FR-14). Ak je to vypnute, riesi ich hotelovy system.
        if (need.Type == GuestNeedType.Room && !serveRoomRequests)
            return;

        // Zabranime duplicitnemu vlozeniu do aktivneho zoznamu aj frontu.
        foreach (ServiceRequest existing in activeRequests)
        {
            if (existing.Need == need)
                return;
        }

        foreach (ServiceRequest existing in pendingRequests)
        {
            if (existing.Need == need)
                return;
        }

        ServiceRequest request = new ServiceRequest(guest, need);

        if (CountUnassignedActiveRequests() < ActiveRequestLimit)
        {
            activeRequests.Add(request);
            Debug.Log("Nova poziadavka: " + need.Type +
                      " od hosta " + guest.gameObject.name);
        }
        else
        {
            pendingRequests.Enqueue(request);
            Debug.Log("Front poziadaviek je plny. Poziadavka " +
                      need.Type + " od hosta " + guest.gameObject.name +
                      " caka vo fronte.");
        }

        PromotePendingRequests();
        RequestAutoAssign();
        OnRequestsChanged?.Invoke();
    }

    // Najprv udrziava standardny zoznam do maxActiveRequests.
    // Ak je cely tento zoznam uz priradeny a stale mame volny personal,
    // zobrazi dalsie poziadavky - najviac tolko, kolko mame volnych zamestnancov.
    private void PromotePendingRequests()
    {
        bool changed = false;
        int limit = ActiveRequestLimit;

        // Standardne doplnenie zoznamu do 7 poziadaviek.
        while (activeRequests.Count < limit && pendingRequests.Count > 0)
        {
            ServiceRequest next = pendingRequests.Dequeue();

            if (next == null || next.Guest == null ||
                next.Need == null || next.Need.IsCompleted)
                continue;

            activeRequests.Add(next);
            changed = true;

            if (pendingAssignments.TryGetValue(next, out PendingAssignment saved))
            {
                pendingAssignments.Remove(next);
                StartRestoredAssignment(next, saved.Stars, saved.Remaining, saved.EmployeeId);
            }
        }

        // Ak je uz kazda zobrazena poziadavka priradena, volny personal
        // nesmie stat. Ukaz dalsie poziadavky podla poctu volnych zamestnancov.
        bool allVisibleRequestsAssigned = activeRequests.Count >= limit;
        if (allVisibleRequestsAssigned)
        {
            foreach (ServiceRequest request in activeRequests)
            {
                if (request != null && !request.IsAssigned)
                {
                    allVisibleRequestsAssigned = false;
                    break;
                }
            }
        }

        if (allVisibleRequestsAssigned && (Roster != null || staffManager != null))
        {
            int extraSlots = AvailableServiceSlots();

            while (extraSlots > 0 && pendingRequests.Count > 0)
            {
                ServiceRequest next = pendingRequests.Peek();

                if (next == null || next.Guest == null ||
                    next.Need == null || next.Need.IsCompleted)
                {
                    pendingRequests.Dequeue();
                    continue;
                }

                // VIP poziadavka spotrebuje dvoch volnych zamestnancov.
                if (next.StaffRequired > extraSlots)
                    break;

                pendingRequests.Dequeue();
                activeRequests.Add(next);
                extraSlots -= next.StaffRequired;
                changed = true;

                if (pendingAssignments.TryGetValue(next, out PendingAssignment saved))
                {
                    pendingAssignments.Remove(next);
                    StartRestoredAssignment(next, saved.Stars, saved.Remaining, saved.EmployeeId);
                }
            }
        }

        if (changed)
            OnRequestsChanged?.Invoke();
    }

    private static bool IsVipGuest(GuestNeeds guest)
    {
        if (guest == null) return false;

        return guest.GetComponent<VipGuestMarker>() != null ||
               guest.GetComponentInParent<VipGuestMarker>() != null ||
               guest.GetComponentInChildren<VipGuestMarker>(true) != null;
    }

    // Obslúži najlepší voľný zamestnanec budovy (volá automatická obsluha).
    public bool AssignRequest(ServiceRequest request)
    {
        return AssignRequest(request, null);
    }

    // employee = konkrétny zamestnanec (null = najlepší voľný v budove).
    public bool AssignRequest(ServiceRequest request, StaffRoster.Employee employee)
    {
        if (request == null || request.IsAssigned)
            return false;

        if (!activeRequests.Contains(request))
            return false;

        if (Roster == null && staffManager == null)
        {
            Debug.LogError("GuestServiceManager: Chýba personál (StaffRoster / StaffManager).");
            return false;
        }

        if (!ReserveStaff(request, employee))
            return false;

        float responseTime = Time.time - request.CreatedAt;

        // FR-21: päť hviezdičiek ide aj bez platenia. Štartoví zamestnanci sú 1★ (bonus 0),
        // takže obsluha do 5 sekúnd je 5/5. Najatie aj drahokamy hodnotenie nenastavujú.
        // Hodnotenie hosťa: rýchlosť reakcie + lepší zamestnanec (2★ +1, 3★ +2), najviac 5.
        int bonus = StaffRoster.RatingBonus(request.Servers);
        request.Stars = LiveRules.StarsWithStaff(responseTime, 1 + bonus);
        request.IsAssigned = true;
        ratingCounts[request.Stars]++;

        Debug.Log("Poziadavka " + request.Type +
                  " bola priradena" +
                  (request.MainServer != null ? " (" + request.MainServer.name + ", " + request.MainServer.stars + "★)" : "") +
                  ". Reakcny cas: " + responseTime.ToString("F1") +
                  " s. Hodnotenie: " + request.Stars + "/5" + (bonus > 0 ? " (bonus zamestnanca +" + bonus + ")" : ""));

        OnRatingRecorded?.Invoke(request.Stars);
        OnRequestRated?.Invoke(request, responseTime);

        request.ServiceEndsAt = Time.time + serviceDuration;
        Coroutine routine = StartCoroutine(CompleteService(request, serviceDuration));
        runningServices.Add(request, routine);

        PromotePendingRequests();
        OnRequestsChanged?.Invoke();

        return true;
    }

    // FR-39: priradená obsluha potreby (hodnotenie a zostávajúci čas) - pre uloženie hry.
    public bool TryGetAssignment(GuestNeed need, out int stars, out float remaining)
    {
        return TryGetAssignment(need, out stars, out remaining, out _);
    }

    // FR-14: aj ktorý zamestnanec obsluhuje (-1 = neznámy).
    public bool TryGetAssignment(GuestNeed need, out int stars, out float remaining, out int employeeId)
    {
        foreach (ServiceRequest request in activeRequests)
        {
            if (request.Need != need || !request.IsAssigned)
                continue;

            stars = request.Stars;
            remaining = Mathf.Max(0f, request.ServiceEndsAt - Time.time);
            employeeId = request.MainServer != null ? request.MainServer.id : -1;
            return true;
        }

        stars = 0;
        remaining = 0f;
        employeeId = -1;
        return false;
    }

    // FR-39: obnova priradenej obsluhy po načítaní - zamestnanec je znova obsadený a obsluha
    // dobehne o zostávajúci čas. Hodnotenie sa nepripočíta znova (obnovuje sa cez RestoreRatings).
    public bool RestoreAssignment(GuestNeed need, int stars, float remaining)
    {
        return RestoreAssignment(need, stars, remaining, -1);
    }

    public bool RestoreAssignment(GuestNeed need, int stars, float remaining, int employeeId)
    {
        ServiceRequest request = null;

        foreach (ServiceRequest r in activeRequests)
        {
            if (r.Need == need)
            {
                request = r;
                break;
            }
        }

        if (request != null)
        {
            if (request.IsAssigned)
                return false;

            return StartRestoredAssignment(request, stars, remaining, employeeId);
        }

        // Poziadavka moze byt po nacitani este vo fronte za prvymi 7.
        foreach (ServiceRequest r in pendingRequests)
        {
            if (r.Need == need)
            {
                request = r;
                break;
            }
        }

        if (request == null)
            return false;

        pendingAssignments[request] =
            new PendingAssignment(Mathf.Clamp(stars, 1, 5), Mathf.Max(0.1f, remaining), employeeId);

        return true;
    }

    private bool StartRestoredAssignment(ServiceRequest request, int stars, float remaining, int employeeId = -1)
    {
        if (request == null || request.IsAssigned || (Roster == null && staffManager == null))
            return false;

        // Ten istý zamestnanec ako pred uložením (ak má voľné miesto), inak ktorýkoľvek voľný.
        StaffRoster.Employee preferred = null;
        if (Roster != null && employeeId >= 0)
        {
            preferred = Roster.FindById(employeeId);
            if (preferred != null && preferred.FreeSlots <= 0) preferred = null;
        }

        if (!ReserveStaff(request, preferred))
        {
            Debug.LogWarning("GuestServiceManager: Po obnoveni nie je dost volnych zamestnancov pre poziadavku.");
            return false;
        }

        request.IsAssigned = true;
        request.Stars = Mathf.Clamp(stars, 1, 5);

        float duration = Mathf.Max(0.1f, remaining);
        request.ServiceEndsAt = Time.time + duration;

        Coroutine routine = StartCoroutine(CompleteService(request, duration));
        runningServices.Add(request, routine);

        OnRequestsChanged?.Invoke();
        return true;
    }

    private IEnumerator CompleteService(ServiceRequest request, float duration)
    {
        yield return new WaitForSeconds(duration);
        FinishService(request);
    }

    // Okamžite dokončí bežiacu obsluhu vybraných požiadaviek. Vráti počet dokončených.
    private int FinishRunningServices(Predicate<ServiceRequest> match)
    {
        var done = new List<ServiceRequest>();
        foreach (var pair in runningServices)
        {
            if (pair.Key != null && match(pair.Key))
                done.Add(pair.Key);
        }

        foreach (ServiceRequest request in done)
        {
            if (runningServices.TryGetValue(request, out Coroutine routine) && routine != null)
                StopCoroutine(routine);
            FinishService(request);
        }

        return done.Count;
    }

    private void FinishService(ServiceRequest request)
    {
        if (request == null || !runningServices.ContainsKey(request))
            return;

        if (request.Guest != null && request.Need != null)
        {
            for (int i = 0; i < request.Guest.Needs.Count; i++)
            {
                if (request.Guest.Needs[i] == request.Need)
                {
                    request.Guest.CompleteNeed(i);
                    break;
                }
            }
        }

        activeRequests.Remove(request);
        runningServices.Remove(request);

        ReleaseStaff(request);

        Debug.Log("Sluzba " + request.Type + " dokoncena. Uvolneni zamestnanci: " + request.StaffRequired + ".");

        // Uvolnilo sa miesto: zobrazime dalsiu cakajucu poziadavku a volny zamestnanec ju hned prevezme.
        PromotePendingRequests();
        RequestAutoAssign();
        OnRequestsChanged?.Invoke();
    }

    private void OnDestroy()
    {
        foreach (var pair in guestHandlers)
        {
            if (pair.Key != null)
                pair.Key.NeedAdded -= pair.Value;
        }

        foreach (var pair in runningServices)
        {
            if (pair.Value != null)
                StopCoroutine(pair.Value);
        }

        guestHandlers.Clear();
        runningServices.Clear();

        if (staffManager != null)
            staffManager.OnStaffChanged -= HandleStaffChanged;

        if (subscribedRoster != null)
            subscribedRoster.Changed -= HandleStaffChanged;
        subscribedRoster = null;

        if (waveManager != null)
        {
            waveManager.GuestStayFinished -= OnGuestsLeaving;
            waveManager.WaveRejected -= OnGuestsLeaving;
            waveManager.WaveAccepted -= OnWaveAccepted;
        }
    }
}
