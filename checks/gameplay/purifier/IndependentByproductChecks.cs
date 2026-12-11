using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Purifier;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class IndependentByproductChecks
{
    private sealed class Feed : IRefillableFishFeed, IItemStateComponent
    {
        public int? Calories { get; private set; } = 913;
        public string StateKey => "external::component/feed";
        public int SchemaVersion => 1;
        public JObject SaveData() => new() { ["left"] = Calories };
        public void ReadData(JObject data, int version) => SetCalories((int)data["left"]);
        public void SetCalories(int kcal) => Calories = kcal;
        public int AddCalories(int amount, int? cap = null)
        {
            int added = Math.Min(amount, (cap ?? int.MaxValue) - Calories.Value);
            Calories += added;
            return added;
        }
        public FeedPortion Draw(int requested)
        {
            int amount = Math.Min(requested, Calories.Value);
            Calories -= amount;
            return new FeedPortion(amount, pellets: amount);
        }
    }

    private sealed class DrainOnly : IPortionedFishFeed, IItemCalories
    {
        public int? Calories { get; private set; }
        internal DrainOnly(int initial) => Calories = initial;
        public FeedPortion Draw(int requested)
        {
            int portion = Math.Min(Calories.Value, requested);
            Calories -= portion;
            return new FeedPortion(portion, pellets: portion);
        }
    }

    private sealed class Host : IPurifierByproductHost
    {
        internal readonly List<IGameItem> Products = new();
        internal IPurifierByproductAttachment Attachment;
        public bool HasActiveByproductTray => Attachment is { IsInstalled: true, UsesByproductTray: true };
        public IEnumerable<IGameItem> ByproductItems => Products;
        public void AttachByproduct(IPurifierByproductAttachment attachment)
        {
            if (Attachment != null) throw new InvalidOperationException("duplicate installation");
            Attachment = attachment;
        }
        public bool TryStoreByproduct(IGameItem item) { Products.Add(item); return true; }
        public int LastRemovedMicroliters => 0;
        public int UnplacedItemCount => 0;
        public int RunNightlyCycle() => 0;
        private readonly BasicSlot containerSlot = new();
        public int SlotCount => PurifierDefinition.ContainerIndex + 1;
        public bool TryTakeUnplacedItem(int index, out IGameItem item) { item = null; return false; }
        public ISlotBase GetSlot(int index) => index == PurifierDefinition.ContainerIndex ? containerSlot : null;
        public bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public bool TryExportItem(int index, out IGameItem item, string side = null) { item = null; return false; }
    }
    private sealed class Controls : IInventoryWindowControls
    {
        public IGameItem Item { get; }
        internal MachineSection[] Sections;
        internal Controls(IGameItem item) => Item = item;
        public WindowElement SectionRow(params MachineSection[] sections) { Sections = sections; return _ => {}; }
        public WindowElement SectionGrid(int columns, params MachineSection[] sections) => SectionRow(sections);
        public WindowElement Slots(int section) => _ => {};
        public WindowElement CommandButtons() => _ => {};
        public WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height) => _ => {};
        public WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick, WindowValue<bool> selected = null,
            WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22) => _ => {};
    }
    private sealed class Contributor : ContentMod
    {
        private readonly Func<int> startingBalance;
        public Contributor(Func<int> startingBalance = null) : base("external") { this.startingBalance = startingBalance; }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                var purifier = w.Items.Get(PurifierRules.PurifierId);
                purifier.DefaultUnitValue = long.MaxValue - 1;
                purifier.Extend(b => b.Set<IPurifierMachine>(new Host()));
                w.Items.Get(GutterflowPressAttachment.PelletId).Extend(b =>
                {
                    IPortionedFishFeed feed = startingBalance == null ? new Feed() : new DrainOnly(startingBalance());
                    b.Set<IPortionedFishFeed>(feed);
                    b.Set<IItemCalories>((IItemCalories)feed);
                });
            });
        }
    }

    private static void CheckDrainOnly(Action<bool, string> check)
    {
        using var events = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), events);
        int startingBalance = 913;
        content.Load(new ContentMod[] { new BaseGameContent(), new Contributor(() => startingBalance) });
        using var purifier = content.ItemFactory.Create(PurifierRules.PurifierId);
        var host = (Host)purifier.Get<IPurifierMachine>();
        var press = purifier.Get<GutterflowPressAttachment>();
        press.TryInstall(1);
        int input = press.MicrolitresPerStep.Value;
        var removed = new Dictionary<ResourceId, int> { [GutterflowPressAttachment.OrganicWasteId] = input };
        for (int i = 0; i < 2; i++) press.OnChemicalsRemoved(host, removed, ItemProcessTrigger.Overnight);
        try
        {
            check(host.Products.Count == 2 && host.Products.All(p => p.Get<IItemCalories>().Calories == press.KcalStep.Value),
                "drain-only external portions receive the correct output in separate bags");
        }
        finally { foreach (var item in host.Products) item.Dispose(); }
        host.Products.Clear();
        startingBalance = 0;
        press.OnChemicalsRemoved(host, removed, ItemProcessTrigger.Overnight);
        check(host.Products.Count == 0, "a provider with no issuable portion cannot create calories");
        using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(purifier));
        var restoredHost = (Host)restored.Get<IPurifierMachine>();
        startingBalance = 913;
        restoredHost.Attachment.OnBeginCycle(restoredHost, ItemProcessTrigger.Overnight);
        using var issued = restoredHost.Products.Single();
        check(issued.Get<IItemCalories>().Calories == press.KcalStep.Value, "unissued calories survive a save and are delivered once on the next night");
        restoredHost.Attachment.OnBeginCycle(restoredHost, ItemProcessTrigger.Overnight);
        check(restoredHost.Products.Count == 1, "a subsequent night cannot issue saved calories a second time");
    }

    internal static void Run(Action<bool, string> check)
    {
        CheckDrainOnly(check);
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(), new Contributor() });
        var factory = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        using var purifier = factory.Create(PurifierRules.PurifierId);
        using var press = factory.Create(GutterflowPressContent.ItemId);
        shop.Storage.PlaceInFirstSpace(purifier);
        shop.Storage.PlaceInFirstSpace(press);
        var host = (Host)purifier.Get<IPurifierMachine>();
        var ui = new Controls(purifier);
        ((ItemInventoryWindow)PurifierWindowBuilder.Instance.Build(purifier)).Body(ui);
        var visibility = ui.Sections[PurifierWindowBuilder.OutputSectionIndex].Visible;
        check(visibility != null && !visibility.Read() && ReferenceEquals(purifier.Get<IPurifierByproductAttachment>(), host.Attachment),
            "purifier attaches to the final host and reads its initial tray visibility");
        check(press.Get<IItemDropSource>().TryUseOn(purifier) && visibility.Read(), "installing the press opens the independent host's tray");
        check(purifier.Get<IItemUnitValue>().UnitValue == long.MaxValue, "installed press honors the published base price and saturates a full-value purifier");
        var waste = content.Chemicals.Get(GutterflowPressAttachment.OrganicWasteId);
        var attachment = purifier.Get<GutterflowPressAttachment>();
        var removed = new Dictionary<ResourceId, int> { [waste.Id] = attachment.MicrolitresPerStep.Value };
        int portion = attachment.KcalStep.Value;
        host.Attachment.OnChemicalsRemoved(host, removed, ItemProcessTrigger.Overnight);
        using var pellet = host.Products.Single();
        var feed = (Feed)pellet.Get<IPortionedFishFeed>();
        var ingredient = pellet.Get<IBlendableIngredient>();
        int firstWaste = ingredient.Composition.GetAmount(waste);
        check(feed.Calories == portion && firstWaste > 0, "the new bag receives precisely the first pressed portion");
        host.Attachment.OnChemicalsRemoved(host, removed, ItemProcessTrigger.Overnight);
        check(host.Products.Count == 1 && feed.Calories == 2 * portion && ingredient.Composition.GetAmount(waste) == 2 * firstWaste,
            "second batch tops up the external feed and its blendable organic waste");
        var modifier = new object();
        attachment.KcalPerMl.SetModifier(modifier, GutterflowPressAttachment.DefaultKcalPerMl);
        host.Attachment.OnChemicalsRemoved(host, removed, ItemProcessTrigger.Overnight);
        check(feed.Calories == 4 * portion, "a doubled rate produces twice as many calories from the same amount of waste");
        attachment.KcalPerMl.RemoveModifier(modifier);
        feed.Draw(3 * portion);
        using var restored = factory.Restore(factory.Save(pellet));
        check(restored.Get<IItemCalories>().Calories == portion && restored.Get<IBlendableIngredient>().Composition.GetAmount(waste) == firstWaste,
            "consuming a portion and restoring the bag rebuilds chemistry from its surviving calories");
    }
}
