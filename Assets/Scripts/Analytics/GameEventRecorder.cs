using System.Collections.Generic;
using UnityEngine;

// FR-41: Napojenie záznamu udalostí (GameEventLog) na existujúce systémy hry.
// Počúva udalosti vĺn (GuestWaveManager), odmeny (WaveRewardManager) a VIP (VipInviteManager) -
// do ich kódu netreba nič dopĺňať. Stavby a vylepšenia zapisujú budovy priamo (GameEventLog.Upgrade...).
// Vytvorí sa automaticky v scéne s vlnami hostí, v scéne netreba nič nastavovať.
public class GameEventRecorder : MonoBehaviour
{
    // Posledná vlna, ktorej koniec už je v zázname (aby sa po načítaní uloženej hry nezapísal znova).
    const string LastWaveEndKey = "RRH.EventLog.LastWaveEnd";

    GuestWaveManager waves;
    WaveRewardManager rewards;
    VipInviteManager vips;
    GuestServiceManager services;
    float nextSearch;
    bool paused;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindAnyObjectByType<GuestWaveManager>() == null) return;   // len herná scéna
        if (FindAnyObjectByType<GameEventRecorder>() != null) return;
        new GameObject("GameEventRecorder (FR-41)").AddComponent<GameEventRecorder>();
    }

    void Start()
    {
        Hook();
        var res = ResortResources.Instance;
        GameEventLog.Record("session_start", Application.platform.ToString(), -1, 0, 0, 0,
            GameEventLog.Pairs("version", Application.version, "language", UiText.IsEnglish ? "en" : "sk",
                               "balance_coins", res != null ? res.Coins : 0, "balance_energy", res != null ? res.Energy : 0,
                               "balance_gems", res != null ? res.Gems : 0, "resort_value", res != null ? res.ResortValue : 0));
    }

    void Update()
    {
        if (waves != null) GameEventLog.CurrentWave = waves.WaveNumber;

        // Manažéri môžu vzniknúť až po štarte scény (napr. VipInviteManager) - hľadáme ich každú sekundu.
        if (Time.unscaledTime < nextSearch) return;
        nextSearch = Time.unscaledTime + 1f;
        Hook();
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
                waves.DepartureFinished += OnDepartureFinished;
                GameEventLog.CurrentWave = waves.WaveNumber;
            }
        }

        if (rewards == null)
        {
            rewards = FindAnyObjectByType<WaveRewardManager>();
            if (rewards != null) rewards.RewardsBecameReady += OnRewardsReady;
        }

        if (vips == null)
        {
            vips = VipInviteManager.Instance;
            if (vips != null)
            {
                vips.VipInvited += OnVipInvited;
                vips.VipVisitFinished += OnVipVisitFinished;
            }
        }

        if (services == null) services = FindAnyObjectByType<GuestServiceManager>();
    }

    void OnDestroy()
    {
        if (waves != null)
        {
            waves.WaveStarted -= OnWaveStarted;
            waves.WaveAccepted -= OnWaveAccepted;
            waves.WaveRejected -= OnWaveRejected;
            waves.DepartureFinished -= OnDepartureFinished;
        }
        if (rewards != null) rewards.RewardsBecameReady -= OnRewardsReady;
        if (vips != null)
        {
            vips.VipInvited -= OnVipInvited;
            vips.VipVisitFinished -= OnVipVisitFinished;
        }
    }

    // ------------------------------------------------------------------ vlny

    void OnWaveStarted()
    {
        int wave = waves.WaveNumber;
        GameEventLog.CurrentWave = wave;

        // Nová hra začína znova od vlny 1 - starší záznam konca vlny už neplatí.
        if (PlayerPrefs.GetInt(LastWaveEndKey, 0) >= wave)
        {
            PlayerPrefs.SetInt(LastWaveEndKey, wave - 1);
            PlayerPrefs.Save();
        }

        var res = ResortResources.Instance;
        int resortLevel = waves.GetResortLevel();
        GameEventLog.Record("wave_start", "wave", resortLevel, 0, 0, 0,
            GameEventLog.Pairs("resort_level", resortLevel, "vip", InvitedVipFor(wave),
                               "balance_coins", res != null ? res.Coins : 0, "balance_energy", res != null ? res.Energy : 0,
                               "balance_gems", res != null ? res.Gems : 0, "resort_value", res != null ? res.ResortValue : 0),
            wave);
    }

    void OnWaveAccepted(IReadOnlyList<GameObject> guests)
    {
        int wave = waves.WaveNumber;
        GameEventLog.Record("wave_accept", "accepted", -1, 0, 0, 0,
            GameEventLog.Pairs("guests", guests != null ? guests.Count : 0, "vip", InvitedVipFor(wave)), wave);
    }

    void OnWaveRejected(IReadOnlyList<GameObject> guests)
    {
        int wave = waves.WaveNumber;
        GameEventLog.Record("wave_reject", "rejected", -1, 0, 0, 0,
            GameEventLog.Pairs("guests", guests != null ? guests.Count : 0, "vip", InvitedVipFor(wave)), wave);
    }

    // Koniec odmietnutej vlny: hostia odplávali (odmena sa za odmietnutú vlnu nepripravuje).
    void OnDepartureFinished()
    {
        if (waves == null || waves.IsWaveAccepted) return;   // prijatú vlnu zapíše OnRewardsReady
        int wave = waves.WaveNumber;
        if (!MarkWaveEnded(wave)) return;
        GameEventLog.Record("wave_end", "rejected", -1, 0, 0, 0, GameEventLog.Pairs("guests", waves.CurrentWaveGuests.Count), wave);
    }

    // Po načítaní uloženej hry s nevyzdvihnutou odmenou sa udalosť vyvolá znova - nezapisujeme dvakrát.
    static bool MarkWaveEnded(int wave)
    {
        if (PlayerPrefs.GetInt(LastWaveEndKey, 0) >= wave) return false;
        PlayerPrefs.SetInt(LastWaveEndKey, wave);
        PlayerPrefs.Save();
        return true;
    }

    // Koniec prijatej vlny: hostia odplávali a odmena je pripravená.
    void OnRewardsReady()
    {
        int wave = waves != null ? waves.WaveNumber : GameEventLog.CurrentWave;
        if (!MarkWaveEnded(wave)) return;

        bool accepted = waves != null && waves.IsWaveAccepted;
        string detail = GameEventLog.Pairs(
            "served_room", rewards.RoomCount, "served_food", rewards.FoodCount,
            "served_drink", rewards.DrinkCount, "served_relax", rewards.RelaxCount,
            "ratings", accepted ? rewards.TotalRatingsAtWaveEnd : 0,
            "ratings_below_5", accepted ? rewards.RatingsBelowFiveAtWaveEnd : 0,
            "avg_rating", accepted ? AverageRating() : 0f,
            "penalty", rewards.RatingPenaltyApplied,
            "resort_value", rewards.TotalResortValue,
            "vip", rewards.HasVipGuest, "vip_bonus_coins", rewards.VipBonusCoins);

        GameEventLog.Record("wave_end", accepted ? "accepted" : "rejected", -1,
                            rewards.TotalCoins, rewards.TotalEnergy, 0, detail, wave);
    }

    float AverageRating()
    {
        if (services == null) return 0f;
        int count = 0, sum = 0;
        for (int stars = 1; stars <= 5; stars++)
        {
            int n = services.GetRatingCount(stars);
            count += n;
            sum += n * stars;
        }
        return count > 0 ? (float)sum / count : 0f;
    }

    string InvitedVipFor(int wave)
    {
        if (vips == null || vips.InvitedVip == null || vips.InvitedForWave != wave) return "";
        return vips.InvitedVip.id;
    }

    // ------------------------------------------------------------------ VIP

    void OnVipInvited(VipPersonality vip)
    {
        if (vip == null) return;
        GameEventLog.Record("vip_invite", vip.id, -1, vip.inviteCost, 0, 0,
            GameEventLog.Pairs("name", vip.displayName, "rarity", vip.rarity, "for_wave", vips.InvitedForWave,
                               "reward_multiplier", vip.rewardMultiplier));
    }

    void OnVipVisitFinished(VipPersonality vip)
    {
        if (vip == null) return;
        GameEventLog.Record("vip_visit_end", vip.id, -1, 0, 0, 0, GameEventLog.Pairs("name", vip.displayName));
    }

    // ------------------------------------------------------------------ relácia

    // Na mobile = hráč odišiel z hry / vrátil sa. V editore sa to volá pri každom kliknutí mimo okna hry,
    // preto sa tam nezapisuje.
    void OnApplicationPause(bool pause)
    {
        if (Application.isEditor) return;
        if (pause == paused) return;
        paused = pause;
        GameEventLog.Record(pause ? "session_pause" : "session_resume");
    }

    void OnApplicationQuit()
    {
        GameEventLog.Record("session_end", "", -1, 0, 0, 0,
            GameEventLog.Pairs("play_minutes", GameEventLog.PlaySeconds / 60f));
    }
}
