using UnityEngine;

// NFR-07: hlavná akcia obrazovky má komponent PrimaryButton.
// Ostrov: Spustiť vlnu. Vlna: Personál (keď požiadavka čaká na voľného zamestnanca). Personál: Najať.
// Výsledok: Vyzdvihnúť.
// Vylepšenie: Vylepšiť. VIP ponuka: Pozvať. VIP priania: Splniť.
// Zavrieť, odmietnuť, odložiť, zrušiť stavbu a urýchliť hlavné nie sú.
public class PrimaryButton : MonoBehaviour
{
    public static void Ensure(Component control)
    {
        if (control == null)
            return;
        if (control.GetComponent<PrimaryButton>() == null)
            control.gameObject.AddComponent<PrimaryButton>();
    }

    public static void Clear(Component control)
    {
        if (control == null)
            return;
        PrimaryButton mark = control.GetComponent<PrimaryButton>();
        if (mark == null)
            return;
        if (Application.isPlaying)
            Destroy(mark);
        else
            DestroyImmediate(mark);
    }
}
