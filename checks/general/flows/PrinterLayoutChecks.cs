using System;
using System.Collections.Generic;
using Orchard;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;

// Exercise the published printer and add-on delegates without a Unity player.
// Text and stock widgets supply measured sizes; layout, style and resize propagation run production code.
internal static class PrinterLayoutChecks
{
    internal static void Run(EventBus events)
    {
        VerifySliderInput();
        var id = ResourceId.Parse("ps::item/bottle_printer");
        foreach (bool decorated in new[] { true, false })
        {
            var registration = new ContentRegistration(new ItemRegistry(), events);
            registration.Load(decorated ? new ContentMod[] { new PrinterCaption(), new BaseGameContent() } : new ContentMod[] { new BaseGameContent() });
            using var item = registration.ItemFactory.Create(id);
            item.CustomName = "Instance caption";
            var content = (ItemInventoryWindow)ItemWindows.Build(item);
            var controls = new Controls(item);
            using var lifetime = new WindowLifetime();
            foreach (var box in new[] { "water_test_container", "water_tablet_container" })
            {
                using var container = registration.ItemFactory.Create("ps::item/" + box);
                var panel = (ItemInventoryWindow)ItemWindows.Build(container);
                var boxControls = new Controls(container);
                var grid = new Measure(lifetime);
                panel.Body(boxControls)(grid);
                var layout = container.Get<IItemInventoryPanel>();
                if (panel.SectionFrames || boxControls.Sections != null || boxControls.Mounted.Count != 1 ||
                    boxControls.Mounted[0] != "slots/0" || !grid.Size.Equals(new Vector2(layout.VisibleWidth(0), layout.Region(0).Height) * 16))
                    throw new Exception("The registered container lost its single grid or stock frame.");
            }
            var root = new Measure(lifetime);
            content.Body(controls)(root);
            if (controls.Sections.Length != 3 || controls.Sections[0].Icon == null ||
                !controls.Sections[1].Inset ||
                controls.Sections[2].TitleKey != ((IItemPanelCommands)content.Commands).TitleKey || controls.Sections[2].Inset ||
                controls.Mounted[0] != "slots/0" || controls.Mounted[1] != "slots/1" || controls.Mounted[2] != "commands")
                throw new Exception("Printer window did not mount its actual socket, output and actions in order.");

            var output = root.Children[1];
            if (!decorated)
            {
                VerifyFinisherQuantity(registration);
                if (output != controls.Tray || output.Children.Count != 0) throw new Exception("The stock output was decorated.");
                // Increasing the section's content height must grow its measured height by the same delta.
                var skin = new MachinePanelSkin { PanelPadding = 4, IntakePadding = 4, ContentTop = 18 };
                var before = skin.MeasureSection(32, skin.ContentTop, true, 64, 48);
                var after = skin.MeasureSection(32, skin.ContentTop, true, 64, 68);
                if (after.x != before.x || after.y - before.y != 20) throw new Exception("Section resizing lost its content delta.");
                continue;
            }
            var column = output.Children[0];
            var caption = column.Children[1];
            if (caption.Text != item.CustomName || !column.Position.Equals(new Vector2(2, 2)) ||
                !caption.Position.Equals(new Vector2(0, 66)) || !output.Size.Equals(new Vector2(68, 80)))
                throw new Exception("The decorated output lost its caption, spacing or native tray.");
            int drawCount = caption.Draws;
            int controlCount = controls.Mounted.Count;
            controls.Tray.SetSize(new Vector2(96, 64));
            controls.Tray.SetSize(new Vector2(96, 64));
            if (!output.Size.Equals(new Vector2(100, 80)) || !ReferenceEquals(caption, column.Children[1]))
                throw new Exception("Tray expansion did not resize the existing controls.");
            item.CustomName = "Changed by another mod";
            if (caption.Text != item.CustomName || caption.Draws != drawCount + 1 ||
                controls.Mounted.Count != controlCount || !ReferenceEquals(caption, column.Children[1]))
                throw new Exception("One change must redraw the existing caption once without remounting controls.");
            int releases = 0;
            caption.OnClose(() => releases++);
            lifetime.Dispose(); lifetime.Dispose();
            item.CustomName = "Closed";
            if (caption.Text == item.CustomName) throw new Exception("A closed control received an item change.");
            if (releases != 1) throw new Exception("An opening released its resource more than once.");
        }
        Console.WriteLine("Printer layout passed: registered stock and external section, instance caption, retained resize and close.");
    }

    internal static void VerifyFinisherQuantity(ContentRegistration registration)
    {
        var factory = registration.ItemFactory;
        using var station = factory.Create("ps::item/chem_finisher");
        using var bottle = factory.Create("ps::item/med_bottle_red");
        using var lifetime = new WindowLifetime();
        var mount = new Measure(lifetime);
        var machine = (ChemicalFinisher)station.Get<IChemicalFinisher>();
        var window = new FinisherWindow(machine, station, new Controls(station), mount);
        string caption = null;
        float slider = -1;
        window.ProduceCaption.Watch(mount, text => caption = text);
        window.RequestedAmount.Watch(mount, value => slider = value);

        void Expect(int selected, int capacity)
        {
            var expected = selected == 0 ? machine.Texts.Get("produce") : machine.Texts["produce_count"].Format(selected);
            if (slider != selected || caption != expected || machine.AvailableBatches() != capacity)
                throw new Exception($"Finisher selected {slider}/{machine.AvailableBatches()} with caption '{caption}', expected {selected}/{capacity} with '{expected}'.");
        }
        Expect(0, 0);
        var liquid = new GameLiquid(registration.Chemicals);
        liquid.SetAmount(registration.Chemicals.Get(ResourceId.Parse("ps::chemical/dream_cap_extract")), 6000);
        var input = bottle.Get<ILiquidContainer>();
        if (!input.SetContents(liquid) || !station.Storage.TryPutItem(bottle, 0) || !machine.AutoMatch())
            throw new Exception("Could not load and match the finisher input.");
        Expect(1, 3);
        window.ChooseQuantity(3);
        Expect(3, 3);
        window.ChooseQuantity(2);
        Expect(2, 3);
        window.ProduceRequested();
        Expect(1, 1);
        if (input.Contents.Volume != 2000) throw new Exception("Output consumed the wrong quantity.");

        var output = station.Get<IItemInventoryPanel>().Region(2);
        for (int i = output.Start; i < output.Start + output.Width * output.Height; i++)
        {
            if (!station.Storage.GetSlot(i).IsEmpty) continue;
            if (!station.Storage.TryPutItem(factory.Create("ps::item/caffeine_pill"), i))
                throw new Exception("Could not fill the finisher output tray.");
        }
        Expect(0, 0);
        window.ProduceRequested();
        if (input.Contents.Volume != 2000) throw new Exception("Clicking a full finisher consumed the input.");
        if (!station.Storage.TryExportItem(output.Start, out var removed)) throw new Exception("Could not clear an output cell.");
        removed.Destroy();
        Expect(1, 1);
        if (!station.Storage.TryExportItem(0, out var detached) || detached != bottle) throw new Exception("Could not remove the input bottle.");
        Expect(0, 0);
    }

    private static void VerifySliderInput()
    {
        bool owned = true, enabled = true;
        using var scope = new WindowLifetime(canInteract: () => owned);
        var mount = new Measure(scope);
        var scale = new WindowSliderScale(0, 12, 5);
        (float Low, float High) pair = (0, 10);
        var value = new WindowValue<(float, float)>(() => pair);
        int writes = 0;
        void Write(bool upper, float raw) => WindowUI.CommitSlider(mount, scale, value,
            (a,b) => { pair = (a,b); writes++; }, true, upper, raw, new WindowValue<bool>(() => enabled));
        Write(false, 7);
        Write(false, 7);
        if (writes != 1 || pair != (5, 10)) throw new Exception("Repeating a slider step committed twice.");
        Write(false, 12);
        Write(true, 0);
        Write(true, scale.Nudge(pair.High, 1));
        if (pair != (10, 12) || scale.Nudge(12, -1) != 10 || writes != 3)
            throw new Exception("Range handles crossed or the last keyboard step was unreachable.");
        owned = false; Write(false, 0);
        owned = true; enabled = false; Write(false, 0);
        enabled = true; scope.Dispose(); Write(false, 0);
        if (writes != 3) throw new Exception("A disabled, transferred or closed control wrote through.");
    }

    private sealed class Controls : IInventoryWindowControls
    {
        public IGameItem Item { get; }
        internal Controls(IGameItem item) => Item = item;
        internal MachineSection[] Sections;
        internal readonly List<string> Mounted = new();
        internal WindowMount Tray;
        public WindowElement SectionRow(params MachineSection[] sections) => root =>
        {
            Sections = sections;
            foreach (var section in sections) section.Content(this)(root.Child("Section"));
        };
        public WindowElement SectionGrid(int columns, params MachineSection[] sections) => SectionRow(sections);
        public WindowElement Slots(int index) => mount =>
        {
            Mounted.Add("slots/" + index);
            var panel = Item.Get<IItemInventoryPanel>();
            mount.SetSize(new Vector2(panel.VisibleWidth(index), panel.Region(index).Height) * 16);
            if (index == 1) Tray = mount;
        };
        public WindowElement CommandButtons() => mount => Mounted.Add("commands");
        public WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height) =>
            mount => mount.SetSize(new Vector2(width, height));
        public WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
            WindowValue<bool> selected = null, WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22) =>
            mount => { Mounted.Add("item_button"); mount.SetSize(new Vector2(size, size)); };
    }

    private sealed class Measure : WindowMount
    {
        internal Measure(WindowLifetime scope, Action<Vector2> resized = null) : base(scope, resized) { }
        internal readonly List<Measure> Children = new();
        internal Vector2 Position;
        internal string Text;
        internal int Draws;
        public override TMP_FontAsset Font => null;
        public override RectTransform Root => throw new NotSupportedException();
        public override WindowMount Child(string name, Action<Vector2> sizeChanged = null)
        {
            var child = new Measure(Lifetime, sizeChanged);
            Children.Add(child);
            return child;
        }
        public override void Place(float x, float y) => Position = new Vector2(x, y);
        internal override void ApplySize(Vector2 size) { }
        internal override Vector2 DrawText(string value, float size, Color? color)
        {
            Draws++;
            Text = value;
            return new Vector2(24, 10);
        }
    }
}
