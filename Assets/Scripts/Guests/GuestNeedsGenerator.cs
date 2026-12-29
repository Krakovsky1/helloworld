using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(GuestNeeds))]
public class GuestNeedsGenerator : MonoBehaviour
{
    // Požiadavky chodia o niečo pomalšie (predtým 20-60 s, VIP 10-25 s).
    [Header("Generation interval - normal guests")]
    [SerializeField] private float minIntervalSeconds = 30f;
    [SerializeField] private float maxIntervalSeconds = 75f;

    [Header("Generation interval - VIP guests")]
    [SerializeField] private float vipMinIntervalSeconds = 15f;
    [SerializeField] private float vipMaxIntervalSeconds = 35f;

    // Na konci pobytu už nové požiadavky nevznikajú - personál stihne dokončiť rozbehnuté
    // (obsluha trvá 15 s, takže 20 s pred koncom je posledná šanca na novú požiadavku).
    [Header("Koniec pobytu")]
    [SerializeField] private float noNewNeedsBeforeEndSeconds = 20f;

    [Header("VIP special needs")]
    [Range(0f, 1f)]
    [SerializeField] private float vipDoubleNeedChance = 0.6f;

    private GuestNeeds guestNeeds;
    private Coroutine generationRoutine;
    private float nextNeedAt = -1f;

    // FR-39: o koľko sekúnd príde ďalšia potreba (-1 = generátor nebeží).
    public float SecondsToNextNeed =>
        generationRoutine != null && nextNeedAt >= 0f
            ? Mathf.Max(0f, nextNeedAt - Time.time)
            : -1f;

    private readonly GuestNeedType[] availableNeeds =
    {
        GuestNeedType.Room,
        GuestNeedType.Drink,
        GuestNeedType.Food,
        GuestNeedType.Relax
    };

    private void Awake()
    {
        guestNeeds = GetComponent<GuestNeeds>();
    }

    // Volá sa až v momente, keď hosť po príchode z móla vojde do prvej budovy (SCRUM-102: do budovy
    // podľa vopred vybranej prvej požiadavky - PlanFirstNeed). Generátor sa nespúšťa pri vytvorení hosťa na móle.
    public void StartGenerating()
    {
        if (generationRoutine != null)
            return;

        GenerateRandomNeed();
        generationRoutine = StartCoroutine(GenerateNeedsOverTime());
    }

    // FR-39: pokračovanie po načítaní uloženej hry - bez okamžitej novej potreby,
    // prvá ďalšia príde o firstDelay sekúnd (ako pred uložením).
    public void ResumeGenerating(float firstDelay)
    {
        if (generationRoutine != null)
            return;

        if (guestNeeds == null)
            guestNeeds = GetComponent<GuestNeeds>();

        generationRoutine = StartCoroutine(GenerateNeedsOverTime(firstDelay));
    }

    public void StopGenerating()
    {
        pendingNeeds.Clear();

        if (generationRoutine == null)
            return;

        StopCoroutine(generationRoutine);
        generationRoutine = null;
        nextNeedAt = -1f;
    }

    private IEnumerator GenerateNeedsOverTime(float firstDelay = -1f)
    {
        while (true)
        {
            bool isVip = IsVipGuest();

            float min = isVip ? vipMinIntervalSeconds : minIntervalSeconds;
            float max = isVip ? vipMaxIntervalSeconds : maxIntervalSeconds;

            min = Mathf.Max(1f, min);
            max = Mathf.Max(min, max);

            float interval = firstDelay >= 0f
                ? firstDelay
                : Random.Range(min, max);

            firstDelay = -1f;
            nextNeedAt = Time.time + interval;

            yield return new WaitForSeconds(interval);
            GenerateRandomNeed();
        }
    }

    private bool IsVipGuest()
    {
        // Marker môže byť na tom istom objekte alebo na nadradenom objekte hosťa.
        return GetComponent<VipGuestMarker>() != null ||
               GetComponentInParent<VipGuestMarker>() != null;
    }

    // SCRUM-102: prvá požiadavka sa vyberie vopred (hosť podľa nej ide z móla do budovy),
    // ale do hry sa pridá až po príchode do budovy (StartGenerating) - až vtedy zaberie kapacitu.
    private List<GuestNeedType> plannedNeeds;

    public GuestNeedType? PlanFirstNeed()
    {
        if (guestNeeds == null)
            guestNeeds = GetComponent<GuestNeeds>();

        if (plannedNeeds == null)
            plannedNeeds = PickNeeds();

        return plannedNeeds.Count > 0 ? plannedNeeds[0] : (GuestNeedType?)null;
    }

    private void GenerateRandomNeed()
    {
        if (guestNeeds == null || availableNeeds.Length == 0)
        {
            plannedNeeds = null;
            return;
        }

        List<GuestNeedType> picked = plannedNeeds ?? PickNeeds();
        plannedNeeds = null;

        if (picked.Count > 1)
            Debug.Log($"VIP {gameObject.name} dostal súčasne potreby {string.Join(" + ", picked)}.");

        if (DeferUntilArrival)
        {
            // Hosť najprv dôjde do príslušnej budovy, požiadavka vznikne až tam (CommitPending).
            pendingNeeds.AddRange(picked);
            return;
        }

        foreach (GuestNeedType type in picked)
            guestNeeds.AddNeed(type);
    }

    // SCRUM-102: ďalšie požiadavky vzniknú až v budove, ktorá ich obsluhuje - kým k nej hosť nedôjde,
    // požiadavka nie je v zozname, nezaberá kapacitu a nepočíta sa čakanie ani spokojnosť.
    public bool DeferUntilArrival { get; set; }

    private readonly List<GuestNeedType> pendingNeeds = new List<GuestNeedType>();

    // Vybrané požiadavky, ku ktorým hosť ešte len ide.
    public IReadOnlyList<GuestNeedType> PendingNeeds => pendingNeeds;

    // Pridá odložené požiadavky, pre ktoré platí podmienka (napr. "obsluhuje ich budova, v ktorej hosť je").
    public int CommitPending(System.Predicate<GuestNeedType> match)
    {
        if (guestNeeds == null)
            guestNeeds = GetComponent<GuestNeeds>();

        // Hosť došiel tesne pred koncom pobytu - požiadavka by sa už nestihla vybaviť.
        if (StayEndingSoon())
        {
            pendingNeeds.Clear();
            return 0;
        }

        int added = 0;
        for (int i = 0; i < pendingNeeds.Count; i++)
        {
            if (match != null && !match(pendingNeeds[i])) continue;
            guestNeeds.AddNeed(pendingNeeds[i]);
            pendingNeeds.RemoveAt(i);
            i--;
            added++;
        }
        return added;
    }

    // Ktoré potreby hosť dostane (zatiaľ ich nepridáva).
    private List<GuestNeedType> PickNeeds()
    {
        var result = new List<GuestNeedType>();

        if (availableNeeds.Length == 0 || StayEndingSoon())
            return result;

        // VIP má častejšie viacero potrieb naraz.
        // Každá potreba sa pridá samostatne, takže GuestServiceManager
        // vytvorí samostatnú požiadavku pre každú službu.
        if (IsVipGuest() && Random.value < vipDoubleNeedChance &&
            CanBeServed(GuestNeedType.Food) && CanBeServed(GuestNeedType.Drink))
        {
            result.Add(GuestNeedType.Food);
            result.Add(GuestNeedType.Drink);
            return result;
        }

        // Len potreby, ktoré sa dajú splniť - napr. Relax až keď je postavený bazén alebo wellness.
        var possible = new List<GuestNeedType>();
        foreach (GuestNeedType type in availableNeeds)
            if (CanBeServed(type)) possible.Add(type);

        if (possible.Count > 0)
            result.Add(possible[Random.Range(0, possible.Count)]);
        return result;
    }

    static GuestStayTimer stayTimer;

    // Pobyt hostí končí o menej ako noNewNeedsBeforeEndSeconds -> nová požiadavka by sa už nestihla vybaviť.
    private bool StayEndingSoon()
    {
        if (stayTimer == null)
            stayTimer = FindAnyObjectByType<GuestStayTimer>(FindObjectsInactive.Include);
        if (stayTimer == null || !stayTimer.IsRunning || stayTimer.IsCooldown)
            return false;

        return stayTimer.RemainingTime <= noNewNeedsBeforeEndSeconds;
    }

    // Dá sa potreba splniť? Musí byť postavená aspoň jedna budova, ktorá ju obsluhuje
    // (Room -> Hotel, Food -> Reštaurácia, Drink -> Bar, Relax -> Bazén alebo Wellness).
    private static bool CanBeServed(GuestNeedType type)
    {
        StaffRoster roster = StaffRoster.Instance;
        if (roster == null)
            return true;   // bez personálu po budovách sa neobmedzuje (pôvodné správanie)

        if (type == GuestNeedType.Relax)
            return LiveRules.RelaxAvailable(
                roster.IsBuildingAvailable("Pool"),
                roster.IsBuildingAvailable("Wellness"));

        foreach (string building in StaffRoster.BuildingsFor(type))
            if (roster.IsBuildingAvailable(building))
                return true;

        return false;
    }

    private void OnDestroy()
    {
        StopGenerating();
    }
}
