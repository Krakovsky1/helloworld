using System;

// Pravidlá živej hry, bez Unity. Volajú ich spokojnosť, hviezdičky, výplata, peňaženka a personál.
// Školské váhy izieb a samostatný projekt Core tu nie sú. Testy idú proti týmto funkciám.
public static class LiveRules
{
    public const float SatisfactionFull = 1f;
    public const float SatisfactionWaiting = 0.6f;
    public const float SatisfactionBottleneck = 0.15f;

    public const int ReferenceWaveGuests = 30;
    public const float MinSpawnGapSeconds = 0.05f;

    // Splnená potreba je 100 %. Čakanie je 60 %. Úzke miesto bez priradeného človeka je 15 %.
    public static float NeedSatisfaction(bool completed, bool bottleneck, bool assigned)
    {
        if (completed)
            return SatisfactionFull;
        if (bottleneck && !assigned)
            return SatisfactionBottleneck;
        return SatisfactionWaiting;
    }

    public static float Average(int count, float sum)
    {
        if (count <= 0)
            return SatisfactionFull;
        return sum / count;
    }

    // Hranice času odpovede: 5 s päť hviezd, 10 štyri, 15 tri, 20 dve, inak jedna.
    public static int StarsFromResponseSeconds(float responseTime)
    {
        if (responseTime <= 5f) return 5;
        if (responseTime <= 10f) return 4;
        if (responseTime <= 15f) return 3;
        if (responseTime <= 20f) return 2;
        return 1;
    }

    // Bonus personálu je najlepšie hviezdy zamestnanca mínus jedna. Platba hviezdy nemení.
    public static int StarsWithStaff(float responseTime, int bestStaffStars)
    {
        int bonus = bestStaffStars > 0 ? bestStaffStars - 1 : 0;
        int stars = StarsFromResponseSeconds(responseTime) + bonus;
        if (stars < 1) return 1;
        if (stars > 5) return 5;
        return stars;
    }

    public static int StaffCapacity(int stars)
    {
        if (stars < 1) stars = 1;
        if (stars > 3) stars = 3;
        return stars >= 3 ? 2 : 1;
    }

    public static bool CanReserve(int freeSlots, int needed)
    {
        return needed > 0 && freeSlots >= needed;
    }

    public static int ScaleCoins(int amount, float satisfaction)
    {
        if (satisfaction < 0f) satisfaction = 0f;
        if (satisfaction > 1f) satisfaction = 1f;
        return (int)Math.Floor(amount * satisfaction);
    }

    public static bool RatingPenaltyApplies(int belowFive, int total)
    {
        return total > 0 && belowFive * 2 > total;
    }

    public static int ApplyPercentCut(int amount, bool penalty, float percent)
    {
        if (!penalty)
            return amount;
        float multiplier = 1f - percent / 100f;
        return (int)Math.Floor(amount * multiplier);
    }

    public static int ServiceCoins(int rooms, int relax, int food, int drinks)
    {
        return rooms * 8 + relax * 5 + food * 3 + drinks * 2;
    }

    public static bool TrySpend(int coins, int energy, int coinCost, int energyCost, out int nextCoins, out int nextEnergy)
    {
        if (coinCost < 0) coinCost = 0;
        if (energyCost < 0) energyCost = 0;
        if (coins < coinCost || energy < energyCost)
        {
            nextCoins = coins;
            nextEnergy = energy;
            return false;
        }

        nextCoins = coins - coinCost;
        nextEnergy = energy - energyCost;
        return true;
    }

    public static bool CanClaim(bool ready, bool claimed)
    {
        return ready && !claimed;
    }

    // Relax (bazén) sa ponúkne, len keď je postavený bazén alebo wellness.
    public static bool RelaxAvailable(bool poolBuilt, bool wellnessBuilt)
    {
        return poolBuilt || wellnessBuilt;
    }

    // Násobiteľ z karty ide do výplaty, len keď sú priania hotové. Inak ostane 1.
    public static float VipPayMultiplier(bool hasVip, bool wishesEarned, float cardMultiplier)
    {
        if (!hasVip || !wishesEarned)
            return 1f;
        return cardMultiplier < 1f ? 1f : cardMultiplier;
    }

    // NFR-23: 30 hostí nesmie vzniknúť v jednom snímku. Medzera medzi nimi drží spawn rozložený.
    public static float SpawnGap(float intervalSeconds)
    {
        return intervalSeconds < MinSpawnGapSeconds ? MinSpawnGapSeconds : intervalSeconds;
    }

    public static int SpawnFrames(int guests, float intervalSeconds, float frameSeconds)
    {
        if (guests <= 0)
            return 0;
        if (frameSeconds <= 0f)
            frameSeconds = 1f / 60f;
        float gap = SpawnGap(intervalSeconds);
        return (int)Math.Ceiling(guests * gap / frameSeconds);
    }
}
