using UnityEngine;

// Počas vlny (od START WAVE, kým hostia neodplávajú) sa nedá najímať personál ani začať stavať / vylepšovať budovu.
// Cooldown po odchode hostí už vlnou nie je - vtedy sa stavať aj najímať dá.
public partial class GuestWaveManager
{
    // Vlna prebieha: loď s hosťami, rozhodovanie, pobyt aj odchod hostí.
    public bool IsWaveInProgress =>
        WaveRunning || (currentWaveGuests.Count > 0 && !departureAnimationComplete);

    static GuestWaveManager cachedForLock;

    /// <summary>Prebieha práve vlna? (statický prístup pre budovy a personál)</summary>
    public static bool AnyWaveInProgress
    {
        get
        {
            // Unity "== null" spozná aj zničený objekt (vypnutý Domain Reload).
            if (cachedForLock == null) cachedForLock = FindAnyObjectByType<GuestWaveManager>();
            return cachedForLock != null && cachedForLock.IsWaveInProgress;
        }
    }

    /// <summary>Dôvod, prečo sa teraz nedá stavať (null = dá sa).</summary>
    public static string BuildLockReason()
    {
        return AnyWaveInProgress
            ? StaffText.T("wave_lock_build", "Počas vlny sa nedá stavať – počkaj, kým hostia odplávajú.",
                          "You can't build during a wave – wait until the guests leave.")
            : null;
    }

    /// <summary>Dôvod, prečo sa teraz nedá najímať personál (null = dá sa).</summary>
    public static string HireLockReason()
    {
        return AnyWaveInProgress
            ? StaffText.T("wave_lock_hire", "Počas vlny sa nedá najímať personál – počkaj, kým hostia odplávajú.",
                          "You can't hire staff during a wave – wait until the guests leave.")
            : null;
    }
}
