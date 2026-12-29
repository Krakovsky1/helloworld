using System.Collections.Generic;
using System.Text;
using UnityEngine;

// NFR-10: Vysvetlenie výsledku vlny - prečo hostia dali menej hviezdičiek a prečo je odmena taká, aká je.
//
// Počas prijatej vlny sa zbiera (bez zásahu do pravidiel hry):
//   - každé hodnotenie: typ požiadavky, čas čakania (GuestServiceManager.OnRequestRated),
//   - požiadavky, ktoré čakali, lebo budova nemala voľný personál (hráč mal presunúť / najať zamestnanca),
//   - požiadavky, ktoré čakali vyše 5 s, hoci personál voľný bol (hráč ich priradil neskoro),
//   - nevybavené požiadavky na konci pobytu.
// Okno výsledku vlny (GuestWaveResultPopup) z toho ukáže najviac 3 zrozumiteľné dôvody (ExplainResult).
// Vytvorí sa automaticky v scéne s vlnami hostí, v scéne netreba nič nastavovať.
public class WaveReport : MonoBehaviour
{
    public const int MaxLines = 3;
    const float SampleInterval = 0.5f;
    const float FiveStarSeconds = 5f;   // rovnaká hranica ako hodnotenie hosťa (GuestServiceManager.CalculateStars)

    static readonly GuestNeedType[] Types = { GuestNeedType.Room, GuestNeedType.Food, GuestNeedType.Drink, GuestNeedType.Relax };

    class ServiceStats
    {
        public int rated;
        public int below5;
        public float waitSum;
        public readonly HashSet<GuestServiceManager.ServiceRequest> noStaff = new HashSet<GuestServiceManager.ServiceRequest>();
        public readonly HashSet<GuestServiceManager.ServiceRequest> slowAssign = new HashSet<GuestServiceManager.ServiceRequest>();
        public readonly HashSet<GuestServiceManager.ServiceRequest> assigned = new HashSet<GuestServiceManager.ServiceRequest>();
    }

    public static WaveReport Instance { get; private set; }

    readonly Dictionary<GuestNeedType, ServiceStats> stats = new Dictionary<GuestNeedType, ServiceStats>();
    GuestWaveManager waves;
    GuestServiceManager services;
    bool tracking;        // prijatá vlna, hostia sú ešte v rezorte
    bool hasData;         // vlna sa sledovala od rozhodnutia (po načítaní uloženej hry nemusí)
    bool accepted;
    int unservedAtEnd = -1;
    int lastUnserved;
    float nextSample;
    float nextSearch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindAnyObjectByType<GuestWaveManager>() == null) return;   // len herná scéna
        if (FindAnyObjectByType<WaveReport>() != null) return;
        new GameObject("WaveReport (NFR-10)").AddComponent<WaveReport>();
    }

    void Awake()
    {
        Instance = this;
        foreach (var type in Types) stats[type] = new ServiceStats();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (waves != null)
        {
            waves.WaveStarted -= OnWaveStarted;
            waves.WaveAccepted -= OnWaveAccepted;
            waves.WaveRejected -= OnWaveRejected;
            waves.GuestStayFinished -= OnStayFinished;
        }
        if (services != null) services.OnRequestRated -= OnRequestRated;
    }

    void Update()
    {
        if (Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 1f;
            Hook();
        }

        if (!tracking || services == null || Time.time < nextSample) return;
        nextSample = Time.time + SampleInterval;
        Sample();
    }

    void Hook()
    {
        // Unity "== null" spozná aj zničený objekt (vypnutý Domain Reload).
        if (waves == null)
        {
            waves = FindAnyObjectByType<GuestWaveManager>();
            if (waves != null)
            {
                waves.WaveStarted += OnWaveStarted;
                waves.WaveAccepted += OnWaveAccepted;
                waves.WaveRejected += OnWaveRejected;
                waves.GuestStayFinished += OnStayFinished;
            }
        }

        if (services == null)
        {
            services = FindAnyObjectByType<GuestServiceManager>();
            if (services != null) services.OnRequestRated += OnRequestRated;
        }
    }

    // ------------------------------------------------------------------ zber údajov

    void ResetStats()
    {
        foreach (var s in stats.Values)
        {
            s.rated = 0;
            s.below5 = 0;
            s.waitSum = 0f;
            s.noStaff.Clear();
            s.slowAssign.Clear();
            s.assigned.Clear();
        }
        unservedAtEnd = -1;
        lastUnserved = 0;
    }

    void OnWaveStarted()
    {
        ResetStats();
        tracking = false;
        hasData = false;
        accepted = false;
    }

    void OnWaveAccepted(IReadOnlyList<GameObject> guests)
    {
        ResetStats();
        accepted = true;
        tracking = true;
        hasData = true;
    }

    void OnWaveRejected(IReadOnlyList<GameObject> guests)
    {
        accepted = false;
        tracking = false;
        hasData = true;
    }

    void OnStayFinished(IReadOnlyList<GameObject> guests)
    {
        if (!tracking) return;
        Sample();
        tracking = false;
        // požiadavky sa môžu pri odchode hostí hneď mazať - vtedy platí posledné meranie
        int now = CountUnserved();
        unservedAtEnd = now > 0 ? now : lastUnserved;
    }

    void OnRequestRated(GuestServiceManager.ServiceRequest request, float responseTime)
    {
        if (!tracking || request == null || !stats.TryGetValue(request.Type, out var s)) return;
        s.rated++;
        s.assigned.Add(request);
        s.waitSum += responseTime;
        if (request.Stars < 5) s.below5++;
    }

    void Sample()
    {
        foreach (var request in services.ActiveRequests)
        {
            if (request == null || request.IsAssigned || !stats.TryGetValue(request.Type, out var s)) continue;
            if (!services.CanAssign(request)) s.noStaff.Add(request);
            else if (Time.time - request.CreatedAt > FiveStarSeconds) s.slowAssign.Add(request);
        }
        lastUnserved = CountUnserved();
    }

    int CountUnserved()
    {
        if (services == null) return 0;
        int n = services.PendingRequestCount;
        foreach (var request in services.ActiveRequests)
            if (request != null && !request.IsAssigned) n++;
        return n;
    }

    // ------------------------------------------------------------------ vysvetlenie

    // Najviac MaxLines dôvodov (každý na samostatnom riadku, s odrážkou). Texty sú v aktuálnom jazyku.
    public static string ExplainResult(WaveRewardManager rewards)
    {
        var lines = new List<string>();
        var report = Instance;

        bool rejected = report != null && report.hasData && !report.accepted;
        if (rejected)
        {
            lines.Add(UiText.T("why_rejected2", "Vlnu si odmietol – za odmietnutých hostí sa odmena nevypláca a odmietnutie stojí {0} mincí.",
                "You rejected the wave – rejected guests give no reward and rejecting costs {0} coins.", GuestWaveManager.RejectPenaltyCoins));
            return Join(lines);
        }

        if (rewards != null && rewards.RatingPenaltyApplied)
        {
            lines.Add(UiText.T("why_penalty", "Odmena je nižšia o 20 %, lebo viac ako polovica hodnotení bola pod 5 hviezdičiek ({0} z {1}).",
                "The reward is 20% lower because more than half of the ratings were below 5 stars ({0} of {1}).",
                rewards.RatingsBelowFiveAtWaveEnd, rewards.TotalRatingsAtWaveEnd));
        }

        if (report == null || !report.hasData)
        {
            // napr. po načítaní uloženej hry - podrobnosti vlny nie sú známe
            if (lines.Count == 0)
                lines.Add(UiText.T("why_unknown2", "Hviezdičky dáva hosť podľa toho, ako rýchlo ho obslúži voľný zamestnanec – do 5 sekúnd dostaneš 5 hviezdičiek. Presúvaj personál tam, kde je najviac požiadaviek.",
                    "Guests rate how fast a free employee serves them – within 5 seconds you get 5 stars. Move staff to where most requests are."));
            return Join(lines);
        }

        report.AddDetailLines(lines);
        return Join(lines);
    }

    void AddDetailLines(List<string> lines)
    {
        if (unservedAtEnd > 0 && lines.Count < MaxLines)
        {
            lines.Add(UiText.T("why_unserved", "Nevybavené požiadavky: {0} – hostia odišli bez obsluhy.",
                "Unserved requests: {0} – the guests left without being served.", unservedAtEnd));
        }

        // Najväčší nedostatok personálu (najviac požiadaviek čakalo na voľného zamestnanca).
        GuestNeedType shortType = GuestNeedType.Room;
        int shortCount = 0;
        int slowCount = 0;
        int rated = 0, below5 = 0;
        GuestNeedType slowestType = GuestNeedType.Room;
        float slowestAvg = 0f;
        foreach (var pair in stats)
        {
            var s = pair.Value;
            if (s.noStaff.Count > shortCount)
            {
                shortCount = s.noStaff.Count;
                shortType = pair.Key;
            }
            // neskoré priradenie = požiadavka čakala pri voľnom personáli, ale nakoniec bola priradená
            // (nevybavené požiadavky sú v samostatnom riadku)
            foreach (var request in s.slowAssign)
                if (s.assigned.Contains(request)) slowCount++;
            rated += s.rated;
            below5 += s.below5;
            if (s.below5 > 0 && s.rated > 0 && s.waitSum / s.rated > slowestAvg)
            {
                slowestAvg = s.waitSum / s.rated;
                slowestType = pair.Key;
            }
        }

        if (shortCount > 0 && lines.Count < MaxLines)
        {
            lines.Add(UiText.T("why_no_staff2", "Chýbal voľný personál ({0}) – požiadavky, ktoré čakali na voľného zamestnanca: {1}. Presuň sem zamestnancov z menej vyťažených budov alebo najmi ďalšieho.",
                "Not enough free staff ({0}) – requests that had to wait for a free employee: {1}. Move employees here from quieter buildings or hire another one.", ServiceName(shortType), shortCount));
        }

        if (slowCount > 0 && lines.Count < MaxLines)
        {
            lines.Add(UiText.T("why_slow_assign", "Neskoré priradenie – požiadavky, ktoré čakali dlhšie ako 5 sekúnd, hoci bol personál voľný: {0}. Priraďuj hneď – do 5 sekúnd dá hosť 5 hviezdičiek.",
                "Late assignment – requests that waited longer than 5 seconds although staff was free: {0}. Assign right away – within 5 seconds the guest gives 5 stars.", slowCount));
        }

        if (below5 > 0 && shortCount == 0 && slowCount == 0 && lines.Count < MaxLines)
        {
            lines.Add(UiText.T("why_slowest", "Najdlhšie sa čakalo na službu {0} – priemerne {1} sekúnd. Plných 5 hviezdičiek dá hosť len pri obsluhe do 5 sekúnd.",
                "The longest wait was for {0} – {1} seconds on average. Guests give the full 5 stars only when served within 5 seconds.", ServiceName(slowestType), Mathf.RoundToInt(slowestAvg)));
        }

        if (lines.Count == 0)
        {
            if (rated > 0)
                lines.Add(UiText.T("why_perfect", "Výborne! Všetky požiadavky si obslúžil rýchlo.",
                    "Great! You served every request quickly."));
            else
                lines.Add(UiText.T("why_no_requests", "Hostia počas pobytu nič nežiadali – odmena je len za ubytovanie.",
                    "The guests asked for nothing during their stay – the reward is for the rooms only."));
        }
    }

    // Názov služby podľa budovy, ktorá ju obsluhuje (Reštaurácia, Plážový bar, Bazén / Wellness, Hotel).
    public static string ServiceName(GuestNeedType type)
    {
        var labels = StaffRoster.BuildingsFor(type);
        var sb = new StringBuilder();
        foreach (var label in labels)
        {
            if (sb.Length > 0) sb.Append(" / ");
            sb.Append(StaffText.Building(label));
        }
        return sb.ToString();
    }

    static string Join(List<string> lines)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Count && i < MaxLines; i++)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append("• ").Append(lines[i]);
        }
        return sb.ToString();
    }
}
