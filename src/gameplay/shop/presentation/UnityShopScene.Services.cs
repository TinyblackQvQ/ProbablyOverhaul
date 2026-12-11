using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Presentation;
using System;
using System.Linq;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private int weighedVersion, offerVersion;
    private const int ServicesPerPage = 4;
    private ShopFloatingWindow serviceWindow;
    private RectTransform serviceBody, serviceRows;
    private int servicePage;

    private void RefreshOrderMail() => visuals.DrawOrderMail?.Invoke(shop.Get<ShopOrderBoard>().Orders.Any(order => !order.Delivered),shop.Get<ShopOrderBoard>().UnreadOrders);

    private void BindServices()
    {
        visuals.BindComputer?.Invoke(OpenTrade);
        visuals.BindOrdersComputer?.Invoke(() =>
        {
            if (shop.Get<ShopTravel>().IsOutside || !Windows.IsRegistered(ShopWindows.Orders)) return;
            ToggleWindow(ShopWindows.Orders);
            shop.Get<ShopOrderBoard>().ReadOrderBoard();
        });
        shop.Get<ShopOrderBoard>().OrdersChanged += RefreshOrderMail;
        RefreshOrderMail();
        if (visuals.BellControl) bellInput = RegisterControl(visuals.BellControl, new SceneControl(
            () => { Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.Bell); RingBell(); },
            () => shop.CurrentVisit != null && !visuals.InstantBell(), .4f));
        if (visuals.DismissControl) RegisterControl(visuals.DismissControl, new SceneControl(() =>
        {
            Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.Dismiss);
            if (shop.CurrentVisit == null || !CanAdvanceVisit()) return;
            if (PerformVisitAction(shop.TryDismissCustomer)) CloseServices();
        }, () => shop.CurrentVisit != null && shop.Get<DialogueSession>().AllowsDismiss && !visuals.InstantDismiss(), .4f));
        shop.Get<ShopServiceAccess>().NetworkServicesRequested += OpenNetwork;
        if (visuals.AlarmControl) RegisterControl(visuals.AlarmControl, new SceneControl(() =>
        {
            Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.SecurityButton);
            CounterAct(CounterAction.Report);
        }, () => !visuals.InstantReport() && shop.Get<CounterSecuritySession>().CanReportVisitor, .4f));
        if (visuals.SidearmControl) RegisterControl(visuals.SidearmControl, new SceneControl(
            () => CounterAct(shop.Get<CounterSecuritySession>().IsAiming ? CounterAction.Holster : CounterAction.Draw), () => !shop.Get<CounterSecuritySession>().IsAiming && shop.Get<CounterSecuritySession>().CanDrawSidearm, .4f));
        if (visuals.CustomerViewportControl)
            RegisterControl(visuals.CustomerViewportControl, new SceneControl(OpenCustomerViewport));
        visuals.BindPhone?.Invoke(() => ToggleWindow(ShopWindows.Phone));
        visuals.BindDoor?.Invoke(ShowTransit);
    }

    private SceneControlInput bellInput;
    private const int BellKeyboard = int.MinValue;
    private bool bellKeyDown;

    private void UpdateBellKey(bool available)
    {
        if (!bellInput) return;
        var key = available ? visuals.BellKey() : default;
        if (!key.allowed)
        {
            if (bellKeyDown) bellInput.Cancel(BellKeyboard);
            bellKeyDown = false;
            return;
        }
        if (key.pressed) { bellKeyDown = true; bellInput.Begin(BellKeyboard); }
        else if (bellKeyDown && !key.held) { bellKeyDown = false; bellInput.End(BellKeyboard); }
    }

    private bool CounterAct(CounterAction action) =>
        PerformVisitAction(() => shop.Get<CounterSecuritySession>().TryAct(shop.Player,shop.CurrentVisit,action));

    private void OpenNetwork()
    {
        Windows.Open(ShopWindows.Network);
        Windows.Close(ShopWindows.Phone);
    }

    private bool CanAdvanceVisit() => visuals.Arrest?.Busy != true && (visuals.Actor == null || visuals.Actor.CanAdvance(shop.CurrentVisit));

    private void RingBell()
    {
        if (shop.Get<ShopTravel>().IsOutside || !shop.Get<ShopStorefront>().IsShutterOpen || !CanAdvanceVisit()) return;
        bool replacing = shop.CurrentVisit != null;
        if (replacing && !PerformVisitAction(shop.TryDismissCustomer)) return;
        if (shop.Get<ShopVisitQueue>().Count > 0)
            PerformVisitAction(shop.Get<ShopVisitQueue>().TryCallNext);
        else if ((shop.Get<ShopVisitQueue>().HasInvitations || !shop.HasDayCycle) && shop.Get<ShopVisitQueue>().CustomerChoices.Count != 0) OpenServices();
    }

    private void OpenServices()
    {
        if (shop.Get<ShopTravel>().IsOutside) return;
        Windows.Close(ShopWindows.Trade);
        servicePage = 0;
        CancelSelection();
        if (serviceWindow == null)
        {
            serviceBody = new GameObject("Shop services", typeof(RectTransform)).GetComponent<RectTransform>();
            serviceBody.SetParent(root, false);
            serviceBody.sizeDelta = new Vector2(272, 226);
            serviceWindow = new ShopFloatingWindow(windowLayer, serviceBody, visuals, "", CloseServices);
            serviceWindow.Root.name = "Customer invitations";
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
        if (shop.Get<ShopTravel>().IsOutside || shop.CurrentVisit != null)
        {
            CloseServices();
            return;
        }
        serviceWindow.SetTitle(visuals.Ui("customers"));
        if (serviceRows != null)
        {
            serviceRows.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(serviceRows.gameObject);
        }
        serviceRows = WindowUI.Column(serviceBody, "Options", serviceBody.sizeDelta.x - 8, serviceBody.sizeDelta.y - 8);
        serviceRows.GetComponent<VerticalLayoutGroup>().spacing = 4;
        int count = shop.Get<ShopVisitQueue>().CustomerChoices.Count;
        if (shop.Get<ShopVisitQueue>().Count > 0)
            AddServiceAction(visuals.Ui("call"), () => PerformVisitAction(shop.Get<ShopVisitQueue>().TryCallNext), shop.Get<ShopStorefront>().IsShutterOpen);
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
        if (shop.Get<RunOutcome>().Ending != null) ShowEnding();
        return completed;
    }

    private void AddRegisteredOption(int index)
    {
        var customer = shop.Get<ShopVisitQueue>().CustomerChoices[index];
        AddServiceAction(customer.Name, () => { if (RunShopAction(() => shop.TryWelcomeCustomer(customer.Id))) RefreshServices(); },
            shop.CanWelcomeCustomer(customer));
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
            console?.Log(error.Message);
            return false;
        }
    }
}
