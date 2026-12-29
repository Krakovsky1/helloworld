using UnityEngine;

// SCRUM-102: kde sa hosť práve nachádza (v ktorej budove) - pridá ho GuestWaveManager každému hosťovi.
// Hosť ide do budovy podľa svojej najstaršej nesplnenej požiadavky (Izba -> Hotel, Jedlo -> Reštaurácia,
// Nápoj -> Bar, Relax -> Bazén / Wellness) a ostane v nej, kým nedostane požiadavku pre inú budovu.
public class GuestVisit : MonoBehaviour
{
    // Budova, v ktorej hosť je (Hotel, Restaurant, Bar, Pool, Wellness); null = ešte nikde nebol.
    public string Building { get; internal set; }

    // Hosť je vnútri budovy (neviditeľný).
    public bool Inside { get; internal set; }

    // Hosť stojí pred budovou a čaká na voľného zamestnanca (viditeľný).
    public bool Waiting { get; internal set; }

    // Hosť práve prechádza medzi budovami.
    public bool Moving { get; internal set; }

    // Budova, ku ktorej hosť práve ide (null = nikam).
    public string Heading { get; internal set; }

    // Hosť odchádza na loď - rozbehnutý presun sa preruší.
    public bool Leaving { get; internal set; }

    // Miesto v rade pred budovou a odkedy hosť na zamestnanca čaká (-1 = nečaká).
    internal int WaitSlot;
    internal float WaitSince = -1f;

    // Kedy sa môže znova skúsiť presun, ak sa cesta nenašla.
    internal float RetryAt;

    // Posun do strany a rýchlosť chôdze (aby hostia nešli presne v jednej stope).
    internal float SideOffset;
    internal float Speed = 1f;
}
