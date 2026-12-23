using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// FR-15: Výber konkrétneho zamestnanca pri požiadavke hosťa (tlačidlo ASSIGN v GuestServiceUI).
// Ukáže zamestnancov budovy, ktorá požiadavku obsluhuje (Food -> Reštaurácia, Drink -> Bar,
// Relax -> Bazén / Wellness, Room -> Hotel), s hodnotením a voľnou kapacitou. Hráč vyberie jedného.
// VIP požiadavka potrebuje 2 miesta: zvyšok sa doberie od ďalších voľných zamestnancov tej istej služby.
public class StaffPicker : MonoBehaviour
{
    const float PanelWidth = 760f;
    const float RowHeight = 60f;
    const int MaxRows = 7;
    static readonly Color ErrorColor = new Color(1f, 0.42f, 0.38f, 1f);

    class Row
    {
        public GameObject root;
        public Text name;
        public Text building;
        public Image[] stars;
        public Text info;
        public Button choose;
        public Image chooseImage;
        public Text chooseText;
        public StaffRoster.Employee employee;
    }

    static StaffPicker instance;

    GuestServiceManager services;
    GuestServiceManager.ServiceRequest request;
    bool wishMode;
    GuestNeedType wishType;
    Action<StaffRoster.Employee> wishChosen;
    bool built;
    float openAnim;

    GameObject root;
    RectTransform panel;
    Text title;
    Text subtitle;
    Text message;
    RectTransform list;
    Button closeButton;
    readonly List<Row> rows = new List<Row>();

    public bool IsOpen => root != null && root.activeSelf;

    /// <summary>Otvorí výber zamestnanca pre požiadavku hosťa.</summary>
    public static void Open(GuestServiceManager services, GuestServiceManager.ServiceRequest request)
    {
        if (instance == null)
        {
            var go = new GameObject("StaffPicker");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<StaffPicker>();
        }
        instance.Show(services, request);
    }

    /// <summary>Otvorí výber jedného zamestnanca, ktorý bude plniť VIP prianie.</summary>
    public static void OpenForWish(GuestNeedType type, Action<StaffRoster.Employee> onChosen)
    {
        if (onChosen == null)
            return;
        if (instance == null)
        {
            var go = new GameObject("StaffPicker");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<StaffPicker>();
        }
        instance.ShowWish(type, onChosen);
    }

    void Show(GuestServiceManager manager, GuestServiceManager.ServiceRequest req)
    {
        wishMode = false;
        wishChosen = null;
        Build();
        services = manager;
        request = req;

        var roster = StaffRoster.Instance;
        if (roster != null)
        {
            roster.Changed -= Refresh;
            roster.Changed += Refresh;
        }
        if (services != null)
        {
            services.OnRequestsChanged -= OnRequestsChanged;
            services.OnRequestsChanged += OnRequestsChanged;
        }

        root.SetActive(true);
        openAnim = 1f;
        panel.localScale = Vector3.one * 0.85f;
        message.gameObject.SetActive(false);
        Refresh();
    }

    void ShowWish(GuestNeedType type, Action<StaffRoster.Employee> onChosen)
    {
        Build();
        if (services != null)
            services.OnRequestsChanged -= OnRequestsChanged;
        services = null;
        request = null;
        wishMode = true;
        wishType = type;
        wishChosen = onChosen;

        var roster = StaffRoster.Instance;
        if (roster != null)
        {
            roster.Changed -= Refresh;
            roster.Changed += Refresh;
        }

        root.SetActive(true);
        openAnim = 1f;
        panel.localScale = Vector3.one * 0.85f;
        message.gameObject.SetActive(false);
        Refresh();
    }

    public void Close()
    {
        var roster = StaffRoster.Instance;
        if (roster != null) roster.Changed -= Refresh;
        if (services != null) services.OnRequestsChanged -= OnRequestsChanged;
        request = null;
        wishMode = false;
        wishChosen = null;
        if (root != null) root.SetActive(false);
    }

    void OnDestroy()
    {
        var roster = StaffRoster.Instance;
        if (roster != null) roster.Changed -= Refresh;
        if (services != null) services.OnRequestsChanged -= OnRequestsChanged;
        if (instance == this) instance = null;
    }

    // Požiadavka medzitým zmizla (hosť odišiel) alebo ju už niekto obsluhuje -> zavrieť.
    void OnRequestsChanged()
    {
        if (!IsOpen || services == null || request == null) return;

        bool stillThere = false;
        foreach (var r in services.ActiveRequests)
            if (r == request) { stillThere = true; break; }

        if (!stillThere || request.IsAssigned) Close();
        else Refresh();
    }

    void Refresh()
    {
        if (!IsOpen) return;
        if (!wishMode && request == null) return;
        var roster = StaffRoster.Instance;

        GuestNeedType type = wishMode ? wishType : request.Type;
        int required = wishMode ? 1 : request.StaffRequired;
        string service = ServiceName(type);
        bool vip = required > 1;
        title.text = wishMode
            ? StaffText.T("staff_pick_wish", "Kto splní prianie?", "Who will fulfill the wish?")
            : StaffText.T("staff_pick_title", "Kto obslúži hosťa?", "Who will serve the guest?");
        subtitle.text = wishMode
            ? StaffText.T("staff_pick_wish_sub", "{0}  •  vybraný zamestnanec je celý obsadený 20 sekúnd", "{0}  •  the chosen employee stays fully busy for 20 seconds", service)
            : vip
            ? StaffText.T("staff_pick_sub_vip", "{0}  •  VIP hosť potrebuje 2 miesta na obsluhu", "{0}  •  a VIP guest needs 2 service slots", service)
            : StaffText.T("staff_pick_sub", "{0}  •  lepší zamestnanec = lepšie hodnotenie hosťa", "{0}  •  a better employee = a better guest rating", service);

        var employees = roster != null ? roster.EmployeesFor(type) : new List<StaffRoster.Employee>();
        employees.Sort((a, b) =>
        {
            bool fa = a.FreeSlots > 0, fb = b.FreeSlots > 0;
            if (fa != fb) return fa ? -1 : 1;
            if (a.stars != b.stars) return b.stars.CompareTo(a.stars);
            return a.id.CompareTo(b.id);
        });

        int groupFree = roster != null ? roster.FreeSlotsFor(type) : 0;
        bool enoughInGroup = groupFree >= required;
        bool showBuilding = StaffRoster.BuildingsFor(type).Length > 1;

        int count = Mathf.Min(employees.Count, MaxRows);
        SetRowCount(count);
        for (int i = 0; i < count; i++)
        {
            var row = rows[i];
            var e = employees[i];
            row.employee = e;
            row.name.text = e.name;
            row.building.text = showBuilding ? StaffText.Building(e.building) : "";
            row.building.gameObject.SetActive(showBuilding);
            row.name.rectTransform.anchoredPosition = new Vector2(18f, showBuilding ? 9f : 0f);
            StaffUi.SetStars(row.stars, e.stars);

            if (e.FreeSlots > 0)
            {
                row.info.text = StaffText.T("staff_pick_free", "voľné {0} z {1}", "{0} of {1} free", e.FreeSlots, e.Capacity);
                row.info.color = StaffUiSprites.FreeColor;
            }
            else
            {
                row.info.text = StaffText.T("staff_full", "Plne obsadený", "Fully busy");
                row.info.color = StaffUiSprites.BusyColor;
            }

            bool can = e.FreeSlots > 0 && enoughInGroup;
            row.choose.interactable = can;
            row.chooseImage.sprite = can ? StaffUiSprites.Green : StaffUiSprites.Gray;
            row.chooseText.color = can ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f);
            if (can)
                PrimaryButton.Ensure(row.choose);
            else
                PrimaryButton.Clear(row.choose);
        }

        for (int i = count; i < rows.Count; i++)
            PrimaryButton.Clear(rows[i].choose);

        // Výška panelu podľa počtu riadkov
        float listHeight = Mathf.Max(1, count) * (RowHeight + 8f);
        float height = 175f + listHeight + 115f;
        panel.sizeDelta = new Vector2(PanelWidth, height);
        ((RectTransform)closeButton.transform).anchoredPosition = new Vector2(0f, -height + 52f);
        message.rectTransform.anchoredPosition = new Vector2(0f, -height + 104f);

        if (employees.Count == 0)
            ShowMessage(StaffText.T("staff_pick_none", "Táto služba ešte nemá personál (postav budovu).",
                                    "This service has no staff yet (build the building)."), StaffUiSprites.TitleColor);
        else if (!enoughInGroup)
            ShowMessage(StaffText.T("staff_pick_busy", "Všetci zamestnanci sú obsadení – počkaj, kým dokončia obsluhu, alebo najmi ďalších.",
                                    "All employees are busy – wait until they finish or hire more."), ErrorColor);
        else
            message.gameObject.SetActive(false);
    }

    void OnChoose(Row row)
    {
        StaffRoster.Employee picked = row.employee;
        if (wishMode)
        {
            Action<StaffRoster.Employee> callback = wishChosen;
            Close();
            if (picked != null && callback != null)
                callback(picked);
            return;
        }

        if (services == null || request == null || picked == null) return;

        // Reserving the employee notifies the roster synchronously. Avoid
        // rebuilding the picker just before it closes on success.
        var roster = StaffRoster.Instance;
        if (roster != null) roster.Changed -= Refresh;
        if (services.AssignRequest(request, picked))
        {
            Debug.Log("FR-15: požiadavku obsluhuje " + picked.name + " (" + picked.stars + "★).");
            Close();
        }
        else
        {
            if (roster != null && IsOpen) roster.Changed += Refresh;
            ShowMessage(StaffText.T("staff_pick_failed", "Zamestnanca sa nepodarilo priradiť.", "The employee could not be assigned."), ErrorColor);
            Refresh();
        }
    }

    void ShowMessage(string text, Color color)
    {
        message.text = text;
        message.color = color;
        message.gameObject.SetActive(true);
    }

    static string ServiceName(GuestNeedType type)
    {
        string building = StaffText.Building(StaffRoster.BuildingsFor(type)[0]);
        switch (type)
        {
            case GuestNeedType.Food: return StaffText.T("staff_service_food", "Jedlo – {0}", "Food – {0}", building);
            case GuestNeedType.Drink: return StaffText.T("staff_service_drink", "Nápoj – {0}", "Drink – {0}", building);
            case GuestNeedType.Relax: return StaffText.T("staff_service_relax", "Relax – Bazén / Wellness", "Relax – Pool / Wellness");
            default: return StaffText.T("staff_service_room", "Izba – {0}", "Room – {0}", building);
        }
    }

    void Update()
    {
        if (!IsOpen) return;
        panel.localScale = Vector3.one * StaffUi.OpenScale(ref openAnim);
        if (StaffUi.EscapePressed()) Close();
    }

    // =====================================================================
    // Stavba UI
    // =====================================================================

    void Build()
    {
        if (built) return;
        built = true;

        StaffUi.SetupCanvas(gameObject, 220);   // nad panelom požiadaviek aj panelom personálu

        root = StaffUi.CreateUi("Root", transform);
        StaffUi.Stretch((RectTransform)root.transform);
        root.AddComponent<Image>().color = new Color(0.04f, 0.02f, 0.01f, 0.55f);

        var panelGo = StaffUi.CreateUi("Panel", root.transform);
        panel = (RectTransform)panelGo.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(PanelWidth, 500f);
        var panelImage = panelGo.AddComponent<Image>();
        panelImage.sprite = StaffUiSprites.Panel;
        panelImage.type = Image.Type.Sliced;
        var shadow = panelGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -12f);

        var badgeGo = StaffUi.CreateUi("Badge", panel);
        StaffUi.Place(badgeGo, new Vector2(0f, 0f), new Vector2(100f, 100f));
        var badge = badgeGo.AddComponent<Image>();
        badge.sprite = StaffUiSprites.Person;
        badge.raycastTarget = false;

        title = StaffUi.CreateText("Title", panel, new Vector2(0f, -84f), new Vector2(700f, 48f), 34, StaffUiSprites.TitleColor, TextAnchor.MiddleCenter);
        subtitle = StaffUi.CreateText("Subtitle", panel, new Vector2(0f, -124f), new Vector2(720f, 26f), 19, StaffUiSprites.SubColor, TextAnchor.MiddleCenter);

        var listGo = StaffUi.CreateUi("List", panel);
        list = (RectTransform)listGo.transform;
        list.anchorMin = new Vector2(0.5f, 1f);
        list.anchorMax = new Vector2(0.5f, 1f);
        list.pivot = new Vector2(0.5f, 1f);
        list.anchoredPosition = new Vector2(0f, -160f);
        list.sizeDelta = new Vector2(PanelWidth - 60f, 0f);
        var layout = listGo.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        listGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        message = StaffUi.CreateText("Message", panel, new Vector2(0f, -400f), new Vector2(720f, 26f), 19, ErrorColor, TextAnchor.MiddleCenter);
        message.gameObject.SetActive(false);

        closeButton = StaffUi.CreateButton(panel, "CloseButton", "", StaffUiSprites.WoodButton, new Vector2(0f, -450f), new Vector2(260f, 62f), 24, out _, out Text closeLabel);
        GameTextView.Set(closeLabel, () => GameText.Get("close"));
        closeButton.onClick.AddListener(Close);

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
        row.root = StaffUi.CreateUi("Row" + index, list);
        ((RectTransform)row.root.transform).sizeDelta = new Vector2(0f, RowHeight);
        row.root.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        var bg = row.root.AddComponent<Image>();
        bg.sprite = StaffUiSprites.Row;
        bg.type = Image.Type.Sliced;

        row.name = StaffUi.CreateRowText(row.root.transform, "Name", 18f, 250f, 21, StaffUiSprites.ValueColor, TextAnchor.MiddleLeft);
        row.building = StaffUi.CreateRowText(row.root.transform, "Building", 18f, 250f, 14, StaffUiSprites.SubColor, TextAnchor.MiddleLeft);
        row.building.rectTransform.anchoredPosition = new Vector2(18f, -14f);
        row.stars = StaffUi.CreateStars(row.root.transform, 282f, 28f, 32f);
        row.info = StaffUi.CreateRowText(row.root.transform, "Info", 392f, 140f, 18, StaffUiSprites.FreeColor, TextAnchor.MiddleLeft);

        row.choose = StaffUi.CreateButton(row.root.transform, "Choose", "", StaffUiSprites.Green, Vector2.zero, new Vector2(150f, 46f), 19,
                                          out row.chooseImage, out row.chooseText);
        StaffUi.FitText(row.chooseText, 11, 10f, 8f);
        var cr = (RectTransform)row.choose.transform;
        cr.anchorMin = cr.anchorMax = new Vector2(1f, 0.5f);
        cr.pivot = new Vector2(1f, 0.5f);
        cr.anchoredPosition = new Vector2(-10f, 0f);
        GameTextView.Set(row.chooseText, () => StaffText.T("staff_pick_choose", "VYBRAŤ", "CHOOSE"));
        row.choose.onClick.AddListener(() => OnChoose(row));
        return row;
    }
}
