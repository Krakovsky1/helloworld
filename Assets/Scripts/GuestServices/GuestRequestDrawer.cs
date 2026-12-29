using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Grafický update požiadaviek hostí: výsuvný panel z ľavého okraja obrazovky.
//
//  [▷ 3]   zatvorený: len záložka so šípkou a červeným krúžkom = počet nevybavených požiadaviek
//  ┌──────────────────────────────┐[◁]
//  │ POŽIADAVKY HOSTÍ             │
//  │ (F) [ikonka  Jedlo     ] [P] │   F = portrét hosťa, Z = želanie (+ čakanie / kto obsluhuje), P = PERSONÁL
//  │ (F) [ikonka  Nápoj     ] [P] │   najnovšia požiadavka je hore, zoznam sa dá skrolovať
//  └──────────────────────────────┘
//
// Údaje berie z GuestServiceManager (aktívne požiadavky). Hostí obsluhujú zamestnanci budov automaticky.
// Keď požiadavka čaká, lebo v budove nie je voľný zamestnanec, PERSONÁL otvorí panel personálu tejto
// budovy - hráč tam presunie alebo najme zamestnanca.
// Vytvára ho GuestServiceUI a je viditeľný spolu s ním (počas prijatej vlny). Celé UI sa stavia v kóde.
public class GuestRequestDrawer : MonoBehaviour
{
    const float PanelWidth = 560f;
    const float PanelHeight = 600f;
    const float CenterY = -40f;          // mierne pod stredom (hore sú zdroje a varovania)
    const float TabWidth = 64f;
    const float TabHeight = 124f;
    const float RowHeight = 84f;
    const float SlideSpeed = 6f;

    static readonly Color TitleColor = new Color(0.98f, 0.86f, 0.45f, 1f);
    static readonly Color ValueColor = new Color(1f, 0.97f, 0.88f, 1f);
    static readonly Color SubColor = new Color(0.91f, 0.84f, 0.69f, 1f);
    static readonly Color OkColor = new Color(0.45f, 0.95f, 0.5f, 1f);
    static readonly Color WarnColor = new Color(1f, 0.78f, 0.3f, 1f);
    static readonly Color BadColor = new Color(1f, 0.42f, 0.38f, 1f);
    static readonly Color VipColor = new Color(1f, 0.78f, 0.28f, 1f);

    class Row
    {
        public GuestServiceManager.ServiceRequest request;
        public GameObject root;
        public Image background;
        public Image portrait;
        public Image icon;
        public Text wish;
        public Text sub;
        public GameObject progress;
        public RectTransform progressFill;
        public Button button;
        public Image buttonImage;
        public Text buttonText;
        public float flash;
        public bool wasAssigned;
        public float assignStart;
        public float assignEnd;
    }

    GuestServiceManager services;
    GameObject root;
    RectTransform panel;
    RectTransform tab;
    RectTransform arrow;
    GameObject badge;
    Text badgeText;
    Text title;
    Text subtitle;
    Text emptyText;
    RectTransform listContent;
    ScrollRect scroll;

    readonly Dictionary<GuestServiceManager.ServiceRequest, Row> rows = new Dictionary<GuestServiceManager.ServiceRequest, Row>();
    readonly List<Row> pool = new List<Row>();

    bool open;
    float slide;          // 0 = zatvorené, 1 = otvorené
    float tabPulse;
    int lastOpenCount = -1;
    float nextTick;

    static Sprite arrowSprite, vipRowSprite, rowSprite, tabSprite, trackSprite, wishBoxSprite, dockedPanelSprite;

    public bool IsOpen => open;

    public static GuestRequestDrawer Create(GuestServiceManager services)
    {
        var go = new GameObject("GuestRequestDrawer");
        var drawer = go.AddComponent<GuestRequestDrawer>();
        drawer.services = services;
        drawer.Build();
        return drawer;
    }

    public void SetVisible(bool visible)
    {
        if (root != null) root.SetActive(visible);
        if (visible) Refresh();
    }

    public void Toggle()
    {
        open = !open;
        tabPulse = 0f;
    }

    public void SetOpen(bool value)
    {
        open = value;
    }

    // ------------------------------------------------------------------ obsah

    /// <summary>Prekreslí zoznam podľa aktívnych požiadaviek (volá GuestServiceUI pri každej zmene).</summary>
    public void Refresh()
    {
        if (root == null || !root.activeSelf) return;

        var active = new List<GuestServiceManager.ServiceRequest>();
        if (services != null)
            foreach (var r in services.ActiveRequests)
                if (r != null && r.Need != null) active.Add(r);

        // najnovšia požiadavka hore
        active.Sort((a, b) => b.CreatedAt.CompareTo(a.CreatedAt));

        // zrušené / dokončené riadky -> späť do zásobníka
        var gone = new List<GuestServiceManager.ServiceRequest>();
        foreach (var pair in rows)
            if (!active.Contains(pair.Key)) gone.Add(pair.Key);
        foreach (var r in gone)
        {
            var row = rows[r];
            rows.Remove(r);
            row.request = null;
            row.root.SetActive(false);
            pool.Add(row);
        }

        for (int i = 0; i < active.Count; i++)
        {
            var request = active[i];
            if (!rows.TryGetValue(request, out var row))
            {
                row = pool.Count > 0 ? pool[pool.Count - 1] : CreateRow();
                if (pool.Count > 0) pool.RemoveAt(pool.Count - 1);
                row.request = request;
                row.flash = 1f;
                row.wasAssigned = false;
                row.root.SetActive(true);
                rows[request] = row;
                FillStatic(row);
            }
            row.root.transform.SetSiblingIndex(i);
            FillDynamic(row);
        }

        emptyText.gameObject.SetActive(active.Count == 0);
        UpdateCounts();
    }

    int OpenRequestCount()
    {
        if (services == null) return 0;
        int n = services.PendingRequestCount;
        foreach (var r in services.ActiveRequests)
            if (r != null && !r.IsAssigned) n++;
        return n;
    }

    void UpdateCounts()
    {
        int openCount = OpenRequestCount();
        badge.SetActive(openCount > 0);
        badgeText.text = openCount > 99 ? "99+" : openCount.ToString();
        if (lastOpenCount >= 0 && openCount > lastOpenCount && !open) tabPulse = 1f;   // nová požiadavka -> záložka zabliká
        lastOpenCount = openCount;

        int waiting = services != null ? services.PendingRequestCount : 0;
        subtitle.text = waiting > 0
            ? StaffText.T("requests_sub_queue", "Nevybavené: {0}   •   vo fronte: {1}", "Open: {0}   •   queued: {1}", openCount, waiting)
            : StaffText.T("requests_sub", "Nevybavené: {0}", "Open: {0}", openCount);
    }

    // Časti riadku, ktoré sa počas života požiadavky nemenia.
    void FillStatic(Row row)
    {
        var request = row.request;
        var vip = VipMarker(request);

        row.portrait.sprite = Portrait(request, vip);
        row.icon.sprite = Resources.Load<Sprite>(ServiceIcon(request.Type));
        row.background.sprite = vip != null ? VipRowSprite() : RowSprite();
        row.wish.text = vip != null
            ? StaffText.T("request_vip_wish", "VIP: {0}", "VIP: {0}", WishName(request.Type))
            : WishName(request.Type);
        row.wish.color = vip != null ? VipColor : ValueColor;
    }

    // Časti, ktoré sa menia: čakanie, obsluha, tlačidlo.
    void FillDynamic(Row row)
    {
        var request = row.request;
        if (request == null) return;

        if (request.IsAssigned)
        {
            if (!row.wasAssigned)
            {
                row.wasAssigned = true;
                row.assignStart = Time.time;
                row.assignEnd = Mathf.Max(Time.time + 0.1f, request.ServiceEndsAt);
            }

            var server = request.MainServer;
            row.sub.text = server != null
                ? StaffText.T("request_served_by", "Obsluhuje {0}", "Served by {0}", server.name)
                : StaffText.T("request_serving", "Obsluhuje sa…", "Being served…");
            row.sub.color = OkColor;

            row.progress.SetActive(true);
            float p = Mathf.Clamp01((Time.time - row.assignStart) / Mathf.Max(0.1f, row.assignEnd - row.assignStart));
            row.progressFill.anchorMax = new Vector2(Mathf.Max(0.04f, p), 1f);

            row.button.interactable = false;
            row.buttonImage.sprite = UpgradePopup.Sprites.WoodButton;
            row.buttonText.text = GameText.GetOr("serving", StaffText.T("request_serving_btn", "OBSLUHA", "SERVING"));
            row.buttonText.color = SubColor;
            return;
        }

        row.progress.SetActive(false);

        // čakanie - rovnaké hranice ako hodnotenie hosťa (5 / 10 / 15 / 20 s)
        float waited = Mathf.Max(0f, Time.time - request.CreatedAt);
        string extra = request.StaffRequired > 1
            ? StaffText.T("request_vip_staff", "  •  2 zamestnanci", "  •  2 employees")
            : "";
        row.sub.text = StaffText.T("request_waiting", "čaká {0} s", "waiting {0} s", Mathf.FloorToInt(waited)) + extra;
        row.sub.color = waited <= 10f ? SubColor : waited <= 15f ? WarnColor : BadColor;

        // Voľný zamestnanec požiadavku prevezme sám (najneskôr na konci snímku).
        // Čaká len vtedy, keď v budove nikto voľný nie je - NFR-10: hráč vidí prečo.
        bool canBeServed = services != null && services.CanAssign(request);
        if (!canBeServed)
        {
            string why = ProblemText.WhyCannotAssign(request);
            if (!string.IsNullOrEmpty(why))
                row.sub.text = Mathf.FloorToInt(waited) + " s  •  " + why;
        }

        // PERSONÁL: otvorí personál budovy, ktorá požiadavku obsluhuje (presun / najatie zamestnanca).
        bool canOpen = StaffRoster.Instance != null && ServingBuilding(request.Type) != null;
        bool highlight = canOpen && !canBeServed;
        row.button.interactable = canOpen;
        row.buttonImage.sprite = highlight ? UpgradePopup.Sprites.Green : UpgradePopup.Sprites.WoodButton;
        row.buttonText.text = StaffText.T("request_staff_btn", "PERSONÁL", "STAFF");
        row.buttonText.color = highlight ? Color.white : SubColor;
    }

    void OnStaffClicked(Row row)
    {
        var request = row.request;
        if (request == null || request.IsAssigned) return;

        string building = ServingBuilding(request.Type);
        if (building != null)
            StaffBuildingButtons.OpenStaffPanel(building);
    }

    // Budova, ktorá požiadavku obsluhuje (relax: bazén, ak je postavený, inak wellness).
    static string ServingBuilding(GuestNeedType type)
    {
        var roster = StaffRoster.Instance;
        foreach (var label in StaffRoster.BuildingsFor(type))
            if (roster == null || roster.IsBuildingAvailable(label))
                return label;
        return null;
    }

    // ------------------------------------------------------------------ pomocné

    static VipGuestMarker VipMarker(GuestServiceManager.ServiceRequest request)
    {
        if (request == null || request.Guest == null) return null;
        var marker = request.Guest.GetComponent<VipGuestMarker>();
        if (marker == null) marker = request.Guest.GetComponentInParent<VipGuestMarker>();
        return marker != null && marker.Personality != null ? marker : null;
    }

    static readonly Dictionary<string, Sprite> portraitCache = new Dictionary<string, Sprite>();

    // Portrét: VIP má vlastný (FR-37), bežný hosť podľa modelu (Resources/UI/Guests/guest_<model>.png).
    static Sprite Portrait(GuestServiceManager.ServiceRequest request, VipGuestMarker vip)
    {
        if (vip != null && vip.Personality.portrait != null) return vip.Personality.portrait;

        string name = request.Guest != null ? request.Guest.gameObject.name : "";
        // koreň hosťa sa volá "Guest_" + meno modelu, napr. "Guest_Guest_Father"
        string model = name.StartsWith("Guest_") ? name.Substring("Guest_".Length) : name;

        if (!portraitCache.TryGetValue(model, out var sprite) || sprite == null)
        {
            sprite = Resources.Load<Sprite>("UI/Guests/guest_" + model);
            if (sprite == null) sprite = StaffUiSprites.Person;
            portraitCache[model] = sprite;
        }
        return sprite;
    }

    static string WishName(GuestNeedType type)
    {
        switch (type)
        {
            case GuestNeedType.Food: return StaffText.T("wish_food", "Jedlo", "Food");
            case GuestNeedType.Drink: return StaffText.T("wish_drink", "Nápoj", "Drink");
            case GuestNeedType.Relax: return StaffText.T("wish_relax", "Relax", "Relax");
            default: return StaffText.T("wish_room", "Izba", "Room");
        }
    }

    static string ServiceIcon(GuestNeedType type)
    {
        switch (type)
        {
            case GuestNeedType.Food: return "UI/Icons/building_restaurant";
            case GuestNeedType.Drink: return "UI/Icons/building_bar";
            case GuestNeedType.Relax: return "UI/Icons/building_pool";
            default: return "UI/Icons/building_hotel";
        }
    }

    // ------------------------------------------------------------------ animácia

    void Update()
    {
        if (root == null || !root.activeSelf) return;

        float target = open ? 1f : 0f;
        slide = Mathf.MoveTowards(slide, target, Time.unscaledDeltaTime * SlideSpeed);
        float e = slide * slide * (3f - 2f * slide);   // smoothstep
        float closedX = -PanelWidth - 2f;
        panel.anchoredPosition = new Vector2(Mathf.Lerp(closedX, 0f, e), CenterY);   // otvorený panel lícuje s ľavým okrajom
        arrow.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(0f, 180f, e));

        // záložka jemne zabliká, keď príde nová požiadavka a panel je zatvorený
        float s = 1f;
        if (tabPulse > 0f)
        {
            tabPulse = Mathf.Max(0f, tabPulse - Time.unscaledDeltaTime * 0.8f);
            s = 1f + Mathf.Sin(Time.unscaledTime * 12f) * 0.06f * tabPulse;
        }
        tab.localScale = new Vector3(s, s, 1f);

        // čakanie / priebeh obsluhy / zvýraznenie nových riadkov
        foreach (var row in rows.Values)
        {
            if (row.flash > 0f)
            {
                row.flash = Mathf.Max(0f, row.flash - Time.unscaledDeltaTime * 1.2f);
                row.background.color = Color.Lerp(Color.white, new Color(1f, 0.95f, 0.6f, 1f), row.flash);
            }
        }

        if (Time.unscaledTime >= nextTick)
        {
            nextTick = Time.unscaledTime + 0.25f;
            foreach (var row in rows.Values) FillDynamic(row);
            UpdateCounts();
        }
    }

    // =====================================================================
    // Stavba UI
    // =====================================================================

    void Build()
    {
        StaffUi.SetupCanvas(gameObject, 95);   // nad ikonkami budov (50), pod HUD (100) a oknami (200+)

        root = StaffUi.CreateUi("Root", transform);
        StaffUi.Stretch((RectTransform)root.transform);

        // panel (vysúva sa zľava)
        var panelGo = StaffUi.CreateUi("Panel", root.transform);
        panel = (RectTransform)panelGo.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 0.5f);
        panel.pivot = new Vector2(0f, 0.5f);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        panel.anchoredPosition = new Vector2(-PanelWidth - 2f, CenterY);
        var panelImage = panelGo.AddComponent<Image>();
        panelImage.sprite = DockedPanelSprite();
        panelImage.type = Image.Type.Sliced;
        var shadow = panelGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -10f);

        title = StaffUi.CreateText("Title", panel, new Vector2(0f, -38f), new Vector2(PanelWidth - 40f, 40f), 28, TitleColor, TextAnchor.MiddleCenter);
        GameTextView.Set(title, () => StaffText.T("requests_title", "POŽIADAVKY HOSTÍ", "GUEST REQUESTS"));
        subtitle = StaffUi.CreateText("Subtitle", panel, new Vector2(0f, -70f), new Vector2(PanelWidth - 40f, 24f), 18, SubColor, TextAnchor.MiddleCenter);

        // zoznam so scrollovaním (najnovšie hore)
        var view = StaffUi.CreateUi("List", panel);
        var viewRect = (RectTransform)view.transform;
        viewRect.anchorMin = new Vector2(0f, 0f);
        viewRect.anchorMax = new Vector2(1f, 1f);
        viewRect.offsetMin = new Vector2(14f, 18f);
        viewRect.offsetMax = new Vector2(-18f, -94f);
        view.AddComponent<RectMask2D>();
        view.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);   // aby šlo scrollovať aj medzi riadkami

        var content = StaffUi.CreateUi("Content", view.transform);
        listContent = (RectTransform)content.transform;
        listContent.anchorMin = new Vector2(0f, 1f);
        listContent.anchorMax = new Vector2(1f, 1f);
        listContent.pivot = new Vector2(0.5f, 1f);
        listContent.anchoredPosition = Vector2.zero;
        listContent.sizeDelta = Vector2.zero;
        var layout = content.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll = view.AddComponent<ScrollRect>();
        scroll.content = listContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        emptyText = StaffUi.CreateText("Empty", view.transform, new Vector2(0f, -60f), new Vector2(PanelWidth - 60f, 30f), 20, SubColor, TextAnchor.MiddleCenter);
        GameTextView.Set(emptyText, () => StaffText.T("requests_empty", "Hostia zatiaľ nič nepotrebujú", "Guests don't need anything yet"));

        // záložka so šípkou (pri pravom okraji panela - keď je panel zasunutý, je pri okraji obrazovky)
        var tabGo = StaffUi.CreateUi("Tab", panel);
        tab = (RectTransform)tabGo.transform;
        tab.anchorMin = tab.anchorMax = new Vector2(1f, 0.5f);
        tab.pivot = new Vector2(0f, 0.5f);
        tab.anchoredPosition = new Vector2(-6f, 0f);
        tab.sizeDelta = new Vector2(TabWidth, TabHeight);
        var tabImage = tabGo.AddComponent<Image>();
        tabImage.sprite = TabSprite();
        tabImage.type = Image.Type.Sliced;
        var tabShadow = tabGo.AddComponent<Shadow>();
        tabShadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        tabShadow.effectDistance = new Vector2(3f, -5f);
        var tabButton = tabGo.AddComponent<Button>();
        tabButton.targetGraphic = tabImage;
        var colors = tabButton.colors;
        colors.highlightedColor = new Color(1f, 0.95f, 0.8f, 1f);
        colors.pressedColor = new Color(0.8f, 0.75f, 0.65f, 1f);
        colors.fadeDuration = 0f;
        tabButton.colors = colors;
        tabButton.onClick.AddListener(Toggle);

        var arrowGo = StaffUi.CreateUi("Arrow", tab);
        arrow = (RectTransform)arrowGo.transform;
        arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0.5f);
        arrow.sizeDelta = new Vector2(40f, 52f);
        var arrowImage = arrowGo.AddComponent<Image>();
        arrowImage.sprite = ArrowSprite();
        arrowImage.raycastTarget = false;

        // červený krúžok s počtom nevybavených požiadaviek
        badge = StaffUi.CreateUi("Badge", tab);
        var br = (RectTransform)badge.transform;
        br.anchorMin = br.anchorMax = new Vector2(1f, 1f);
        br.pivot = new Vector2(0.5f, 0.5f);
        br.anchoredPosition = new Vector2(-2f, -2f);
        br.sizeDelta = new Vector2(40f, 40f);
        var bimg = badge.AddComponent<Image>();
        bimg.sprite = StaffUiSprites.Badge;
        bimg.raycastTarget = false;
        badgeText = StaffUi.CreateText("Count", badge.transform, Vector2.zero, Vector2.zero, 20, Color.white, TextAnchor.MiddleCenter);
        StaffUi.Stretch(badgeText.rectTransform);
        badge.SetActive(false);

        root.SetActive(false);
    }

    Row CreateRow()
    {
        var row = new Row();
        row.root = StaffUi.CreateUi("Request", listContent);
        ((RectTransform)row.root.transform).sizeDelta = new Vector2(0f, RowHeight);
        row.root.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        row.background = row.root.AddComponent<Image>();
        row.background.sprite = RowSprite();
        row.background.type = Image.Type.Sliced;

        // F - portrét hosťa
        var portraitGo = StaffUi.CreateUi("Portrait", row.root.transform);
        var pr = (RectTransform)portraitGo.transform;
        pr.anchorMin = pr.anchorMax = new Vector2(0f, 0.5f);
        pr.pivot = new Vector2(0f, 0.5f);
        pr.anchoredPosition = new Vector2(8f, 0f);
        pr.sizeDelta = new Vector2(70f, 70f);
        row.portrait = portraitGo.AddComponent<Image>();
        row.portrait.preserveAspect = true;
        row.portrait.raycastTarget = false;

        // Z - želanie (ikonka služby, názov, čakanie / kto obsluhuje, priebeh obsluhy)
        var wishGo = StaffUi.CreateUi("Wish", row.root.transform);
        var wr = (RectTransform)wishGo.transform;
        wr.anchorMin = new Vector2(0f, 0.5f);
        wr.anchorMax = new Vector2(1f, 0.5f);
        wr.pivot = new Vector2(0f, 0.5f);
        wr.offsetMin = new Vector2(88f, -32f);
        wr.offsetMax = new Vector2(-152f, 32f);
        var wishBg = wishGo.AddComponent<Image>();
        wishBg.sprite = WishBoxSprite();   // menšie zaoblenie ako LevelBox, aby priebeh nevytŕčal z rohov
        wishBg.type = Image.Type.Sliced;
        wishBg.raycastTarget = false;

        var iconGo = StaffUi.CreateUi("Icon", wishGo.transform);
        var ir = (RectTransform)iconGo.transform;
        ir.anchorMin = ir.anchorMax = new Vector2(0f, 0.5f);
        ir.pivot = new Vector2(0f, 0.5f);
        ir.anchoredPosition = new Vector2(8f, 0f);
        ir.sizeDelta = new Vector2(46f, 46f);
        row.icon = iconGo.AddComponent<Image>();
        row.icon.preserveAspect = true;
        row.icon.raycastTarget = false;

        // texty siahajú len po pravý okraj rámika a pri dlhšom texte (EN/SK) sa zmenšia
        row.wish = StaffUi.CreateRowText(wishGo.transform, "WishText", 62f, 200f, 22, ValueColor, TextAnchor.MiddleLeft);
        StretchInBox(row.wish.rectTransform, 13f, 28f);
        StaffUi.FitText(row.wish, 14);
        row.sub = StaffUi.CreateRowText(wishGo.transform, "Sub", 62f, 220f, 15, SubColor, TextAnchor.MiddleLeft);
        StretchInBox(row.sub.rectTransform, -7f, 20f);
        StaffUi.FitText(row.sub, 10);

        row.progress = StaffUi.CreateUi("Progress", wishGo.transform);
        var tr = (RectTransform)row.progress.transform;
        tr.anchorMin = new Vector2(0f, 0f);
        tr.anchorMax = new Vector2(1f, 0f);
        tr.pivot = new Vector2(0.5f, 0f);
        tr.offsetMin = new Vector2(62f, 7f);
        tr.offsetMax = new Vector2(-16f, 13f);
        var track = row.progress.AddComponent<Image>();
        track.sprite = TrackSprite();
        track.type = Image.Type.Sliced;
        track.color = new Color(0f, 0f, 0f, 0.45f);
        track.raycastTarget = false;
        var fillGo = StaffUi.CreateUi("Fill", row.progress.transform);
        row.progressFill = (RectTransform)fillGo.transform;
        row.progressFill.anchorMin = Vector2.zero;
        row.progressFill.anchorMax = new Vector2(0.3f, 1f);
        row.progressFill.offsetMin = Vector2.zero;
        row.progressFill.offsetMax = Vector2.zero;
        var fill = fillGo.AddComponent<Image>();
        fill.sprite = TrackSprite();
        fill.type = Image.Type.Sliced;
        fill.color = OkColor;
        fill.raycastTarget = false;
        row.progress.SetActive(false);

        // P - tlačidlo PERSONÁL (otvorí personál budovy, ktorá požiadavku obsluhuje)
        row.button = StaffUi.CreateButton(row.root.transform, "Staff", "", UpgradePopup.Sprites.Green, Vector2.zero, new Vector2(136f, 56f), 19,
                                          out row.buttonImage, out row.buttonText);
        // nápis drží odstup od okrajov tlačidla a dlhší preklad sa zmenší (nie pretečie)
        StaffUi.FitText(row.buttonText, 11, 10f, 12f);
        var ar = (RectTransform)row.button.transform;
        ar.anchorMin = ar.anchorMax = new Vector2(1f, 0.5f);
        ar.pivot = new Vector2(1f, 0.5f);
        ar.anchoredPosition = new Vector2(-8f, 0f);
        row.button.onClick.AddListener(() => OnStaffClicked(row));

        return row;
    }

    // ------------------------------------------------------------------ sprity

    // Vypnutý Domain Reload: zničený sprite treba spoznať cez Unity "== null".
    static Sprite RowSprite()
    {
        if (rowSprite == null)
            rowSprite = UpgradePopup.Sprites.RoundRect(120, 64, 20f, 2.5f,
                new Color(0f, 0f, 0f, 0.30f), new Color(0.12f, 0.07f, 0.03f, 0.30f),
                new Color(0.93f, 0.72f, 0.28f, 0.45f), new Color(0.93f, 0.72f, 0.28f, 0.6f));
        return rowSprite;
    }

    static Sprite VipRowSprite()
    {
        if (vipRowSprite == null)
            vipRowSprite = UpgradePopup.Sprites.RoundRect(120, 64, 20f, 3.5f,
                new Color(0.36f, 0.24f, 0.06f, 0.75f), new Color(0.5f, 0.34f, 0.08f, 0.75f),
                new Color(1f, 0.78f, 0.28f, 1f), new Color(1f, 0.88f, 0.5f, 1f));
        return vipRowSprite;
    }

    static Sprite TabSprite()
    {
        if (tabSprite == null)
            tabSprite = UpgradePopup.Sprites.RoundRect(64, 96, 18f, 4f,
                new Color(0.16f, 0.1f, 0.06f, 0.98f), new Color(0.28f, 0.18f, 0.1f, 0.98f),
                new Color(0.93f, 0.72f, 0.28f, 1f), new Color(1f, 0.9f, 0.55f, 1f));
        return tabSprite;
    }

    // Panel prilepený k ľavému okraju obrazovky: pravá polovica sprite-u UpgradePopup.Sprites.Panel
    // (vľavo rovná hrana bez rámu a zaoblenia, vpravo zaoblené rohy).
    static Sprite DockedPanelSprite()
    {
        if (dockedPanelSprite == null || dockedPanelSprite.texture == null)
        {
            var source = UpgradePopup.Sprites.Panel;
            var tex = source.texture;
            float half = tex.width * 0.5f;
            dockedPanelSprite = Sprite.Create(tex, new Rect(half, 0f, tex.width - half, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
                                              SpriteMeshType.FullRect, new Vector4(0f, source.border.y, source.border.z, source.border.w));
        }
        return dockedPanelSprite;
    }

    static Sprite WishBoxSprite()
    {
        if (wishBoxSprite == null)
            wishBoxSprite = UpgradePopup.Sprites.RoundRect(120, 64, 14f, 3f,
                new Color(0f, 0f, 0f, 0.3f), new Color(0f, 0f, 0f, 0.26f),
                new Color(0.93f, 0.72f, 0.28f, 0.6f), new Color(0.93f, 0.72f, 0.28f, 0.6f));
        return wishBoxSprite;
    }

    // Text roztiahnutý od x = 62 po pravý okraj rámika (14 px odstup), y = stred, h = výška.
    static void StretchInBox(RectTransform rect, float y, float height)
    {
        rect.anchorMin = new Vector2(0f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.offsetMin = new Vector2(62f, y - height * 0.5f);
        rect.offsetMax = new Vector2(-14f, y + height * 0.5f);
    }

    static Sprite TrackSprite()
    {
        if (trackSprite == null)
            trackSprite = UpgradePopup.Sprites.RoundRect(24, 16, 5f, 0.01f, Color.white, Color.white, Color.white, Color.white);
        return trackSprite;
    }

    // Obrys trojuholníka ▷ (zlatý s tmavým okrajom) ako na náčrte.
    static Sprite ArrowSprite()
    {
        if (arrowSprite != null) return arrowSprite;

        const int W = 80, H = 104;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var a = new Vector2(16f, 12f);
        var b = new Vector2(16f, H - 12f);
        var c = new Vector2(W - 12f, H * 0.5f);
        var gold = new Color(1f, 0.82f, 0.3f, 1f);
        var dark = new Color(0.25f, 0.13f, 0.04f, 1f);
        var pixels = new Color[W * H];
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(SegmentDistance(p, a, b), Mathf.Min(SegmentDistance(p, b, c), SegmentDistance(p, c, a)));
                // čiara hrúbky ~8 px: zlatý stred, tmavý okraj, vyhladené hrany
                float goldA = Mathf.Clamp01(4.5f - d);
                float darkA = Mathf.Clamp01(7f - d);
                var col = Color.Lerp(dark, gold, goldA);
                col.a = darkA;
                pixels[y * W + x] = col;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        arrowSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        return arrowSprite;
    }

    static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }
}
