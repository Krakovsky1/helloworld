using System.Collections.Generic;
using UnityEngine;

// NFR-10: Krátke a zrozumiteľné dôvody problémov, ktoré vidí hráč.
// Napr. prečo požiadavka hosťa čaká (nikto voľný ju neprevezme):
//   "Bazén nie je postavený", "Reštaurácia: bez personálu", "Plážový bar: personál obsadený", "VIP: treba 2 voľných".
// Hráč to vyrieši presunom / najatím zamestnanca (tlačidlo PERSONÁL pri požiadavke).
// Texty: najprv tabuľka GameTexts, inak slovenčina / angličtina z kódu (UiText).
public static class ProblemText
{
    const float CacheSeconds = 0.5f;

    struct Cached
    {
        public float time;
        public int revision;
        public string text;
    }

    // Dôvod sa počíta najviac 2x za sekundu (riadky požiadaviek sa prekresľujú každý snímok).
    static readonly Dictionary<int, Cached> cache = new Dictionary<int, Cached>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cache.Clear(); }

    /// <summary>Prečo sa požiadavka teraz nedá priradiť (null = dá sa, alebo dôvod nie je známy).</summary>
    public static string WhyCannotAssign(GuestServiceManager.ServiceRequest request)
    {
        if (request == null || request.IsAssigned) return null;

        int key = (int)request.Type * 10 + Mathf.Clamp(request.StaffRequired, 0, 9);
        if (cache.TryGetValue(key, out var hit) && Time.unscaledTime - hit.time < CacheSeconds && hit.revision == GameText.Revision)
            return hit.text;

        string text = Compute(request.Type, request.StaffRequired);
        cache[key] = new Cached { time = Time.unscaledTime, revision = GameText.Revision, text = text };
        return text;
    }

    static string Compute(GuestNeedType type, int staffRequired)
    {
        var roster = StaffRoster.Instance;
        if (roster == null) return null;

        string service = WaveReport.ServiceName(type);
        var employees = roster.EmployeesFor(type);   // zamestnanci budov, ktoré službu poskytujú
        if (employees.Count == 0)
        {
            foreach (var label in StaffRoster.BuildingsFor(type))
                if (roster.IsBuildingAvailable(label))
                    return UiText.T("assign_why_no_staff", "{0}: bez personálu", "{0}: no staff", service);
            return UiText.T("assign_why_not_built", "{0} nie je postavený", "{0} not built", service);
        }

        int free = roster.FreeSlotsFor(type);
        if (free <= 0)
            return UiText.T("assign_why_busy", "{0}: personál obsadený", "{0}: staff busy", service);
        if (free < staffRequired)
            return UiText.T("assign_why_vip", "VIP hosť potrebuje {0} voľných zamestnancov", "VIP guest needs {0} free employees", staffRequired);
        return null;
    }
}
