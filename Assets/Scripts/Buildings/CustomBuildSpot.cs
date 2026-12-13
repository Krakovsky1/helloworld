using UnityEngine;

// NFR-28: Všeobecné miesto pre novú budovu, ktorá sa na ostrove najprv postaví (ako bazén alebo wellness) -
// bez písania nového skriptu. Celá logika je v BuildSpot, tu sa len zadá interný názov (Label).
//
// Ako pridať novú budovu:
//  1. V scéne vytvor prázdny objekt na mieste budovy (Create Empty) a pridaj mu komponent CustomBuildSpot.
//  2. V Inspectore nastav: Label (napr. "Spa"), názov pre hráča (Name Nominative / Accusative),
//     od akej úrovne hotela sa dá postaviť, max. úroveň, ceny, modely úrovní (Level Models) a ikonku
//     (Built Icon Resource = cesta v Resources bez prípony).
//  3. Hotovo - ikonka "+", stavba na čas, platba drahokamami, zrušenie stavby aj uloženie hry fungujú samy.
// Personál a požiadavky hostí majú zatiaľ len budovy Hotel, Reštaurácia, Bar, Bazén a Wellness.
public class CustomBuildSpot : BuildSpot
{
    [Header("NFR-28: nová budova")]
    [Tooltip("Interný názov budovy (napr. Spa). Používa sa v uložení hry a v zázname udalostí - po vydaní nemeniť.")]
    [SerializeField] string label = "Spa";

    public override string Label => string.IsNullOrEmpty(label) ? name : label;

    // Modely sa priraďujú ručne v Inspectore (Level Models).
    protected override string[] DefaultModelPaths => new string[0];
}
