using System;
using ProbablyOverhaul.Events;

namespace ProbablyOverhaul.Runtime;

/// <summary>The game runtime shares its lifecycle and event bus with mounted items and scenes.</summary>
public sealed class ItemRuntimeContext : RuntimeContext
{
    public IEventBus Events { get; }

    public ItemRuntimeContext(IEventBus events, double initialTicksPerSecond = 50) : base(initialTicksPerSecond)
        => Events = events ?? throw new ArgumentNullException(nameof(events));
}
