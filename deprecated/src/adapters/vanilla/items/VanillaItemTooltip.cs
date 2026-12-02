using System;
using HarmonyLib;
using ProbablyOverhaul.Items;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaItemTooltip
{
    // Bind the native event field once. Native unsubscribe and mod unload both replace this field.
    private static readonly AccessTools.FieldRef<Action<RichTextBuilder, NativeItem>> Subscribers =
        AccessTools.StaticFieldRefAccess<Action<RichTextBuilder, NativeItem>>(
            AccessTools.Field(typeof(ModHook), nameof(ModHook.OnCreateTooltipLate)));
    private readonly VanillaItemTargets targets;
    internal static bool HasSubscribers => Subscribers() != null;
    internal VanillaItemTooltip(VanillaItemTargets targets) => this.targets = targets;

    internal void Append(IGameItem item, IItemInfoWriter output)
    {
        if (!HasSubscribers || !targets.TryGet(item, out var native)) return;
        var builder = new RichTextBuilder();
        ModInternal.CreateTooltipLate(builder, native);
        if (!builder.IsEmpty())
            output.Add(new ItemInfoEntry(builder.Build().richTextForeground));
    }
}
