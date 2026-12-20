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

    internal static IEnumerator Measure()
    {
        // Allow the HUD and starting employees to finish initialising.
        yield return new WaitForSecondsRealtime(2);
        var manager = Object.FindAnyObjectByType<GuestServiceManager>();
        var ui = Object.FindAnyObjectByType<GuestServiceUI>(FindObjectsInactive.Include);
        var capacity = Object.FindAnyObjectByType<BuildingStaffCapacity>();
        Require(manager && ui && capacity && StaffRoster.Instance, "Chýbajú komponenty scény.");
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
        foreach (var type in types)
        {
            var guest = new GameObject("NFR05_" + type).AddComponent<GuestNeeds>();
            guest.enabled = false;
            manager.AddRequest(guest, new GuestNeed(type));
            yield return new WaitForSecondsRealtime(0.35f);
        }

        bool passed = true;
        for (int waiting = types.Length; waiting > 0; waiting--)
        {
            var type = types[waiting - 1];
            var request = manager.ActiveRequests.Single(r => r.Type == type);
            var building = StaffRoster.BuildingsFor(type)[0];
            var value = capacity.transform.Find(building + "StaffCard")
                .GetComponentsInChildren<TextMeshProUGUI>().Single(t => t.name == "Value");
            var total = StaffRoster.Instance.CountInBuilding(building);
            var row = list.GetChild(types.Length - waiting);
            var assign = row.Find("Assign").GetComponent<Button>();
            var sub = row.Find("Wish/Sub").GetComponent<Text>();
            yield return new WaitForSecondsRealtime(0.6f);
            Require(drawer.IsOpen && count.isActiveAndEnabled && count.text == waiting.ToString()
                && value.isActiveAndEnabled && value.text == "0 / " + total && assign.IsInteractable(),
                "Neočakávaný počiatočný stav " + building);
            assign.onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.8f);
            var picker = Object.FindAnyObjectByType<StaffPicker>();
            Require(picker && picker.IsOpen, "Výber personálu sa neotvoril.");
            var choose = picker.GetComponentsInChildren<Button>()
                .First(b => b.name == "Choose" && b.IsInteractable());

            var timer = Stopwatch.StartNew();
            choose.onClick.Invoke();
            double capacityMs = -1, queueMs = -1;
            do
            {
                yield return end;
                double ms = timer.Elapsed.TotalMilliseconds;
                if (capacityMs < 0 && value.isActiveAndEnabled && value.text == "1 / " + total)
                    capacityMs = ms;
                if (queueMs < 0 && request.IsAssigned && request.MainServer != null &&
                    !picker.IsOpen && drawer.IsOpen && sub.isActiveAndEnabled &&
                    sub.text.Contains(request.MainServer.name) && !assign.interactable &&
                    subtitle.isActiveAndEnabled && subtitle.text.EndsWith((waiting - 1).ToString()) &&
                    count.text == (waiting - 1).ToString() && count.isActiveAndEnabled == (waiting > 1))
                    queueMs = ms;
            } while ((capacityMs < 0 || queueMs < 0) && timer.ElapsedMilliseconds < LimitMs);

            bool ok = capacityMs >= 0 && capacityMs <= LimitMs && queueMs >= 0 && queueMs <= LimitMs;
            passed &= ok;
            Debug.Log($"NFR-05 {building} {(ok ? "PASS" : "FAIL")} | {value.text} ({capacityMs:F2} ms) | " +
                      $"{subtitle.text} ({queueMs:F2} ms) | {sub.text}");
        }
        Require(passed, "Limit 1 s alebo stav UI. Čas -1 znamená chýbajúcu zmenu.");
        Debug.Log("NFR-05 PASS 3/3 | Kapacita aj rad do 1 s.");
    }
}
#endif
