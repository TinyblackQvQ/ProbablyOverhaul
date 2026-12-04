using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace Orchard;

// Compiled as an ordinary contributor with access only to the public API.
public sealed class CounterPanels : ContentMod
{
    private static readonly ResourceId Note = ResourceId.Parse("ps::item/handnote");
    public CounterPanels() : base("counterpanels", "ps") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            var box = new ItemDefinition(ResourceId.Parse("counterpanels::item/sample_box"), builder =>
            {
                var storage = new ItemGridContainer(builder.Factory, 3, 2, _ => true);
                builder.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)));
                builder.Add<IItemStorageAccess>(storage);
                builder.Add<IItemContents>(storage);
                builder.Add<IItemInventoryPanel>(new GridInventoryPanel(storage));
            });
            items.Register(box);
            items.SetWindowBuilder(box.Id, ItemInventoryWindow.FromItem);
        });
        plan.OnPostRegister(BuiltInFlows.Items, items =>
        {
            var bag = items.Items.Get<GridContainerDefinition>(ResourceId.Parse("ps::item/fanny_pack"));
            bag.SetInterior(4, 3);
            items.Edit(bag.AcceptsItem).RegBefore(static (ref FunctionCall<IGameItem, bool> call) =>
            {
                if (call.Arguments.Definition.Id.Equals(Note)) call.Return(false);
            });
            var printer = ResourceId.Parse("ps::item/bottle_printer");
            var previous = items.Items.GetShared<IItemWindow>(printer);
            items.SetWindowBuilder(printer, item => new ItemInventoryWindow(
                ((ItemInventoryWindow)previous.Build(item)).Layout, new PrintSmall(item)));

            items.SetWindowBuilder(ResourceId.Parse("ps::item/water_test_container"), item =>
                new ItemPanelWindow(140, 40, root => ShowText(root, item.DisplayName)));
            items.SetWindowBuilder(ResourceId.Parse("ps::item/handnote"), item =>
                new ItemPageWindow(2, (root, page) => ShowText(root, page == 0 ? item.DisplayName : item.Description)));
        });
    }

    private static void ShowText(RectTransform root, string words)
    {
        var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        label.rectTransform.SetParent(root, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        label.text = words;
    }

    private sealed class PrintSmall : IItemCommands
    {
        private readonly IBottlePrinter printer;
        internal PrintSmall(IGameItem item) => printer = item.Get<IBottlePrinter>();
        public int Count => 1;
        public bool CanExecute(int index) => index == 0;
        public string LabelKey(int index) => null;
        public string Label(int index) => "Print sample";
        public bool Execute(int index) => index == 0 && printer.Print(BottleSize.Small);
    }
}
