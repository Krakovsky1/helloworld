using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

// FR-14: Tabuľka vpravo hore (ServiceCapacityPanel z FR-07) ukazuje vyťaženosť personálu po budovách:
//   H  HOTEL         1 / 3     <- obsadení zamestnanci / všetci zamestnanci budovy
//   R  REŠTAURÁCIA   0 / 2
//   ...
// Pôvodné karty (Services / Drinks / Food, demo hodnoty) sa skryjú a namiesto nich sa vytvoria karty
// pre postavené budovy (kópie pôvodnej karty, takže dizajn ostáva rovnaký). Panel sa podľa počtu kariet predĺži.
// Pridá sa automaticky (StaffBuildingButtons), v scéne netreba nič nastavovať.
public class BuildingStaffCapacity : MonoBehaviour
{
    const float FirstCardY = -100f;     // ako pôvodná prvá karta (ServicesCard)
    const float CardSpacing = 64f;
    const float WaveGap = 14f;
    const float BottomPadding = 18f;

    class Card
    {
        public string label;
        public GameObject root;
        public TextMeshProUGUI initial;
        public TextMeshProUGUI title;
        public TextMeshProUGUI value;
        public RectTransform fill;
        public string shown;
    }

    static readonly string[] OriginalCards = { "ServicesCard", "DrinksCard", "FoodCard" };

    RectTransform panelRect;
    RectTransform template;
    RectTransform waveLabel;
    StaffRoster roster;
    readonly List<Card> cards = new List<Card>();
    string shownBuildings = "";
    float nextCheck;

    public static void AttachTo(ServiceCapacityPanel panel)
    {
        if (panel == null || panel.GetComponent<BuildingStaffCapacity>() != null) return;
        panel.gameObject.AddComponent<BuildingStaffCapacity>();
    }

    void Start()
    {
        panelRect = (RectTransform)transform;
        template = transform.Find("ServicesCard") as RectTransform;
        waveLabel = transform.Find("Wave") as RectTransform;

        if (template == null)
        {
            Debug.LogWarning("FR-14: v ServiceCapacityPanel chýba ServicesCard - vyťaženosť personálu sa nezobrazí.");
            enabled = false;
            return;
        }

        foreach (var name in OriginalCards)
        {
            var card = transform.Find(name);
            if (card != null) card.gameObject.SetActive(false);
        }

        Refresh();
    }

    void OnEnable()
    {
        GameText.Changed -= ForceRefresh;   // zmena jazyka -> názvy budov
        GameText.Changed += ForceRefresh;
    }

    void OnDisable()
    {
        GameText.Changed -= ForceRefresh;
        if (roster != null) roster.Changed -= Refresh;
        roster = null;
    }

    void Update()
    {
        // StaffRoster vzniká po štarte scény; postavené budovy (bazén / wellness) pribúdajú počas hry.
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;

        if (roster != StaffRoster.Instance)
        {
            if (roster != null) roster.Changed -= Refresh;
            roster = StaffRoster.Instance;
            if (roster != null) roster.Changed += Refresh;
        }
        Refresh();
    }

    void ForceRefresh()
    {
        foreach (var c in cards) c.shown = null;
        Refresh();
    }

    void Refresh()
    {
        if (template == null) return;
        var r = StaffRoster.Instance;
        var buildings = r != null ? r.AvailableBuildings() : new List<string>();

        string key = string.Join(",", buildings);
        if (key != shownBuildings)
        {
            shownBuildings = key;
            RebuildCards(buildings);
        }

        foreach (var c in cards)
        {
            int total = r != null ? r.CountInBuilding(c.label) : 0;
            int busy = 0;
            if (r != null)
                foreach (var e in r.InBuilding(c.label))
                    if (e.IsBusy) busy++;

            string name = StaffText.Building(c.label).ToUpperInvariant();
            string text = busy + " / " + total;
            string state = name + "|" + text;
            if (state == c.shown) continue;
            c.shown = state;

            if (c.title != null) c.title.text = name;
            if (c.value != null) c.value.text = text;
            if (c.fill != null)
            {
                float p = total > 0 ? Mathf.Clamp01((float)busy / total) : 0f;
                c.fill.anchorMin = Vector2.zero;
                c.fill.anchorMax = new Vector2(p, 1f);
                c.fill.offsetMin = Vector2.zero;
                c.fill.offsetMax = Vector2.zero;
                c.fill.gameObject.SetActive(p > 0.0001f);
            }
        }
    }

    void RebuildCards(List<string> buildings)
    {
        foreach (var c in cards)
            if (c.root != null) Destroy(c.root);
        cards.Clear();

        for (int i = 0; i < buildings.Count; i++)
        {
            var go = Instantiate(template.gameObject, transform);
            go.name = buildings[i] + "StaffCard";
            go.SetActive(true);

            // Kópia nesmie mať lokalizáciu pôvodnej karty (prepisovala by názov späť na SERVICES / S).
            foreach (var loc in go.GetComponentsInChildren<LocalizeStringEvent>(true)) Destroy(loc);
            foreach (var bind in go.GetComponentsInChildren<GameTextBinding>(true)) Destroy(bind);

            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = new Vector2(template.anchoredPosition.x, FirstCardY - i * CardSpacing);

            var card = new Card { label = buildings[i], root = go };
            foreach (var t in go.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (t.name == "Initial") card.initial = t;
                else if (t.name == "Title") card.title = t;
                else if (t.name == "Value") card.value = t;
            }
            foreach (var img in go.GetComponentsInChildren<Image>(true))
                if (img.name == "ProgressFill") card.fill = img.rectTransform;

            if (card.initial != null) card.initial.text = Initial(buildings[i]);
            cards.Add(card);
        }

        // Riadok s vlnou pod poslednú kartu a panel na výšku kariet.
        float cardHeight = template.sizeDelta.y;
        float lastBottom = FirstCardY - (Mathf.Max(1, buildings.Count) - 1) * CardSpacing - cardHeight;
        float height = -lastBottom + BottomPadding;
        if (waveLabel != null)
        {
            waveLabel.anchoredPosition = new Vector2(waveLabel.anchoredPosition.x, lastBottom - WaveGap);
            height = -(lastBottom - WaveGap - waveLabel.sizeDelta.y) + BottomPadding;
        }
        panelRect.sizeDelta = new Vector2(panelRect.sizeDelta.x, height);
    }

    static string Initial(string label)
    {
        switch (label)
        {
            case "Restaurant": return "R";
            case "Bar": return "B";
            case "Pool": return "P";
            case "Wellness": return "W";
            default: return "H";
        }
    }
}
