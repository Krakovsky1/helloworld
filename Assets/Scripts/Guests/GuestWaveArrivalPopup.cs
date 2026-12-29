using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Okno príchodu vlny: v každom riadku jeden hosť - náhľad (portrét) a jeho požiadavka,
// dole PRIJAŤ / ODMIETNUŤ. Pri väčšom počte hostí sa zoznam dá scrollovať. Celé sa stavia v kóde (ako StaffPanel a
// GuestRequestDrawer), nahrádza starý panel ACCEPT ALL / REJECT ALL zo scény (GuestWaveUI).
public class GuestWaveArrivalPopup : MonoBehaviour
{
    const float PanelWidth = 500f;
    const float PanelHeight = 600f;
    const float RowHeight = 68f;
    const float ChipWidth = 116f;

    static readonly Color TitleColor = StaffUiSprites.TitleColor;
    static readonly Color ValueColor = StaffUiSprites.ValueColor;
    static readonly Color SubColor = StaffUiSprites.SubColor;
    static readonly Color VipColor = new Color(1f, 0.78f, 0.28f, 1f);

    class Card
    {
        public GameObject guest;
        public GameObject root;
        public Image background;
        public Image portrait;
        public GameObject vipBadge;
        public GameObject[] chips;   // požiadavka = ikonka budovy + názov (VIP môže mať viac naraz)
        public Image[] icons;
        public Text[] wishes;
        public Text none;
        public string lastKey;
    }

    Action onAccept;
    Action onReject;

    GameObject root;
    RectTransform panel;
    Text subtitle;
    RectTransform listContent;
    ScrollRect scroll;
    Button acceptButton;
    Button rejectButton;

    readonly List<Card> cards = new List<Card>();
    readonly List<Card> pool = new List<Card>();
    float openAnim;
    float nextTick;
    int lastRevision = -1;

    static Sprite cardSprite, vipCardSprite, wishSprite, redSprite;
    static readonly Dictionary<string, Sprite> portraitCache = new Dictionary<string, Sprite>();
    static readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();

    public static GuestWaveArrivalPopup Create(Action accept, Action reject)
    {
        var go = new GameObject("GuestWaveArrivalPopup");
        var popup = go.AddComponent<GuestWaveArrivalPopup>();
        popup.onAccept = accept;
        popup.onReject = reject;
        return popup;
    }

    public bool IsOpen => root != null && root.activeSelf;

    public void Show(IReadOnlyList<GameObject> guests)
    {
        if (root == null) Build();

        foreach (var card in cards)
        {
            card.guest = null;
            card.root.SetActive(false);
            pool.Add(card);
        }
        cards.Clear();

        int vipCount = 0;
        if (guests != null)
        {
            foreach (var guest in guests)
            {
                if (guest == null) continue;
                var card = pool.Count > 0 ? pool[pool.Count - 1] : CreateCard();
                if (pool.Count > 0) pool.RemoveAt(pool.Count - 1);
                card.guest = guest;
                card.lastKey = null;
                card.root.SetActive(true);
                card.root.transform.SetAsLastSibling();
                cards.Add(card);

                var vip = Vip(guest);
                if (vip != null) vipCount++;
                card.portrait.sprite = Portrait(guest, vip);
                card.background.sprite = vip != null ? VipCardSprite() : CardSprite();
                card.vipBadge.SetActive(vip != null);
                FillNeeds(card);
            }
        }

        subtitle.text = vipCount > 0
            ? StaffText.T("arrival_sub_vip", "Hostia: {0}   •   VIP: {1}", "Guests: {0}   •   VIP: {1}", cards.Count, vipCount)
            : StaffText.T("arrival_sub", "Hostia: {0}", "Guests: {0}", cards.Count);

        listContent.anchoredPosition = Vector2.zero;   // vždy od začiatku zoznamu
        scroll.velocity = Vector2.zero;
        root.SetActive(true);
        openAnim = 1f;
        lastRevision = GameText.Revision;
    }

    public void Hide()
    {
        if (root != null) root.SetActive(false);
    }

    void Update()
    {
        if (root == null || !root.activeSelf) return;

        float s = StaffUi.OpenScale(ref openAnim);
        panel.localScale = new Vector3(s, s, 1f);

        // hosť môže počas rozhodovania dostať ďalšiu požiadavku; zmena jazyka prepíše texty
        if (Time.unscaledTime >= nextTick || GameText.Revision != lastRevision)
        {
            nextTick = Time.unscaledTime + 0.5f;
            if (GameText.Revision != lastRevision)
            {
                lastRevision = GameText.Revision;
                foreach (var card in cards) card.lastKey = null;
            }
            foreach (var card in cards) FillNeeds(card);
        }
    }

    // Požiadavky hosťa vedľa seba: ikonka budovy + názov.
    void FillNeeds(Card card)
    {
        var types = new List<GuestNeedType>();
        var needs = card.guest != null ? card.guest.GetComponent<GuestNeeds>() : null;
        if (needs != null)
            foreach (var need in needs.Needs)
                if (need != null && !need.IsCompleted) types.Add(need.Type);

        string key = string.Join(",", types);
        if (key == card.lastKey) return;
        card.lastKey = key;

        bool vip = Vip(card.guest) != null;
        for (int i = 0; i < card.chips.Length; i++)
        {
            bool on = i < types.Count;
            card.chips[i].SetActive(on);
            if (!on) continue;
            card.icons[i].sprite = Icon(ServiceIcon(types[i]));
            card.wishes[i].text = WishName(types[i]);
            card.wishes[i].color = vip ? VipColor : ValueColor;
        }
        card.none.gameObject.SetActive(types.Count == 0);
    }

    // =====================================================================
    // Stavba UI
    // =====================================================================

    void Build()
    {
        StaffUi.SetupCanvas(gameObject, 150);   // nad HUD (100), pod oknami (200+)

        root = StaffUi.CreateUi("Root", transform);
        StaffUi.Stretch((RectTransform)root.transform);

        // jemné stmavenie pozadia (kliky neblokuje)
        var dim = StaffUi.CreateUi("Dim", root.transform);
        StaffUi.Stretch((RectTransform)dim.transform);
        var dimImage = dim.AddComponent<Image>();
        dimImage.color = new Color(0f, 0f, 0f, 0.35f);
        dimImage.raycastTarget = false;

        var panelGo = StaffUi.CreateUi("Panel", root.transform);
        panel = (RectTransform)panelGo.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = new Vector2(0f, 10f);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        var panelImage = panelGo.AddComponent<Image>();
        panelImage.sprite = StaffUiSprites.Panel;
        panelImage.type = Image.Type.Sliced;
        var shadow = panelGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -10f);

        // ikonka lode prekrývajúca horný okraj (ako pri tlačidle START WAVE)
        var boat = StaffUi.CreateUi("Boat", panel);
        StaffUi.Place(boat, new Vector2(0f, 2f), new Vector2(76f, 76f));
        var boatImage = boat.AddComponent<Image>();
        boatImage.sprite = Resources.Load<Sprite>("UI/Icons/wave_boat");
        boatImage.preserveAspect = true;
        boatImage.raycastTarget = false;
        boat.SetActive(boatImage.sprite != null);

        var title = StaffUi.CreateText("Title", panel, new Vector2(0f, -62f), new Vector2(PanelWidth - 60f, 38f), 28, TitleColor, TextAnchor.MiddleCenter);
        GameTextView.Set(title, () => GameText.GetOr("guest_arrival", StaffText.T("arrival_title", "PRÍCHOD HOSTÍ", "GUEST ARRIVAL")));
        subtitle = StaffUi.CreateText("Subtitle", panel, new Vector2(0f, -92f), new Vector2(PanelWidth - 60f, 24f), 18, SubColor, TextAnchor.MiddleCenter);

        // zoznam hostí so scrollovaním (jeden hosť = jeden riadok)
        var view = StaffUi.CreateUi("List", panel);
        var viewRect = (RectTransform)view.transform;
        viewRect.anchorMin = new Vector2(0f, 0f);
        viewRect.anchorMax = new Vector2(1f, 1f);
        viewRect.offsetMin = new Vector2(20f, 106f);   // pod zoznamom sú tlačidlá ODMIETNUŤ / PRIJAŤ
        viewRect.offsetMax = new Vector2(-20f, -112f);
        view.AddComponent<RectMask2D>();
        var viewBg = view.AddComponent<Image>();
        viewBg.sprite = WishSprite();
        viewBg.type = Image.Type.Sliced;
        viewBg.color = new Color(1f, 1f, 1f, 0.55f);   // tmavší podklad, aby karty vynikli; zároveň plocha na scroll

        var content = StaffUi.CreateUi("Content", view.transform);
        listContent = (RectTransform)content.transform;
        listContent.anchorMin = new Vector2(0f, 1f);
        listContent.anchorMax = new Vector2(1f, 1f);
        listContent.pivot = new Vector2(0.5f, 1f);
        listContent.anchoredPosition = Vector2.zero;
        listContent.sizeDelta = Vector2.zero;
        var layout = content.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(8, 8, 8, 8);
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

        // ODMIETNUŤ / PRIJAŤ (pri odmietnutí aj pokuta: -10 + minca)
        const float ButtonWidth = 220f, ButtonHeight = 80f, ButtonY = -PanelHeight + 56f;
        rejectButton = StaffUi.CreateButton(panel, "Reject", "", RedSprite(),
            new Vector2(-120f, ButtonY), new Vector2(ButtonWidth, ButtonHeight), 26, out _, out var rejectText);
        // nápis v hornej časti tlačidla, pod ním pokuta
        var rejectRect = rejectText.rectTransform;
        rejectRect.offsetMin = new Vector2(12f, 32f);
        rejectRect.offsetMax = new Vector2(-12f, -6f);
        StaffUi.FitText(rejectText, 16);
        GameTextView.Set(rejectText, () => StaffText.T("arrival_reject", "ODMIETNUŤ", "REJECT"));

        // "-10" + minca v jednom riadku, vycentrované podľa skutočnej šírky textu (HorizontalLayoutGroup)
        var penaltyRow = StaffUi.CreateUi("Penalty", rejectButton.transform);
        StaffUi.Place(penaltyRow, new Vector2(0f, -56f), new Vector2(ButtonWidth - 24f, 30f));
        var rowLayout = penaltyRow.AddComponent<HorizontalLayoutGroup>();
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.spacing = 6f;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        var penaltyGo = StaffUi.CreateUi("Amount", penaltyRow.transform);
        var penalty = penaltyGo.AddComponent<Text>();
        StaffUi.SetupText(penalty, 24, Color.white, TextAnchor.MiddleCenter);
        StaffUi.AddOutline(penaltyGo, 1.4f);
        penalty.horizontalOverflow = HorizontalWrapMode.Overflow;
        penalty.text = "-" + GuestWaveManager.RejectPenaltyCoins;
        penalty.fontStyle = FontStyle.Bold;

        var coinGo = StaffUi.CreateUi("Coin", penaltyRow.transform);
        var coinSize = coinGo.AddComponent<LayoutElement>();
        coinSize.preferredWidth = coinSize.minWidth = 28f;
        coinSize.preferredHeight = coinSize.minHeight = 28f;
        var coin = coinGo.AddComponent<Image>();
        coin.sprite = Resources.Load<Sprite>("UI/Icons/coin");
        coin.preserveAspect = true;
        coin.raycastTarget = false;
        coinGo.SetActive(coin.sprite != null);
        rejectButton.onClick.AddListener(() => onReject?.Invoke());

        acceptButton = StaffUi.CreateButton(panel, "Accept", "", StaffUiSprites.Green,
            new Vector2(120f, ButtonY), new Vector2(ButtonWidth, ButtonHeight), 28, out _, out var acceptText);
        StaffUi.FitText(acceptText, 16, 12f, 8f);
        GameTextView.Set(acceptText, () => StaffText.T("arrival_accept", "PRIJAŤ", "ACCEPT"));
        acceptButton.onClick.AddListener(() => onAccept?.Invoke());

        root.SetActive(false);
    }

    Card CreateCard()
    {
        var card = new Card();
        card.root = StaffUi.CreateUi("Guest", listContent);
        ((RectTransform)card.root.transform).sizeDelta = new Vector2(0f, RowHeight);
        card.root.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        card.background = card.root.AddComponent<Image>();
        card.background.sprite = CardSprite();
        card.background.type = Image.Type.Sliced;
        card.background.raycastTarget = true;   // scroll aj ťahaním za riadok

        // náhľad hosťa
        var portraitGo = StaffUi.CreateUi("Portrait", card.root.transform);
        var pr = (RectTransform)portraitGo.transform;
        pr.anchorMin = pr.anchorMax = new Vector2(0f, 0.5f);
        pr.pivot = new Vector2(0f, 0.5f);
        pr.anchoredPosition = new Vector2(8f, 0f);
        pr.sizeDelta = new Vector2(56f, 56f);
        card.portrait = portraitGo.AddComponent<Image>();
        card.portrait.preserveAspect = true;
        card.portrait.raycastTarget = false;

        // VIP hviezdička na rohu portrétu
        card.vipBadge = StaffUi.CreateUi("Vip", portraitGo.transform);
        var vr = (RectTransform)card.vipBadge.transform;
        vr.anchorMin = vr.anchorMax = new Vector2(1f, 1f);
        vr.pivot = new Vector2(0.5f, 0.5f);
        vr.anchoredPosition = new Vector2(-4f, -4f);
        vr.sizeDelta = new Vector2(26f, 26f);
        var star = card.vipBadge.AddComponent<Image>();
        star.sprite = Resources.Load<Sprite>("UI/Icons/vip_star");
        star.preserveAspect = true;
        star.raycastTarget = false;
        card.vipBadge.SetActive(false);

        // požiadavky (ikonka budovy + názov), vedľa seba
        var wishGo = StaffUi.CreateUi("Wishes", card.root.transform);
        var wr = (RectTransform)wishGo.transform;
        wr.anchorMin = new Vector2(0f, 0.5f);
        wr.anchorMax = new Vector2(1f, 0.5f);
        wr.pivot = new Vector2(0f, 0.5f);
        wr.offsetMin = new Vector2(74f, -24f);
        wr.offsetMax = new Vector2(-10f, 24f);
        var wishBg = wishGo.AddComponent<Image>();
        wishBg.sprite = WishSprite();
        wishBg.type = Image.Type.Sliced;
        wishBg.raycastTarget = false;

        card.chips = new GameObject[3];
        card.icons = new Image[3];
        card.wishes = new Text[3];
        for (int i = 0; i < card.chips.Length; i++)
        {
            var chip = StaffUi.CreateUi("Wish" + i, wishGo.transform);
            var cr = (RectTransform)chip.transform;
            cr.anchorMin = new Vector2(0f, 0f);
            cr.anchorMax = new Vector2(0f, 1f);
            cr.pivot = new Vector2(0f, 0.5f);
            cr.offsetMin = new Vector2(6f + i * ChipWidth, 0f);
            cr.offsetMax = new Vector2(6f + (i + 1) * ChipWidth - 4f, 0f);
            card.chips[i] = chip;

            var iconGo = StaffUi.CreateUi("Icon", chip.transform);
            var ir = (RectTransform)iconGo.transform;
            ir.anchorMin = ir.anchorMax = new Vector2(0f, 0.5f);
            ir.pivot = new Vector2(0f, 0.5f);
            ir.anchoredPosition = Vector2.zero;
            ir.sizeDelta = new Vector2(36f, 36f);
            card.icons[i] = iconGo.AddComponent<Image>();
            card.icons[i].preserveAspect = true;
            card.icons[i].raycastTarget = false;

            var textGo = StaffUi.CreateUi("Text", chip.transform);
            var tr = (RectTransform)textGo.transform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(40f, 0f);
            tr.offsetMax = Vector2.zero;
            card.wishes[i] = textGo.AddComponent<Text>();
            StaffUi.SetupText(card.wishes[i], 19, ValueColor, TextAnchor.MiddleLeft);
            StaffUi.AddOutline(textGo, 1.4f);
            StaffUi.FitText(card.wishes[i], 12);
            chip.SetActive(false);
        }

        card.none = StaffUi.CreateText("None", wishGo.transform, Vector2.zero, Vector2.zero, 19, SubColor, TextAnchor.MiddleCenter);
        StaffUi.Stretch(card.none.rectTransform);
        card.none.text = "—";
        card.none.gameObject.SetActive(false);

        return card;
    }

    // =====================================================================
    // Pomocné
    // =====================================================================

    static VipGuestMarker Vip(GameObject guest)
    {
        if (guest == null) return null;
        var marker = guest.GetComponent<VipGuestMarker>();
        if (marker == null) marker = guest.GetComponentInParent<VipGuestMarker>();
        if (marker == null) marker = guest.GetComponentInChildren<VipGuestMarker>();
        return marker != null && marker.Personality != null ? marker : null;
    }

    // VIP má vlastný portrét, bežný hosť podľa modelu (Resources/UI/Guests/guest_<model>.png).
    static Sprite Portrait(GameObject guest, VipGuestMarker vip)
    {
        if (vip != null && vip.Personality.portrait != null) return vip.Personality.portrait;

        string name = guest != null ? guest.name : "";
        if (name.EndsWith("(Clone)")) name = name.Substring(0, name.Length - "(Clone)".Length).Trim();
        // koreň hosťa sa volá "Guest_" + meno modelu, napr. "Guest_Guest_Father"
        string model = name.StartsWith("Guest_") ? name.Substring("Guest_".Length) : name;

        if (!portraitCache.TryGetValue(model, out var sprite) || sprite == null)
        {
            sprite = Resources.Load<Sprite>("UI/Guests/guest_" + model);
            if (sprite == null) sprite = Resources.Load<Sprite>("UI/Guests/guest_" + name);
            if (sprite == null) sprite = StaffUiSprites.Person;
            portraitCache[model] = sprite;
        }
        return sprite;
    }

    static Sprite Icon(string path)
    {
        if (!iconCache.TryGetValue(path, out var sprite) || sprite == null)
        {
            sprite = Resources.Load<Sprite>(path);
            iconCache[path] = sprite;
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

    // Vypnutý Domain Reload: zničený sprite treba spoznať cez Unity "== null".
    static Sprite CardSprite()
    {
        if (cardSprite == null)
            cardSprite = UpgradePopup.Sprites.RoundRect(120, 64, 18f, 2.5f,
                new Color(0.2f, 0.12f, 0.06f, 1f), new Color(0.32f, 0.21f, 0.11f, 1f),
                new Color(0.93f, 0.72f, 0.28f, 0.7f), new Color(1f, 0.88f, 0.55f, 0.8f));
        return cardSprite;
    }

    static Sprite VipCardSprite()
    {
        if (vipCardSprite == null)
            vipCardSprite = UpgradePopup.Sprites.RoundRect(120, 64, 18f, 3.5f,
                new Color(0.36f, 0.24f, 0.06f, 1f), new Color(0.52f, 0.35f, 0.08f, 1f),
                new Color(1f, 0.78f, 0.28f, 1f), new Color(1f, 0.92f, 0.6f, 1f));
        return vipCardSprite;
    }

    static Sprite WishSprite()
    {
        if (wishSprite == null)
            wishSprite = UpgradePopup.Sprites.RoundRect(120, 64, 14f, 2.5f,
                new Color(0f, 0f, 0f, 0.32f), new Color(0f, 0f, 0f, 0.26f),
                new Color(0.93f, 0.72f, 0.28f, 0.45f), new Color(0.93f, 0.72f, 0.28f, 0.45f));
        return wishSprite;
    }

    static Sprite RedSprite()
    {
        if (redSprite == null)
            redSprite = UpgradePopup.Sprites.RoundRect(120, 80, 20f, 4f,
                new Color(0.72f, 0.1f, 0.08f, 1f), new Color(1f, 0.36f, 0.3f, 1f),
                new Color(0.42f, 0.04f, 0.03f, 1f), new Color(0.55f, 0.08f, 0.06f, 1f));
        return redSprite;
    }
}
