using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// FR-10: priebežná spokojnosť hostí.
// Drevený pruh vľavo od stredu, v rade s VIP a tlačidlom vlny.
public class GuestSatisfactionHud : MonoBehaviour
{
    static GuestSatisfactionHud instance;
    static bool sceneHooked;

    static readonly Color TitleColor = new Color(0.98f, 0.86f, 0.45f, 1f);
    static readonly Color ValueColor = new Color(1f, 0.97f, 0.88f, 1f);
    static readonly Color GoodColor = new Color(0.45f, 0.95f, 0.5f, 1f);
    static readonly Color BadColor = new Color(1f, 0.42f, 0.38f, 1f);

    const float BarWidth = 340f;
    const float BarHeight = 64f;
    const float Left = 268f;

    GuestWaveManager wave;
    Canvas canvas;
    RectTransform bar;
    RectTransform startWave;
    Text satisfactionTitle;
    Text satisfactionValue;
    float nextRefresh;
    float nextSearch;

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
        bool onIsland = scene.IsValid() &&
            (scene.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0 ||
             FindAnyObjectByType<BuildPlot>() != null);

        if (!onIsland)
        {
            if (instance != null)
                instance.gameObject.SetActive(false);
            return;
        }

        if (instance == null)
        {
            var go = new GameObject("GuestSatisfactionHud");
            DontDestroyOnLoad(go);
            go.AddComponent<GuestSatisfactionHud>();
            return;
        }

        instance.gameObject.SetActive(true);
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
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
        if (Time.unscaledTime < nextRefresh)
            return;

        nextRefresh = Time.unscaledTime + 0.25f;
        Refresh();
    }

    void Refresh()
    {
        if (satisfactionValue == null)
            return;

        if (satisfactionTitle != null)
            satisfactionTitle.text = UiText.T("guest_satisfaction", "Spokojnosť hostí", "Guest satisfaction");

        if (wave == null)
            wave = FindAnyObjectByType<GuestWaveManager>();

        // Odmietnutá vlna: hostia len odchádzajú na loď, ich spokojnosť sa nepočíta (zobrazí sa "—").
        bool rejected = wave != null && wave.WaveDecisionMade && !wave.IsWaveAccepted;
        bool hasGuests = wave != null && wave.CurrentWaveGuests.Count > 0 && !rejected;
        if (!hasGuests)
        {
            satisfactionValue.text = "—";
            satisfactionValue.color = ValueColor;
            return;
        }

        float score = GuestSatisfaction.Average(wave.CurrentWaveGuests, IsBottleneck);
        ApplyToGuests();
        satisfactionValue.text = Mathf.RoundToInt(score * 100f) + " %";
        satisfactionValue.color = score >= 0.75f ? GoodColor : score >= 0.4f ? TitleColor : BadColor;
    }

    void LateUpdate()
    {
        if (bar == null || canvas == null)
            return;

        if (startWave == null && Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 1f;
            var button = FindAnyObjectByType<StartWaveButton>(FindObjectsInactive.Include);
            if (button != null)
                startWave = button.transform as RectTransform;
        }

        float y = 100f;
        if (startWave != null)
        {
            var owner = startWave.GetComponentInParent<Canvas>(true);
            if (owner != null && owner.rootCanvas.renderMode != RenderMode.WorldSpace)
            {
                owner = owner.rootCanvas;
                var cam = owner.renderMode == RenderMode.ScreenSpaceOverlay ? null : owner.worldCamera;
                var corners = new Vector3[4];
                startWave.GetWorldCorners(corners);
                float bottom = RectTransformUtility.WorldToScreenPoint(cam, corners[0]).y;
                float top = RectTransformUtility.WorldToScreenPoint(cam, corners[1]).y;
                float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
                y = (bottom + top) * 0.5f / scale;
            }
        }

        bar.anchoredPosition = new Vector2(Left, y);
    }

    void ApplyToGuests()
    {
        var guests = wave.CurrentWaveGuests;
        for (int i = 0; i < guests.Count; i++)
        {
            GameObject guest = guests[i];
            if (guest == null)
                continue;

            var anim = guest.GetComponent<CharacterAnimator>();
            if (anim == null)
                continue;

            anim.SetSatisfaction(GuestSatisfaction.ForGuest(guest.GetComponent<GuestNeeds>(), IsBottleneck));
        }
    }

    static bool IsBottleneck(GuestNeedType type)
    {
        return GuestSatisfaction.TryMap(type, out BottleneckService service)
            && GuestSatisfaction.ServiceIsStruggling(service);
    }

    void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        var pill = CreateUi("Satisfaction", transform);
        bar = pill.GetComponent<RectTransform>();
        bar.anchorMin = new Vector2(0f, 0f);
        bar.anchorMax = new Vector2(0f, 0f);
        bar.pivot = new Vector2(0f, 0.5f);
        bar.anchoredPosition = new Vector2(Left, 100f);
        bar.sizeDelta = new Vector2(BarWidth, BarHeight);

        var pillImage = pill.AddComponent<Image>();
        pillImage.sprite = UpgradePopup.Sprites.Bar;
        pillImage.type = Image.Type.Sliced;
        pillImage.raycastTarget = false;
        var shadow = pill.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
        shadow.effectDistance = new Vector2(0f, -4f);

        satisfactionTitle = CreateText("Title", pill.transform, "Spokojnosť hostí", 18, TitleColor);
        satisfactionTitle.fontStyle = FontStyle.Bold;
        satisfactionTitle.alignment = TextAnchor.MiddleLeft;
        var titleRect = satisfactionTitle.rectTransform;
        titleRect.anchorMin = Vector2.zero;
        titleRect.anchorMax = Vector2.one;
        titleRect.offsetMin = new Vector2(18f, 0f);
        titleRect.offsetMax = new Vector2(-108f, 0f);
        var titleOutline = satisfactionTitle.gameObject.AddComponent<Outline>();
        titleOutline.effectColor = new Color(0.16f, 0.08f, 0.03f, 0.9f);
        titleOutline.effectDistance = new Vector2(1f, -1f);

        satisfactionValue = CreateText("Value", pill.transform, "—", 26, ValueColor);
        satisfactionValue.fontStyle = FontStyle.Bold;
        satisfactionValue.alignment = TextAnchor.MiddleRight;
        var valueRect = satisfactionValue.rectTransform;
        valueRect.anchorMin = Vector2.zero;
        valueRect.anchorMax = Vector2.one;
        valueRect.offsetMin = new Vector2(180f, 0f);
        valueRect.offsetMax = new Vector2(-16f, 0f);
        var valueOutline = satisfactionValue.gameObject.AddComponent<Outline>();
        valueOutline.effectColor = new Color(0.16f, 0.08f, 0.03f, 0.9f);
        valueOutline.effectDistance = new Vector2(1f, -1f);
    }

    static Text CreateText(string name, Transform parent, string value, int size, Color color)
    {
        var go = CreateUi(name, parent);
        var text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (text.font == null)
            text.font = Font.CreateDynamicFontFromOSFont("Arial", size);
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    static GameObject CreateUi(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }
}
