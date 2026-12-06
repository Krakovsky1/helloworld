using UnityEngine;
using UnityEngine.UI;
using TMPro;

// FR-14: s personálom po budovách (StaffRoster) sa tlačidlo najímania aj celkový počet zamestnancov skryjú -
// personál sa najíma v paneli budovy (ikonka vedľa H / R / B ...) a vyťaženosť budov ukazuje tabuľka vpravo hore.
[DisallowMultipleComponent]
public class StaffHUD : MonoBehaviour
{
    [Header("References (Button = this object)")]
    [SerializeField] private StaffManager staffManager;
    [SerializeField] private TMP_Text staffCountText;
    [SerializeField] private Button hireStaffButton;
    [SerializeField] private TMP_Text hireButtonText;

    private ResortResources subscribedResources;
    private StaffRoster subscribedRoster;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();

        if (staffManager != null)
        {
            staffManager.OnStaffChanged -= RefreshUI;
            staffManager.OnStaffChanged += RefreshUI;
        }
        else
        {
            Debug.LogError("StaffHUD: Nenasiel sa StaffManager. Prirad ho v Inspectore.");
        }

        SubscribeToResources();
        SubscribeToRoster();
        GameText.Changed -= RefreshUI;
        GameText.Changed += RefreshUI;

        RefreshUI();
    }

    private void SubscribeToRoster()
    {
        StaffRoster roster = StaffRoster.Instance;
        if (roster == subscribedRoster)
            return;

        if (subscribedRoster != null)
            subscribedRoster.Changed -= RefreshUI;

        subscribedRoster = roster;

        if (subscribedRoster != null)
            subscribedRoster.Changed += RefreshUI;
    }

    // StaffRoster vzniká až po štarte scény.
    private void Update()
    {
        if (subscribedRoster == null && StaffRoster.Instance != null)
        {
            SubscribeToRoster();
            RefreshUI();
        }
    }

    private void OnDisable()
    {
        if (staffManager != null)
            staffManager.OnStaffChanged -= RefreshUI;

        if (subscribedResources != null)
            subscribedResources.Changed -= OnResourcesChanged;

        subscribedResources = null;

        if (subscribedRoster != null)
            subscribedRoster.Changed -= RefreshUI;
        subscribedRoster = null;
        GameText.Changed -= RefreshUI;
    }

    private void ResolveReferences()
    {
        // Najbezpecnejsie: StaffHUD je priamo na HireStaffButton.
        if (hireStaffButton == null)
            hireStaffButton = GetComponent<Button>();

        if (staffManager == null)
            staffManager = FindFirstObjectByType<StaffManager>();

        if (staffCountText == null)
        {
            GameObject countObject = GameObject.Find("StaffCountText");
            if (countObject != null)
                staffCountText = countObject.GetComponent<TMP_Text>();
        }

        if (hireButtonText == null && hireStaffButton != null)
            hireButtonText = hireStaffButton.GetComponentInChildren<TMP_Text>(true);
    }

    private void SubscribeToResources()
    {
        ResortResources current = ResortResources.Instance;

        if (subscribedResources == current)
            return;

        if (subscribedResources != null)
            subscribedResources.Changed -= OnResourcesChanged;

        subscribedResources = current;

        if (subscribedResources != null)
            subscribedResources.Changed += OnResourcesChanged;
        else
            Debug.LogError("StaffHUD: ResortResources.Instance je null. Skontroluj, ci je v scene aktivny objekt ResortResources.");
    }

    private void OnResourcesChanged()
    {
        RefreshUI();
    }

    private void RefreshUI()
    {
        ResolveReferences();

        // FR-14: personál po budovách - tlačidlo aj celkový počet skryjeme
        if (StaffRoster.Instance != null)
        {
            if (staffCountText != null && staffCountText.gameObject.activeSelf)
                staffCountText.gameObject.SetActive(false);

            if (hireStaffButton != null && hireStaffButton.gameObject.activeSelf)
                hireStaffButton.gameObject.SetActive(false);   // StaffHUD je na tomto objekte - tým sa vypne aj on
            return;
        }

        if (staffManager == null)
            return;

        if (staffCountText != null)
        {
            GameTextBinding.Set(staffCountText, "staff_count",
                staffManager.AvailableStaff, staffManager.TotalStaff);
        }

        int price = staffManager.HireCost;
        bool atMax = staffManager.TotalStaff >= staffManager.MaxStaff;

        if (hireButtonText != null)
        {
            if (atMax)
                GameTextBinding.Set(hireButtonText, "max_staff");
            else
                GameTextBinding.Set(hireButtonText, "hire_staff_hud", price);
        }

        // Pri chybajucom Resource manageri nedeaktivujeme Button potichu:
        // kliknutie zachyti handler a do Console vypise konkretny problem.
        ResortResources resources = ResortResources.Instance;
        if (hireStaffButton != null)
        {
            bool canAfford = resources != null && resources.Coins >= price;
            hireStaffButton.interactable = !atMax && (resources == null || canAfford);
        }
    }
}
