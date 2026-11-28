using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// FR-13 Otvorenie výberu personálu: panel sa otvorí pre konkrétnu budovu (klik na ikonku nad budovou).
// FR-14 Prehľad zamestnancov: každý zamestnanec má meno, hodnotenie hviezdičkami a dostupnosť.
// FR-15 Priradenie zamestnanca: pri voľnom zamestnancovi je tlačidlo PRIDELIŤ,
//        pri zamestnancovi, ktorý pracuje v tejto budove, tlačidlo ODOBRAŤ.
//        Kým zamestnanec obsluhuje hosťa, ODOBRAŤ je sivé (odobrať sa dá až po dokončení obsluhy).
// Celé UI sa vytvára v kóde (rovnako ako UpgradePopup), v scéne netreba nič nastavovať.
public class StaffPanel : MonoBehaviour
{
    const float PanelWidth = 900f;
    const float PanelHeight = 760f;
    const float RowHeight = 66f;
    static readonly Color ErrorColor = new Color(1f, 0.42f, 0.38f, 1f);

    class Row
    {
        public GameObject root;
        public Text name;
        public Image[] stars = new Image[5];
        public Text status;
        public Button assign;
        public Image assignImage;
        public Text assignText;
        public StaffRoster.Employee employee;
    }

    StaffRoster roster;
    string buildingLabel;
    string buildingName;
    bool built;
    float openAnim;

    GameObject root;
    RectTransform panel;
    Text title;
    Text subtitle;
    Text message;
    float messageTimer;
    RectTransform listContent;
    readonly List<Row> rows = new List<Row>();

    public bool IsOpen => root != null && root.activeSelf;
    public string OpenBuilding => IsOpen ? buildingLabel : null;

    public static StaffPanel Create(Transform parent)
    {
        var go = new GameObject("StaffPanel");
        go.transform.SetParent(parent, false);
        var p = go.AddComponent<StaffPanel>();
        p.Build();
        return p;
    }

    /// <summary>FR-13: otvorí panel personálu pre budovu (label: Hotel, Restaurant, Bar, Pool, Wellness).</summary>
    public void Open(string label, string displayName)
    {
        Build();
        roster = StaffRoster.Instance;
        buildingLabel = label;
        buildingName = displayName;

        if (roster != null)
        {
            roster.Changed -= Refresh;
            roster.Changed += Refresh;
        }
        GameText.Changed -= Refresh;   // NFR-24: zmena jazyka prekreslí zoznam
        GameText.Changed += Refresh;

        root.SetActive(true);
        openAnim = 1f;
        panel.localScale = Vector3.one * 0.85f;
        message.gameObject.SetActive(false);
        Refresh();
    }

    public void Close()
    {
        if (roster != null) roster.Changed -= Refresh;
        GameText.Changed -= Refresh;
        if (root != null) root.SetActive(false);
    }

    void OnDestroy()
    {
        if (roster != null) roster.Changed -= Refresh;
        GameText.Changed -= Refresh;
    }

    // FR-14: zoradenie – voľní (od najlepšieho hodnotenia), pracujúci tu, pracujúci tu a obsluhujúci,
    // pridelení inde, dočasne obsluhujúci.
    static int SortKey(StaffRoster.Employee e, string building)
    {
        if (e.availability == StaffRoster.Availability.Free) return 0;
        if (e.building == building) return e.busy ? 2 : 1;
        if (e.availability == StaffRoster.Availability.Assigned) return 3;
        return 4;
    }

    void Refresh()
    {
        if (!IsOpen) return;

        buildingName = StaffText.Building(buildingLabel);   // aj po zmene jazyka
        title.text = StaffText.T("staff_panel_title", "Personál – {0}", "Staff – {0}", buildingName);

        if (roster == null || roster.Staff == null)
        {
            subtitle.text = StaffText.T("staff_unavailable", "Personál nie je dostupný", "Staff is not available");
            SetRowCount(0);
            return;
        }

        int here = roster.CountInBuilding(buildingLabel);
        subtitle.text = StaffText.T("staff_panel_summary", "V tejto budove: {0}     Voľní: {1} z {2}",
                                    "In this building: {0}     Free: {1} of {2}", here, roster.FreeCount, roster.Employees.Count);

        var list = new List<StaffRoster.Employee>(roster.Employees);
        list.Sort((a, b) =>
        {
            int ka = SortKey(a, buildingLabel), kb = SortKey(b, buildingLabel);
            if (ka != kb) return ka.CompareTo(kb);
            if (a.stars != b.stars) return b.stars.CompareTo(a.stars);
            return a.id.CompareTo(b.id);
        });

        SetRowCount(list.Count);
        for (int i = 0; i < list.Count; i++)
            FillRow(rows[i], list[i]);
    }

    void FillRow(Row row, StaffRoster.Employee e)
    {
        row.employee = e;
        row.name.text = e.name;
        for (int s = 0; s < 5; s++)
            row.stars[s].sprite = s < e.stars ? StaffUiSprites.StarFull : StaffUiSprites.StarEmpty;

        bool here = e.building == buildingLabel;
        row.assign.gameObject.SetActive(false);

        switch (e.availability)
        {
            case StaffRoster.Availability.Free:
                row.status.text = StaffText.T("staff_free", "Voľný", "Free");
                row.status.color = StaffUiSprites.FreeColor;
                ShowButton(row, StaffText.T("staff_assign", "PRIDELIŤ", "ASSIGN"), StaffUiSprites.Green, Color.white);
                break;

            case StaffRoster.Availability.Assigned when here:
                if (e.busy)
                {
                    row.status.text = StaffText.T("staff_serving", "Obsluhuje hosťa", "Serving a guest");
                    row.status.color = StaffUiSprites.BusyColor;
                }
                else
                {
                    row.status.text = StaffText.T("staff_works_here", "Pracuje tu", "Works here");
                    row.status.color = StaffUiSprites.TitleColor;
                }
                bool canRemove = roster.CanRemove(e, out _);
                // Sivé tlačidlo sa dá stlačiť – vysvetlí, prečo sa zamestnanec teraz odobrať nedá.
                ShowButton(row, StaffText.T("staff_remove", "ODOBRAŤ", "REMOVE"), canRemove ? StaffUiSprites.WoodButton : StaffUiSprites.Gray,
                           canRemove ? StaffUiSprites.ValueColor : new Color(0.85f, 0.85f, 0.85f, 1f));
                break;

            case StaffRoster.Availability.Assigned:
                // pridelený v inej budove – odobrať sa dá v paneli tej budovy
                row.status.text = StaffText.T("staff_assigned_to", "Pridelený: {0}", "Assigned: {0}", StaffText.Building(e.building));
                row.status.color = StaffUiSprites.BusyColor;
                break;

            default:
                // dočasná obsluha požiadavky (GuestServiceUI) – po skončení sa vráti medzi voľných sám
                row.status.text = StaffText.T("staff_serving", "Obsluhuje hosťa", "Serving a guest");
                row.status.color = StaffUiSprites.BusyColor;
                break;
        }
    }

    static void ShowButton(Row row, string label, Sprite sprite, Color textColor)
    {
        row.assign.gameObject.SetActive(true);
        row.assign.interactable = true;
        row.assignText.text = label;
        row.assignText.color = textColor;
        row.assignImage.sprite = sprite;
    }

    void OnRowButton(Row row)
    {
        if (roster == null || row.employee == null) return;
        var e = row.employee;

        if (e.availability == StaffRoster.Availability.Free)
        {
            if (roster.Assign(e, buildingLabel))
                ShowMessage(StaffText.T("staff_assigned_msg", "{0} teraz pracuje v budove {1}.", "{0} now works in {1}.", e.name, buildingName),
                            StaffUiSprites.FreeColor);
            else
                ShowMessage(StaffText.T("staff_assign_failed", "Zamestnanca sa nepodarilo prideliť.", "The employee could not be assigned."), ErrorColor);
            return;
        }

        if (e.building == buildingLabel)
        {
            if (!roster.CanRemove(e, out string reason))
            {
                ShowMessage(reason, StaffUiSprites.TitleColor);
                return;
            }
            if (roster.Remove(e))
                ShowMessage(StaffText.T("staff_removed_msg", "{0} už nepracuje v budove {1} a je voľný.", "{0} no longer works in {1} and is free.", e.name, buildingName),
                            StaffUiSprites.FreeColor);
            else
                ShowMessage(StaffText.T("staff_remove_failed", "Zamestnanca sa nepodarilo odobrať.", "The employee could not be removed."), ErrorColor);
        }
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

        if (openAnim > 0f)
        {
            openAnim = Mathf.Max(0f, openAnim - Time.unscaledDeltaTime * 7f);
            float t = 1f - openAnim;
            float back = 1f + 2.70158f * Mathf.Pow(t - 1f, 3f) + 1.70158f * Mathf.Pow(t - 1f, 2f);
            panel.localScale = Vector3.one * (0.85f + 0.15f * back);
        }

        if (messageTimer > 0f)
        {
            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer <= 0f) message.gameObject.SetActive(false);
        }

        if (EscapePressed()) Close();
    }

    static bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    // =====================================================================
    // Stavba UI
    // =====================================================================

    void Build()
    {
        if (built) return;
        built = true;

        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 210;   // nad HUD, ikonkami budov aj oknom vylepšenia

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        // stmavenie – blokuje kliky do hry
        root = CreateUi("Root", transform);
        Stretch((RectTransform)root.transform);
        root.AddComponent<Image>().color = new Color(0.04f, 0.02f, 0.01f, 0.55f);

        var panelGo = CreateUi("Panel", root.transform);
        panel = (RectTransform)panelGo.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        var panelImage = panelGo.AddComponent<Image>();
        panelImage.sprite = StaffUiSprites.Panel;
        panelImage.type = Image.Type.Sliced;
        var shadow = panelGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -12f);

        // ikonka zamestnanca prekrývajúca horný okraj
        var badgeGo = CreateUi("Badge", panel);
        Place(badgeGo, new Vector2(0f, 0f), new Vector2(120f, 120f));
        var badge = badgeGo.AddComponent<Image>();
        badge.sprite = StaffUiSprites.Person;
        badge.raycastTarget = false;

        title = CreateText("Title", panel, new Vector2(0f, -100f), new Vector2(820f, 56f), 40, StaffUiSprites.TitleColor, TextAnchor.MiddleCenter);
        subtitle = CreateText("Subtitle", panel, new Vector2(0f, -142f), new Vector2(820f, 30f), 21, StaffUiSprites.SubColor, TextAnchor.MiddleCenter);

        // hlavička stĺpcov
        GameTextView.Set(CreateText("HeadName", panel, new Vector2(-250f, -186f), new Vector2(260f, 26f), 17, StaffUiSprites.TitleColor, TextAnchor.MiddleLeft), () => StaffText.T("staff_col_employee", "ZAMESTNANEC", "EMPLOYEE"));
        GameTextView.Set(CreateText("HeadStars", panel, new Vector2(-62f, -186f), new Vector2(200f, 26f), 17, StaffUiSprites.TitleColor, TextAnchor.MiddleCenter), () => StaffText.T("staff_col_rating", "HODNOTENIE", "RATING"));
        GameTextView.Set(CreateText("HeadStatus", panel, new Vector2(152f, -186f), new Vector2(200f, 26f), 17, StaffUiSprites.TitleColor, TextAnchor.MiddleLeft), () => StaffText.T("staff_col_availability", "DOSTUPNOSŤ", "AVAILABILITY"));

        // zoznam so scrollovaním (max. 20 zamestnancov)
        var view = CreateUi("List", panel);
        Place(view, new Vector2(0f, -425f), new Vector2(820f, 440f));
        view.AddComponent<RectMask2D>();
        var viewImage = view.AddComponent<Image>();
        viewImage.color = new Color(0f, 0f, 0f, 0.001f);   // aby šlo scrollovať aj medzi riadkami

        var content = CreateUi("Content", view.transform);
        listContent = (RectTransform)content.transform;
        listContent.anchorMin = new Vector2(0f, 1f);
        listContent.anchorMax = new Vector2(1f, 1f);
        listContent.pivot = new Vector2(0.5f, 1f);
        listContent.anchoredPosition = Vector2.zero;
        listContent.sizeDelta = new Vector2(0f, 0f);
        var layout = content.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = content.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = view.AddComponent<ScrollRect>();
        scroll.content = listContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        message = CreateText("Message", panel, new Vector2(0f, -665f), new Vector2(820f, 28f), 20, StaffUiSprites.FreeColor, TextAnchor.MiddleCenter);
        message.gameObject.SetActive(false);

        var close = CreateButton(panel, "CloseButton", "", StaffUiSprites.WoodButton, new Vector2(0f, -712f), new Vector2(280f, 64f), 26, out _, out Text closeLabel);
        GameTextView.Set(closeLabel, () => GameText.Get("close"));
        close.onClick.AddListener(Close);

        root.SetActive(false);
    }

    void SetRowCount(int count)
    {
        while (rows.Count < count) rows.Add(CreateRow(rows.Count));
        for (int i = 0; i < rows.Count; i++) rows[i].root.SetActive(i < count);
    }

    Row CreateRow(int index)
    {
        var row = new Row();
        row.root = CreateUi("Row" + index, listContent);
        var rect = (RectTransform)row.root.transform;
        rect.sizeDelta = new Vector2(0f, RowHeight);
        var le = row.root.AddComponent<LayoutElement>();
        le.preferredHeight = RowHeight;
        var bg = row.root.AddComponent<Image>();
        bg.sprite = StaffUiSprites.Row;
        bg.type = Image.Type.Sliced;

        row.name = CreateRowText(row.root.transform, "Name", 20f, 250f, 23, StaffUiSprites.ValueColor, TextAnchor.MiddleLeft);

        for (int s = 0; s < 5; s++)
        {
            var star = CreateUi("Star" + s, row.root.transform);
            var sr = (RectTransform)star.transform;
            sr.anchorMin = sr.anchorMax = new Vector2(0f, 0.5f);
            sr.pivot = new Vector2(0.5f, 0.5f);
            sr.anchoredPosition = new Vector2(280f + s * 34f, 0f);
            sr.sizeDelta = new Vector2(32f, 32f);
            row.stars[s] = star.AddComponent<Image>();
            row.stars[s].raycastTarget = false;
        }

        row.status = CreateRowText(row.root.transform, "Status", 462f, 196f, 19, StaffUiSprites.FreeColor, TextAnchor.MiddleLeft);

        row.assign = CreateButton(row.root.transform, "Assign", "PRIDELIŤ", StaffUiSprites.Green, Vector2.zero, new Vector2(140f, 48f), 20,
                                  out row.assignImage, out row.assignText);
        var ar = (RectTransform)row.assign.transform;
        ar.anchorMin = ar.anchorMax = new Vector2(1f, 0.5f);
        ar.pivot = new Vector2(1f, 0.5f);
        ar.anchoredPosition = new Vector2(-12f, 0f);
        row.assignText.color = Color.white;
        row.assign.onClick.AddListener(() => OnRowButton(row));

        return row;
    }

    // ---------- pomocné ----------

    static GameObject CreateUi(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static void Place(GameObject go, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static Text CreateText(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor align)
    {
        var go = CreateUi(name, parent);
        Place(go, position, size);
        var text = go.AddComponent<Text>();
        SetupText(text, fontSize, color, align);
        AddOutline(go, fontSize >= 30 ? 2f : 1.4f);
        return text;
    }

    static Text CreateRowText(Transform parent, string name, float x, float width, int fontSize, Color color, TextAnchor align)
    {
        var go = CreateUi(name, parent);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = new Vector2(x, 0f);
        rect.sizeDelta = new Vector2(width, 40f);
        var text = go.AddComponent<Text>();
        SetupText(text, fontSize, color, align);
        AddOutline(go, 1.4f);
        return text;
    }

    static Button CreateButton(Transform parent, string name, string label, Sprite sprite, Vector2 position, Vector2 size, int fontSize,
                               out Image image, out Text text)
    {
        var go = CreateUi(name, parent);
        Place(go, position, size);
        image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        var shadow = go.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.4f);
        shadow.effectDistance = new Vector2(0f, -5f);

        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1f, 0.97f, 0.88f, 1f);
        colors.pressedColor = new Color(0.8f, 0.78f, 0.72f, 1f);
        colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 1f);
        button.colors = colors;

        var labelGo = CreateUi("Label", go.transform);
        Stretch((RectTransform)labelGo.transform);
        text = labelGo.AddComponent<Text>();
        SetupText(text, fontSize, StaffUiSprites.ValueColor, TextAnchor.MiddleCenter);
        text.text = label;
        AddOutline(labelGo, 1.4f);
        return button;
    }

    static void SetupText(Text text, int size, Color color, TextAnchor align)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", size);
        text.font = font;
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.color = color;
        text.alignment = align;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
    }

    static void AddOutline(GameObject target, float distance)
    {
        var outline = target.AddComponent<Outline>();
        outline.effectColor = StaffUiSprites.OutlineColor;
        outline.effectDistance = new Vector2(distance, -distance);
    }
}
