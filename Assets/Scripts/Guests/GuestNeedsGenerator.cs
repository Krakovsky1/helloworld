using System.Collections;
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

    // Volá sa až v momente, keď je hosť ubytovaný.
    // Generátor sa nespúšťa automaticky pri vytvorení hosťa na móle.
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

    private void GenerateRandomNeed()
    {
        if (guestNeeds == null || availableNeeds.Length == 0)
            return;

        if (StayEndingSoon())
            return;

        // VIP má častejšie viacero potrieb naraz.
        // Každá potreba sa pridá samostatne, takže GuestServiceManager
        // vytvorí samostatnú požiadavku pre každú službu.
        if (IsVipGuest() && Random.value < vipDoubleNeedChance &&
            CanBeServed(GuestNeedType.Food) && CanBeServed(GuestNeedType.Drink))
        {
            guestNeeds.AddNeed(GuestNeedType.Food);
            guestNeeds.AddNeed(GuestNeedType.Drink);

            Debug.Log($"VIP {gameObject.name} dostal súčasne potreby Food + Drink.");
            return;
        }

        // Len potreby, ktoré sa dajú splniť - napr. Relax až keď je postavený bazén alebo wellness.
        var possible = new System.Collections.Generic.List<GuestNeedType>();
        foreach (GuestNeedType type in availableNeeds)
            if (CanBeServed(type)) possible.Add(type);

        if (possible.Count == 0)
            return;

        GuestNeedType selectedNeed = possible[Random.Range(0, possible.Count)];
        guestNeeds.AddNeed(selectedNeed);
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
