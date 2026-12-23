using System;
using UnityEngine;
using UnityEngine.UI;

// Výsledok vlny (po odchode hostí): obslúžené požiadavky, hodnotenie hostí, odmena a tlačidlo VYZDVIHNÚŤ.
// Celé sa stavia v kóde (štýl ako okno príchodu vlny), nahrádza starý RewardPanel zo scény (GuestWaveUI).
// NFR-10: sekcia PREČO TAKÝ VÝSLEDOK? - najviac 3 dôvody (WaveReport): odmietnutá vlna, zníženie odmeny,
//         nevybavené požiadavky, chýbajúci personál, neskoré priradenie ...
public class GuestWaveResultPopup : MonoBehaviour
{
    const float PanelWidth = 520f;
    const float WhyShift = 215f;              // NFR-10: o toľko je okno vyššie (sekcia PREČO)
    const float PanelHeight = 640f + WhyShift;

    static readonly Color TitleColor = StaffUiSprites.TitleColor;
    static readonly Color ValueColor = StaffUiSprites.ValueColor;
    static readonly Color SubColor = StaffUiSprites.SubColor;
    static readonly Color GoodColor = new Color(0.49f, 1f, 0.61f, 1f);
    static readonly Color BadColor = new Color(1f, 0.42f, 0.42f, 1f);
    static readonly Color VipColor = new Color(1f, 0.78f, 0.28f, 1f);
    static readonly Color BarColor = new Color(1f, 0.8f, 0.3f, 1f);

    static readonly GuestNeedType[] ServedTypes =
        { GuestNeedType.Room, GuestNeedType.Food, GuestNeedType.Drink, GuestNeedType.Relax };

    Action onClaim;
    WaveRewardManager rewards;
    GuestServiceManager services;

    GameObject root;
    RectTransform panel;
    readonly Text[] servedCounts = new Text[4];
    Image[] stars;
    Text average;
    Text ratingInfo;
    readonly RectTransform[] barFills = new RectTransform[5];
    readonly Text[] barCounts = new Text[5];
    Text penalty;
    Text why;   // NFR-10
    readonly Text[] rewardValues = new Text[3];
    readonly Text[] vipBonus = new Text[3];

    float openAnim;
    int lastRevision = -1;

    static Sprite boxSprite, barSprite;

    public static GuestWaveResultPopup Create(Action claim)
    {
        var go = new GameObject("GuestWaveResultPopup");
        var popup = go.AddComponent<GuestWaveResultPopup>();
        popup.onClaim = claim;
        return popup;
    }

    public void Show(WaveRewardManager rewardManager, GuestServiceManager serviceManager)
    {
        if (root == null) Build();

        rewards = rewardManager;
        services = serviceManager;
        root.SetActive(true);
        openAnim = 1f;
        Fill();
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

        if (GameText.Revision != lastRevision) Fill();   // zmena jazyka
    }

    void Fill()
    {
        lastRevision = GameText.Revision;
        if (rewards == null) return;

        // obslúžené požiadavky
        int[] served = { rewards.RoomCount, rewards.FoodCount, rewards.DrinkCount, rewards.RelaxCount };
        for (int i = 0; i < servedCounts.Length; i++)
            servedCounts[i].text = served[i].ToString();

        // hodnotenie hostí
        int total = services != null ? services.TotalRatings : 0;
        int sum = 0;
        int maxCount = 1;
        for (int star = 1; star <= 5; star++)
        {
            int count = services != null ? services.GetRatingCount(star) : 0;
            sum += star * count;
            maxCount = Mathf.Max(maxCount, count);
        }

        float avg = total > 0 ? (float)sum / total : 0f;
        StaffUi.SetStars(stars, total > 0 ? Mathf.Clamp(Mathf.RoundToInt(avg), 0, 5) : 0);
        string avgText = avg.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        if (!StaffText.IsEnglish) avgText = avgText.Replace('.', ',');
        average.text = total > 0 ? avgText : "–";

        if (total > 0)
        {
            int below = services.RatingsBelowFive;
            ratingInfo.text = StaffText.T("result_ratings", "Hodnotení: {0}   •   pod 5 hviezdičiek: {1} ({2} %)",
                "Ratings: {0}   •   below 5 stars: {1} ({2}%)", total, below, Mathf.RoundToInt(services.RatingsBelowFivePercentage));
        }
        else if (rewards.TotalRatingsAtWaveEnd > 0)
        {
            // po načítaní uloženej hry sú známe len súhrnné čísla z konca vlny
            ratingInfo.text = StaffText.T("result_ratings", "Hodnotení: {0}   •   pod 5 hviezdičiek: {1} ({2} %)",
                "Ratings: {0}   •   below 5 stars: {1} ({2}%)", rewards.TotalRatingsAtWaveEnd, rewards.RatingsBelowFiveAtWaveEnd,
                Mathf.RoundToInt(rewards.RatingsBelowFivePercentage));
        }
        else
        {
            ratingInfo.text = StaffText.T("result_no_ratings", "Bez hodnotení", "No ratings");
        }

        for (int i = 0; i < 5; i++)
        {
            int star = 5 - i;
            int count = services != null ? services.GetRatingCount(star) : 0;
            barCounts[i].text = count.ToString();
            barFills[i].anchorMax = new Vector2(total > 0 ? (float)count / maxCount : 0f, 1f);
        }

        if (rewards.RatingPenaltyApplied)
        {
            penalty.text = GameText.GetOr("reward_penalty", StaffText.T("result_penalty", "ZNÍŽENIE ODMENY: -20 %", "REWARD PENALTY: -20%"));
            penalty.color = BadColor;
        }
        else
        {
            penalty.text = GameText.GetOr("no_reward_penalty", StaffText.T("result_no_penalty", "BEZ ZNÍŽENIA ODMENY", "NO REWARD PENALTY"));
            penalty.color = GoodColor;
        }
        if (rewards.HasVipGuest && rewards.VipWishesEarned)
            penalty.text += "   •   " + StaffText.T("result_vip", "VIP x{0}", "VIP x{0}", rewards.VipRewardMultiplier.ToString("0.##"));
        else if (rewards.HasVipGuest)
            penalty.text += "\n" + StaffText.T("result_vip_locked", "VIP násobiteľ čaká na splnené priania", "The VIP multiplier waits until the wishes are done");
        penalty.text += "\n" + StaffText.T(
            "result_satisfaction_pay",
            "Spokojnosť {0} % je výplata v minciach",
            "Satisfaction {0}% is the coin payout",
            Mathf.RoundToInt(rewards.SatisfactionPay * 100f));

        // NFR-10: prečo taký výsledok
        why.text = WaveReport.ExplainResult(rewards);

        // odmena
        int[] values = { rewards.TotalCoins, rewards.TotalEnergy, rewards.TotalResortValue };
        int[] bonus = { rewards.VipBonusCoins, rewards.VipBonusEnergy, rewards.VipBonusResortValue };
        for (int i = 0; i < 3; i++)
        {
            rewardValues[i].text = "+" + values[i];
            bool showVip = rewards.HasVipGuest && bonus[i] > 0;
            vipBonus[i].gameObject.SetActive(showVip);
            if (showVip) vipBonus[i].text = "VIP +" + bonus[i];
        }
    }

    // =====================================================================
    // Stavba UI
    // =====================================================================

    void Build()
    {
        StaffUi.SetupCanvas(gameObject, 150);   // nad HUD (100), pod oknami (200+)

        root = StaffUi.CreateUi("Root", transform);
        StaffUi.Stretch((RectTransform)root.transform);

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

        // hviezda prekrývajúca horný okraj
        var badge = StaffUi.CreateUi("Badge", panel);
        StaffUi.Place(badge, new Vector2(0f, 2f), new Vector2(80f, 80f));
        var badgeImage = badge.AddComponent<Image>();
        badgeImage.sprite = Resources.Load<Sprite>("UI/Icons/vip_star");
        badgeImage.preserveAspect = true;
        badgeImage.raycastTarget = false;
        badge.SetActive(badgeImage.sprite != null);

        var title = StaffUi.CreateText("Title", panel, new Vector2(0f, -60f), new Vector2(PanelWidth - 60f, 38f), 28, TitleColor, TextAnchor.MiddleCenter);
        GameTextView.Set(title, () => GameText.GetOr("wave_reward", StaffText.T("result_title", "ODMENA ZA VLNU", "WAVE REWARD")));

        // --- obslúžené požiadavky ---
        var servedLabel = StaffUi.CreateText("ServedLabel", panel, new Vector2(0f, -98f), new Vector2(PanelWidth - 60f, 24f), 17, SubColor, TextAnchor.MiddleCenter);
        GameTextView.Set(servedLabel, () => StaffText.T("result_served", "OBSLÚŽENÉ POŽIADAVKY", "SERVED REQUESTS"));
        for (int i = 0; i < ServedTypes.Length; i++)
        {
            float x = (i - 1.5f) * 114f;
            var tile = Box("Served" + i, new Vector2(x, -136f), new Vector2(106f, 50f));
            var icon = StaffUi.CreateUi("Icon", tile.transform);
            var ir = (RectTransform)icon.transform;
            ir.anchorMin = ir.anchorMax = new Vector2(0f, 0.5f);
            ir.pivot = new Vector2(0f, 0.5f);
            ir.anchoredPosition = new Vector2(6f, 0f);
            ir.sizeDelta = new Vector2(38f, 38f);
            var iconImage = icon.AddComponent<Image>();
            iconImage.sprite = Resources.Load<Sprite>(ServiceIcon(ServedTypes[i]));
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            servedCounts[i] = StaffUi.CreateRowText(tile.transform, "Count", 48f, 52f, 24, ValueColor, TextAnchor.MiddleCenter);
        }

        // --- hodnotenie hostí ---
        var ratingLabel = StaffUi.CreateText("RatingLabel", panel, new Vector2(0f, -184f), new Vector2(PanelWidth - 60f, 24f), 17, SubColor, TextAnchor.MiddleCenter);
        GameTextView.Set(ratingLabel, () => GameText.GetOr("guest_rating", StaffText.T("result_rating", "HODNOTENIE HOSTÍ", "GUEST RATING")));

        var ratingBox = Box("Rating", new Vector2(0f, -300f), new Vector2(PanelWidth - 56f, 196f));
        var starsRow = StaffUi.CreateUi("Stars", ratingBox.transform);
        StaffUi.Place(starsRow, new Vector2(-34f, -28f), new Vector2(220f, 40f));
        stars = new Image[5];   // StaffUi.CreateStars robí len 3 (personál), tu treba 5
        for (int i = 0; i < stars.Length; i++)
        {
            var star = StaffUi.CreateUi("Star" + i, starsRow.transform);
            var sr = (RectTransform)star.transform;
            sr.anchorMin = sr.anchorMax = new Vector2(0f, 0.5f);
            sr.pivot = new Vector2(0.5f, 0.5f);
            sr.anchoredPosition = new Vector2(20f + i * 42f, 0f);
            sr.sizeDelta = new Vector2(36f, 36f);
            stars[i] = star.AddComponent<Image>();
            stars[i].raycastTarget = false;
        }
        average = StaffUi.CreateText("Average", ratingBox.transform, new Vector2(124f, -28f), new Vector2(90f, 40f), 32, ValueColor, TextAnchor.MiddleLeft);
        ratingInfo = StaffUi.CreateText("Info", ratingBox.transform, new Vector2(0f, -62f), new Vector2(PanelWidth - 80f, 22f), 16, SubColor, TextAnchor.MiddleCenter);
        StaffUi.FitText(ratingInfo, 11);

        // rozdelenie hodnotení 5 -> 1 hviezdička
        for (int i = 0; i < 5; i++)
        {
            float y = -90f - i * 21f;
            var label = StaffUi.CreateText("Stars" + (5 - i), ratingBox.transform, new Vector2(-170f, y), new Vector2(24f, 20f), 16, ValueColor, TextAnchor.MiddleRight);
            label.text = (5 - i).ToString();
            var starIcon = StaffUi.CreateUi("Star", ratingBox.transform);
            StaffUi.Place(starIcon, new Vector2(-146f, y), new Vector2(18f, 18f));
            var si = starIcon.AddComponent<Image>();
            si.sprite = StaffUiSprites.StarFull;
            si.raycastTarget = false;

            var track = StaffUi.CreateUi("Track", ratingBox.transform);
            StaffUi.Place(track, new Vector2(10f, y), new Vector2(270f, 12f));
            var trackImage = track.AddComponent<Image>();
            trackImage.sprite = BarSprite();
            trackImage.type = Image.Type.Sliced;
            trackImage.color = new Color(0f, 0f, 0f, 0.45f);
            trackImage.raycastTarget = false;
            var fill = StaffUi.CreateUi("Fill", track.transform);
            barFills[i] = (RectTransform)fill.transform;
            barFills[i].anchorMin = Vector2.zero;
            barFills[i].anchorMax = new Vector2(0f, 1f);
            barFills[i].offsetMin = Vector2.zero;
            barFills[i].offsetMax = Vector2.zero;
            var fillImage = fill.AddComponent<Image>();
            fillImage.sprite = BarSprite();
            fillImage.type = Image.Type.Sliced;
            fillImage.color = BarColor;
            fillImage.raycastTarget = false;

            barCounts[i] = StaffUi.CreateText("Count", ratingBox.transform, new Vector2(176f, y), new Vector2(44f, 20f), 16, ValueColor, TextAnchor.MiddleLeft);
        }

        penalty = StaffUi.CreateText("Penalty", panel, new Vector2(0f, -416f), new Vector2(PanelWidth - 60f, 26f), 18, GoodColor, TextAnchor.MiddleCenter);
        StaffUi.FitText(penalty, 12);

        // --- NFR-10: prečo taký výsledok ---
        var whyLabel = StaffUi.CreateText("WhyLabel", panel, new Vector2(0f, -446f), new Vector2(PanelWidth - 60f, 24f), 17, SubColor, TextAnchor.MiddleCenter);
        GameTextView.Set(whyLabel, () => UiText.T("result_why", "PREČO TAKÝ VÝSLEDOK?", "WHY THIS RESULT?"));
        var whyBox = Box("Why", new Vector2(0f, -554f), new Vector2(PanelWidth - 56f, 180f));
        why = StaffUi.CreateText("Text", whyBox.transform, Vector2.zero, Vector2.zero, 18, ValueColor, TextAnchor.MiddleLeft);
        StaffUi.Stretch(why.rectTransform);
        StaffUi.FitText(why, 13, 14f, 8f);

        // --- odmena ---
        string[] icons = { "UI/Icons/coin", "UI/Icons/energy", "UI/Icons/value" };
        for (int i = 0; i < 3; i++)
        {
            // kolónka s energiou (i = 1) je posunutá o 10 px doľava, aby nebola natlačená na hodnotu rezortu
            float x = (i - 1f) * 152f + (i == 1 ? -10f : 0f);
            var pill = Box("Reward" + i, new Vector2(x + 10f, -470f - WhyShift), new Vector2(124f, 50f));
            var icon = StaffUi.CreateUi("Icon", panel);
            StaffUi.Place(icon, new Vector2(x - 52f, -470f - WhyShift), new Vector2(58f, 58f));
            var iconImage = icon.AddComponent<Image>();
            iconImage.sprite = Resources.Load<Sprite>(icons[i]);
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            // menšie písmo a text začína až za ikonkou; väčšia suma (napr. +12 500) sa ešte zmenší, neprelína
            rewardValues[i] = StaffUi.CreateRowText(pill.transform, "Value", 30f, 88f, 22, ValueColor, TextAnchor.MiddleCenter);
            StaffUi.FitText(rewardValues[i], 12);
            vipBonus[i] = StaffUi.CreateText("Vip", panel, new Vector2(x + 10f, -506f - WhyShift), new Vector2(124f, 20f), 15, VipColor, TextAnchor.MiddleCenter);
            vipBonus[i].gameObject.SetActive(false);
        }

        var claim = StaffUi.CreateButton(panel, "Claim", "", StaffUiSprites.Green,
            new Vector2(0f, -PanelHeight + 54f), new Vector2(240f, 62f), 26, out _, out var claimText);
        StaffUi.FitText(claimText, 14, 12f, 8f);
        GameTextView.Set(claimText, () => GameText.GetOr("claim", StaffText.T("result_claim", "VYZDVIHNÚŤ", "CLAIM")));
        claim.onClick.AddListener(() => onClaim?.Invoke());
        PrimaryButton.Ensure(claim);

        root.SetActive(false);
    }

    // tmavý rámik so zlatým okrajom (umiestnený od horného stredu panela)
    GameObject Box(string name, Vector2 position, Vector2 size)
    {
        var go = StaffUi.CreateUi(name, panel);
        StaffUi.Place(go, position, size);
        var image = go.AddComponent<Image>();
        image.sprite = BoxSprite();
        image.type = Image.Type.Sliced;
        image.raycastTarget = false;
        return go;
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
    static Sprite BoxSprite()
    {
        if (boxSprite == null)
            boxSprite = UpgradePopup.Sprites.RoundRect(120, 64, 14f, 2.5f,
                new Color(0f, 0f, 0f, 0.32f), new Color(0f, 0f, 0f, 0.26f),
                new Color(0.93f, 0.72f, 0.28f, 0.45f), new Color(0.93f, 0.72f, 0.28f, 0.45f));
        return boxSprite;
    }

    static Sprite BarSprite()
    {
        if (barSprite == null)
            barSprite = UpgradePopup.Sprites.RoundRect(24, 12, 5f, 0.01f, Color.white, Color.white, Color.white, Color.white);
        return barSprite;
    }
}
