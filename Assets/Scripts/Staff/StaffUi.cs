using UnityEngine;
using UnityEngine.UI;

// Spoločné pomocné funkcie pre UI personálu (StaffPanel, StaffPicker) - všetko sa stavia v kóde.
public static class StaffUi
{
    public static GameObject CreateUi(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    // Umiestnenie relatívne k hornému stredu rodiča (y ide dole do mínusu).
    public static void Place(GameObject go, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    public static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    public static Text CreateText(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor align)
    {
        var go = CreateUi(name, parent);
        Place(go, position, size);
        var text = go.AddComponent<Text>();
        SetupText(text, fontSize, color, align);
        AddOutline(go, fontSize >= 30 ? 2f : 1.4f);
        return text;
    }

    // Text v riadku: ukotvený k ľavému okraju riadku, x = odsadenie zľava.
    public static Text CreateRowText(Transform parent, string name, float x, float width, int fontSize, Color color, TextAnchor align)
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

    public static Button CreateButton(Transform parent, string name, string label, Sprite sprite, Vector2 position, Vector2 size, int fontSize,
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
        colors.disabledColor = Color.white;   // zakázané tlačidlo má sivý sprite
        colors.fadeDuration = 0f;
        button.colors = colors;

        var labelGo = CreateUi("Label", go.transform);
        Stretch((RectTransform)labelGo.transform);
        text = labelGo.AddComponent<Text>();
        SetupText(text, fontSize, StaffUiSprites.ValueColor, TextAnchor.MiddleCenter);
        text.text = label;
        AddOutline(labelGo, 1.4f);
        return button;
    }

    // Tri hviezdičky vedľa seba (x = stred prvej, ukotvené vľavo v riadku).
    public static Image[] CreateStars(Transform parent, float x, float size, float spacing)
    {
        var stars = new Image[StaffRoster.MaxStars];
        for (int s = 0; s < stars.Length; s++)
        {
            var star = CreateUi("Star" + s, parent);
            var sr = (RectTransform)star.transform;
            sr.anchorMin = sr.anchorMax = new Vector2(0f, 0.5f);
            sr.pivot = new Vector2(0.5f, 0.5f);
            sr.anchoredPosition = new Vector2(x + s * spacing, 0f);
            sr.sizeDelta = new Vector2(size, size);
            stars[s] = star.AddComponent<Image>();
            stars[s].raycastTarget = false;
        }
        return stars;
    }

    public static void SetStars(Image[] stars, int count)
    {
        for (int s = 0; s < stars.Length; s++)
            stars[s].sprite = s < count ? StaffUiSprites.StarFull : StaffUiSprites.StarEmpty;
    }

    public static void SetupText(Text text, int size, Color color, TextAnchor align)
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

    // Text sa zmenší (najviac na minSize), aby sa celý zmestil do svojho obdĺžnika -
    // anglický aj slovenský text má inú dĺžku. padX/padY = okraj od hrán (rodiča pri roztiahnutom texte).
    public static void FitText(Text text, int minSize, float padX = 0f, float padY = 0f)
    {
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextMaxSize = text.fontSize;
        text.resizeTextMinSize = Mathf.Min(minSize, text.fontSize);
        text.resizeTextForBestFit = true;
        if (padX != 0f || padY != 0f)
        {
            var rect = text.rectTransform;
            rect.offsetMin += new Vector2(padX, padY);
            rect.offsetMax -= new Vector2(padX, padY);
        }
    }

    public static void AddOutline(GameObject target, float distance)
    {
        var outline = target.AddComponent<Outline>();
        outline.effectColor = StaffUiSprites.OutlineColor;
        outline.effectDistance = new Vector2(distance, -distance);
    }

    // Overlay canvas nad hrou (sortingOrder = poradie vrstvy).
    public static void SetupCanvas(GameObject go, int sortingOrder)
    {
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
    }

    public static bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    // Animácia otvorenia (easeOutBack) - vráti mierku panelu.
    public static float OpenScale(ref float openAnim)
    {
        if (openAnim <= 0f) return 1f;
        openAnim = Mathf.Max(0f, openAnim - Time.unscaledDeltaTime / 0.06f);
        float t = 1f - openAnim;
        float back = 1f + 2.70158f * Mathf.Pow(t - 1f, 3f) + 1.70158f * Mathf.Pow(t - 1f, 2f);
        return 0.85f + 0.15f * back;
    }
}
