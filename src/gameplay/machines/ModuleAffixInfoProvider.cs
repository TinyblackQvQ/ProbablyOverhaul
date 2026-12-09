using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>Tooltip provider emitting the formatted entries for an item's <see cref="IModuleAffixes"/>.</summary>
public interface IModuleAffixInfoProvider : IItemInfoProvider { }

/// <summary>Shared <see cref="IModuleAffixInfoProvider"/> delegating row formatting to each affix on <see cref="IModuleAffixes"/>.</summary>
public class ModuleAffixInfoProvider : IModuleAffixInfoProvider, ISharableComponent
{
    /// <summary>Reusable stateless provider instance for modules carrying <see cref="IModuleAffixes"/>.</summary>
    public static readonly ModuleAffixInfoProvider Instance = new();

    public virtual void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var item = context.Item;
        if (item == null || output == null || !item.TryGet<IModuleAffixes>(out var affixes)) return;
        var view = context.View;
        for (int i = 0; i < affixes.Count; i++)
            affixes.GetAffix(i).BuildInfo.Value().Write(view, output);
    }
}
