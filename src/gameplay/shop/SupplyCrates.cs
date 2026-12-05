using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal static class SupplyCrates
{
    internal static readonly ResourceId OpenSound = new("ps", "sound", "crate_unlock");
    internal static readonly ResourceId WrongCardSound = new("ps", "sound", "crate_wrong_card");

    private sealed class CrateInfo : ItemComponent, IItemUnitValue, IItemInfoProvider
    {
        private readonly I18n.TextRef locked;
        internal CrateInfo(I18n.TextRef locked) => this.locked = locked;
        public long UnitValue => Owner.Storage is ILockableStorage { IsLocked: true } ? Owner.Definition.DefaultUnitValue : 15;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
    var item = context.Item;
            if (item.Storage is ILockableStorage { IsLocked: true }) output.Add(new ItemInfoEntry(locked.Value));
        }
    }

    internal static void Register(ItemWriter w)
    {
        StockItem.Define(w, "xray_scanner", "X-Ray Scanner", 400, "Items/items_tool", "spectral_analyser", 2, 3, b =>
        {
            var scanner = new CrateScanner(b.Factory);
            b.Add<IItemInspectionTool>(scanner);
            b.Add<IItemTargetTool>(scanner);
            b.Add<IItemWindow>(scanner);
        }, "tool");
        const string atlas = "Items/items_container";
        var locked = w.Texts.ForSource(w.Source).Bind(new ResourceId("ps","localization","Mechanic"),"mech_lock_locked","[Locked]");
        var crate = w.Categories.Get(StockItem.Category("supply_crate"));
        var contraband = w.Categories.Get(StockItem.Category("contraband"));
        var important = w.Categories.Get(StockItem.Category("protected_property"));
        var container = w.Categories.Get(StockItem.Category("container"));
        var backpack = w.Categories.Get(StockItem.Category("backpack"));
        var storage = w.Categories.Get(StockItem.Category("storage"));
        var package = w.Categories.Get(StockItem.Category("storable_package"));
        bool Accepts(IGameItem item) => !item.Categories.Contains(storage) && !item.Categories.Contains(backpack) &&
            (!item.Categories.Contains(container) || item.Categories.Contains(package));

        void Box(string id, string name, CrateLockType type, int price, int restriction = 0)
        {
            var closedArt = new ShopSpriteReference(atlas, id);
            var openArt = new ShopSpriteReference(atlas, id + "_u");
            var def = StockItem.DefineGrid(w, id, name, price, closedArt, 6, 4, 7, 5, Accepts, (layout, b) =>
            {
                var provenance = new ItemProvenance();
                var grid = new AccessCardStorage(b.Factory, layout, type, OpenSound, WrongCardSound);
                grid.Opened += box =>
                {
                    box.Categories.Set(crate, false);
                    box.Categories.Set(important, true);
                    box.Categories.Set(contraband, false);
                    provenance.SetStolen(false);
                };
                grid.Assemble(b);
                var manifest = new CrateManifest();
                b.Add<ICrateManifest>(manifest);
                grid.Opened += manifest.OnOpened;
                b.Add<IStolenGoods>(provenance);
                b.Add<IItemUnitValue>(new CrateInfo(locked));
                b.Add<IItemSpriteVariant>(new Agriculture.FarmArtwork(box =>
                    grid.IsLocked ? closedArt : openArt));
            }, "container", "supply_crate");
            if (restriction > 0) Contraband.Mark(def, contraband, restriction);
        }
        Box("sec_box", "Security Department Supply Crate", CrateLockType.Security, 200, 3);
        Box("evidence_box", "Security Department Evidence Locker", CrateLockType.Security, 200, 2);
        Box("eng_box", "Engineering Foundry Supply Crate", CrateLockType.Engineering, 200);
        Box("med_box", "Medical Bay Supply Crate", CrateLockType.Medical, 200);
        Box("service_box", "Service Department Supply Crate", CrateLockType.Service, 175);
    }
}
