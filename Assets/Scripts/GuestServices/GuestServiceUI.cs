using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class GuestServiceUI : MonoBehaviour
{
    [Header("Manažéri")]
    [SerializeField] private GuestServiceManager serviceManager;
    [SerializeField] private StaffManager staffManager;

    [Header("UI")]
    [SerializeField] private Transform requestList;
    [SerializeField] private GameObject requestRowTemplate;
    [SerializeField] private TMP_Text staffCountText;
    [SerializeField] private TMP_Text pendingRequestsCountText;

    [Header("VIP vzhľad")]
    [SerializeField] private Color vipRowColor = new Color(0.24f, 0.18f, 0.08f, 1f);
    [SerializeField] private Color vipTextColor = new Color(1f, 0.78f, 0.28f, 1f);
    [SerializeField] private Color vipOutlineColor = new Color(1f, 0.68f, 0.16f, 1f);

    private readonly List<GameObject> createdRows = new List<GameObject>();

    // Nový vzhľad požiadaviek: výsuvný panel zľava (portrét hosťa, želanie, PERSONÁL, počet nevybavených).
    [Header("Výsuvný panel požiadaviek")]
    [SerializeField] private bool useRequestDrawer = true;
    private GuestRequestDrawer drawer;

    // FR-14: personál po budovách (počet voľných zamestnancov, zmena obsadenia).
    private StaffRoster subscribedRoster;

    private void Awake()
    {
        if (serviceManager == null)
            serviceManager = FindAnyObjectByType<GuestServiceManager>();

        if (staffManager == null)
            staffManager = FindAnyObjectByType<StaffManager>();

        if (useRequestDrawer)
        {
            drawer = GuestRequestDrawer.Create(serviceManager);

            // pôvodný zoznam zo scény sa nahrádza výsuvným panelom
            if (requestList != null)
                requestList.gameObject.SetActive(false);
            if (pendingRequestsCountText != null)
                pendingRequestsCountText.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (drawer != null)
            Destroy(drawer.gameObject);
    }

    private void OnEnable()
    {
        if (drawer != null)
            drawer.SetVisible(true);

        if (serviceManager != null)
            serviceManager.OnRequestsChanged += RefreshUI;

        if (staffManager != null)
            staffManager.OnStaffChanged += RefreshUI;

        SubscribeRoster();
        RefreshUI();
    }

    private void SubscribeRoster()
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

    // StaffRoster vzniká až po štarte scény - prihlásime sa, keď existuje.
    private void Update()
    {
        if (subscribedRoster == null && StaffRoster.Instance != null)
        {
            SubscribeRoster();
            RefreshUI();
        }
    }

    private void OnDisable()
    {
        if (serviceManager != null)
            serviceManager.OnRequestsChanged -= RefreshUI;

        if (staffManager != null)
            staffManager.OnStaffChanged -= RefreshUI;

        if (subscribedRoster != null)
            subscribedRoster.Changed -= RefreshUI;
        subscribedRoster = null;

        if (drawer != null)
            drawer.SetVisible(false);
    }

    private void RefreshUI()
    {
        RefreshStaffCount();
        RefreshRequestList();
        RefreshPendingRequestsCount();
    }

    private void RefreshPendingRequestsCount()
    {
        if (drawer != null)
            return;   // počet nevybavených ukazuje krúžok na záložke panela

        if (pendingRequestsCountText == null || serviceManager == null)
            return;

        GameTextBinding.Set(pendingRequestsCountText, "pending_requests_count", serviceManager.PendingRequestCount);
    }

    private void RefreshStaffCount()
    {
        if (staffCountText == null)
            return;

        // FR-14: celkový počet zamestnancov sa nezobrazuje - vyťaženosť budov je v tabuľke vpravo hore
        if (StaffRoster.Instance != null)
        {
            if (staffCountText.gameObject.activeSelf)
                staffCountText.gameObject.SetActive(false);
            return;
        }

        if (staffManager != null)
            GameTextBinding.Set(staffCountText, "staff_count", staffManager.AvailableStaff, staffManager.TotalStaff);
    }

    private void RefreshRequestList()
    {
        if (drawer != null)
        {
            drawer.Refresh();
            return;
        }

        if (requestList == null || requestRowTemplate == null || serviceManager == null)
            return;

        foreach (GameObject row in createdRows)
        {
            if (row != null)
                Destroy(row);
        }
        createdRows.Clear();

        foreach (GuestServiceManager.ServiceRequest request in serviceManager.ActiveRequests)
        {
            if (request != null)
                CreateRequestRow(request);
        }
    }

    private void CreateRequestRow(GuestServiceManager.ServiceRequest request)
    {
        GameObject row = Instantiate(requestRowTemplate, requestList);
        row.name = (IsVipRequest(request) ? "VIP_Request_" : "Request_") + request.Type;
        row.SetActive(true);
        createdRows.Add(row);

        TMP_Text requestText = null;
        TMP_Text buttonText = null;

        foreach (TMP_Text text in row.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == "RequestText")
                requestText = text;
            else if (text.name == "Text (TMP)")
                buttonText = text;
        }

        Button assignButton = FindAssignButton(row.transform);

        if (requestText == null || assignButton == null)
        {
            Debug.LogError("GuestServiceUI: V RequestRowTemplate chýba RequestText alebo AssignButton.");
            return;
        }

        VipGuestMarker vipMarker = GetVipMarker(request);
        bool isVip = vipMarker != null;

        if (isVip)
        {
            // VIP riadok zobrazuje iba označenie VIP – meno ani požiadavku nezobrazujeme.
            requestText.text = "<b>★ VIP</b>";
            requestText.color = vipTextColor;
            ApplyVipRowStyle(row);
        }
        else
        {
            GameTextBinding.Set(requestText, GetServiceKey(request.Type));
            requestText.color = Color.white;
        }

        if (request.IsAssigned)
        {
            assignButton.interactable = false;
            PrimaryButton.Clear(assignButton);
            if (buttonText != null)
                GameTextBinding.Set(buttonText, "serving");
        }
        else
        {
            // FR-14: hostí obsluhujú zamestnanci budov automaticky. Čakajúca požiadavka (nikto voľný)
            // ponúkne otvorenie personálu budovy - tam hráč presunie alebo najme zamestnanca.
            bool waitsForStaff = !serviceManager.CanAssign(request);
            assignButton.interactable = StaffRoster.Instance != null || waitsForStaff == false;
            if (waitsForStaff)
                PrimaryButton.Ensure(assignButton);
            else
                PrimaryButton.Clear(assignButton);
            if (buttonText != null)
                buttonText.text = StaffText.T("request_staff_btn", "PERSONÁL", "STAFF");

            assignButton.onClick.RemoveAllListeners();
            assignButton.onClick.AddListener(() =>
            {
                if (StaffRoster.Instance != null)
                {
                    StaffBuildingButtons.OpenStaffPanel(StaffRoster.BuildingsFor(request.Type)[0]);
                    return;
                }

                bool assigned = serviceManager.AssignRequest(request);
                if (!assigned)
                    Debug.Log("Požiadavku sa nepodarilo priradiť.");
            });
        }
    }

    private bool IsVipRequest(GuestServiceManager.ServiceRequest request)
    {
        return GetVipMarker(request) != null;
    }

    private VipGuestMarker GetVipMarker(GuestServiceManager.ServiceRequest request)
    {
        if (request == null || request.Guest == null)
            return null;

        VipGuestMarker marker = request.Guest.GetComponent<VipGuestMarker>();
        if (marker == null)
            marker = request.Guest.GetComponentInParent<VipGuestMarker>();
        if (marker == null)
            marker = request.Guest.GetComponentInChildren<VipGuestMarker>(true);

        return marker;
    }

    private void ApplyVipRowStyle(GameObject row)
    {
        // Uprednostníme Image priamo na riadku, aby sme omylom nezafarbili tlačidlo ASSIGN.
        Image background = row.GetComponent<Image>();

        if (background != null)
        {
            background.color = vipRowColor;

            // Outline musí byť na rovnakom GameObjecte ako Image/Graphic.
            Outline outline = background.GetComponent<Outline>();
            if (outline == null)
                outline = background.gameObject.AddComponent<Outline>();

            outline.effectColor = vipOutlineColor;
            outline.effectDistance = new Vector2(3f, 3f);
            outline.useGraphicAlpha = true;
        }
        else
        {
            // Ak template nemá Image na koreni, zvýrazníme aspoň samotný text.
            Outline outline = row.GetComponent<Outline>();
            if (outline == null)
                outline = row.AddComponent<Outline>();

            outline.effectColor = vipOutlineColor;
            outline.effectDistance = new Vector2(2f, 2f);
            outline.useGraphicAlpha = true;
        }
    }

    private Button FindAssignButton(Transform root)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "AssignButton")
                return child.GetComponent<Button>();
        }

        return null;
    }

    private string GetServiceKey(GuestNeedType type)
    {
        switch (type)
        {
            case GuestNeedType.Food:
                return "request_restaurant";

            case GuestNeedType.Drink:
                return "request_bar";

            case GuestNeedType.Relax:
                return "request_relax";

            default:
                return "request_room";
        }
    }
}
