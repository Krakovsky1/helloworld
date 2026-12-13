using UnityEngine;

// NFR-28: Hostia z konfigurácie obsahu (Resources/Config/GameContent.asset, GameContentConfig).
// Ak konfigurácia existuje a má aspoň jedného platného hosťa, nahradí zoznam Guest Models zo scény
// a hosť sa vyberá podľa váhy (weight). Inak ostáva pôvodné správanie - náhodný hosť zo scény.
public partial class GuestWaveManager
{
    float[] guestWeights;   // váhy k guestModels (null = všetci rovnako často)

    void Awake()
    {
        ApplyContentConfig();
    }

    void ApplyContentConfig()
    {
        var content = GameContentConfig.Load();
        if (content == null) return;

        var list = content.ValidGuests();
        if (list.Count == 0) return;

        guestModels = new GuestModel[list.Count];
        guestWeights = new float[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            guestModels[i] = new GuestModel { model = list[i].model, rig = list[i].rig };
            guestWeights[i] = list[i].weight;
        }
        Debug.Log("NFR-28 | Hostia z konfigurácie obsahu: " + list.Count + " typov.");
    }

    // Index hosťa v guestModels - podľa váhy z konfigurácie, inak rovnomerne náhodne.
    int PickGuestModelIndex()
    {
        int count = guestModels != null ? guestModels.Length : 0;
        if (count == 0) return 0;
        if (guestWeights == null || guestWeights.Length != count) return Random.Range(0, count);

        float total = 0f;
        foreach (float w in guestWeights) total += Mathf.Max(0f, w);
        if (total <= 0f) return Random.Range(0, count);

        float roll = Random.value * total;
        for (int i = 0; i < count; i++)
        {
            roll -= Mathf.Max(0f, guestWeights[i]);
            if (roll < 0f) return i;
        }
        return count - 1;
    }
}
