using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    internal static bool CheckHostCore { get; } = Environment.GetCommandLineArgs().Contains("-po-host-core");
    private static readonly ResourceId HostMode = ResourceId.Parse("input_check::run_mode/host_core");
    private static readonly ResourceId HostEnding = ResourceId.Parse("input_check::ending/host_core");
    private static readonly ResourceId HostOwner = ResourceId.Parse("input_check::owner/host_core");
    private static readonly ResourceId HostPerk = Id("perk/prime_real_estate");
    private const long HostBalance = 50000;
    private static GameRun endingCallbackRun;

    internal static void RegisterHostCore(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.RunModes, writer => writer.Register(new RunModeDefinition(HostMode,
            writer.Texts.ForSource(HostMode.Source).Bind(HostMode, "title", "Host core check"))));
        plan.OnRegister(BuiltInFlows.RunEndings, writer => writer.Register(new RunEndingDefinition(HostEnding,
            writer.Texts.ForSource(HostEnding.Source).Bind(HostEnding, "reason", "Host core check complete"),
            reached: run => endingCallbackRun = run)));
    }

    private IEnumerator HostCore(RunSaveLibrary saves, Guid slot)
    {
        var shop = Scene.Session;
        var player = shop.Player;
        var opening = shop.Get<RunOpening>();
        var wallet = player.Get<IPlayerWallet>();
        var perks = player.Get<PlayerPerks>();
        Check(ReferenceEquals(opening, fixture.Get<RunOpening>()) && opening.SkipIntro && opening.IsEnabled(HostMode) &&
            opening.StartingPerks.SequenceEqual(new[] { HostPerk }), "the installed load menu mounts the saved scenario, modes and starting perks");
        Check(player.OwnerId.Equals(HostOwner) && wallet.Balance == HostBalance && perks.Owned.Any(perk => perk.Id.Equals(HostPerk)),
            "the mounted player retains its owner, balance and selected perk");
        var properties = player.Get<PlayerProperties>();
        Check(properties.GetOrDefault(ShopPlayerProperties.VisitorAdjustment) == 1 && perks.TryRemove(HostPerk) &&
            properties.GetOrDefault(ShopPlayerProperties.VisitorAdjustment) == 0 && perks.TryAdd(HostPerk) &&
            properties.GetOrDefault(ShopPlayerProperties.VisitorAdjustment) == 1, "removing and restoring a mounted perk updates the player property each time");

        var storefront = shop.Get<ShopStorefront>();
        var queue = shop.Get<ShopVisitQueue>();
        Check(!queue.TryCallNext() && !shop.CanEndDay, "a new morning cannot admit visitors or settle before opening");
        storefront.SetShutterOpen(true);
        Check(storefront.IsShutterOpen && queue.Count > 0, "opening the shop generates today's visitor queue");
        int arrivals = 0;
        using var arrival = shop.CustomerArrived.Subscribe(_ => arrivals++);
        int waiting = queue.Count;
        Check(queue.TryCallNext() && shop.CurrentVisit != null && queue.Count == waiting - 1 && !queue.TryCallNext() && arrivals == 1,
            "one visitor becomes active and blocks another admission");
        CloseForHostCheck(shop);

        var phases = new List<NightPhase>();
        int starts = 0, settled = 0;
        using var started = shop.Events.Subscribe<StartingShopNight>(message => { if (ReferenceEquals(message.Shop, shop)) starts++; });
        using var processed = shop.Events.Subscribe<CompletedNightPhase>(message => { if (ReferenceEquals(message.Shop, shop)) phases.Add(message.Phase); });
        using var completed = shop.NightCompleted.Subscribe(_ => settled++);
        Scene.Windows.Open(ShopWindows.NightServices);
        yield return null;
        var rest = Scene.WindowRoot.GetComponentsInChildren<Button>().Single(button => button.interactable &&
            button.GetComponentInChildren<TMP_Text>()?.text == shop.Text("UI", "ui_end_day"));
        yield return pointer.Click(rest);
        float deadline = Time.realtimeSinceStartup + 10;
        while ((!Scene.Windows.IsOpen(ShopWindows.Calendar) || shop.Day == 1) && Time.realtimeSinceStartup < deadline) yield return null;
        Check(shop.Day == 2 && Scene.Windows.IsOpen(ShopWindows.Calendar) && starts == 1 && settled == 1 &&
            phases.SequenceEqual(new[] { NightPhase.Early, NightPhase.Normal, NightPhase.Late }) &&
            !shop.Get<ShopNightPhases>().IsProcessing && !storefront.ClosedForDay && !storefront.IsShutterOpen,
            "the night-services button processes each phase once, saves and opens the next morning report");
        using (var restored = GameRun.Restore(saves.Load(slot, saves.ListSlots().Single(saved => saved.Id == slot).Latest.Id), installed.Framework))
        {
            Check(restored.Day == shop.Day && restored.Player.OwnerId.Equals(player.OwnerId) &&
                restored.Player.Get<IPlayerWallet>().Balance == wallet.Balance && restored.Get<RunOpening>().IsEnabled(HostMode),
                "autosave from the installed shop reloads the day, wallet, owner and custom mode");
        }
        Scene.Windows.Close(ShopWindows.Calendar);
        yield return new WaitForSeconds(1f);

        storefront.SetShutterOpen(true);
        CloseForHostCheck(shop);
        var args = Environment.GetCommandLineArgs();
        bool quitAtMerchant = args.Contains("-po-host-quit-merchant");
        yield return Market(resize: args.Contains("-po-host-resize"), quitAtMerchant: quitAtMerchant);
        if (quitAtMerchant)
        {
            Check(shop.Get<ShopTravel>().HasMerchantCounters, "exit Unity with the merchant layout and trade window still mounted");
            yield break;
        }

        var replacement = new ExternalEndingWindow();
        var windows = Scene.Windows;
        windows.Register(ShopWindows.RunSummary, () => replacement);
        var outcome = shop.Get<RunOutcome>();
        outcome.FinishRun(HostEnding);
        Check(ReferenceEquals(endingCallbackRun, fixture) && outcome.Definition?.Id.Equals(HostEnding) == true &&
            windows.TryGetOpen(ShopWindows.RunSummary, out var active) && ReferenceEquals(active, replacement) && replacement.Owner == windows,
            "the registered ending calls the mounted run and opens the replacement summary window");
        Check(windows.Close(replacement) && replacement.Owner == null, "closing the ending releases the replacement window");
        Scene.LeaveShop();
        deadline = Time.realtimeSinceStartup + 10;
        while (!(FindObjectOfType<UnitySceneApplication>()?.Host?.Active is MainMenuScene) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Check(FindObjectOfType<UnitySceneApplication>()?.Host?.Active is MainMenuScene,
            "leaving the completed run remounts the installed main menu");
    }

    private static void CloseForHostCheck(ShopSession shop)
    {
        var storefront = shop.Get<ShopStorefront>();
        var queue = shop.Get<ShopVisitQueue>();
        var conversation = shop.Get<DialogueSession>();
        for (int customer = 0; customer < 40 && (shop.CurrentVisit != null || !storefront.CanCloseShutter); customer++)
        {
            if (shop.CurrentVisit == null && !queue.TryCallNext()) break;
            for (int line = 0; line < 50 && conversation.IsActive; line++) conversation.Advance();
            shop.TryDismissCustomer();
        }
        storefront.SetShutterOpen(false);
        Check(storefront.ClosedForDay && queue.Count == 0 && shop.CurrentVisit == null && shop.CanEndDay,
            "closing the storefront releases the active visit and clears the queue");
    }
}
