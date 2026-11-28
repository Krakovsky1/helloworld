using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// FR-13 Otvorenie výberu personálu.
// Nad každou budovou (vedľa ikonky vylepšenia H / R / B) je malá ikonka zamestnanca.
// Klik na ňu otvorí StaffPanel pre túto konkrétnu budovu. Číslo v rohu = koľko ľudí v budove pracuje.
// Vytvorí sa automaticky na ostrove, ak je v scéne StaffManager – v scéne netreba nič nastavovať.
public class StaffBuildingButtons : MonoBehaviour
{
    const float IconSize = 56f;
    const float OffsetRight = 74f;   // posun doprava od ikonky vylepšenia (px pri 1920 x 1080)

    class Entry
    {
        public string label;
        public RectTransform root;
        public Text count;
        public GameObject badge;
        public BuildSpot spot;      // bazén / wellness (BuildSpot); pre hotel, reštauráciu, bar je null
        public float punch;
    }

    static readonly string[] UpgradeLabels = { "Hotel", "Restaurant", "Bar" };

    static bool sceneHooked;

    readonly List<Entry> entries = new List<Entry>();
    Canvas canvas;
    CanvasScaler scaler;
    Camera cam;
    BuildingUpgradeManager upgrades;
    StaffPanel panel;
    StaffRoster roster;
    float nextScan;

    // ---------------- automatické vytvorenie ----------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!sceneHooked)
        {
            SceneManager.sceneLoaded += (scene, _) => ApplyTo(scene);
            sceneHooked = true;
        }
        ApplyTo(SceneManager.GetActiveScene());
    }

    static void ApplyTo(Scene scene)
    {
        if (!scene.IsValid()) return;
        if (FindAnyObjectByType<StaffBuildingButtons>() != null) return;
        if (FindAnyObjectByType<StaffManager>() == null) return;   // bez personálu nie je čo prideľovať

        var go = new GameObject("StaffAssignment");
        go.AddComponent<StaffRoster>();
        go.AddComponent<StaffBuildingButtons>();
    }

    /// <summary>Názov budovy v aktuálnom jazyku.</summary>
    public static string DisplayName(string label) => StaffText.Building(label);

    // ---------------- životný cyklus ----------------

    void Start()
    {
        BuildCanvas();
        panel = StaffPanel.Create(transform);
        roster = StaffRoster.Instance;
        if (roster != null) roster.Changed += RefreshCounts;

        foreach (var label in UpgradeLabels)
            entries.Add(CreateEntry(label, null));
        foreach (var spot in FindObjectsByType<BuildSpot>(FindObjectsSortMode.None))
            entries.Add(CreateEntry(spot.Label, spot));

        RefreshCounts();
    }

    void OnDestroy()
    {
        if (roster != null) roster.Changed -= RefreshCounts;
    }

    /// <summary>FR-13: otvorí panel personálu pre budovu (dá sa volať aj z iného skriptu).</summary>
    public void OpenFor(string label)
    {
        if (panel == null) return;
        panel.Open(label, DisplayName(label));
    }

    void RefreshCounts()
    {
        foreach (var e in entries)
        {
            int n = roster != null ? roster.CountInBuilding(e.label) : 0;
            e.count.text = n.ToString();
            e.badge.SetActive(n > 0);
            e.punch = 1f;
        }
    }

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        if (upgrades == null && Time.unscaledTime >= nextScan)
        {
            upgrades = FindAnyObjectByType<BuildingUpgradeManager>();
            nextScan = Time.unscaledTime + 1f;
        }

        float pxScale = scaler != null ? ScreenScale() : 1f;

        foreach (var e in entries)
        {
            Vector3 world;
            bool exists = TryGetAnchor(e, out world);
            bool visible = exists;
            Vector3 screen = Vector3.zero;
            if (visible)
            {
                screen = cam.WorldToScreenPoint(world);
                visible = screen.z > 0f;
            }

            // Kým je otvorené okno personálu, ikonky schováme (nič neprekrývajú).
            if (panel != null && panel.IsOpen) visible = false;

            if (e.root.gameObject.activeSelf != visible) e.root.gameObject.SetActive(visible);
            if (!visible) continue;

            e.root.position = new Vector3(screen.x + OffsetRight * pxScale, screen.y, 0f);

            float s = 1f;
            if (e.punch > 0f)
            {
                e.punch = Mathf.Max(0f, e.punch - Time.unscaledDeltaTime * 3f);
                s = 1f + Mathf.Sin(e.punch * Mathf.PI) * 0.2f;
            }
            e.root.localScale = new Vector3(s, s, 1f);
        }
    }

    // Kam ikonku umiestniť: nad strechu budovy (rovnaký bod ako ikonka vylepšenia).
    bool TryGetAnchor(Entry e, out Vector3 world)
    {
        world = Vector3.zero;
        GameObject building = null;

        if (e.spot != null)
        {
            if (!e.spot.IsBuilt) return false;   // nepostavený bazén / wellness nemá personál
            world = e.spot.transform.position + Vector3.up * 2.8f;
            return true;
        }

        if (upgrades != null) building = upgrades.GetBuilding(e.label);
        if (building == null) return false;

        var renderers = building.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            world = building.transform.position + Vector3.up * 3f;
            return true;
        }
        var bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        world = new Vector3(bounds.center.x, bounds.max.y + 0.8f, bounds.center.z);
        return true;
    }

    // Prepočet referenčných px (1920 x 1080) na skutočné px obrazovky (match 0.5 ako CanvasScaler).
    float ScreenScale()
    {
        float logW = Mathf.Log(Screen.width / 1920f, 2f);
        float logH = Mathf.Log(Screen.height / 1080f, 2f);
        return Mathf.Pow(2f, Mathf.Lerp(logW, logH, 0.5f));
    }

    // ---------------- stavba UI ----------------

    void BuildCanvas()
    {
        var go = new GameObject("StaffIcons");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 51;   // tesne nad ikonkami budov (50), pod HUD (100)
        scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
    }

    Entry CreateEntry(string label, BuildSpot spot)
    {
        var e = new Entry { label = label, spot = spot };

        var icon = new GameObject(label + "StaffIcon", typeof(RectTransform));
        icon.transform.SetParent(canvas.transform, false);
        e.root = (RectTransform)icon.transform;
        e.root.sizeDelta = new Vector2(IconSize, IconSize);

        var image = icon.AddComponent<Image>();
        image.sprite = StaffUiSprites.Person;
        var button = icon.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1f, 0.95f, 0.8f, 1f);
        colors.pressedColor = new Color(0.8f, 0.75f, 0.65f, 1f);
        button.colors = colors;
        string l = label;
        button.onClick.AddListener(() => OpenFor(l));

        // červený krúžok s počtom pridelených zamestnancov
        e.badge = new GameObject("Count", typeof(RectTransform));
        e.badge.transform.SetParent(icon.transform, false);
        var br = (RectTransform)e.badge.transform;
        br.anchorMin = br.anchorMax = new Vector2(1f, 1f);
        br.pivot = new Vector2(0.5f, 0.5f);
        br.anchoredPosition = new Vector2(-6f, -6f);
        br.sizeDelta = new Vector2(26f, 26f);
        var bimg = e.badge.AddComponent<Image>();
        bimg.sprite = StaffUiSprites.Badge;
        bimg.raycastTarget = false;

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(e.badge.transform, false);
        var tr = (RectTransform)textGo.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = Vector2.zero;
        tr.offsetMax = Vector2.zero;
        e.count = textGo.AddComponent<Text>();
        e.count.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        e.count.fontSize = 16;
        e.count.fontStyle = FontStyle.Bold;
        e.count.alignment = TextAnchor.MiddleCenter;
        e.count.color = Color.white;
        e.count.raycastTarget = false;

        icon.SetActive(false);
        return e;
    }
}
