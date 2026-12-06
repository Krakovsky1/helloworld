using System;
using UnityEngine;

// FR-29: Pravidlá stavby na čas a ceny v drahokamoch (všetko na jednom mieste, ľahko sa ladí).
//
// Čas stavby podľa úrovne, na ktorú sa budova stavia:
//   Level 0 -> 1 (nová budova) ... 1 min
//   Level 1 -> 2 ................. 2 min
//   Level 2 -> 3 ................. 10 min
//   Level 3 -> 4 a každá ďalšia .. 30 min
public static class BuildTimers
{
    // Index = cieľová úroveň (1 = postavenie novej budovy). Posledná hodnota platí pre všetky vyššie úrovne.
    static readonly int[] DurationByTargetLevel = { 0, 60, 2 * 60, 10 * 60, 30 * 60 };

    // Urýchlenie: 1 drahokam za každých začatých 5 minút zostávajúceho času (najmenej 1).
    //   1 min -> 1, 2 min -> 1, 10 min -> 2, 30 min -> 6
    public const int SecondsPerSpeedUpGem = 5 * 60;

    // Platba drahokamami namiesto mincí aj energie (pri drahokamoch sa energia neplatí):
    //   drahokamy = mince / 8 + energia / 2, zaokrúhlené nahor, najmenej 1.
    //   napr. 30 mincí + 4 energie = 6, 80 mincí + 10 energie = 15, 130 mincí + 16 energie = 25
    public const int CoinsPerGem = 8;
    public const int EnergyPerGem = 2;

    // Ako dlho trvá stavba na úroveň targetLevel (1 = nová budova).
    public static int DurationSeconds(int targetLevel)
    {
        if (targetLevel < 1) return 0;
        int index = Mathf.Min(targetLevel, DurationByTargetLevel.Length - 1);
        return DurationByTargetLevel[index];
    }

    // Koľko drahokamov stojí okamžité dokončenie pri zostávajúcom čase.
    public static int SpeedUpGemCost(double remainingSeconds)
    {
        if (remainingSeconds <= 0.0) return 0;
        return Math.Max(1, (int)Math.Ceiling(remainingSeconds / SecondsPerSpeedUpGem));
    }

    // Cena v drahokamoch namiesto mincí a energie.
    public static int GemPrice(int coinCost, int energyCost)
    {
        double gems = Math.Max(0, coinCost) / (double)CoinsPerGem + Math.Max(0, energyCost) / (double)EnergyPerGem;
        if (gems <= 0.0) return 0;
        return Math.Max(1, (int)Math.Ceiling(gems - 1e-9));
    }

    // "1 min", "8 min", "1 h", "1 h 30 min", "45 s"
    public static string FormatDuration(double seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
        if (total < 60) return total + " s";
        int hours = total / 3600;
        int minutes = (total % 3600 + 59) / 60;
        if (minutes == 60) { hours++; minutes = 0; }
        if (hours == 0) return minutes + " min";
        return minutes == 0 ? hours + " h" : hours + " h " + minutes + " min";
    }

    // Odpočet: "0:45", "7:59", "1:00:00"
    public static string FormatCountdown(double seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
        int hours = total / 3600;
        int minutes = total % 3600 / 60;
        int secs = total % 60;
        return hours > 0
            ? hours + ":" + minutes.ToString("00") + ":" + secs.ToString("00")
            : minutes + ":" + secs.ToString("00");
    }
}

// Jedna prebiehajúca stavba (postavenie alebo vylepšenie budovy).
// Keď je čas servera známy, koniec je v UTC unix sekundách. Zmena času v PC ho neovplyvní.
// NFR-15: kým server neodpovie, odpočet beží podľa monotónnych hodín hry, aby šla stavba aj bez internetu.
public class Construction
{
    public readonly int targetLevel;        // úroveň po dokončení (1 = nová budova)
    public readonly double duration;        // s
    double endUnix = double.NaN;
    double localEndRealtime = double.NaN;   // NFR-15: odpočet bez internetu, monotónne hodiny

    // FR-23: čo hráč za stavbu zaplatil - pri zrušení stavby sa mu to vráti.
    public int paidCoins;
    public int paidEnergy;
    public int paidGems;

    public Construction WithPayment(int coins, int energy, int gems)
    {
        paidCoins = Math.Max(0, coins);
        paidEnergy = Math.Max(0, energy);
        paidGems = Math.Max(0, gems);
        return this;
    }

    // FR-23: vráti hráčovi zaplatené zdroje (volá sa pri zrušení stavby).
    // Energia sa vráti najviac po maximum energie (ResortResources.AddEnergy).
    public void Refund()
    {
        var res = ResortResources.Instance;
        if (res == null) return;
        if (paidCoins > 0) res.AddCoins(paidCoins);
        if (paidEnergy > 0) res.AddEnergy(paidEnergy);
        if (paidGems > 0) res.AddGems(paidGems);
    }

    public Construction(int targetLevel, double duration)
    {
        this.targetLevel = targetLevel;
        this.duration = Math.Max(0.0, duration);
        ServerClock.EnsureExists();
        TryStart();
    }

    // FR-39: obnova z uloženej hry. endUnix < 0 = odpočet ešte nezačal (čakal na čas servera).
    public Construction(int targetLevel, double duration, double savedEndUnix)
    {
        this.targetLevel = targetLevel;
        this.duration = Math.Max(0.0, duration);
        if (savedEndUnix >= 0.0) endUnix = savedEndUnix;
        ServerClock.EnsureExists();
        TryStart();
    }

    // Koniec stavby (čas servera, UTC unix s) na uloženie; -1 = odpočet ešte nezačal.
    public double EndUnixForSave
    {
        get
        {
            TryStart();
            return double.IsNaN(endUnix) ? -1.0 : endUnix;
        }
    }

    void TryStart()
    {
        if (!double.IsNaN(endUnix))
            return;

        if (ServerClock.IsSynced)
        {
            double remaining = double.IsNaN(localEndRealtime)
                ? duration
                : Math.Max(0.0, localEndRealtime - Time.realtimeSinceStartupAsDouble);
            endUnix = ServerClock.NowUnix + remaining;
            localEndRealtime = double.NaN;
            return;
        }

        // NFR-15: bez času zo servera stavba nestojí. Hodiny PC sa nepoužívajú,
        // len monotónny čas hry, takže posun systémových hodín stavbu nepreskočí.
        if (double.IsNaN(localEndRealtime))
            localEndRealtime = Time.realtimeSinceStartupAsDouble + duration;
    }

    public bool RunningOffline => double.IsNaN(endUnix) && !double.IsNaN(localEndRealtime);

    // Čaká sa na čas zo servera len vtedy, keď ešte nebeží ani lokálny odpočet.
    public bool WaitingForServer
    {
        get
        {
            if (duration <= 0.0) return false;
            TryStart();
            return double.IsNaN(endUnix) && double.IsNaN(localEndRealtime);
        }
    }

    public double Remaining
    {
        get
        {
            if (duration <= 0.0) return 0.0;
            TryStart();
            if (!double.IsNaN(endUnix))
                return ServerClock.IsSynced ? Math.Max(0.0, endUnix - ServerClock.NowUnix) : duration;
            if (!double.IsNaN(localEndRealtime))
                return Math.Max(0.0, localEndRealtime - Time.realtimeSinceStartupAsDouble);
            return duration;
        }
    }

    public bool IsDone => !WaitingForServer && Remaining <= 0.0;

    // 0..1
    public float Progress => duration <= 0.0 ? 1f : Mathf.Clamp01(1f - (float)(Remaining / duration));

    public int SpeedUpCost => BuildTimers.SpeedUpGemCost(Remaining);

    // Čas konca v Bratislave (na zobrazenie), alebo null ak ešte nebeží.
    public DateTime? EndBratislava
    {
        get
        {
            TryStart();
            if (double.IsNaN(endUnix)) return null;
            return ServerClock.ToBratislava(endUnix);
        }
    }
}
