using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// FR-13 Otvorenie výberu personálu.
// Nad každou budovou (vedľa ikonky vylepšenia H / R / B) je malá ikonka zamestnanca.
// Klik na ňu otvorí StaffPanel na karte tejto budovy. Číslo v rohu = koľko zamestnancov budova má.
// Panel sa dá otvoriť aj odinakiaľ: StaffBuildingButtons.OpenStaffPanel("Hotel") (napr. tlačidlo PERSONÁL v HUD).
// Vytvorí sa automaticky na ostrove, ak je v scéne StaffManager – v scéne netreba nič nastavovať.
public class StaffBuildingButtons : MonoBehaviour
{
    const float IconSize = 56f;      // počiatočná veľkosť; v hre sa prispôsobí ikonke budovy
    const float SizeRatio = 0.8f;    // ikonka personálu je o niečo menšia ako ikonka budovy
    const float Gap = 6f;            // medzera medzi ikonkou budovy a ikonkou personálu (px pri 1920 x 1080)

    class Entry
    {
        public string label;
        public RectTransform root;
        public Text count;
        public GameObject badge;
        public BuildSpot spot;      // bazén / wellness (BuildSpot); pre hotel, reštauráciu, bar je null
        public float punch;
        public int shownCount = -1;
    }

    static readonly string[] UpgradeLabels = { "Hotel", "Restaurant", "Bar" };

    static bool sceneHooked;

    readonly List<Entry> entries = new List<Entry>();
    Canvas canvas;
    CanvasScaler scaler;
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

    public static StaffBuildingButtons Instance { get; private set; }

    /// <summary>Otvorí panel personálu na karte budovy (label: Hotel, Restaurant, Bar, Pool, Wellness).</summary>
    public static bool OpenStaffPanel(string label)
    {
        if (Instance == null) Instance = FindAnyObjectByType<StaffBuildingButtons>();
        if (Instance == null) return false;
        Instance.OpenFor(label);
        return true;
    }

    // ---------------- životný cyklus ----------------

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        BuildCanvas();
        panel = StaffPanel.Create(transform);
        roster = StaffRoster.Instance;
        if (roster != null) roster.Changed += RefreshCounts;

        // Tabuľka vpravo hore: vyťaženosť personálu po budovách
        BuildingStaffCapacity.AttachTo(FindAnyObjectByType<ServiceCapacityPanel>(FindObjectsInactive.Include));

        foreach (var label in UpgradeLabels)
            entries.Add(CreateEntry(label, null));
        foreach (var spot in FindObjectsByType<BuildSpot>(FindObjectsSortMode.None))
            entries.Add(CreateEntry(spot.Label, spot));

        RefreshCounts();
    }

    void OnDestroy()
    {
        if (roster != null) roster.Changed -= RefreshCounts;
        if (Instance == this) Instance = null;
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
            if (n == e.shownCount) continue;   // obsadenie zamestnancov počet nemení - bez animácie
            if (e.shownCount >= 0) e.punch = 1f;
            e.shownCount = n;
            e.count.text = n.ToString();
            e.badge.SetActive(n > 0);
        }
    }

    void LateUpdate()
    {
        if (upgrades == null && Time.unscaledTime >= nextScan)
        {
            upgrades = FindAnyObjectByType<BuildingUpgradeManager>();
            nextScan = Time.unscaledTime + 1f;
        }

        float myScale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;

        foreach (var e in entries)
        {
            // Ikonka personálu stojí hneď vpravo od ikonky budovy (H / R / B / P / W), v rovnakej výške.
            RectTransform buildingIcon = BuildingIcon(e);
            bool visible = buildingIcon != null && buildingIcon.gameObject.activeInHierarchy;

            // Kým je otvorené okno personálu, ikonky schováme (nič neprekrývajú).
            if (panel != null && panel.IsOpen) visible = false;

            if (e.root.gameObject.activeSelf != visible) e.root.gameObject.SetActive(visible);
            if (!visible) continue;

            // Veľkosť a poloha ikonky budovy v pixeloch obrazovky (overlay canvas: svetové = pixely)
            var owner = buildingIcon.GetComponentInParent<Canvas>();
            float theirScale = owner != null && owner.rootCanvas.scaleFactor > 0f ? owner.rootCanvas.scaleFactor : myScale;
            float buildingSize = buildingIcon.rect.width;
            float size = Mathf.Max(32f, buildingSize * SizeRatio);
            e.root.sizeDelta = new Vector2(size, size);

            Vector3 center = buildingIcon.position;
            float offset = buildingSize * 0.5f * theirScale + (Gap + size * 0.5f) * myScale;
            e.root.position = new Vector3(center.x + offset, center.y, 0f);

            float s = 1f;
            if (e.punch > 0f)
            {
                e.punch = Mathf.Max(0f, e.punch - Time.unscaledDeltaTime * 3f);
                s = 1f + Mathf.Sin(e.punch * Mathf.PI) * 0.2f;
            }
            e.root.localScale = new Vector3(s, s, 1f);
        }
    }

    // Ikonka budovy, vedľa ktorej má byť ikonka personálu (null = budova nie je / nemá personál).
    RectTransform BuildingIcon(Entry e)
    {
        if (e.spot != null)
            return e.spot.IsBuilt ? e.spot.IconRect : null;   // nepostavený bazén / wellness nemá personál

        return upgrades != null ? upgrades.GetIconRect(e.label) : null;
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
        colors.fadeDuration = 0f;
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
