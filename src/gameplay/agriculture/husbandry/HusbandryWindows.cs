using System;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Agriculture;

internal static class HusbandryWindows
{
    internal static WindowChanges ItemChanges(IGameItem item) => (mount, refresh) =>
    {
        item.Components.InformationChanged += refresh;
        mount.OnClose(() => item.Components.InformationChanged -= refresh);
    };

    internal static ItemWindowContent Feeder(IGameItem item)
    {
        var target = item.Get<IFeedTarget>();
        var blender = item.Get<IFeedBlender>();
        var changed = ItemChanges(item);
        return new ItemInventoryWindow(item.Get<IItemInventoryPanel>(), null, null, controls => controls.SectionRow(
            new MachineSection(c => c.Slots(0), "mech_blender_label_container"),
            new MachineSection(c => Column(4,
                Button(WindowCaption.Localized("mech_blender_btn_start"), () => blender.Blend(), minWidth: 96),
                Button(WindowCaption.Localized("livestock_feed_dispenser_empty"), blender.EmptyStoredFeed, minWidth: 96),
                ReactiveText(new WindowValue<int>(() => target.TargetPercent, changed), (m, percent) =>
                    string.Format(m.Translate("Mechanic", "mech_feed_dispenser_feed_up_to"), percent)),
                Slider(new WindowSliderScale(0, 100, 5), new WindowValue<float>(() => target.TargetPercent, changed),
                    v => target.SetTarget((int)v))), "mech_blender_label_control", inset: false)));
    }

    // A clipboard retains a snapshot per owner. Transferring a machine never grants access to another player's copy.
    private sealed class Clipboard
    {
        internal ButcherSettings Value;
        internal event Action Changed;
        internal void Copy(ButcherSettings settings)
        {
            bool first = Value == null;
            Value = settings;
            if (first) Changed?.Invoke();
        }
        internal void Observe(WindowMount mount, Action refresh)
        {
            Changed += refresh;
            mount.OnClose(() => Changed -= refresh);
        }
    }
    private static readonly ConditionalWeakTable<ItemPossession, Clipboard> clipboards = new();
    private static WindowCaption Caption(string suffix) => WindowCaption.Localized("mech_auto_butcher_" + suffix);
    internal static ItemWindowContent Butcher(IGameItem item)
    {
        var machine = item.Get<IAutoButcher>();
        return new ItemInventoryWindow(item.Get<IItemInventoryPanel>(), null, null, controls => mount =>
        {
            var clipboard = item.Components.Possession is { } owner ? clipboards.GetValue(owner, _ => new Clipboard()) : new Clipboard();
            var view = new ButcherPage(machine, clipboard, () => Gameplay.ItemSound.Play(item, Gameplay.GameAudio.MechanicalClick));
            view.Mount(mount);
            int initial = item.Slots() is { } slots &&
                slots.Holder is IItemOwnedComponent holder &&
                holder.Owner.TryGet<IButcherSocket>(out var socket) && socket.Habitat == StockHabitat.Water &&
                ReferenceEquals(slots.GetSlot(socket.ButcherIndex).Item, item) ? 1 : 0;
            controls.SectionRow(
                new MachineSection(c => Tabs(initial, (Caption("tab_cage"), view.Page(false)),
                    (Caption("tab_tank"), view.Page(true))), "mech_auto_butcher_label_settings", inset: false),
                new MachineSection(c => view.Output(c.Slots(0)), "mech_auto_butcher_label_output", inset: false))(mount);
        });
    }

    private sealed class ButcherPage
    {
        private readonly IAutoButcher machine;
        private readonly Clipboard clipboard;
        private ButcherSettings snapshot;
        private event Action Changed;
        private readonly Action acknowledge;
        internal ButcherPage(IAutoButcher machine, Clipboard clipboard, Action acknowledge)
        { this.machine = machine; this.clipboard = clipboard; this.acknowledge = acknowledge; }
        internal void Mount(WindowMount mount)
        {
            snapshot = machine.CopySettings();
            void Refresh() { snapshot = machine.CopySettings(); Changed?.Invoke(); }
            machine.SettingsChanged += Refresh;
            mount.OnClose(() => machine.SettingsChanged -= Refresh);
        }
        private WindowValue<T> Read<T>(Func<ButcherSettings,T> read) =>
            new(() => read(snapshot), (m, update) => { Changed += update; m.OnClose(() => Changed -= update); });
        private void Edit(Action<ButcherSettings> edit)
        {
            var next = machine.CopySettings();
            edit(next);
            machine.ApplySettings(next);
        }
        private WindowElement Flag(string suffix, Func<ButcherSettings,bool> read, Action<ButcherSettings,bool> write,
            WindowValue<bool> enabled = null) => Toggle(Caption("toggle_" + suffix), Read(read), on => Edit(s => write(s, on)), enabled);

        internal WindowElement Output(WindowElement slots) => Column(4, slots,
            Button(Caption("btn_butcher_now"), machine.Run, minWidth: 72),
            Button(Caption("btn_butcher_content"), () => machine.ButcherContents(), minWidth: 72),
            Button(Caption("btn_copy"), () => { clipboard.Copy(machine.CopySettings()); acknowledge(); }, minWidth: 72),
            ShowWhen(new WindowValue<bool>(() => clipboard.Value != null, clipboard.Observe),
                Button(Caption("btn_paste"), () => { if (clipboard.Value != null) { machine.ApplySettings(clipboard.Value); acknowledge(); } }, minWidth: 72)),
            Flag("drop", s => s.DropOn, (s,v) => s.DropOn = v),
            Flag("kill_store", s => s.StoreCarcasses, (s,v) => s.StoreCarcasses = v));

        internal WindowElement Page(bool water)
        {
            HarvestRange Range(ButcherSettings s) => water ? s.Water : s.Land;
            var live = Read(s => Range(s).Mode is HarvestMode.Weight or HarvestMode.Age);
            WindowElement BoundRange(bool weight)
            {
                int max = weight ? (water ? 5000 : 1000) : (water ? 100 : 30);
                var scale = new WindowSliderScale(weight ? 100 : 1, max, weight ? (water ? 100 : 50) : 1);
                var pair = Read<(float Low,float High)>(s => weight ? (Range(s).MinWeight, Range(s).MaxWeight) : (Range(s).MinAge, Range(s).MaxAge));
                string prefix = weight ? "mech_auto_butcher_weight_" : "mech_auto_butcher_age_";
                var active = Read(s => Range(s).Mode == (weight ? HarvestMode.Weight : HarvestMode.Age));
                return Column(2, ReactiveText(pair, (m,v) => string.Format(m.Translate("Mechanic", prefix +
                        (v.High == max ? "min" : "range")), v.Low, v.High), enabled: active),
                    RangeSlider(scale, pair, (low, high) => Edit(s =>
                    {
                        var r = Range(s);
                        if (weight) { r.MinWeight = (int)low; r.MaxWeight = (int)high; }
                        else { r.MinAge = (int)low; r.MaxAge = (int)high; }
                    }), enabled: active));
            }
            WindowElement Keep(bool females)
            {
                var amount = Read<float>(s => females ? Range(s).KeepFemales : Range(s).KeepMales);
                return Row(4, CaptionText(females ? "keep_females" : "keep_males", live),
                    Slider(new WindowSliderScale(0, 10, 1), amount, v => Edit(s =>
                    {
                        if (females) Range(s).KeepFemales = (int)v; else Range(s).KeepMales = (int)v;
                    }), 60, live), ReactiveText(amount, (_, n) => n.ToString(), enabled: live));
            }
            var modes = new[] { Caption("harvest_off"), Caption("harvest_carcasses"), Caption("harvest_weight"), Caption("harvest_age") };
            return Column(4, CaptionText("label_harvest"), RadioGroup(modes, Read(s => (int)Range(s).Mode),
                    mode => Edit(s => Range(s).Mode = (HarvestMode)mode)),
                BoundRange(true), BoundRange(false), CaptionText("label_keep"),
                Row(2, Flag("count_protected", s => Range(s).CountProtected, (s,v) => Range(s).CountProtected = v, live),
                    InfoLink(Caption("info_count_protected"))),
                Keep(true), Keep(false), water ? Column(4,
                    Flag("spare_egg_layers", s => s.SpareEggLayers, (s,v) => s.SpareEggLayers = v),
                    Flag("fillet_carcasses", s => s.FilletCarcasses, (s,v) => s.FilletCarcasses = v),
                    Flag("cuts_to_dispenser", s => s.CutsToDispenser, (s,v) => s.CutsToDispenser = v, Read(s => !s.StoreCarcasses)),
                    Flag("collect_roe", s => s.CollectRoe, (s,v) => s.CollectRoe = v)) : Column(4,
                    Flag("spare_pregnant", s => s.SparePregnant, (s,v) => s.SparePregnant = v),
                    Flag("cull_sick", s => s.CullSick, (s,v) => s.CullSick = v),
                    Flag("cull_prion", s => s.CullPrions, (s,v) => s.CullPrions = v)));
        }

        private static WindowElement CaptionText(string suffix, WindowValue<bool> enabled = null) =>
            ReactiveText<string>(suffix, (m, key) => m.Translate("Mechanic", "mech_auto_butcher_" + key), enabled: enabled);
    }
}
