using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// FR-13 Otvorenie výberu personálu: panel personálu s kartami budov (Hotel, Reštaurácia, Bar, Bazén, Wellness).
//        Otvorí sa klikom na ikonku zamestnanca nad budovou alebo tlačidlom PERSONÁL v HUD.
// FR-14 Prehľad zamestnancov budovy: meno, hodnotenie 1 – 3 hviezdičky, kapacita (koľko hostí naraz)
//        a dostupnosť (Voľný / Obsluhuje 1/2 / Plne obsadený).
// FR-15 Najímanie: pre každú budovu sa dá najať 1 zamestnanec 1★ (50 mincí), 2 s 2★ (120) a 2 s 3★ (250).
//        Konkrétneho zamestnanca k hosťovi priradí hráč pri požiadavke (StaffPicker).
// Celé UI sa vytvára v kóde, v scéne netreba nič nastavovať.
public class StaffPanel : MonoBehaviour
{
    const float PanelWidth = 920f;
    const float PanelHeight = 860f;
    const float RowHeight = 60f;
    const float TabWidth = 160f;
    static readonly Color ErrorColor = new Color(1f, 0.42f, 0.38f, 1f);

    class Row
    {
        public GameObject root;
        public Text name;
        public Image[] stars;
        public Text capacity;
        public Text status;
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
        int maxCount = StaffRoster.StartingStaffPerBuilding;
        for (int s = 1; s <= StaffRoster.MaxStars; s++) maxCount += StaffRoster.HireLimits[s];
        summary.text = StaffText.T("staff_panel_summary_slots", "Zamestnanci: {0} / {1}     Voľné miesta na obsluhu: {2} / {3}",
                                   "Employees: {0} / {1}     Free service slots: {2} / {3}",
                                   count, maxCount, roster.FreeSlotsInBuilding(buildingLabel), roster.CapacityInBuilding(buildingLabel));

        // Zoznam: od najlepšieho hodnotenia, potom podľa poradia najatia
        var list = roster.InBuilding(buildingLabel);
        list.Sort((a, b) => a.stars != b.stars ? b.stars.CompareTo(a.stars) : a.id.CompareTo(b.id));
        SetRowCount(list.Count);
        for (int i = 0; i < list.Count; i++) FillRow(rows[i], list[i]);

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
            hb.label.color = can ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f);
            bool short_ = left > 0 && res != null && res.Coins < cost;
            hb.sub.color = short_ ? ErrorColor : (can ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f));
        }
    }

    void FillRow(Row row, StaffRoster.Employee e)
    {
        row.name.text = e.name;
        StaffUi.SetStars(row.stars, e.stars);
        row.capacity.text = e.Capacity == 1
            ? StaffText.T("staff_capacity_1", "1 hosť naraz", "1 guest at a time")
            : StaffText.T("staff_capacity_n", "{0} hostia naraz", "{0} guests at a time", e.Capacity);

        if (!e.IsBusy)
        {
            row.status.text = StaffText.T("staff_free", "Voľný", "Free");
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
            ShowMessage(StaffText.T("staff_hired_msg2", "{0} teraz pracuje v budove {1}.", "{0} now works in {1}.",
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
        Header(-106f, 170f, TextAnchor.MiddleCenter, "staff_col_rating", "HODNOTENIE", "RATING");
        Header(65f, 170f, TextAnchor.MiddleLeft, "staff_col_capacity", "KAPACITA", "CAPACITY");
        Header(285f, 230f, TextAnchor.MiddleLeft, "staff_col_availability", "DOSTUPNOSŤ", "AVAILABILITY");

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
        GameTextView.Set(StaffUi.CreateText("HireCaption", panel, new Vector2(0f, -598f), new Vector2(860f, 26f), 18, StaffUiSprites.TitleColor, TextAnchor.MiddleCenter),
            () => StaffText.T("staff_hire_caption", "NAJAŤ ZAMESTNANCA", "HIRE AN EMPLOYEE"));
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
        var bg = row.root.AddComponent<Image>();
        bg.sprite = StaffUiSprites.Row;
        bg.type = Image.Type.Sliced;

        row.name = StaffUi.CreateRowText(row.root.transform, "Name", 20f, 230f, 22, StaffUiSprites.ValueColor, TextAnchor.MiddleLeft);
        row.stars = StaffUi.CreateStars(row.root.transform, 280f, 30f, 34f);
        row.capacity = StaffUi.CreateRowText(row.root.transform, "Capacity", 400f, 170f, 18, StaffUiSprites.SubColor, TextAnchor.MiddleLeft);
        row.status = StaffUi.CreateRowText(row.root.transform, "Status", 590f, 230f, 19, StaffUiSprites.FreeColor, TextAnchor.MiddleLeft);
        return row;
    }
}
