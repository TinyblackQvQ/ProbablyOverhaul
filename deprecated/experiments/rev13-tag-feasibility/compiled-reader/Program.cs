using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using Native = global::GameItem;

internal static class Program
{
    private static Native NativeItem(string id, int capacity, bool open)
    {
        var item = (GameItemElement)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        item.identifier = id;
        item.state = new TagSystem();
        item.state.EnableTag("IS_OWNED_TAG");
        item.state.GetTag("LIQUID_CONTAINER_TAG").SetEnabled(open);
        item.state.GetTag("LIQUID_CONTAINER_CAPACITY").Enable().SetInt(capacity);
        item.modifiedState = item.state.Clone();
        item.canThisTargetItemFunc = (_, _) => true;
        return item;
    }

    private static void Main()
    {
        var assembly = Assembly.LoadFrom(Environment.GetEnvironmentVariable("PO_TAG_CHECK_MOD"));
        var getCapacity = (Func<Native, int>)assembly.GetType("PenPipette.PipetteItem", true)
            .GetMethod("GetCapacity").CreateDelegate(typeof(Func<Native, int>));
        var modPostfix = AccessTools.Method(assembly.GetType("PenPipette.PatchNoPourTargetCan", true), "Postfix");
        var pipette = NativeItem("Pen_mod_pipette.pipette", 1000, true);
        var native = NativeItem("wine_bottle", 750000, true);
        var patch = new Harmony("scratch.compiled-reader");
        if (!native.CanTarget(pipette)) throw new Exception("Native input must reach the mod");
        patch.Patch(AccessTools.Method(typeof(Native), "CanTarget"), postfix: new HarmonyMethod(modPostfix));
        try
        {
            bool openExpected = native.CanTarget(pipette);
            native.state.DisableTag("LIQUID_CONTAINER_TAG");
            bool sealedExpected = native.CanTarget(pipette);
            int capacity = getCapacity(native);
            if (openExpected || !sealedExpected || capacity != 750000) throw new Exception("Unexpected native baseline");
            using var events = new EventBus(e => throw e);
            var content = new ContentRegistration(new ItemRegistry(), events);
            content.Load(new ContentMod[] { new BaseGameContent(liquidSprites: content.Assets) });
            using var player = Player.CreateNew(content);
            using var views = new VanillaLiquidTargets();
            views.Install();
            views.SetPlayerItems(player.HeldItems);
            using var wine = content.ItemFactory.Create(ResourceId.Parse("ps::item/wine_bottle"));
            ItemPossession.Transfer(wine, player.HeldItems);
            if (!views.TryGet(wine, out var view)) throw new Exception("Missing PO bottle");
            view.canThisTargetItemFunc = (_, _) => true;
            if (view.CanTarget(pipette) != openExpected || getCapacity(view) != capacity) throw new Exception("Open bottle");
            var liquid = wine.Get<ILiquidContainer>();
            var catalog = liquid.Contents.Catalog;
            liquid.SetContents(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(catalog.Get(ResourceId.Parse("ps::chemical/water")), 750000) }));
            var bottle = wine.Get<IWineBottle>();
            using var yeast = content.ItemFactory.Create(ResourceId.Parse("ps::item/wine_yeast_red"));
            if (!bottle.TryPutIngredient(yeast, 0, 0) || bottle.TryStartFermentation(new List<IGameItem>()) != WineStartResult.Started)
                throw new Exception("Fermentation setup");
            if (view.CanTarget(pipette) != sealedExpected) throw new Exception("Sealed bottle");
            Console.WriteLine($"PASS installed DLL on native and PO: capacity={capacity}, open={openExpected}, sealed={sealedExpected}");
        }
        finally { patch.UnpatchAll(patch.Id); }
    }
}
