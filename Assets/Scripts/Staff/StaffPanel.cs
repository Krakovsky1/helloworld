using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// FR-13 Otvorenie výberu personálu: panel personálu s kartami budov (Hotel, Reštaurácia, Bar, Bazén, Wellness).
//        Otvorí sa klikom na ikonku zamestnanca nad budovou alebo tlačidlom PERSONÁL v HUD.
// FR-14 Prehľad personálu: meno, hodnotenie 1 – 3 hviezdičky, dostupnosť (Voľný / Obsluhuje 1/2 / Plne
//        obsadený, kapacita = koľko hostí naraz) a značky budov H / R / B / P / W. Zvýraznená značka = budova,
//        kde zamestnanec pracuje. Klik na inú značku ho tam presunie (ak práve nikoho neobsluhuje).
//        V zozname sú všetci zamestnanci - najprv tí z otvorenej budovy, potom ostatní.
// FR-15 Najímanie: najatý zamestnanec začne pracovať v otvorenej budove. Limit je spoločný pre rezort
//        (za každú postavenú budovu 1 zamestnanec 1★ za 50 mincí, 2 s 2★ po 120 a 2 s 3★ po 250).
//        Hostí obsluhujú zamestnanci budov automaticky (GuestServiceManager).
// Celé UI sa vytvára v kóde, v scéne netreba nič nastavovať.
public class StaffPanel : MonoBehaviour
{
    const float PanelWidth = 920f;
    const float PanelHeight = 860f;
    const float RowHeight = 60f;
    const float TabWidth = 160f;
    const float BadgeSize = 46f;
    const float BadgeStep = 52f;
    const float BadgeX = 580f;      // ľavý okraj prvej značky v riadku
    static readonly Color ErrorColor = new Color(1f, 0.42f, 0.38f, 1f);

    class Badge
    {
        public string label;
        public Button button;
        public Image ring;
        public Image icon;
    }

    class Row
    {
        public GameObject root;
        public Image background;
        public Text name;
        public Image[] stars;
        public Text status;
        public Badge[] badges;
        public StaffRoster.Employee employee;
    }

    class Tab
    {
        public string label;
        public Button button;
        public Image image;
        public Text text;
    }

    class HireButton
    {
        public int stars;
        public Button button;
        public Image image;
        public Text label;
        public Text sub;
    }

    StaffRoster roster;
    ResortResources subscribedResources;
    string buildingLabel;
    bool built;
    float openAnim;

    GameObject root;
    RectTransform panel;
    Text title;
    Text summary;
    Text hireCaption;
    Text message;
    float messageTimer;
    RectTransform tabsRoot;
    RectTransform listContent;
    readonly List<Row> rows = new List<Row>();
    readonly List<Tab> tabs = new List<Tab>();
    readonly List<HireButton> hireButtons = new List<HireButton>();
    string shownTabs = "";

    public bool IsOpen => root != null && root.activeSelf;
    public string OpenBuilding => IsOpen ? buildingLabel : null;

    public static StaffPanel Create(Transform parent)
    {
        var go = new GameObject("StaffPanel");
        go.transform.SetParent(parent, false);
        var p = go.AddComponent<StaffPanel>();
        return p;
    }

    // NFR-03: prepare expensive procedural sprites after the island's first frame.
    // Open can still build immediately if the player taps during preparation.
    System.Collections.IEnumerator Start()
    {
        yield return null;
        if (built) yield break;
        _ = StaffUiSprites.Panel;
        yield return null;
        if (built) yield break;
        _ = StaffUiSprites.Green;
        _ = StaffUiSprites.WoodButton;
        _ = StaffUiSprites.Gray;
        yield return null;
        if (built) yield break;
        Build();
        yield return null;
        if (IsOpen) yield break;

        // Populate pooled rows while hidden. Open refreshes the current data.
        roster = StaffRoster.Instance;
        if (roster != null && roster.AvailableBuildings().Count > 0)
            Populate();
    }

    /// <summary>FR-13: otvorí panel personálu na karte budovy (Hotel, Restaurant, Bar, Pool, Wellness).</summary>
    public void Open(string label, string displayName = null)
    {
        Build();
        roster = StaffRoster.Instance;
        buildingLabel = label;

        Subscribe(true);
        root.SetActive(true);
        openAnim = 1f;
        panel.localScale = Vector3.one * 0.85f;
        message.gameObject.SetActive(false);
        Refresh();
    }

    public void Close()
    {
        Subscribe(false);
        if (root != null) root.SetActive(false);
    }

    void OnDestroy()
    {
        Subscribe(false);
    }

    void Subscribe(bool on)
    {
        if (roster != null)
        {
            roster.Changed -= Refresh;
            if (on) roster.Changed += Refresh;
        }

        if (subscribedResources != null) subscribedResources.Changed -= Refresh;
        subscribedResources = on ? ResortResources.Instance : null;
        if (subscribedResources != null) subscribedResources.Changed += Refresh;

        GameText.Changed -= Refresh;   // NFR-24: zmena jazyka prekreslí panel
        if (on) GameText.Changed += Refresh;
    }

    // ------------------------------------------------------------------ obsah

    void Refresh()
    {
        if (IsOpen) Populate();
    }

    void Populate()
    {

        if (roster == null)
        {
            title.text = StaffText.T("staff_panel_title_all", "Personál", "Staff");
            summary.text = StaffText.T("staff_unavailable", "Personál nie je dostupný", "Staff is not available");
            SetRowCount(0);
            return;
        }

        // Karty budov (len postavené)
        var available = roster.AvailableBuildings();
        if (!available.Contains(buildingLabel) && available.Count > 0) buildingLabel = available[0];
        RebuildTabs(available);

        string name = StaffText.Building(buildingLabel);
        title.text = StaffText.T("staff_panel_title", "Personál – {0}", "Staff – {0}", name);

        int count = roster.CountInBuilding(buildingLabel);
        summary.text = StaffText.T("staff_panel_summary_move", "V budove: {0}     Voľné miesta na obsluhu: {1} / {2}     Celý personál: {3}",
                                   "In this building: {0}     Free service slots: {1} / {2}     All staff: {3}",
                                   count, roster.FreeSlotsInBuilding(buildingLabel), roster.CapacityInBuilding(buildingLabel),
                                   roster.Employees.Count);
        hireCaption.text = StaffText.T("staff_hire_caption_to", "NAJAŤ ZAMESTNANCA DO BUDOVY {0}", "HIRE AN EMPLOYEE FOR {0}",
                                       name.ToUpperInvariant());

        // Zoznam: najprv zamestnanci otvorenej budovy, potom ostatní (podľa poradia budov),
        // v rámci budovy od najlepšieho hodnotenia, potom podľa poradia najatia.
        var list = new List<StaffRoster.Employee>(roster.Employees);
        list.Sort((a, b) =>
        {
            int ga = a.building == buildingLabel ? -1 : System.Array.IndexOf(StaffRoster.AllBuildings, a.building);
            int gb = b.building == buildingLabel ? -1 : System.Array.IndexOf(StaffRoster.AllBuildings, b.building);
            if (ga != gb) return ga.CompareTo(gb);
            return a.stars != b.stars ? b.stars.CompareTo(a.stars) : a.id.CompareTo(b.id);
        });
        SetRowCount(list.Count);
        for (int i = 0; i < list.Count; i++) FillRow(rows[i], list[i], available);

        // Najímanie
        var res = ResortResources.Instance;
        foreach (var hb in hireButtons)
        {
            int left = roster.HiresLeft(buildingLabel, hb.stars);
            int cost = StaffRoster.HireCost(hb.stars);
            bool can = roster.CanHire(buildingLabel, hb.stars, out _);
            hb.label.text = StaffText.T("staff_hire_price", "za {0}", "for {0}", cost);
            hb.sub.text = left > 0
                ? StaffText.T("staff_hire_left", "zostáva {0}", "{0} left", left)
                : StaffText.T("staff_hire_none", "už nie je k dispozícii", "none left");
            hb.image.sprite = can ? StaffUiSprites.Green : StaffUiSprites.Gray;
            // NFR-07: hlavná akcia panelu personálu je najatie (ak je možné)
            if (can) PrimaryButton.Ensure(hb.button);
            else PrimaryButton.Clear(hb.button);
            hb.label.color = can ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f);
            bool short_ = left > 0 && res != null && res.Coins < cost;
            hb.sub.color = short_ ? ErrorColor : (can ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f));
        }
    }

    void FillRow(Row row, StaffRoster.Employee e, List<string> available)
    {
        row.employee = e;
        row.root.name = "Employee_" + e.id;
        bool here = e.building == buildingLabel;
        row.name.text = e.name;
        row.name.color = here ? StaffUiSprites.ValueColor : StaffUiSprites.SubColor;
        row.background.color = here ? Color.white : new Color(1f, 1f, 1f, 0.55f);
        StaffUi.SetStars(row.stars, e.stars);

        if (!e.IsBusy)
        {
            row.status.text = e.Capacity == 1
                ? StaffText.T("staff_free_cap1", "Voľný · 1 hosť", "Free · 1 guest")
                : StaffText.T("staff_free_capn", "Voľný · {0} hostia", "Free · {0} guests", e.Capacity);
            row.status.color = StaffUiSprites.FreeColor;
        }
        else if (e.FreeSlots > 0)
        {
            row.status.text = StaffText.T("staff_serving_n", "Obsluhuje {0}/{1}", "Serving {0}/{1}", e.usedSlots, e.Capacity);
            row.status.color = StaffUiSprites.TitleColor;
        }
        else
        {
            row.status.text = StaffText.T("staff_full", "Plne obsadený", "Fully busy");
            row.status.color = StaffUiSprites.BusyColor;
        }

        // značky budov: zvýraznená = tu pracuje, ostatné = presun (nepostavené budovy sú skryté)
        foreach (var b in row.badges)
        {
            bool built = available.Contains(b.label);
            bool current = e.building == b.label;
            b.button.gameObject.SetActive(built || current);
            b.button.interactable = built && !current;
            b.ring.enabled = current;
            float alpha = current ? 1f : e.IsBusy ? 0.3f : 0.6f;
            b.icon.color = new Color(1f, 1f, 1f, alpha);
        }
    }

    void OnBadgeClicked(Row row, string label)
    {
        var e = row.employee;
        if (roster == null || e == null || e.building == label) return;

        if (!roster.CanMove(e, label, out string reason))
        {
            ShowMessage(reason, StaffUiSprites.TitleColor);
            return;
        }

        if (roster.TryMove(e, label))
            ShowMessage(StaffText.T("staff_moved_msg", "{0} teraz pracuje v budove {1}.", "{0} now works in {1}.",
                                    e.name, StaffText.Building(label)), StaffUiSprites.FreeColor);
    }

    void RebuildTabs(List<string> available)
    {
        string key = string.Join(",", available);
        if (key != shownTabs)
        {
            shownTabs = key;
            foreach (var t in tabs) Destroy(t.button.gameObject);
            tabs.Clear();

            float start = -(available.Count - 1) * (TabWidth + 10f) * 0.5f;
            for (int i = 0; i < available.Count; i++)
            {
                var tab = new Tab { label = available[i] };
                tab.button = StaffUi.CreateButton(tabsRoot, "Tab" + available[i], "", StaffUiSprites.WoodButton,
                    new Vector2(start + i * (TabWidth + 10f), -26f), new Vector2(TabWidth, 52f), 19, out tab.image, out tab.text);
                string l = available[i];
                tab.button.onClick.AddListener(() => SelectBuilding(l));
                tabs.Add(tab);
            }
        }

        foreach (var t in tabs)
        {
            bool selected = t.label == buildingLabel;
            t.text.text = StaffText.Building(t.label) + "  " + roster.CountInBuilding(t.label);
            t.image.sprite = selected ? StaffUiSprites.Green : StaffUiSprites.WoodButton;
            t.text.color = selected ? Color.white : StaffUiSprites.ValueColor;
        }
    }

    void SelectBuilding(string label)
    {
        buildingLabel = label;
        message.gameObject.SetActive(false);
        Refresh();
    }

    void OnHireClicked(HireButton hb)
    {
        if (roster == null) return;
        if (!roster.CanHire(buildingLabel, hb.stars, out string reason))
        {
            ShowMessage(reason, StaffUiSprites.TitleColor);
            return;
        }

        var e = roster.TryHire(buildingLabel, hb.stars);
        if (e != null)
            ShowMessage(StaffText.T("staff_hired_msg3", "{0} najatý – pracuje v budove {1}.", "{0} hired – works in {1}.",
                                    e.name, StaffText.Building(buildingLabel)), StaffUiSprites.FreeColor);
        else
            ShowMessage(StaffText.T("staff_hire_failed", "Zamestnanca sa nepodarilo najať.", "The employee could not be hired."), ErrorColor);
    }

    void ShowMessage(string text, Color color)
    {
        message.text = text;
        message.color = color;
        message.gameObject.SetActive(true);
        messageTimer = 3f;
    }

    void Update()
    {
        if (!IsOpen) return;

        panel.localScale = Vector3.one * StaffUi.OpenScale(ref openAnim);

        if (messageTimer > 0f)
        {
            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer <= 0f) message.gameObject.SetActive(false);
        }

        if (StaffUi.EscapePressed()) Close();
    }

    // =====================================================================
    // Stavba UI
    // =====================================================================

    void Build()
    {
        if (built) return;
        built = true;

        StaffUi.SetupCanvas(gameObject, 210);   // nad HUD, ikonkami budov aj oknom vylepšenia

        // stmavenie - blokuje kliky do hry
        root = StaffUi.CreateUi("Root", transform);
        StaffUi.Stretch((RectTransform)root.transform);
        root.AddComponent<Image>().color = new Color(0.04f, 0.02f, 0.01f, 0.55f);

        var panelGo = StaffUi.CreateUi("Panel", root.transform);
        panel = (RectTransform)panelGo.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = new Vector2(0f, -20f);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        var panelImage = panelGo.AddComponent<Image>();
        panelImage.sprite = StaffUiSprites.Panel;
        panelImage.type = Image.Type.Sliced;
        var shadow = panelGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -12f);

        var badgeGo = StaffUi.CreateUi("Badge", panel);
        StaffUi.Place(badgeGo, new Vector2(0f, 0f), new Vector2(110f, 110f));
        var badge = badgeGo.AddComponent<Image>();
        badge.sprite = StaffUiSprites.Person;
        badge.raycastTarget = false;

        title = StaffUi.CreateText("Title", panel, new Vector2(0f, -92f), new Vector2(860f, 52f), 38, StaffUiSprites.TitleColor, TextAnchor.MiddleCenter);

        var tabsGo = StaffUi.CreateUi("Tabs", panel);
        StaffUi.Place(tabsGo, new Vector2(0f, -158f), new Vector2(880f, 52f));
        tabsRoot = (RectTransform)tabsGo.transform;

        summary = StaffUi.CreateText("Summary", panel, new Vector2(0f, -214f), new Vector2(860f, 28f), 20, StaffUiSprites.SubColor, TextAnchor.MiddleCenter);

        // hlavička stĺpcov (riadok zoznamu začína na x = -420)
        Header(-300f, 200f, TextAnchor.MiddleLeft, "staff_col_employee", "ZAMESTNANEC", "EMPLOYEE");
        Header(-128f, 160f, TextAnchor.MiddleCenter, "staff_col_rating", "HODNOTENIE", "RATING");
        Header(40f, 200f, TextAnchor.MiddleLeft, "staff_col_availability", "DOSTUPNOSŤ", "AVAILABILITY");
        Header(BadgeX - 420f + (BadgeStep * (StaffRoster.AllBuildings.Length - 1) + BadgeSize) * 0.5f, 270f, TextAnchor.MiddleCenter,
               "staff_col_building", "PRACUJE V (klik = presun)", "WORKS IN (click = move)");

        // zoznam so scrollovaním
        var view = StaffUi.CreateUi("List", panel);
        StaffUi.Place(view, new Vector2(0f, -420f), new Vector2(840f, 300f));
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

        var scroll = view.AddComponent<ScrollRect>();
        scroll.content = listContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // najímanie
        hireCaption = StaffUi.CreateText("HireCaption", panel, new Vector2(0f, -598f), new Vector2(860f, 26f), 18, StaffUiSprites.TitleColor, TextAnchor.MiddleCenter);
        for (int s = 1; s <= StaffRoster.MaxStars; s++)
        {
            var hb = new HireButton { stars = s };
            hb.button = StaffUi.CreateButton(panel, "Hire" + s, "", StaffUiSprites.Green, new Vector2((s - 2) * 280f, -655f),
                                             new Vector2(260f, 76f), 24, out hb.image, out hb.label);
            // hore: hviezdičky (obrázky - písmo nemusí mať znak ★) a cena vedľa nich, dole: koľko ešte zostáva
            const float StarSize = 24f, PriceWidth = 78f;
            float rowWidth = s * StarSize + 8f + PriceWidth;
            float start = -rowWidth * 0.5f;
            for (int i = 0; i < s; i++)
            {
                var star = StaffUi.CreateUi("Star" + i, hb.button.transform);
                var sr = (RectTransform)star.transform;
                sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 1f);
                sr.pivot = new Vector2(0.5f, 0.5f);
                sr.anchoredPosition = new Vector2(start + StarSize * 0.5f + i * StarSize, -26f);
                sr.sizeDelta = new Vector2(StarSize, StarSize);
                var img = star.AddComponent<Image>();
                img.sprite = StaffUiSprites.StarFull;
                img.raycastTarget = false;
            }
            var labelRect = hb.label.rectTransform;
            labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 1f);
            labelRect.pivot = new Vector2(0f, 0.5f);
            labelRect.anchoredPosition = new Vector2(start + s * StarSize + 8f, -26f);
            labelRect.sizeDelta = new Vector2(PriceWidth + 40f, 32f);
            hb.label.alignment = TextAnchor.MiddleLeft;
            hb.sub = StaffUi.CreateText("Sub", hb.button.transform, Vector2.zero, new Vector2(250f, 24f), 16, Color.white, TextAnchor.MiddleCenter);
            var subRect = hb.sub.rectTransform;
            subRect.anchorMin = subRect.anchorMax = new Vector2(0.5f, 0f);
            subRect.anchoredPosition = new Vector2(0f, 20f);
            var captured = hb;
            hb.button.onClick.AddListener(() => OnHireClicked(captured));
            hireButtons.Add(hb);
        }

        message = StaffUi.CreateText("Message", panel, new Vector2(0f, -722f), new Vector2(860f, 28f), 20, StaffUiSprites.FreeColor, TextAnchor.MiddleCenter);
        message.gameObject.SetActive(false);

        var close = StaffUi.CreateButton(panel, "CloseButton", "", StaffUiSprites.WoodButton, new Vector2(0f, -790f), new Vector2(280f, 64f), 26, out _, out Text closeLabel);
        GameTextView.Set(closeLabel, () => GameText.Get("close"));
        close.onClick.AddListener(Close);

        root.SetActive(false);
    }

    void Header(float x, float width, TextAnchor align, string key, string sk, string en)
    {
        var text = StaffUi.CreateText("Head_" + key, panel, new Vector2(x, -252f), new Vector2(width, 26f), 17, StaffUiSprites.TitleColor, align);
        GameTextView.Set(text, () => StaffText.T(key, sk, en));
    }

    void SetRowCount(int count)
    {
        while (rows.Count < count) rows.Add(CreateRow(rows.Count));
        for (int i = 0; i < rows.Count; i++) rows[i].root.SetActive(i < count);
    }

    Row CreateRow(int index)
    {
        var row = new Row();
        row.root = StaffUi.CreateUi("Row" + index, listContent);
        ((RectTransform)row.root.transform).sizeDelta = new Vector2(0f, RowHeight);
        row.root.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        row.background = row.root.AddComponent<Image>();
        row.background.sprite = StaffUiSprites.Row;
        row.background.type = Image.Type.Sliced;

        row.name = StaffUi.CreateRowText(row.root.transform, "Name", 20f, 210f, 22, StaffUiSprites.ValueColor, TextAnchor.MiddleLeft);
        StaffUi.FitText(row.name, 14);
        row.stars = StaffUi.CreateStars(row.root.transform, 258f, 28f, 32f);
        row.status = StaffUi.CreateRowText(row.root.transform, "Status", 360f, 205f, 18, StaffUiSprites.FreeColor, TextAnchor.MiddleLeft);
        StaffUi.FitText(row.status, 12);

        var labels = StaffRoster.AllBuildings;
        row.badges = new Badge[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            var badge = new Badge { label = labels[i] };
            var go = StaffUi.CreateUi("Move_" + labels[i], row.root.transform);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(BadgeX + i * BadgeStep, 0f);
            rect.sizeDelta = new Vector2(BadgeSize, BadgeSize);

            // zelený krúžok = tu pracuje
            badge.ring = go.AddComponent<Image>();
            badge.ring.sprite = StaffUiSprites.Green;
            badge.ring.type = Image.Type.Sliced;

            var iconGo = StaffUi.CreateUi("Icon", go.transform);
            var ir = (RectTransform)iconGo.transform;
            ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 0.5f);
            ir.pivot = new Vector2(0.5f, 0.5f);
            ir.anchoredPosition = Vector2.zero;
            ir.sizeDelta = new Vector2(BadgeSize - 8f, BadgeSize - 8f);
            badge.icon = iconGo.AddComponent<Image>();
            badge.icon.sprite = BuildingIcon(labels[i]);
            badge.icon.preserveAspect = true;

            badge.button = go.AddComponent<Button>();
            badge.button.targetGraphic = badge.icon;
            var colors = badge.button.colors;
            colors.highlightedColor = new Color(1f, 0.95f, 0.75f, 1f);
            colors.pressedColor = new Color(0.8f, 0.78f, 0.72f, 1f);
            colors.disabledColor = Color.white;   // farbu riadi FillRow (zvýraznená / priesvitná)
            colors.fadeDuration = 0f;
            badge.button.colors = colors;

            var capturedRow = row;
            string label = labels[i];
            badge.button.onClick.AddListener(() => OnBadgeClicked(capturedRow, label));
            row.badges[i] = badge;
        }
        return row;
    }

    // Ikonky budov ako nad budovami (krémový krúžok s písmenom H / R / B / P / W).
    static Sprite BuildingIcon(string label)
    {
        string file;
        switch (label)
        {
            case "Restaurant": file = "building_restaurant"; break;
            case "Bar": file = "building_bar"; break;
            case "Pool": file = "building_pool"; break;
            case "Wellness": file = "building_wellness"; break;
            default: file = "building_hotel"; break;
        }
        var sprite = Resources.Load<Sprite>("UI/Icons/" + file);
        return sprite != null ? sprite : StaffUiSprites.Chip;
    }
}
