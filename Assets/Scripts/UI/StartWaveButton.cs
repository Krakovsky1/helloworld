using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Tlačidlo START WAVE (spodok obrazovky).
// Vzhľad: rovnaký štýl ako tlačidlo VIP (zaoblený pás so zlatým okrajom a veľkou ikonkou vľavo),
// ale zelený ako pôvodné tlačidlo. Celé sa prestaví v kóde pri štarte, scénu netreba meniť.
// Časovač: počas pobytu hostí aj cooldownu do ďalšej vlny sa odpočet ukazuje priamo v tlačidle
// (text časovača po obrazovke z GuestStayTimer je preto skrytý).
public class StartWaveButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    [SerializeField] private UnityEvent onStartWaveRequested;

    [Header("Vzhľad (ako tlačidlo VIP, zelené)")]
    [SerializeField] private bool restyle = true;

    // Na túto udalosť sa napája GuestWaveManager (príchod hostí loďou).
    public static event Action WaveRequested;

    const float Width = 380f;
    const float Height = 88f;

    static readonly Color GreenDark = new Color(0f, 0.68f, 0.16f, 1f);
    static readonly Color GreenLight = new Color(0.22f, 1f, 0.36f, 1f);
    static readonly Color Gold = new Color(0.93f, 0.72f, 0.28f, 1f);
    static readonly Color GoldLight = new Color(1f, 0.9f, 0.55f, 1f);
    static readonly Color TextOutline = new Color(0.02f, 0.24f, 0.06f, 0.95f);
    static readonly Color CaptionColor = new Color(0.9f, 1f, 0.88f, 1f);

    enum State { Ready, Stay, Cooldown, InProgress }

    static Sprite pillSprite;

    Button button;
    RectTransform content;
    Image bar;
    Image icon;
    Text label;     // jeden riadok: SPUSTIŤ VLNU / VLNA PREBIEHA
    Text caption;   // nad časom: POBYT HOSTÍ / ĎALŠIA VLNA O
    Text time;      // 02:35
    Sprite boatIcon;
    Sprite clockIcon;

    GuestStayTimer stayTimer;
    GuestWaveManager waves;
    float nextSearch;
    bool pressed;
    bool built;

    State lastState = (State)(-1);
    int lastSeconds = -1;
    int lastRevision = -1;
    bool lastInteractable;

    public void StartWave()
    {
        Debug.Log("Start Wave button clicked!");

        // Požiadavka na spustenie ďalšej vlny
        onStartWaveRequested?.Invoke();
        WaveRequested?.Invoke();
    }

    void Start()
    {
        if (restyle) Build();
    }

    // ------------------------------------------------------------------
    // Stavba vzhľadu
    // ------------------------------------------------------------------

    void Build()
    {
        var rect = (RectTransform)transform;
        rect.sizeDelta = new Vector2(Width, Height);   // stred ostáva (VIP tlačidlo sa zarovnáva naň)

        // pôvodný text (TMP "START WAVE") skryjeme - nahradí ho nový nápis
        for (int i = 0; i < transform.childCount; i++)
            transform.GetChild(i).gameObject.SetActive(false);

        // koreňový Image ostáva ako neviditeľná klikacia plocha
        var hit = GetComponent<Image>();
        if (hit == null) hit = gameObject.AddComponent<Image>();
        hit.sprite = null;
        hit.color = new Color(1f, 1f, 1f, 0f);
        hit.raycastTarget = true;

        button = GetComponent<Button>();
        if (button != null)
        {
            button.transition = Selectable.Transition.None;   // pri hoveri sa nič nemení (ako VIP)
            button.targetGraphic = hit;
        }

        // obsah sa pri stlačení zmenší (koreň nie, aby VIP tlačidlo vedľa neposkakovalo)
        content = Child("Content", transform);
        content.anchorMin = Vector2.zero;
        content.anchorMax = Vector2.one;
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;

        // Zelený pás so zlatým okrajom
        var barRect = Child("Bar", content);
        barRect.anchorMin = new Vector2(0f, 0.5f);
        barRect.anchorMax = new Vector2(1f, 0.5f);
        barRect.pivot = new Vector2(0.5f, 0.5f);
        barRect.anchoredPosition = new Vector2(14f, 0f);
        barRect.sizeDelta = new Vector2(-28f, 72f);
        bar = barRect.gameObject.AddComponent<Image>();
        bar.sprite = PillSprite();
        bar.type = Image.Type.Sliced;
        bar.raycastTarget = false;
        var barShadow = barRect.gameObject.AddComponent<Shadow>();
        barShadow.effectColor = new Color(0.02f, 0.2f, 0.05f, 0.8f);
        barShadow.effectDistance = new Vector2(0f, -4f);

        // Ikonka prekrývajúca ľavý okraj (loď = spustiť vlnu, hodiny = odpočet)
        boatIcon = Resources.Load<Sprite>("UI/Icons/wave_boat");
        clockIcon = Resources.Load<Sprite>("UI/Icons/clock");
        var iconRect = Child("Icon", content);
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.pivot = new Vector2(0f, 0.5f);
        iconRect.anchoredPosition = new Vector2(-10f, 3f);
        iconRect.sizeDelta = new Vector2(96f, 96f);
        icon = iconRect.gameObject.AddComponent<Image>();
        icon.sprite = boatIcon;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        var iconShadow = iconRect.gameObject.AddComponent<Shadow>();
        iconShadow.effectColor = new Color(0.02f, 0.2f, 0.05f, 0.6f);
        iconShadow.effectDistance = new Vector2(0f, -3f);

        // dosť miesta, aby sa texty nemuseli zmenšovať; menší text má tenší obrys (inak je rozmazaný/zubatý)
        label = CreateText("Label", 34, 20, Color.white, 2f, new Vector2(94f, -24f), new Vector2(-24f, 24f));
        caption = CreateText("Caption", 20, 15, CaptionColor, 1.2f, new Vector2(94f, 5f), new Vector2(-24f, 31f));
        time = CreateText("Time", 34, 22, Color.white, 2f, new Vector2(94f, -33f), new Vector2(-24f, 7f));

        built = true;
        lastState = (State)(-1);
        Refresh();
    }

    // Text roztiahnutý vodorovne (offsety od stredu výšky). Dlhší preklad sa zmenší, nepretečie.
    Text CreateText(string name, int size, int minSize, Color color, float outlineSize, Vector2 offsetMin, Vector2 offsetMax)
    {
        var rect = Child(name, content);
        rect.anchorMin = new Vector2(0f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        var text = rect.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = minSize;
        text.resizeTextMaxSize = size;
        text.raycastTarget = false;
        var outline = rect.gameObject.AddComponent<Outline>();
        outline.effectColor = TextOutline;
        outline.effectDistance = new Vector2(outlineSize, -outlineSize);
        return text;
    }

    static RectTransform Child(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static Sprite PillSprite()
    {
        // Pozor: vypnutý Domain Reload - zničený sprite treba spoznať cez Unity "== null".
        if (pillSprite == null)
            pillSprite = UpgradePopup.Sprites.RoundRect(280, 64, 30f, 4.5f, GreenDark, GreenLight, Gold, GoldLight);
        return pillSprite;
    }

    // ------------------------------------------------------------------
    // Klik (pri hoveri sa tlačidlo nemení, pri stlačení sa jemne zmenší)
    // ------------------------------------------------------------------

    public void OnPointerDown(PointerEventData e) { pressed = true; }
    public void OnPointerUp(PointerEventData e) { pressed = false; }
    public void OnPointerExit(PointerEventData e) { pressed = false; }

    // ------------------------------------------------------------------
    // Stav a odpočet
    // ------------------------------------------------------------------

    void Update()
    {
        if (!built) return;

        bool interactable = button == null || button.interactable;
        float s = pressed && interactable ? 0.95f : 1f;
        content.localScale = new Vector3(s, s, 1f);

        Refresh();
    }

    void Refresh()
    {
        if ((stayTimer == null || waves == null) && Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 1f;
            if (stayTimer == null) stayTimer = FindAnyObjectByType<GuestStayTimer>();
            if (waves == null) waves = FindAnyObjectByType<GuestWaveManager>();
        }

        State state = State.Ready;
        float remaining = 0f;
        if (stayTimer != null && stayTimer.IsRunning)
        {
            state = stayTimer.IsCooldown ? State.Cooldown : State.Stay;
            remaining = stayTimer.RemainingTime;
        }
        else if (waves != null && waves.IsWaveInProgress)
        {
            state = State.InProgress;
        }

        bool interactable = button == null || button.interactable;
        int seconds = Mathf.CeilToInt(remaining);
        if (state == lastState && seconds == lastSeconds && GameText.Revision == lastRevision && interactable == lastInteractable)
            return;

        lastState = state;
        lastSeconds = seconds;
        lastRevision = GameText.Revision;
        lastInteractable = interactable;

        bool timer = state == State.Stay || state == State.Cooldown;
        label.gameObject.SetActive(!timer);
        caption.gameObject.SetActive(timer);
        time.gameObject.SetActive(timer);
        icon.sprite = timer && clockIcon != null ? clockIcon : boatIcon;

        switch (state)
        {
            case State.Stay:
                caption.text = StaffText.T("wave_btn_stay", "POBYT HOSTÍ", "GUEST STAY");
                time.text = FormatTime(seconds);
                break;
            case State.Cooldown:
                caption.text = StaffText.T("wave_btn_cooldown", "ĎALŠIA VLNA O", "NEXT WAVE IN");
                time.text = FormatTime(seconds);
                break;
            case State.InProgress:
                label.text = StaffText.T("wave_btn_running", "VLNA PREBIEHA", "WAVE IN PROGRESS");
                break;
            default:
                label.text = GameText.GetOr("start_wave", StaffText.T("wave_btn_start", "SPUSTIŤ VLNU", "START WAVE"));
                break;
        }

        // farba ostáva zelená; keď sa nedá kliknúť, je len o kúsok tmavšia
        bar.color = interactable ? Color.white : new Color(0.86f, 0.86f, 0.86f, 1f);
    }

    static string FormatTime(int totalSeconds)
    {
        totalSeconds = Mathf.Max(0, totalSeconds);
        return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
    }
}
