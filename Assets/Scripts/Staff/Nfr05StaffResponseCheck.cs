#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Stopwatch = System.Diagnostics.Stopwatch;

// Runs only when explicitly requested from the editor. No test assets or save files.
[InitializeOnLoad]
internal static class StaffResponseCheck
{
    const string Key = "TropicalResort.NFR05";
    const string Menu = "Tools/Tropical Resort/NFR-05 - Overiť kapacitu a rad";
    const int LimitMs = 1000;

    static StaffResponseCheck()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
                SessionState.EraseBool(Key);
        };
    }

    [MenuItem(Menu, true)]
    static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        SceneManager.GetActiveScene().name == "StarterIsland";

    [MenuItem(Menu)]
    static void Run()
    {
        Debug.Log("NFR-05 | Štart testu bez uloženia hry.");
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    internal static bool Requested => SessionState.GetBool(Key, false);

    static void Require(bool condition, string details)
    {
        if (!condition) throw new System.InvalidOperationException("NFR-05 FAIL: " + details);
    }

    // NFR-05: účinok personálu do 1 s. Požiadavka čaká (budova nemá voľného zamestnanca) -> hráč klikne
    // PERSONÁL pri požiadavke -> v paneli personálu presunie zamestnanca do budovy (značka H / R / B).
    // Meria sa, kedy tabuľka vpravo hore ukáže novú kapacitu budovy a kedy požiadavku prevezme presunutý
    // zamestnanec (riadok ukáže jeho meno, počet nevybavených klesne).
    internal static IEnumerator Measure()
    {
        // Allow the HUD and starting employees to finish initialising.
        yield return new WaitForSecondsRealtime(2);
        var manager = Object.FindAnyObjectByType<GuestServiceManager>();
        var ui = Object.FindAnyObjectByType<GuestServiceUI>(FindObjectsInactive.Include);
        var capacity = Object.FindAnyObjectByType<BuildingStaffCapacity>();
        var staffPanel = Object.FindAnyObjectByType<StaffPanel>(FindObjectsInactive.Include);
        var roster = StaffRoster.Instance;
        Require(manager && ui && capacity && staffPanel && roster, "Chýbajú komponenty scény.");
        ui.gameObject.SetActive(true);
        yield return null;
        var drawer = Object.FindAnyObjectByType<GuestRequestDrawer>();
        Require(drawer && manager.ActiveRequests.Count == 0 && manager.PendingRequestCount == 0,
            "Test potrebuje prázdny rad a zapnutý panel požiadaviek.");
        drawer.SetOpen(true);
        var panel = drawer.transform.Find("Root/Panel");
        var list = panel.Find("List/Content");
        var count = panel.Find("Tab/Badge/Count").GetComponent<Text>();
        var subtitle = panel.Find("Subtitle").GetComponent<Text>();
        var end = new WaitForEndOfFrame();
        var types = new[] { GuestNeedType.Room, GuestNeedType.Food, GuestNeedType.Drink };

        bool passed = true;
        foreach (var type in types)
        {
            var building = StaffRoster.BuildingsFor(type)[0];
            var other = building == "Hotel" ? "Restaurant" : "Hotel";

            // 1) budova bez voľného personálu - voľných zamestnancov presunieme inam
            foreach (var e in roster.InBuilding(building))
                if (!e.IsBusy) roster.TryMove(e, other);
            Require(roster.FreeSlotsInBuilding(building) == 0, "Budova " + building + " má stále voľný personál.");

            // 2) požiadavka čaká na voľného zamestnanca
            var guest = new GameObject("NFR05_" + type).AddComponent<GuestNeeds>();
            guest.enabled = false;
            manager.AddRequest(guest, new GuestNeed(type));
            yield return new WaitForSecondsRealtime(0.6f);
            var request = manager.ActiveRequests.Single(r => r.Guest == guest);
            Require(!request.IsAssigned, "Požiadavka " + type + " sa priradila bez voľného personálu.");

            var value = capacity.transform.Find(building + "StaffCard")
                .GetComponentsInChildren<TextMeshProUGUI>().Single(t => t.name == "Value");
            var row = list.GetChild(0);   // najnovšia požiadavka je hore
            var staffButton = row.Find("Staff").GetComponent<Button>();
            var sub = row.Find("Wish/Sub").GetComponent<Text>();
            int capBefore = roster.CapacityInBuilding(building);
            Require(drawer.IsOpen && count.isActiveAndEnabled && count.text == "1" && staffButton.IsInteractable() &&
                    value.isActiveAndEnabled && value.text == capBefore + " / " + capBefore,
                "Neočakávaný počiatočný stav " + building + " (" + value.text + ", " + count.text + ")");

            // 3) PERSONÁL pri požiadavke otvorí personál budovy
            staffButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.5f);
            Require(staffPanel.IsOpen && staffPanel.OpenBuilding == building, "Panel personálu budovy " + building + " sa neotvoril.");

            // 4) presun voľného zamestnanca klikom na značku budovy
            var mover = roster.Employees.First(e => e.building == other && !e.IsBusy);
            var moverRow = staffPanel.GetComponentsInChildren<Transform>(true).First(t => t.name == "Employee_" + mover.id && t.gameObject.activeInHierarchy);
            var move = moverRow.Find("Move_" + building).GetComponent<Button>();
            Require(move.IsInteractable(), "Značka " + building + " pri zamestnancovi " + mover.name + " nie je aktívna.");
            string expected = (capBefore + request.StaffRequired) + " / " + (capBefore + mover.Capacity);

            var timer = Stopwatch.StartNew();
            move.onClick.Invoke();
            double capacityMs = -1, queueMs = -1;
            do
            {
                yield return end;
                double ms = timer.Elapsed.TotalMilliseconds;
                if (capacityMs < 0 && value.isActiveAndEnabled && value.text == expected)
                    capacityMs = ms;
                if (queueMs < 0 && request.IsAssigned && request.MainServer == mover &&
                    sub.text.Contains(mover.name) && subtitle.text.EndsWith("0") && !count.isActiveAndEnabled)
                    queueMs = ms;
            } while ((capacityMs < 0 || queueMs < 0) && timer.ElapsedMilliseconds < LimitMs);

            bool ok = capacityMs >= 0 && capacityMs <= LimitMs && queueMs >= 0 && queueMs <= LimitMs;
            passed &= ok;
            Debug.Log($"NFR-05 {building} {(ok ? "PASS" : "FAIL")} | {value.text} ({capacityMs:F2} ms) | " +
                      $"{subtitle.text} ({queueMs:F2} ms) | {sub.text}");
            staffPanel.Close();
        }
        Require(passed, "Limit 1 s alebo stav UI. Čas -1 znamená chýbajúcu zmenu.");
        Debug.Log("NFR-05 PASS 3/3 | Presun personálu: kapacita aj rad do 1 s.");
    }
}
#endif
