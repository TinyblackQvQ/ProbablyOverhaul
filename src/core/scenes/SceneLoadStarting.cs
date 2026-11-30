using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Scenes;

/// <summary>The destination has begun loading while its view is not yet mounted.</summary>
public readonly struct SceneLoadStarting
{
    public ResourceId Destination { get; }
    public ItemRuntimeContext Runtime { get; }
    public SceneLoadStarting(ResourceId destination, ItemRuntimeContext runtime)
    { Destination = destination; Runtime = runtime; }
}
