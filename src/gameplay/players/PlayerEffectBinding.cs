using System;
using System.Collections.Generic;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Players;

/// <summary>Owns the runtime handles installed by one effect definition.</summary>
public abstract class RuntimeEffectBinding
{
    private List<IDisposable> effects;
    private bool open = true;
    public ItemRuntimeContext Runtime { get; }

    internal RuntimeEffectBinding(ItemRuntimeContext runtime)
    {
        Runtime = runtime;
    }

    protected void RequireOpen()
    {
        Runtime.RequireMainThread();
        if (!open) throw new InvalidOperationException("Register effects while BindEffects is running.");
    }

    /// <summary>Registers a modifier or subscription for cleanup with this binding.</summary>
    public void Own(IDisposable effect)
    {
        RequireOpen();
        if (effect == null) throw new ArgumentNullException(nameof(effect));
        (effects ??= new List<IDisposable>()).Add(effect);
    }

    internal void Seal() => open = false;

    internal void Release()
    {
        open = false;
        if (effects == null) return;
        while (effects.Count != 0)
        {
            int last = effects.Count - 1;
            effects[last].Dispose();
            effects.RemoveAt(last);
        }
    }
}


public class PlayerEffectBinding : RuntimeEffectBinding
{
    /// <summary>Contribute to a player property until this binding is released.</summary>
    public void Modify<T>(PlayerPropertyKey<T> key, T value)
    {
        RequireOpen();
        var modifier = new Modifier<T>(Player.Properties, key);
        Player.Properties.SetModifier(key, modifier, value);
        Own(modifier);
    }

    private sealed class Modifier<T> : IDisposable
    {
        private readonly PlayerProperties properties;
        private readonly PlayerPropertyKey<T> key;
        internal Modifier(PlayerProperties properties, PlayerPropertyKey<T> key)
        { this.properties = properties; this.key = key; }
        public void Dispose() => properties.RemoveModifier(key, this);
    }

    public Player Player { get; }
    internal PlayerEffectBinding(Player player, ItemRuntimeContext runtime) : base(runtime) => Player = player;
}
