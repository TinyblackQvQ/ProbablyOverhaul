using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class RunBlender
{
    public static int Execute(IGameItem blenderItem)
        => blenderItem.TryGet<IBlender>(out var blender) ? blender.Blend() : 0;
}
