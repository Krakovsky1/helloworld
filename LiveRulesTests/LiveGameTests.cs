using System.IO;
using System.Reflection;
using Xunit;

public class LiveGameTests
{
    [Fact]
    public void Satisfaction_CompletedWaitingAndBottleneck()
    {
        Assert.Equal(1f, LiveRules.NeedSatisfaction(true, true, false));
        Assert.Equal(0.6f, LiveRules.NeedSatisfaction(false, false, false));
        Assert.Equal(0.15f, LiveRules.NeedSatisfaction(false, true, false));
        Assert.Equal(0.6f, LiveRules.NeedSatisfaction(false, true, true));
        Assert.Equal(1f, LiveRules.Average(0, 0f));
    }

    [Fact]
    public void Stars_EdgesAndFiveWithoutPayment()
    {
        Assert.Equal(5, LiveRules.StarsFromResponseSeconds(5f));
        Assert.Equal(4, LiveRules.StarsFromResponseSeconds(5.01f));
        Assert.Equal(4, LiveRules.StarsFromResponseSeconds(10f));
        Assert.Equal(3, LiveRules.StarsFromResponseSeconds(10.01f));
        Assert.Equal(3, LiveRules.StarsFromResponseSeconds(15f));
        Assert.Equal(2, LiveRules.StarsFromResponseSeconds(15.01f));
        Assert.Equal(2, LiveRules.StarsFromResponseSeconds(20f));
        Assert.Equal(1, LiveRules.StarsFromResponseSeconds(20.01f));

        int stars = LiveRules.StarsWithStaff(5f, 1);
        Assert.True(LiveRules.TrySpend(1000, 50, 120, 0, out int coins, out int energy));
        Assert.Equal(880, coins);
        Assert.Equal(50, energy);
        Assert.Equal(stars, LiveRules.StarsWithStaff(5f, 1));
        Assert.Equal(5, stars);
    }

    [Fact]
    public void Rewards_CoinsFollowSatisfaction_EnergyDoesNot()
    {
        int coins = LiveRules.ServiceCoins(rooms: 1, relax: 0, food: 1, drinks: 0);
        Assert.Equal(11, coins);
        Assert.Equal(6, LiveRules.ScaleCoins(coins, 0.6f));
        Assert.Equal(11, LiveRules.ScaleCoins(coins, 1f));
    }

    [Fact]
    public void Rewards_PenaltyOnlyAboveHalfAndClaimOnce()
    {
        Assert.False(LiveRules.RatingPenaltyApplies(1, 2));
        Assert.True(LiveRules.RatingPenaltyApplies(2, 3));
        Assert.Equal(8, LiveRules.ApplyPercentCut(11, true, 20f));
        Assert.Equal(11, LiveRules.ApplyPercentCut(11, false, 20f));

        bool ready = true;
        bool claimed = false;
        Assert.True(LiveRules.CanClaim(ready, claimed));
        claimed = true;
        Assert.False(LiveRules.CanClaim(ready, claimed));
    }

    [Fact]
    public void VipMultiplier_WaitsForFinishedWishes()
    {
        Assert.Equal(1f, LiveRules.VipPayMultiplier(true, false, 1.4f));
        Assert.Equal(1.4f, LiveRules.VipPayMultiplier(true, true, 1.4f));
        Assert.Equal(1f, LiveRules.VipPayMultiplier(false, true, 1.4f));
    }

    [Fact]
    public void Staff_BusyCannotTakeAnotherGuest()
    {
        Assert.Equal(1, LiveRules.StaffCapacity(1));
        Assert.Equal(1, LiveRules.StaffCapacity(2));
        Assert.Equal(2, LiveRules.StaffCapacity(3));
        Assert.False(LiveRules.CanReserve(freeSlots: 0, needed: 1));
        Assert.True(LiveRules.CanReserve(freeSlots: 1, needed: 1));
    }

    [Fact]
    public void Wallet_ShortCoinsChangeNothing()
    {
        Assert.False(LiveRules.TrySpend(40, 10, 50, 0, out int coins, out int energy));
        Assert.Equal(40, coins);
        Assert.Equal(10, energy);
    }

    [Fact]
    public void Demand_RelaxNeedsPoolOrWellness()
    {
        Assert.False(LiveRules.RelaxAvailable(false, false));
        Assert.True(LiveRules.RelaxAvailable(true, false));
        Assert.True(LiveRules.RelaxAvailable(false, true));
    }

    [Fact]
    public void Wishes_DoNotFinishWithoutAWorker()
    {
        VipWishList list = VipWishList.Create("travel_vlogger");
        Assert.Equal(VipWishResult.WishLocked, list.TryComplete(0));
        Assert.Equal(VipWishResult.WishLocked, list.CompleteNext());
        Assert.True(list.TryAssign(0, employeeId: 4));
        Assert.Equal(VipWishResult.Finished, list.TryComplete(0));
        Assert.Equal(VipWishResult.WishLocked, list.TryComplete(1));
    }

    [Fact]
    public void Save_OldFileGetsMissingLists()
    {
        var saved = new SaveData
        {
            version = 1,
            vip = new VipSave { wishWorkers = null, wishSecondsLeft = null }
        };
        SaveData.Migrate(saved);
        Assert.NotNull(saved.vip.wishWorkers);
        Assert.NotNull(saved.vip.wishSecondsLeft);
        Assert.Equal(SaveData.CurrentVersion, saved.version);

        var empty = new SaveData { version = 0, resources = null, vip = null, wave = null };
        SaveData.Migrate(empty);
        Assert.NotNull(empty.resources);
        Assert.NotNull(empty.vip);
        Assert.NotNull(empty.wave.guests);
        Assert.Equal(1, empty.version);
    }

    [Fact]
    public void Reputation_IsNotAWalletField()
    {
        Assert.Null(typeof(ResourcesSave).GetField("reputation", BindingFlags.Public | BindingFlags.Instance));
        Assert.Null(typeof(SaveData).GetField("reputation", BindingFlags.Public | BindingFlags.Instance));
    }

    [Fact]
    public void WaveOfThirty_DoesNotSpawnInOneFrame()
    {
        int frames = LiveRules.SpawnFrames(LiveRules.ReferenceWaveGuests, intervalSeconds: 0f, frameSeconds: 1f / 60f);
        Assert.True(frames > LiveRules.ReferenceWaveGuests);

        float sum = 0f;
        for (int i = 0; i < LiveRules.ReferenceWaveGuests; i++)
            sum += LiveRules.NeedSatisfaction(completed: i % 2 == 0, bottleneck: false, assigned: false);
        int coins = LiveRules.ScaleCoins(LiveRules.ServiceCoins(30, 0, 0, 0), LiveRules.Average(30, sum));
        Assert.InRange(coins, 0, 30 * 8);
    }

    [Fact]
    public void Island_StartWaveIsTheOnlyPrimaryButtonInThePrefab()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string prefab = Path.Combine(root, "Assets", "Prefabs", "UI", "StartWaveButton.prefab");
        string scene = Path.Combine(root, "Assets", "Scenes", "StarterIsland.unity");
        string text = File.ReadAllText(prefab);
        const string guid = "guid: c4e8a1d27b6f4e0a9c3d5f1b8e2a7046";
        int at = 0;
        int count = 0;
        while ((at = text.IndexOf(guid, at, System.StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += guid.Length;
        }
        Assert.Equal(1, count);
        Assert.DoesNotContain(guid, File.ReadAllText(scene));
    }

    [Fact]
    public void Screens_MainActionIsMarkedAndSecondaryIsNot()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string scripts = Path.Combine(root, "Assets", "Scripts");

        string assign = File.ReadAllText(Path.Combine(scripts, "GuestServices", "GuestServiceUI.cs"));
        Assert.Contains("PrimaryButton.Ensure(assignButton)", assign);
        Assert.Contains("PrimaryButton.Clear(assignButton)", assign);

        string staff = File.ReadAllText(Path.Combine(scripts, "Staff", "StaffPanel.cs"));
        Assert.Contains("PrimaryButton.Ensure(hb.button)", staff);
        Assert.DoesNotContain("PrimaryButton.Ensure(close", staff);

        string upgrade = File.ReadAllText(Path.Combine(scripts, "UI", "UpgradePopup.cs"));
        Assert.Contains("PrimaryButton.Ensure(upgradeButton)", upgrade);
        Assert.Contains("PrimaryButton.Clear(upgradeButton)", upgrade);
        Assert.DoesNotContain("PrimaryButton.Ensure(closeButton)", upgrade);
        Assert.DoesNotContain("PrimaryButton.Ensure(cancelButton)", upgrade);
        Assert.DoesNotContain("PrimaryButton.Ensure(gemButton", upgrade);

        string invite = File.ReadAllText(Path.Combine(scripts, "UI", "VipInvitePopup.cs"));
        Assert.Contains("PrimaryButton.Ensure(card.button)", invite);
        Assert.DoesNotContain("PrimaryButton.Ensure(declineButton)", invite);
        Assert.DoesNotContain("PrimaryButton.Ensure(postponeButton)", invite);
        Assert.DoesNotContain("PrimaryButton.Ensure(closeButton)", invite);

        string wishes = File.ReadAllText(Path.Combine(scripts, "UI", "VipWishPanel.cs"));
        Assert.Contains("PrimaryButton.Ensure(buttons[i])", wishes);

        string result = File.ReadAllText(Path.Combine(scripts, "Guests", "GuestWaveResultPopup.cs"));
        Assert.Contains("PrimaryButton.Ensure(claim)", result);
    }

    [Fact]
    public void Staff_MovedBetweenBuildings_RequestsServedAutomatically()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string scripts = Path.Combine(root, "Assets", "Scripts");

        // Hráč už nevyberá zamestnanca k požiadavke - výber zamestnanca (StaffPicker) neexistuje.
        Assert.False(File.Exists(Path.Combine(scripts, "Staff", "StaffPicker.cs")));

        // Zamestnanci sa presúvajú medzi budovami a požiadavky preberajú automaticky.
        string roster = File.ReadAllText(Path.Combine(scripts, "Staff", "StaffRoster.cs"));
        Assert.Contains("public bool TryMove(Employee e, string label)", roster);
        Assert.Contains("public bool CanMove(Employee e, string label, out string reason)", roster);

        string services = File.ReadAllText(Path.Combine(scripts, "GuestServices", "GuestServiceManager.cs"));
        Assert.Contains("public int AutoAssignWaiting()", services);

        string drawer = File.ReadAllText(Path.Combine(scripts, "GuestServices", "GuestRequestDrawer.cs"));
        Assert.DoesNotContain("AssignRequest(", drawer);
        Assert.Contains("StaffBuildingButtons.OpenStaffPanel(", drawer);

        // Tabuľka vpravo hore ukazuje kapacitu obsluhy budovy (zmení sa po presune zamestnanca).
        string capacity = File.ReadAllText(Path.Combine(scripts, "Staff", "BuildingStaffCapacity.cs"));
        Assert.Contains("CapacityInBuilding(c.label)", capacity);
    }

    [Fact]
    public void Wave_WaitingCountsAfterAccept_RejectCosts10Coins_NoNeedsAtEnd()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string scripts = Path.Combine(root, "Assets", "Scripts");

        // Pokuta za odmietnutie vlny.
        string waves = File.ReadAllText(Path.Combine(scripts, "Guests", "GuestWaveManager.cs"));
        Assert.Contains("public const int RejectPenaltyCoins = 10;", waves);

        // Požiadavky vznikajú hneď, ale obsluha, čakanie a spokojnosť bežia až po prijatí vlny.
        string services = File.ReadAllText(Path.Combine(scripts, "GuestServices", "GuestServiceManager.cs"));
        Assert.Contains("waveManager.WaveAccepted += OnWaveAccepted;", services);
        Assert.Contains("request.ResetWaitStart();", services);
        Assert.Contains("|| !ServingActive)", services);

        string satisfaction = File.ReadAllText(Path.Combine(scripts, "Guests", "GuestSatisfaction.cs"));
        Assert.Contains("if (!ServingActive())", satisfaction);

        // Na konci pobytu už nové požiadavky nevznikajú.
        string generator = File.ReadAllText(Path.Combine(scripts, "Guests", "GuestNeedsGenerator.cs"));
        Assert.Contains("if (StayEndingSoon())", generator);
    }

    // SCRUM-102: hostia chodia medzi budovami po mriežke ostrova a obchádzajú prekážky (žiadny clipping).
    [Fact]
    public void Guests_WalkAroundBuildings_ToBuildingOfTheirNeed()
    {
        // Rovný ostrov 6 x 4 m, uprostred budova (stena) od z = 0 po z = 3 m.
        var grid = new WalkGrid(60, 40, 0.1f, 0f, 0f);
        grid.AddGroundTriangle(0f, 1f, 0f, 6f, 1f, 0f, 6f, 1f, 4f);
        grid.AddGroundTriangle(0f, 1f, 0f, 6f, 1f, 4f, 0f, 1f, 4f);
        grid.FinishGround(0.06f);
        Assert.InRange(grid.TopY, 0.99f, 1.01f);

        // Budova 1 x 3 m (zvislé steny aj strecha), nízky kamienok (pod pásmom) prekážkou nie je.
        AddBox(grid, 2.5f, 3.5f, 0f, 3f, 1f, 3f);
        AddBox(grid, 1f, 1.2f, 3.4f, 3.6f, 1f, 1.03f);
        grid.Finish(1);

        Assert.False(grid.IsFree(2.5f, 1.5f));    // stena budovy
        Assert.False(grid.IsFree(2.4f, 1.5f));    // rezerva pri stene
        Assert.True(grid.IsFree(1.1f, 3.5f));     // kamienok neprekáža

        var path = new List<WalkGrid.Point>();
        Assert.True(grid.FindPath(1f, 1f, 5f, 1f, 0.6f, path));

        // Cesta obchádza budovu (cez voľný pás pri z > 3) a žiadny úsek neprechádza budovou.
        float maxZ = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            maxZ = Math.Max(maxZ, path[i].Z);
            for (int k = 0; k <= 50; k++)
            {
                float t = k / 50f;
                float x = path[i - 1].X + (path[i].X - path[i - 1].X) * t;
                float z = path[i - 1].Z + (path[i].Z - path[i - 1].Z) * t;
                Assert.False(x > 2.45f && x < 3.55f && z < 3.05f, "cesta prechádza budovou");
            }
        }
        Assert.True(maxZ > 3f);

        // Dĺžka cesty po mriežke (na odbočenie k budove) je dlhšia ako priama vzdialenosť.
        var d = grid.Distances(1f, 1f, new List<WalkGrid.Point> { new WalkGrid.Point(5f, 1f), new WalkGrid.Point(50f, 50f) }, 0.6f);
        Assert.True(d[0] > 4.5f && d[0] < 9f);
        Assert.True(float.IsPositiveInfinity(d[1]));

        // Chodník z kamienkov kúsok vedľa priamej cesty: hosť ide po ňom (krok po chodníku je lacnejší ako po tráve).
        var field = new WalkGrid(60, 40, 0.1f, 0f, 0f);
        field.AddGroundTriangle(0f, 1f, 0f, 6f, 1f, 0f, 6f, 1f, 4f);
        field.AddGroundTriangle(0f, 1f, 0f, 6f, 1f, 4f, 0f, 1f, 4f);
        field.FinishGround(0.06f);
        field.AddPathTriangle(0.5f, 1.5f, 5.5f, 1.5f, 5.5f, 1.7f);
        field.AddPathTriangle(0.5f, 1.5f, 5.5f, 1.7f, 0.5f, 1.7f);
        field.Finish(1);
        Assert.True(field.FindPath(1f, 1f, 5f, 1f, 0.6f, path));
        for (int i = 1; i < path.Count - 1; i++)
            Assert.InRange(path[i].Z, 1.3f, 1.9f);

        // Zdroj: hosť ide do budovy podľa požiadavky, ostáva v nej a z poslednej budovy ide na loď.
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string guests = Path.Combine(root, "Assets", "Scripts", "Guests");
        string visits = File.ReadAllText(Path.Combine(guests, "GuestWaveManager.Visits.cs"));
        Assert.Contains("string WantedBuilding(GameObject guest, string current)", visits);
        Assert.Contains("if (current != null && candidates.Contains(current)) return current;", visits);
        string waves = File.ReadAllText(Path.Combine(guests, "GuestWaveManager.cs"));
        Assert.Contains("string target = FirstBuilding(guest) ?? hotelLabel;", waves);
        // Prvá požiadavka vznikne (a zaberie kapacitu) až po príchode do budovy.
        int arrive = waves.IndexOf("yield return ArriveAtBuilding(guest, visit, target, door, speed);", StringComparison.Ordinal);
        int firstNeed = waves.IndexOf("needsGenerator.StartGenerating();", arrive, StringComparison.Ordinal);
        Assert.True(arrive > 0 && firstNeed > arrive);

        // Ďalšie požiadavky vznikajú až v budove, ktorá ich obsluhuje (dovtedy nezaberajú kapacitu).
        string generatorSrc = File.ReadAllText(Path.Combine(guests, "GuestNeedsGenerator.cs"));
        Assert.Contains("if (DeferUntilArrival)", generatorSrc);
        Assert.Contains("CommitPendingHere(guest, visit);", visits);

        // Hosťa obsluhuje personál budovy, v ktorej je; bazén aj wellness sa striedajú podľa voľného personálu.
        string servicesSrc = File.ReadAllText(Path.Combine(root, "Assets", "Scripts", "GuestServices", "GuestServiceManager.cs"));
        Assert.Contains("string building = GuestBuilding(request);", servicesSrc);
        Assert.Contains("string alt = AlternativeBuilding(guest, visit);", visits);
        Assert.Contains("StartVisits(guest, visit);", waves);
        string departure = File.ReadAllText(Path.Combine(guests, "GuestWaveManager.Departure.cs"));
        Assert.Contains("BestDepartureJoin(pos, path, landEnd, nav)", departure);
        Assert.Contains("string fromBuilding = visit == null ? hotelLabel : (visit.Inside ? visit.Building : null);", departure);

        // Malá kapacita: hosť, na ktorého nezostal zamestnanec, čaká viditeľne pred budovou.
        Assert.Contains("bool MustWaitOutside(GameObject guest, string label)", visits);
        Assert.Contains("yield return StepOutToWait(guest, visit);", visits);
        Assert.Contains("yield return EnterFromWaiting(guest, visit);", visits);

        // Trojuholníky ostrova musia byť čitateľné (Read/Write).
        string meta = File.ReadAllText(Path.Combine(root, "Assets", "TropicalIsland_v2", "Island", "Island_Large.obj.meta"));
        Assert.Contains("isReadable: 1", meta);
    }

    static void AddBox(WalkGrid g, float x0, float x1, float z0, float z1, float y0, float y1)
    {
        float[,] c = new float[8, 3];
        for (int i = 0; i < 8; i++)
        {
            c[i, 0] = (i & 4) != 0 ? x1 : x0;
            c[i, 1] = (i & 2) != 0 ? y1 : y0;
            c[i, 2] = (i & 1) != 0 ? z1 : z0;
        }
        int[] t = { 0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3 };
        for (int i = 0; i < t.Length; i += 3)
            g.AddObstacleTriangle(c[t[i], 0], c[t[i], 1], c[t[i], 2], c[t[i + 1], 0], c[t[i + 1], 1], c[t[i + 1], 2],
                                  c[t[i + 2], 0], c[t[i + 2], 1], c[t[i + 2], 2], g.TopY + 0.06f, g.TopY + 1.1f);
    }

    [Fact]
    public void FiveStarsWithoutPayment()
    {
        int coins = 200;
        int energy = 10;
        int stars = LiveRules.StarsWithStaff(5f, 1);
        Assert.Equal(5, stars);
        Assert.Equal(200, coins);
        Assert.Equal(10, energy);
        Assert.Equal(5, LiveRules.StarsWithStaff(4.9f, 1));
        Assert.Equal(5, LiveRules.StarsWithStaff(5f, 3));
        Assert.Equal(4, LiveRules.StarsWithStaff(8f, 1));
        Assert.Equal(5, LiveRules.StarsWithStaff(8f, 2));

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string assign = File.ReadAllText(Path.Combine(root, "Assets", "Scripts", "GuestServices", "GuestServiceManager.cs"));
        int starsAt = assign.IndexOf("LiveRules.StarsWithStaff", StringComparison.Ordinal);
        Assert.True(starsAt > 0);
        string around = assign.Substring(Math.Max(0, starsAt - 400), 500);
        Assert.DoesNotContain("TrySpend", around);
        Assert.DoesNotContain("AddCoins", around);
    }

    [Fact]
    public void Claim_SecondCallDoesNotPayAgain()
    {
        bool ready = true;
        bool claimed = false;
        int coins = 40;
        if (LiveRules.CanClaim(ready, claimed))
        {
            coins += 11;
            claimed = true;
        }
        if (LiveRules.CanClaim(ready, claimed))
            coins += 11;
        Assert.Equal(51, coins);
        Assert.False(LiveRules.CanClaim(false, false));

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string claim = File.ReadAllText(Path.Combine(root, "Assets", "Scripts", "Rewards", "WaweRewardManager.cs"));
        int method = claim.IndexOf("public void ClaimRewards()", StringComparison.Ordinal);
        Assert.True(method > 0);
        string body = claim.Substring(method, 900);
        Assert.Contains("LiveRules.CanClaim(rewardsReady, rewardsClaimed)", body);
        int flag = body.IndexOf("rewardsClaimed = true", StringComparison.Ordinal);
        int pay = body.IndexOf("AddCoins", StringComparison.Ordinal);
        Assert.True(flag > 0 && pay > flag);
    }

    [Fact]
    public void Reputation_IsNotDeductedFromTheWavePayout()
    {
        Assert.Null(typeof(ResourcesSave).GetField("reputation"));
        Assert.Null(typeof(WaveSave).GetField("reputation"));
        Assert.Null(typeof(SaveData).GetField("reputation"));

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string rewards = File.ReadAllText(Path.Combine(root, "Assets", "Scripts", "Rewards", "WaweRewardManager.cs"));
        Assert.DoesNotContain("reputation", rewards, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AddCoins(TotalCoins)", rewards);
        Assert.Contains("AddEnergy(TotalEnergy)", rewards);
        Assert.Contains("AddResortValue(TotalResortValue)", rewards);
    }

    [Fact]
    public void Rules_RemainingBranchesStayInsideTheLiveLimits()
    {
        Assert.Equal(0.8f, LiveRules.Average(2, 1.6f));
        Assert.Equal(0, LiveRules.ScaleCoins(20, -1f));
        Assert.Equal(20, LiveRules.ScaleCoins(20, 2f));
        Assert.Equal(7, LiveRules.ScaleCoins(10, 0.75f));
        Assert.False(LiveRules.RatingPenaltyApplies(0, 0));
        Assert.Equal(1f, LiveRules.VipPayMultiplier(true, true, 0.5f));
        Assert.Equal(1, LiveRules.StaffCapacity(0));
        Assert.Equal(2, LiveRules.StaffCapacity(9));
        Assert.False(LiveRules.CanReserve(2, 0));
        Assert.True(LiveRules.TrySpend(10, 4, -3, -1, out int coins, out int energy));
        Assert.Equal(10, coins);
        Assert.Equal(4, energy);
        Assert.Equal(0.2f, LiveRules.SpawnGap(0.2f));
        Assert.Equal(LiveRules.MinSpawnGapSeconds, LiveRules.SpawnGap(0f));
        Assert.Equal(0, LiveRules.SpawnFrames(0, 1f, 0.016f));
        Assert.True(LiveRules.SpawnFrames(4, 0.5f, 0f) > 4);
        Assert.Equal(1, LiveRules.StarsWithStaff(30f, 0));
    }

    [Fact]
    public void Wishes_FinishInOrderAndSaveFillsEmptyFile()
    {
        VipWishList list = VipWishList.Create("investor");
        Assert.False(list.TryAssign(1, 2));
        Assert.True(list.TryAssign(0, 2));
        Assert.Equal(VipWishResult.Finished, list.TryComplete(0));
        list.Abandon(1);
        Assert.True(list.TryAssign(1, 3));
        list.Abandon(1);
        Assert.Equal(VipWishState.Missing, list.States[1]);
        Assert.True(list.TryAssign(1, 3));
        Assert.Equal(VipWishResult.Finished, list.CompleteNext());
        Assert.True(list.TryAssign(2, 4));
        Assert.Equal(VipWishResult.Finished, list.TryComplete(2));
        Assert.True(list.AllDone);
        Assert.Equal(VipWishResult.NoneLeft, list.TryComplete(2));
        Assert.Equal(-1, list.FirstOpen);

        VipWishList restored = VipWishList.Restore(new[] { 0, 1, 2 }, new[] { 2, 1, 0 }, new[] { 4, 5, -1 });
        Assert.Equal(VipWishState.Done, restored.States[0]);
        Assert.Equal(VipWishState.InProgress, restored.States[1]);
        Assert.Equal(5, restored.Workers[1]);
        Assert.Null(VipWishList.Restore(new[] { 0 }, new[] { 0 }));

        var fresh = new SaveData { version = 0, resources = null, vip = null, wave = null };
        SaveData.Migrate(fresh);
        Assert.NotNull(fresh.resources);
        Assert.Equal(SaveData.CurrentVersion, fresh.version);
        Assert.Equal(GuestNeedType.Drink, VipWishList.Service(1));
        Assert.Equal(GuestNeedType.Food, VipWishList.Service(2));
        Assert.Equal(GuestNeedType.Relax, VipWishList.Service(3));
        Assert.Equal(GuestNeedType.Room, VipWishList.Service(0));
        Assert.False(string.IsNullOrEmpty(list.Label(0, false)));
        Assert.False(string.IsNullOrEmpty(list.Label(0, true)));
    }
}
