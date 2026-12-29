using System;
using System.Collections.Generic;
using UnityEngine;

// FR-10: spokojnosť jedného hosťa a priemer celej vlny.
// Hosť bez potreby je spokojný. Splnená potreba drží spokojnosť,
// čakanie ju zníži a čakanie na službe, ktorá je úzke miesto, ju zníži výrazne.
public static class GuestSatisfaction
{
    public const float NoNeeds = LiveRules.SatisfactionFull;
    public const float CompletedNeed = LiveRules.SatisfactionFull;
    public const float WaitingNeed = LiveRules.SatisfactionWaiting;
    public const float BottleneckNeed = LiveRules.SatisfactionBottleneck;

    public static float ForGuest(GuestNeeds needs, Func<GuestNeedType, bool> isBottleneck)
    {
        if (needs == null || needs.Needs.Count == 0)
            return NoNeeds;

        // Kým sa hráč o vlne rozhoduje, hostia nečakajú - spokojnosť sa počíta až od prijatia vlny.
        if (!ServingActive())
            return NoNeeds;

        float sum = 0f;
        int count = 0;
        foreach (GuestNeed need in needs.Needs)
        {
            count++;
            bool struggling = isBottleneck != null && isBottleneck(need.Type);
            sum += LiveRules.NeedSatisfaction(need.IsCompleted, struggling, NeedIsAssigned(need));
        }

        return count == 0 ? NoNeeds : sum / count;
    }

    public static float Average(IReadOnlyList<GameObject> guests, Func<GuestNeedType, bool> isBottleneck)
    {
        if (guests == null || guests.Count == 0)
            return NoNeeds;

        float sum = 0f;
        int count = 0;
        for (int i = 0; i < guests.Count; i++)
        {
            GameObject guest = guests[i];
            if (guest == null)
                continue;

            sum += ForGuest(guest.GetComponent<GuestNeeds>(), isBottleneck);
            count++;
        }

        return count == 0 ? NoNeeds : sum / count;
    }

    // Rovnaký stav ako varovanie pri budove. Bublina aj 15 % idú z neho.
    public static bool ServiceIsStruggling(BottleneckService service)
    {
        BottleneckMonitor monitor = BottleneckMonitor.Instance;
        return monitor != null && monitor.GetState(service) == BottleneckState.Bottleneck;
    }

    static bool NeedIsAssigned(GuestNeed need)
    {
        if (cacheFrame != Time.frameCount)
        {
            cacheFrame = Time.frameCount;
            cachedServices = UnityEngine.Object.FindAnyObjectByType<GuestServiceManager>();
        }

        return cachedServices != null && cachedServices.IsNeedAssigned(need);
    }

    static int cacheFrame = -1;
    static GuestServiceManager cachedServices;

    static bool ServingActive()
    {
        if (cacheFrame != Time.frameCount)
        {
            cacheFrame = Time.frameCount;
            cachedServices = UnityEngine.Object.FindAnyObjectByType<GuestServiceManager>();
        }

        return cachedServices == null || cachedServices.ServingActive;
    }

    public static bool TryMap(GuestNeedType type, out BottleneckService service)
    {
        switch (type)
        {
            case GuestNeedType.Room:
                service = BottleneckService.Rooms;
                return true;
            case GuestNeedType.Drink:
                service = BottleneckService.Drinks;
                return true;
            case GuestNeedType.Food:
                service = BottleneckService.Food;
                return true;
            case GuestNeedType.Relax:
                service = BottleneckService.Relax;
                return true;
            default:
                service = default;
                return false;
        }
    }
}
