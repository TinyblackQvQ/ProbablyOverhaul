using ProbablyOverhaul.Presentation;
using System;
using System.Linq;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public sealed partial class UnityShopScene
{
    private enum ServicePanel { Customers, Phone }
    private readonly (ShopFloatingWindow Window, RectTransform Body, RectTransform Rows)[] serviceViews = new (ShopFloatingWindow, RectTransform, RectTransform)[2];
    private int weighedVersion, offerVersion;
    private const int ServicesPerPage = 4;
    private ShopFloatingWindow serviceWindow;
    private RectTransform serviceBody, serviceRows;
    private ServicePanel servicePanel;
    private int servicePage;

    private void RefreshOrderMail() => visuals.DrawOrderMail?.Invoke(shop.Orders.Any(order => !order.Delivered),shop.UnreadOrders);

    private void BindServices()
    {
        visuals.BindComputer?.Invoke(OpenTrade);
        visuals.BindOrdersComputer?.Invoke(() =>
        {
            if (shop.IsOutside || !Windows.IsRegistered(ShopWindows.Orders)) return;
            ToggleWindow(ShopWindows.Orders);
            shop.ReadOrderBoard();
        });
        shop.OrdersChanged += RefreshOrderMail;
        RefreshOrderMail();
        visuals.BindBell?.Invoke(() => { Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.Bell); RingBell(); });
        visuals.BindDismiss?.Invoke(() =>
        {
            Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.Dismiss);
            if (shop.CurrentVisit == null || !CanAdvanceVisit()) return;
            if (PerformVisitAction(shop.TryDismissCustomer)) CloseServices();
        });
        shop.NetworkServicesRequested += OpenNetwork;
        bool Act(CounterAction action) => PerformVisitAction(() => CounterSecuritySystem.TryAct(shop,shop.Player,shop.CurrentVisit,action));
        visuals.BindAlarm?.Invoke(() => Act(CounterAction.Report));
        visuals.BindSidearm?.Invoke(() => Act(shop.IsAiming ? CounterAction.Holster : CounterAction.Draw), () => !shop.IsAiming);
        visuals.BindPhone?.Invoke(() => ToggleWindow(ShopWindows.Phone));
        visuals.BindDoor?.Invoke(ShowTransit);
    }

    private void OpenNetwork()
    {
        Windows.Close(ShopWindows.Phone);
        OpenServices(ServicePanel.Phone);
    }

    private bool CanAdvanceVisit() => visuals.Arrest?.Busy != true && (visuals.Actor == null || visuals.Actor.CanAdvance(shop.CurrentVisit));

    private void RingBell()
    {
        if (shop.IsOutside || !shop.IsShutterOpen || !CanAdvanceVisit()) return;
        bool replacing = shop.CurrentVisit != null;
        if (replacing && !PerformVisitAction(shop.TryDismissCustomer)) return;
        if (shop.WaitingCustomers > 0)
            PerformVisitAction(shop.TryCallNextCustomer);
        else if ((shop.HasInvitations || !shop.HasDayCycle) && shop.CustomerChoices.Count != 0) OpenServices(ServicePanel.Customers);
        else if (!replacing) statusPanel.ShowMessage(visuals.Ui("none"));
    }

    private void OpenServices(ServicePanel panel)
    {
        if (shop.IsOutside) return;
        Windows.Close(ShopWindows.Trade);
        if (serviceWindow != null)
        {
            serviceWindow.Hide();
            serviceViews[(int)servicePanel] = (serviceWindow, serviceBody, serviceRows);
        }
        (serviceWindow, serviceBody, serviceRows) = serviceViews[(int)panel];
        servicePanel = panel;
        servicePage = 0;
        CancelSelection();
        if (serviceWindow == null)
        {
            serviceBody = new GameObject("Shop services", typeof(RectTransform)).GetComponent<RectTransform>();
            serviceBody.SetParent(root, false);
            serviceBody.sizeDelta = new Vector2(272, 226);
            serviceWindow = new ShopFloatingWindow(windowLayer, serviceBody, visuals, "", CloseServices);
            serviceWindow.Root.name = panel + " window";
        }
        if (!serviceWindow.Root.gameObject.activeSelf)
        {
            var size = serviceWindow.Root.sizeDelta;
            serviceWindow.Root.anchoredPosition = new Vector2((root.rect.width - size.x) / 2f, (size.y - root.rect.height) / 2f);
        }
        RefreshServices();
    }

    private void RefreshServices()
    {
        if (shop.IsOutside || servicePanel == ServicePanel.Customers && shop.CurrentVisit != null)
        {
            CloseServices();
            return;
        }
        serviceWindow.SetTitle(visuals.Ui(servicePanel == ServicePanel.Customers ? "customers" : "phone"));
        if (serviceRows != null)
        {
            serviceRows.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(serviceRows.gameObject);
        }
        serviceRows = WindowUI.Column(serviceBody, "Options", serviceBody.sizeDelta.x - 8, serviceBody.sizeDelta.y - 8);
        serviceRows.GetComponent<VerticalLayoutGroup>().spacing = 4;
        int count = servicePanel == ServicePanel.Customers ? shop.CustomerChoices.Count : shop.Catalog.PhoneServices.Count + shop.Catalog.NetworkUpgrades.Count;
        if (servicePanel == ServicePanel.Phone)
            WindowUI.Text(serviceRows, visuals.Font, $"{visuals.Ui("credits")} {shop.Player.Credits}", 13, 20);
        if (servicePanel == ServicePanel.Customers && shop.WaitingCustomers > 0)
            AddServiceAction(visuals.Ui("call"), () => PerformVisitAction(shop.TryCallNextCustomer), shop.IsShutterOpen);
        else if (count == 0)
            WindowUI.Text(serviceRows, visuals.Font, visuals.Ui("empty"), 13, 34);
        int end = Math.Min(count, (servicePage + 1) * ServicesPerPage);
        for (int i = servicePage * ServicesPerPage; i < end; i++) AddRegisteredOption(i);
        if (servicePage > 0) AddServiceAction(visuals.Ui("prev"), () => { servicePage--; RefreshServices(); });
        if (end < count) AddServiceAction(visuals.Ui("next"), () => { servicePage++; RefreshServices(); });
        Windows.Mount(serviceWindow);
        foreach (var row in serviceRows.GetComponentsInChildren<Button>())
            if (row.interactable) { EventSystem.current.SetSelectedGameObject(row.gameObject); break; }
    }

    private bool PerformVisitAction(Func<bool> action)
    {
        bool completed = RunShopAction(action);
        RefreshSidearm();
        foreach (var view in views)
            if (view.DrawnPlacementVersion != view.Grid.PlacementVersion) RefreshItems(view);
        if (serviceWindow != null && serviceWindow.Root.gameObject.activeSelf)
            RefreshServices();
        if (shop.Ending != null) ShowEnding();
        return completed;
    }

    private void AddRegisteredOption(int index)
    {
        switch (servicePanel)
        {
            case ServicePanel.Customers:
                var customer = shop.CustomerChoices[index];
                AddServiceAction(customer.Name, () => { if (RunShopAction(() => shop.TryWelcomeCustomer(customer.Id))) RefreshServices(); },
                    shop.CanWelcomeCustomer(customer));
                break;
            case ServicePanel.Phone:
                if (index >= shop.Catalog.PhoneServices.Count)
                {
                    var upgrade = shop.Catalog.NetworkUpgrades[index - shop.Catalog.PhoneServices.Count];
                    string title = upgrade.Title.Resolve(shop.Text) + " · " + shop.NetworkPrice(upgrade);
                    if (shop.HasNetworkUpgrade(upgrade.Id)) title += " ✓";
                    AddServiceAction(title, () => PerformVisitAction(() => shop.TryPurchaseNetworkUpgrade(upgrade.Id)),
                        shop.CanPurchaseNetworkUpgrade(upgrade));
                    break;
                }
                var service = shop.Catalog.PhoneServices[index];
                string name = service.LocalizedName?.Resolve(shop.Text) ?? service.Name;
                string label = string.IsNullOrEmpty(service.Group) ? name : service.Group + " · " + name;
                if (service.Cost != 0) label += " · " + service.Cost;
                if (shop.HasPhoneUpgrade(service.Id)) label += " ✓";
                var control = AddServiceAction(label, () => { if (RunShopAction(() => shop.TryUsePhoneService(service.Id))) RefreshServices(); },
                    shop.CanUsePhoneService(service));
                if (!string.IsNullOrEmpty(service.Description))
                    control.gameObject.AddComponent<ShopServiceHint>().Initialize(statusPanel.ShowMessage, service.Description);
                break;
        }
    }

    private Button AddServiceAction(string label, Action callback, bool enabled = true)
    {
        var button = AddAction(serviceRows, label, callback);
        button.interactable = enabled;
        button.GetComponent<LayoutElement>().preferredHeight = 24;
        button.GetComponentInChildren<TMPro.TMP_Text>().fontSize = 12;
        button.gameObject.AddComponent<MenuCancel>().Callback = () => { if (!Input.GetKeyDown(KeyCode.Escape)) Windows.CloseTop(); };
        return button;
    }

    private void CloseServices()
    {
        if (serviceWindow == null) return;
        serviceWindow.Hide();
        EventSystem.current.SetSelectedGameObject(null);
        RefreshSidearm();
    }

    private bool RunShopAction(Func<bool> execute)
    {
        try { return execute(); }
        catch (Exception error)
        {
            Debug.LogException(error);
            statusPanel.ShowMessage(error.Message);
            return false;
        }
    }
}

internal sealed class ShopServiceHint : MonoBehaviour, IPointerEnterHandler
{
    private Action<string> show;
    private string text;
    internal void Initialize(Action<string> showMessage, string description)
    { show = showMessage; text = description; }
    public void OnPointerEnter(PointerEventData eventData) => show(text);
}
