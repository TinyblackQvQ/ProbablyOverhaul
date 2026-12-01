using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed partial class VanillaItemTargets
{
    // Keep the real component data untouched while native code modifies either tag store.
    internal bool TryEdit(IGameItem first, IGameItem second, Action<NativeItem, NativeItem> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        if (ReferenceEquals(first, second) || !TryGet(first, out var a) || !TryGet(second, out var b)) return false;
        var left = targets[first];
        var right = targets[second];
        if (left.Editing || right.Editing || (left.Container != null && ReferenceEquals(left.Container, right.Container))) return false;
        using var one = new Edit(left, a);
        using var two = new Edit(right, b);
        action(a, b);
        if (!one.Prepare() || !two.Prepare()) return false;
        one.StageTags();
        two.StageTags();
        List<Exception> errors = null;
        try { if (!CommitLiquids(one,two)) return false; }
        catch (Exception error) when (one.LiquidCommitted && two.LiquidCommitted)
        {
            // A listener threw after the liquid setters accepted both samples.
            errors = new List<Exception> { error };
        }
        one.Accepted = two.Accepted = true;
        one.CommitCategories(ref errors);
        two.CommitCategories(ref errors);
        if (errors?.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors != null) throw new AggregateException(errors);
        return true;
    }

    private static bool CommitLiquids(Edit one, Edit two)
    {
        if (one.Result == null) return two.Result == null || two.Container.SetContents(two.Result);
        if (two.Result == null) return one.Container.SetContents(one.Result);

        // As in LiquidTransfer.Pour, validate the receiving end before charging the other end.
        var receiver = one.Result.Volume > one.Before.Volume ? one : two;
        var other = ReferenceEquals(receiver, one) ? two : one;
        ExceptionDispatchInfo notification = null;
        bool CommitOther()
        {
            bool accepted = false;
            try { return other.Container.SetContents(other.Result, () => accepted = true); }
            catch (Exception ex) when (accepted)
            {
                notification = ExceptionDispatchInfo.Capture(ex);
                return true;
            }
        }
        bool committed;
        try { committed = receiver.Container.SetContents(receiver.Result, CommitOther); }
        catch (Exception ex) when (notification != null) { throw new AggregateException(notification.SourceException, ex); }
        notification?.Throw();
        return committed;
    }

    private sealed partial class Target
    {
        internal bool Editing;
        internal NativeItem Native { get; private set; }
        private Dictionary<string, BoundValue> nativeValues;

        internal void Link(NativeItem native)
        {
            Native = native ?? throw new InvalidOperationException("The registered native tool factory returned no item.");
            if (native is GameItemElement element) HideNativeRenderer(element);
            foreach (var entry in nativeValues)
            {
                var value = entry.Value;
                if (!native.state.dict.TryGetValue(entry.Key, out var raw))
                    native.state.dict[entry.Key] = raw = value;
                if (!native.modifiedState.dict.TryGetValue(entry.Key, out var effective))
                    native.modifiedState.dict[entry.Key] = effective = raw;
                value.BindNative(raw, effective);
            }
            InstallReaders();
        }

        private static void HideNativeRenderer(GameItemElement item)
        {
            if (item.handler != null) item.handler.gameObject.SetActive(false);
        }

        internal void InstallReaders()
        {
            if (Container == null || nativeValues == null) return;
            if (Native.state is not LinkedTags) Native.state = new LinkedTags(Native.state, nativeValues);
            if (Native.modifiedState is not LinkedTags) Native.modifiedState = new LinkedTags(Native.modifiedState, nativeValues);
        }

        internal void Refresh()
        {
            if (owner == null) return;
            foreach (var value in amounts) value.Read();
            temperature?.Read();
            ownedTag.Read();
            containerTag?.Read();
            ReadContainerStatus();
        }

        internal void FinishEdit(bool accepted)
        {
            Editing = false;
            if (owner == null) return;
            var item = Native;
            foreach (var amount in amounts) amount.RestoreSlots(item);
            temperature?.RestoreSlots(item);
            ownedTag.RestoreSlots(item);
            containerTag?.RestoreSlots(item);
            capacity?.RestoreSlots(item);
            wineStage?.RestoreSlots(item);
            InstallReaders();
            if (!accepted) CategoryTags.RestoreSlots();
            CategoryTags.Refresh(true);
            Refresh();
        }

        internal GameLiquid ReadChanges(NativeItem native, GameLiquid before, out bool valid)
        {
            valid = false;
            if (owner?.Lifecycle != ItemLifecycle.Alive || Container == null ||
                before.DiffersFrom(GameLiquid.Materialize(Container.Contents))) return null;
            var tags = native.state.dict;
            if (!tags.TryGetValue(containerTag.identifier, out var open) || open.valueEnabled != (Capacity?.Microlitres > 0 && !SealedWine) ||
                (wineStage != null && (!tags.TryGetValue(wineStage.identifier, out var stage) || !stage.valueEnabled ||
                    stage.valueInt != (int)Wine.Stage))) return null;
            GameLiquid result = null;
            foreach (var amount in amounts)
            {
                var chemical = amount.Resolve(before.Catalog);
                if (!tags.TryGetValue(amount.identifier, out var field) || !field.valueEnabled || field.valueInt < 0) return null;
                int previous = SealedWine || chemical == null ? 0 : before.GetAmount(chemical);
                if (field.valueInt == previous) continue;
                if (SealedWine || chemical == null) return null;
                (result ??= Copy(before)).SetAmount(chemical, field.valueInt);
            }
            if (!tags.TryGetValue(temperature.identifier, out var temp) || !temp.valueEnabled ||
                double.IsNaN(temp.valueDouble) || double.IsInfinity(temp.valueDouble)) return null;
            if (temp.valueDouble != before.Temperature)
                (result ??= Copy(before)).SetTemperature(temp.valueDouble);
            if (capacity != null && (!tags.TryGetValue(capacity.identifier, out var cap) || !cap.valueEnabled ||
                cap.valueInt != Capacity.Microlitres)) return null;
            valid = true;
            return result;
        }
    }

    private static GameLiquid Copy(GameLiquid sample)
    {
        var copy = new GameLiquid(sample.Catalog);
        copy.CopyFrom(sample);
        return copy;
    }

    private sealed class Edit : IDisposable
    {
        private readonly Target view;
        private readonly NativeItem native;
        internal readonly ILiquidContainer Container;
        internal readonly GameLiquid Before;
        internal GameLiquid Result;
        internal bool Accepted;
        private List<(ItemCategoryDefinition Category, bool Enabled)> categoryChanges;
        private readonly VanillaTargetTool.TagEdit privateTags;
        internal bool LiquidCommitted => Result == null || !Result.DiffersFrom(GameLiquid.Materialize(Container.Contents));
        internal Edit(Target view, NativeItem native)
        {
            this.view = view;
            this.native = native;
            Container = view.Container;
            if (Container != null) Before = Copy(GameLiquid.Materialize(Container.Contents));
            view.Refresh();
            view.CategoryTags.Refresh(true);
            privateTags = view.Tool?.BeginTagEdit();
            view.Editing = true;
        }
        internal bool Prepare()
        {
            if (!view.Alive || !view.CategoryTags.Prepare(out categoryChanges) ||
                !native.state.dict.TryGetValue("IS_OWNED_TAG", out var ownership) || ownership.valueEnabled != view.PlayerOwned) return false;
            if (privateTags != null && !privateTags.Prepare()) return false;
            if (Container == null) return true;
            Result = view.ReadChanges(native, Before, out var valid);
            return valid;
        }
        internal void CommitCategories(ref List<Exception> errors)
        {
            if (categoryChanges == null) return;
            foreach (var change in categoryChanges)
            {
                if (!view.Alive) break;
                try { view.ApplyCategory(change.Category, change.Enabled); }
                catch (Exception error) { (errors ??= new()).Add(error); }
            }
        }
        internal void StageTags() => privateTags?.Stage();
        public void Dispose()
        {
            try { if (view.Alive) privateTags?.Finish(Accepted); }
            finally { view.FinishEdit(Accepted); }
        }
    }
}
