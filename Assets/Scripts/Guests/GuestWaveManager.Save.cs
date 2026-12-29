using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class GuestWaveManager
{
    readonly List<KeyValuePair<GuestNeed, NeedSave>> pendingAssignments =
        new List<KeyValuePair<GuestNeed, NeedSave>>();

    public void CaptureSave(WaveSave save)
    {
        save.waveNumber = WaveNumber;

        bool hasWave = WaveRunning || currentWaveGuests.Count > 0 || WaveDecisionMade;
        save.active = hasWave;

        if (!hasWave) return;

        save.guestCount = !WaveSpawningComplete && currentWaveBoat != null
            ? Mathf.Max(currentWaveBoat.guestCount, ExpectedGuests)
            : ExpectedGuests;

        save.boatIndex = currentWaveBoat != null && boats != null
            ? Mathf.Max(0, Array.IndexOf(boats, currentWaveBoat))
            : 0;

        save.decisionMade = WaveDecisionMade;
        save.accepted = IsWaveAccepted;
        save.departureDone = departureAnimationComplete;

        save.guests.Clear();

        if (departureAnimationComplete) return;

        if (guestServiceManager == null)
            guestServiceManager = FindAnyObjectByType<GuestServiceManager>();

        foreach (var guest in currentWaveGuests)
        {
            if (guest == null) continue;

            var gs = new GuestSave
            {
                modelIndex = ModelIndexOf(guest)
            };

            // Uloženie identity VIP hosťa.
            var vipMarker = guest.GetComponent<VipGuestMarker>();
            if (vipMarker != null && vipMarker.Personality != null)
                gs.vipId = vipMarker.Personality.id;

            var generator = guest.GetComponent<GuestNeedsGenerator>();
            if (generator != null)
                gs.nextNeedIn = generator.SecondsToNextNeed;

            var needs = guest.GetComponent<GuestNeeds>();

            if (needs != null)
            {
                foreach (var need in needs.Needs)
                {
                    var ns = new NeedSave
                    {
                        type = (int)need.Type,
                        completed = need.IsCompleted,
                        age = Mathf.Max(0f, Time.time - need.CreatedAt)
                    };

                    if (!need.IsCompleted &&
                        guestServiceManager != null &&
                        guestServiceManager.TryGetAssignment(
                            need,
                            out int stars,
                            out float remaining,
                            out int employeeId))
                    {
                        ns.assigned = true;
                        ns.stars = stars;
                        ns.serviceRemaining = remaining;
                        ns.employeeId = employeeId;
                    }

                    gs.needs.Add(ns);
                }
            }

            save.guests.Add(gs);
        }
    }

    int ModelIndexOf(GameObject guest)
    {
        if (guestModels == null) return 0;

        for (int i = 0; i < guestModels.Length; i++)
        {
            var gm = guestModels[i];

            if (gm != null &&
                gm.model != null &&
                guest.name == "Guest_" + gm.model.name)
                return i;
        }

        return 0;
    }

    public void ApplyRestoredAssignments()
    {
        if (guestServiceManager == null)
            guestServiceManager = FindAnyObjectByType<GuestServiceManager>();

        if (guestServiceManager == null)
        {
            pendingAssignments.Clear();
            return;
        }

        int restored = 0;

        foreach (var pair in pendingAssignments)
        {
            if (pair.Key == null || pair.Key.IsCompleted) continue;

            if (guestServiceManager.RestoreAssignment(
                pair.Key,
                pair.Value.stars,
                pair.Value.serviceRemaining,
                pair.Value.employeeId))
            {
                restored++;
            }
        }

        if (pendingAssignments.Count > 0)
        {
            Debug.Log(
                "FR-39 | Obnovená obsluha: " +
                restored + "/" + pendingAssignments.Count +
                " zamestnancov pri práci.");
        }

        pendingAssignments.Clear();
    }

    public void RestoreWaveNumber(int waveNumber)
    {
        WaveNumber = Mathf.Max(0, waveNumber);
    }

    public void LockStartButton()
    {
        FindStartButton();

        if (startButton != null)
            startButton.interactable = false;
    }

    public void UnlockStartButtonIfIdle()
    {
        FindStartButton();

        if (startButton != null &&
            !WaveRunning &&
            currentWaveGuests.Count == 0 &&
            !WaveDecisionMade)
        {
            startButton.interactable = true;
        }
    }

    void FindStartButton()
    {
        if (startButton != null) return;

        var swb = FindAnyObjectByType<StartWaveButton>();

        if (swb != null)
            startButton = swb.GetComponent<Button>();
    }

    public bool RestoreGuestsInHotel(
        int guestCount,
        int boatIndex,
        List<GuestSave> savedGuests = null)
    {
        pendingAssignments.Clear();

        if (WaveRunning || currentWaveGuests.Count > 0)
            return false;

        if (boats == null || boats.Length == 0)
            return false;

        bool hasSaved = savedGuests != null && savedGuests.Count > 0;

        // Bez uložených hostí potrebujeme bežné modely.
        if (!hasSaved && (guestModels == null || guestModels.Length == 0))
            return false;

        currentWaveBoat = boats[Mathf.Clamp(boatIndex, 0, boats.Length - 1)];

        if (guestCount <= 0)
            guestCount = currentWaveBoat.guestCount;

        ExpectedGuests = 0;
        ArrivedGuests = 0;
        WaveSpawningComplete = false;
        IsWaveReadyForDecision = false;
        WaveDecisionMade = false;
        IsWaveAccepted = false;
        departureAnimationComplete = false;
        waveCooldownComplete = false;

        LockStartButton();

        if (upgrades == null)
            upgrades = FindAnyObjectByType<BuildingUpgradeManager>();

        var hotel = upgrades != null
            ? upgrades.GetBuilding(hotelLabel)
            : null;

        Vector3 inside = hotel != null
            ? hotel.transform.TransformPoint(hotelDoorLocal)
            : (dock != null ? dock.position : Vector3.zero);

        int count = hasSaved ? savedGuests.Count : guestCount;

        VipCatalog vipCatalog = VipCatalog.Load();

        for (int i = 0; i < count; i++)
        {
            var saved = hasSaved ? savedGuests[i] : null;

            GuestModel gm = null;
            VipPersonality vipPersonality = null;

            // Najprv skúsime obnoviť VIP identitu podľa ID.
            if (saved != null &&
                !string.IsNullOrEmpty(saved.vipId) &&
                vipCatalog != null)
            {
                vipPersonality = vipCatalog.Find(saved.vipId);

                if (vipPersonality != null && vipPersonality.model != null)
                {
                    gm = new GuestModel
                    {
                        model = vipPersonality.model,
                        rig = vipPersonality.rig
                    };
                }
                else
                {
                    Debug.LogWarning(
                        "FR-39 | VIP hosťa sa nepodarilo nájsť: " +
                        saved.vipId +
                        ". Skúšam obnoviť bežný model.");
                }
            }

            // Bežný hosť alebo záložná obnova starého uloženia.
            if (gm == null)
            {
                if (guestModels == null || guestModels.Length == 0)
                    continue;

                int modelIndex = saved != null
                    ? Mathf.Clamp(saved.modelIndex, 0, guestModels.Length - 1)
                    : UnityEngine.Random.Range(0, guestModels.Length);

                gm = guestModels[modelIndex];

                if (gm == null || gm.model == null)
                    continue;
            }

            var guest = BuildGuest(gm);

            // VIP marker musí byť nastavený pred aktiváciou hosťa.
            if (vipPersonality != null)
            {
                var marker = guest.GetComponent<VipGuestMarker>();

                if (marker == null)
                    marker = guest.AddComponent<VipGuestMarker>();

                marker.Initialize(vipPersonality);
                guest.name = "VIP_" + vipPersonality.displayName;
            }

            guest.transform.position = inside;
            guest.SetActive(true);
            HideGuest(guest);

            var anim = guest.GetComponent<CharacterAnimator>();

            if (anim != null)
                anim.state = CharState.Idle;

            var generator = guest.GetComponent<GuestNeedsGenerator>();

            if (saved != null)
            {
                var needs = guest.GetComponent<GuestNeeds>();

                if (needs != null && saved.needs != null)
                {
                    foreach (var ns in saved.needs)
                    {
                        var need = needs.RestoreNeed(
                            (GuestNeedType)ns.type,
                            ns.completed,
                            Time.time - Mathf.Max(0f, ns.age));

                        if (ns.assigned && !ns.completed)
                        {
                            pendingAssignments.Add(
                                new KeyValuePair<GuestNeed, NeedSave>(need, ns));
                        }
                    }
                }

                if (generator != null)
                {
                    if (saved.nextNeedIn >= 0f)
                        generator.ResumeGenerating(saved.nextNeedIn);
                    else if (saved.needs == null || saved.needs.Count == 0)
                        generator.StartGenerating();
                }
            }
            else if (generator != null)
            {
                generator.StartGenerating();
            }

            // SCRUM-102: hosť sa objaví v budove svojej požiadavky (inak v hoteli) a ďalej chodí medzi budovami.
            PlaceRestoredGuest(guest);

            currentWaveGuests.Add(guest);
            ExpectedGuests++;
            ArrivedGuests++;
        }

        WaveSpawningComplete = true;

        Debug.Log(
            "FR-39 | Obnovená vlna " +
            WaveNumber + ": " +
            ExpectedGuests + " hostí je v rezorte.");

        CheckWaveReady();

        return ExpectedGuests > 0;
    }

    public void RestoreCooldownOnly(bool accepted)
    {
        WaveDecisionMade = true;
        IsWaveAccepted = accepted;
        departureAnimationComplete = true;
        waveCooldownComplete = false;

        LockStartButton();
    }
}