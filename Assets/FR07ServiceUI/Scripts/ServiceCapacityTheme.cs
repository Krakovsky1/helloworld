using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// FR-07: panel kapacity služieb v rovnakom štýle ako ostatné okná hry
/// (požiadavky hostí, odmena za vlnu, personál): tmavé drevo so zlatým okrajom,
/// zlatý nadpis, krémový text, riadky s jemným zlatým rámikom a krémové krúžky s písmenom.
/// Volá sa automaticky z ServiceCapacityPanel.Awake – v scéne netreba nič nastavovať.
/// Mení iba vzhľad (sprity a farby), texty, referencie ani rozloženie nemení.
/// </summary>
public static class ServiceCapacityTheme
{
    static readonly Color TrackColor = new Color(0f, 0f, 0f, 0.45f);
    static readonly Color DividerColor = new Color(0.93f, 0.72f, 0.28f, 0.45f);

    // výplne ukazovateľov: služby zelená, nápoje modrá, jedlo zlato-oranžová
    static readonly Color ServicesFill = new Color(0.45f, 0.95f, 0.5f, 1f);
    static readonly Color DrinksFill = new Color(0.42f, 0.8f, 1f, 1f);
    static readonly Color FoodFill = new Color(1f, 0.74f, 0.3f, 1f);

    public static void Apply(Transform root)
    {
        if (root == null) return;

        var panel = root.GetComponent<Image>();
        if (panel != null)
        {
            panel.sprite = StaffUiSprites.Panel;
            panel.type = Image.Type.Sliced;
            panel.pixelsPerUnitMultiplier = 1.5f;   // menší panel -> jemnejšie zaoblenie a okraj
            panel.color = Color.white;
        }
        var shadow = root.GetComponent<Shadow>();
        if (shadow != null)
        {
            shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            shadow.effectDistance = new Vector2(0f, -6f);
        }

        Tint(root.Find("Accent"), StaffUiSprites.Gold);
        Tint(root.Find("Divider"), DividerColor);
        Text(root, "Overline", StaffUiSprites.Gold);
        Text(root, "Heading", StaffUiSprites.TitleColor);
        Text(root, "Wave", StaffUiSprites.SubColor);

        Card(root.Find("ServicesCard"), ServicesFill);
        Card(root.Find("DrinksCard"), DrinksFill);
        Card(root.Find("FoodCard"), FoodFill);
    }

    static void Card(Transform card, Color fill)
    {
        if (card == null) return;

        var image = card.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = StaffUiSprites.Row;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f;
            image.color = Color.white;
        }

        var chip = card.Find("InitialBackground");
        if (chip != null && chip.TryGetComponent(out Image chipImage))
        {
            chipImage.sprite = StaffUiSprites.Chip;
            chipImage.type = Image.Type.Simple;
            chipImage.preserveAspect = true;
            chipImage.color = Color.white;
        }
        Text(card, "Initial", StaffUiSprites.ChipLetter);
        Text(card, "Title", StaffUiSprites.ValueColor);
        Text(card, "Value", StaffUiSprites.TitleColor);

        var track = card.Find("ProgressTrack");
        Tint(track, TrackColor);
        if (track != null) Tint(track.Find("ProgressFill"), fill);
    }

    static void Tint(Transform t, Color color)
    {
        if (t != null && t.TryGetComponent(out Image image)) image.color = color;
    }

    static void Text(Transform parent, string child, Color color)
    {
        var t = parent.Find(child);
        if (t != null && t.TryGetComponent(out TMP_Text text)) text.color = color;
    }
}
