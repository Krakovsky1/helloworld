using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// FR-35: počas návštevy VIP sa priania plnia po jednom.
// Tlačidlo je len na prvom nedokončenom. Ostatné ostanú zamknuté.
public class VipWishPanel : MonoBehaviour
{
    static VipWishPanel instance;
    static bool sceneHooked;

    VipInviteManager vip;
    GuestWaveManager waves;
    RectTransform root;
    static readonly Color TitleColor = new Color(0.98f, 0.86f, 0.45f, 1f);
    static readonly Color ValueColor = new Color(1f, 0.97f, 0.88f, 1f);
    static readonly Color SubColor = new Color(0.91f, 0.84f, 0.69f, 1f);
    static readonly Color GoodColor = new Color(0.45f, 0.95f, 0.5f, 1f);
    static readonly Color BadColor = new Color(1f, 0.42f, 0.38f, 1f);

    readonly Text[] labels = new Text[VipWishList.Count];
    readonly Text[] states = new Text[VipWishList.Count];
    readonly Button[] buttons = new Button[VipWishList.Count];
    readonly Image[] buttonImages = new Image[VipWishList.Count];
    readonly Text[] buttonLabels = new Text[VipWishList.Count];
    Text title;
    Text notice;
    string noticeText = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        if (sceneHooked)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        sceneHooked = false;
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!sceneHooked)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            sceneHooked = true;
        }

        TryCreate(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryCreate(scene);
    }

    static void TryCreate(Scene scene)
    {
        if (instance != null)
            return;

        bool onIsland = scene.IsValid() &&
            (scene.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0 ||
             FindAnyObjectByType<BuildPlot>() != null);
        if (!onIsland)
            return;

        var go = new GameObject("VipWishPanel");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<VipWishPanel>();
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        Build();
        GameText.Changed += Refresh;
    }

    void OnDestroy()
    {
        GameText.Changed -= Refresh;
        if (instance == this)
            instance = null;
    }

    void Update()
    {
        if (vip == null)
            vip = VipInviteManager.Instance;
        if (waves == null)
            waves = FindAnyObjectByType<GuestWaveManager>();

        if (vip != null)
            vip.RecoverWishStaff();

        bool show = vip != null && vip.Wishes != null && vip.HasInvitedVip &&
                    waves != null && waves.WaveNumber == vip.InvitedForWave &&
                    (waves.WaveRunning || waves.CurrentWaveGuests.Count > 0);
        if (root != null && root.gameObject.activeSelf != show)
            root.gameObject.SetActive(show);
        if (show)
            Refresh();
        PlaceBelowCapacity();
    }

    // Kapacita vpravo hore rastie s počtom budov. Priania sedia hneď pod ňou, s medzerou.
    void PlaceBelowCapacity()
    {
        if (root == null)
            return;

        var capacity = FindAnyObjectByType<ServiceCapacityPanel>();
        var cap = capacity != null ? capacity.transform as RectTransform : null;
        var parent = root.parent as RectTransform;
        if (cap == null || parent == null)
            return;

        var canvas = parent.GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;

        var corners = new Vector3[4];
        cap.GetWorldCorners(corners);
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, cam, out Vector2 local))
            return;

        const float gap = 22f;
        root.anchoredPosition = new Vector2(-28f, local.y - parent.rect.yMax - gap);
    }

    void Refresh()
    {
        if (vip == null || vip.Wishes == null || title == null)
            return;

        title.text = UiText.T("vip_wishes", "VIP priania", "VIP wishes");
        VipWishList list = vip.Wishes;
        if (list.AllDone)
            noticeText = UiText.T("vip_wish_all_done", "Priania sú hotové. Násobiteľ VIP ide do výplaty vlny.", "Wishes are done. The VIP multiplier goes into the wave payout.");
        if (notice != null)
        {
            notice.text = noticeText;
            notice.color = list.AllDone ? GoodColor : BadColor;
        }
        int first = list.FirstOpen;
        for (int i = 0; i < VipWishList.Count; i++)
        {
            bool done = list.States[i] == VipWishState.Done;
            bool open = i == first;
            labels[i].text = (i + 1) + ". " + list.Label(i, UiText.IsEnglish);
            labels[i].color = done ? GoodColor : ValueColor;
            bool working = list.States[i] == VipWishState.InProgress;
            var worker = vip.WishWorker(i);
            if (working && worker != null)
            {
                int seconds = Mathf.Max(1, Mathf.CeilToInt(vip.WishSecondsLeft(i)));
                states[i].text = worker.name + "  " + seconds + " s";
            }
            else
                states[i].text = StateLabel(list.States[i]);
            states[i].color = done ? GoodColor : working ? TitleColor : SubColor;
            buttons[i].gameObject.SetActive(!done && !working);
            buttons[i].interactable = open;
            if (open && !done && !working)
                PrimaryButton.Ensure(buttons[i]);
            else
                PrimaryButton.Clear(buttons[i]);
            buttonImages[i].sprite = open ? UpgradePopup.Sprites.Green : UpgradePopup.Sprites.Gray;
            buttonLabels[i].text = !open
                ? UiText.T("vip_wish_locked", "Zamknuté", "Locked")
                : list.States[i] == VipWishState.InProgress
                    ? UiText.T("vip_wish_finish", "Dokončiť", "Finish")
                    : UiText.T("vip_wish_fulfill", "Splniť", "Fulfill");
        }
    }

    void OnWishClicked(int index)
    {
        if (vip == null || vip.Wishes == null)
            return;

        VipWishList list = vip.Wishes;
        if (index != list.FirstOpen)
        {
            noticeText = UiText.T("vip_wish_previous", "Najprv splň predošlé prianie.", "Fulfill the previous wish first.");
            Refresh();
            return;
        }

        if (list.States[index] != VipWishState.Missing)
            return;

        // Prianie splní najlepší voľný zamestnanec budovy (hráč už zamestnanca nevyberá, len ho presúva medzi budovami).
        var service = VipWishList.Service(list.Kinds[index]);
        var roster = StaffRoster.Instance;
        var employee = roster != null ? roster.BestFreeFor(service) : null;
        if (employee == null)
        {
            noticeText = UiText.T("vip_wish_no_free", "{0}: nikto nie je voľný – presuň sem zamestnanca v paneli personálu.",
                                  "{0}: nobody is free – move an employee here in the staff panel.", WaveReport.ServiceName(service));
            Refresh();
            return;
        }

        OnWishStaffChosen(index, employee);
    }

    void OnWishStaffChosen(int index, StaffRoster.Employee employee)
    {
        if (vip == null || employee == null)
            return;

        if (!vip.BeginWish(index, employee))
        {
            noticeText = UiText.T("vip_wish_no_staff", "Zamestnanca sa nepodarilo priradiť.", "The employee could not be assigned.");
            Refresh();
            return;
        }

        noticeText = UiText.T("vip_wish_working", "{0} plní prianie.", "{0} is fulfilling the wish.", employee.name);
        SaveManager.RequestSave();
        Refresh();
    }

    static string StateLabel(VipWishState state)
    {
        switch (state)
        {
            case VipWishState.InProgress:
                return UiText.T("vip_wish_progress", "Prebieha", "In progress");
            case VipWishState.Done:
                return UiText.T("vip_wish_done", "Hotovo", "Done");
            default:
                return UiText.T("vip_wish_waiting", "Čaká", "Waiting");
        }
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        gameObject.AddComponent<GraphicRaycaster>();

        root = Create("Panel", transform);
        root.anchorMin = new Vector2(1f, 1f);
        root.anchorMax = new Vector2(1f, 1f);
        root.pivot = new Vector2(1f, 1f);
        root.anchoredPosition = new Vector2(-28f, -388f);
        root.sizeDelta = new Vector2(460f, 340f);
        var background = root.gameObject.AddComponent<Image>();
        background.sprite = UpgradePopup.Sprites.Panel;
        background.type = Image.Type.Sliced;
        background.raycastTarget = true;
        var shadow = root.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -8f);

        title = CreateText("Title", root, new Vector2(24f, -22f), new Vector2(410f, 40f), 26, TitleColor);
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.MiddleCenter;
        var titleOutline = title.gameObject.AddComponent<Outline>();
        titleOutline.effectColor = new Color(0.16f, 0.08f, 0.03f, 0.9f);
        titleOutline.effectDistance = new Vector2(1f, -1f);

        notice = CreateText("Notice", root, new Vector2(24f, -292f), new Vector2(410f, 32f), 16, BadColor);
        notice.alignment = TextAnchor.MiddleCenter;

        for (int i = 0; i < VipWishList.Count; i++)
        {
            float y = -78f - i * 70f;
            var row = Create("Row" + i, root);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(0f, 1f);
            row.pivot = new Vector2(0f, 1f);
            row.anchoredPosition = new Vector2(18f, y);
            row.sizeDelta = new Vector2(424f, 64f);
            var rowImage = row.gameObject.AddComponent<Image>();
            rowImage.sprite = UpgradePopup.Sprites.LevelBox;
            rowImage.type = Image.Type.Sliced;
            rowImage.raycastTarget = false;

            labels[i] = CreateText("Wish" + i, row, new Vector2(14f, -6f), new Vector2(230f, 30f), 18, ValueColor);
            labels[i].fontStyle = FontStyle.Bold;
            states[i] = CreateText("State" + i, row, new Vector2(14f, -32f), new Vector2(230f, 24f), 15, SubColor);

            var buttonGo = new GameObject("Button" + i, typeof(RectTransform));
            buttonGo.transform.SetParent(row, false);
            var buttonRect = buttonGo.GetComponent<RectTransform>();
            buttonRect.anchorMin = new Vector2(1f, 0.5f);
            buttonRect.anchorMax = new Vector2(1f, 0.5f);
            buttonRect.pivot = new Vector2(1f, 0.5f);
            buttonRect.anchoredPosition = new Vector2(-8f, 0f);
            buttonRect.sizeDelta = new Vector2(150f, 46f);
            buttonImages[i] = buttonGo.AddComponent<Image>();
            buttonImages[i].sprite = UpgradePopup.Sprites.Green;
            buttonImages[i].type = Image.Type.Sliced;
            buttons[i] = buttonGo.AddComponent<Button>();
            buttons[i].targetGraphic = buttonImages[i];
            var colors = buttons[i].colors;
            colors.disabledColor = Color.white;
            colors.fadeDuration = 0f;
            buttons[i].colors = colors;
            buttonLabels[i] = CreateText("ButtonLabel" + i, buttonRect, Vector2.zero, new Vector2(150f, 46f), 16, Color.white);
            buttonLabels[i].fontStyle = FontStyle.Bold;
            buttonLabels[i].alignment = TextAnchor.MiddleCenter;
            var labelRect = buttonLabels[i].rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            var buttonOutline = buttonLabels[i].gameObject.AddComponent<Outline>();
            buttonOutline.effectColor = new Color(0.03f, 0.2f, 0.05f, 0.9f);
            buttonOutline.effectDistance = new Vector2(1f, -1f);
            int captured = i;
            buttons[i].onClick.AddListener(() => OnWishClicked(captured));
        }

        root.gameObject.SetActive(false);
    }

    static RectTransform Create(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static Text CreateText(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (text.font == null)
            text.font = Font.CreateDynamicFontFromOSFont("Arial", fontSize);
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }
}
