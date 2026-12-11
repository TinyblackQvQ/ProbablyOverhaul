using ProbablyOverhaul.Dialogue;
using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Unity;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using UnityEngine;

internal static class StorageCoordinatorChecks
{
    internal static void Verify(ContentRegistration content,ItemRuntimeContext runtime,IReadOnlyDictionary<string,JObject> locales)
    {
        var setup = new NewGameSetup(content.NewGame,content.Perks,false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        setup.TrySetSkipIntro(true);
        using var run = GameRun.Create(setup.CreateRequest(),content);
        var shop = run.Shop;
        run.Mount(runtime); shop.Mount(runtime);
        IGameItem Create(string id) => content.ItemFactory.Create(StockItem.Item(id));
        var a = Create("storage_coordinator");
        var b = Create("storage_coordinator");
        var bay = Create("storage_bay");
        var bag = Create("kids_backpack");
        Check(shop.Storage.PlaceInFirstSpace(bag), "place backpack");
        Check(shop.Counter.PlaceInFirstSpace(a) && shop.Storage.PlaceInFirstSpace(bay), "mount device and storage bay");
        Check(!((IItemSlotAdmission)bag.Storage).CanPutItem(b,0) && bag.Storage.FindInput(b)<0 && !bag.Storage.TryPutItem(b,0), "backpack preview, search and commit all reject device");
        Check(bay.Storage.TryPutItem(b,0), "place device inside closed bay");
        var device = a.Get<IStorageCoordinator>();
        var roots = new[] {ShopArea.Storage, ShopArea.Counter};
        Check(shop.FirstStorageCoordinator(roots) == b.Get<IStorageCoordinator>(), "first visible root wins over device mount order");
        Check(shop.FirstStorageCoordinator(new[] {ShopArea.Counter,ShopArea.Storage}) == device, "reopened root loses priority");
        Check(shop.Counter.Export(a) && shop.Storage.PlaceInFirstSpace(a) && shop.FirstStorageCoordinator(roots) == device, "loose device precedes nested device in same window");
        var info = new ShopItemInfoRows();
        foreach (var (locale,table) in locales)
        {
            content.Texts.SetLocale(locale);
            string Native(string key) => (string)(table[key] ?? locales["en"][key]);
            info.Read(a,ItemInfoView.Details);
            Check(a.DisplayName==Native("Item:item_storage_coordinator_name") && a.Description==Native("Item:item_storage_coordinator_desc") &&
                Enumerable.Range(0,info.Count).Any(i=>info[i].Text==Native("Mechanic:mech_storage_coordinator_no_presets")),locale+" stock metadata and empty tooltip");
        }
        content.Texts.SetLocale("en");
        using (var marker = Create("marking_pen"))
        using (var paper = Create("ingot_book"))
            Check(StorageCoordinator.HasContentWindow(marker) && !StorageCoordinator.HasContentWindow(paper),
                "native control-only content window is eligible; examine-only document is excluded");
        var preset = device.AddPreset("  A  ");
        var second = device.AddPreset("B");
        Check(preset.Name=="A" && !device.TrySetKey(preset,KeyCode.O) && !device.TrySetKey(preset,KeyCode.Mouse0) &&
            device.TrySetKey(preset,KeyCode.Alpha3) && device.TrySetKey(second,KeyCode.Alpha3),"native reserved and shared shortcuts");
        var cage = Create("animal_cage");
        Check(shop.Counter.PlaceInFirstSpace(cage),"place linked machine");
        Check(!device.TryBind(preset,a,null) && device.TryBind(preset,cage,new[] {1}) && !device.TryBind(preset,cage,null) &&
            device.TryBind(second,cage,new[] {0}),"unique within each preset, shared links across presets");
        using var locked = Create("eng_box");
        Check(shop.Counter.PlaceInFirstSpace(locked) && !device.TryBind(preset,locked,null),"locked target excluded");
        device.Rename(preset,"Cage");
        foreach (var (locale,table) in locales)
        {
            content.Texts.SetLocale(locale);
            info.Read(a,ItemInfoView.Details);
            string expected = string.Format(content.Texts.Culture,(string)(table["Mechanic:mech_storage_coordinator_preset_line_one"] ??
                locales["en"]["Mechanic:mech_storage_coordinator_preset_line_one"]),"Cage","3");
            Check(Enumerable.Range(0,info.Count).Any(i=>info[i].Text==expected),locale+" configured tooltip and localized shortcut line");
        }
        content.Texts.SetLocale("en");
        using (var kit = Create("storage_bay_expansion_kit"))
            Check(bay.Get<IExpandableStorageBay>().TryExpand(kit),"expand linked bay");
        var pages = bay.Get<IItemContentTabs>();
        pages.Select(0,1);
        Check(pages.Selected(0)==1 && device.TryBind(preset,bay,new[] {pages.Selected(0)}),"bind a closed bay with its selected page");
        using (var restored = GameRun.Restore(run.SaveData(),content))
        {
            var copy = restored.Shop.Storage.ContainedItems.Single(i=>i.TryGet<IStorageCoordinator>(out _));
            var rows = copy.Get<IStorageCoordinator>().Presets;
            var machine = restored.Shop.Counter.ContainedItems.Single(i=>i.Definition.Id.Equals(cage.Definition.Id));
            Check(rows.Count==2 && rows[0].Name=="Cage" && rows[0].Key==KeyCode.Alpha3 &&
                rows[0].Items[0].Item==machine && rows[1].Items[0].Item==machine && machine!=cage &&
                rows[0].Items[1].Item?.Get<IItemContentTabs>().Selected(0)==1 && rows[0].Items[1].Tabs.Single()==1 &&
                rows[0].Items[0].Tabs.SequenceEqual(new[]{1}) && rows[1].Items[0].Tabs.Single()==0, "snapshot links resolve to restored instances and keep distinct selections");
        }
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        while (!shop.Get<ShopStorefront>().CanCloseShutter && shop.Get<ShopVisitQueue>().TryCallNext())
        {
            for (int i=0;i<25 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
            if (!shop.TryDismissCustomer()) break;
        }
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        Check(shop.Storage.Export(a) && run.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand,a) &&
            shop.Get<ShopTravel>().TryTravelTo(ResourceId.Parse("ps::outside_destination/dumping_ground")),"carry device on outing");
        Check(shop.FirstStorageCoordinator(roots)==device,"device in closed shop bay cannot shadow device in hand outside");
        var linked = shop.StorageWindowTarget(preset.Items[0]);
        Check(linked != null && shop.Get<ShopItemActions>().CanOpenWindow(linked) && !shop.Get<ShopItemActions>().CanOpenWindow(new ShopWindowTarget(ShopArea.Counter,cage)),
            "only bound window opens on home counter while outside");
        Check(shop.HomeGrid(ShopArea.Counter).Export(cage) && !shop.Get<ShopItemActions>().CanOpenWindow(linked),"moving the linked machine invalidates its open window");
        cage.Destroy();
        Console.WriteLine("Storage coordinator passed: area and depth order, backpack admission, shared keys, document links and remote window permissions.");
    }

    private static void Check(bool ok,string message)
    { if (!ok) throw new InvalidOperationException("Storage coordinator: "+message); }
}
