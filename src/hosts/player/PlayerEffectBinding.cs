using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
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

    public void OnRelease(Action release)
    {
        if (release == null) throw new ArgumentNullException(nameof(release));
        Own(new Cleanup(release));
    }

    private sealed class Cleanup : IDisposable
    {
        private readonly Action action;
        internal Cleanup(Action action) => this.action = action;
        public void Dispose() => action();
    }

    internal void Seal() => open = false;

    internal void Release()
    {
        open = false;
        if (effects == null) return;
        List<Exception> errors = null;
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            try { effects[i].Dispose(); }
            catch (Exception error)
            {
                // Keep only failed handles for a later retry.
                (errors ??= new()).Add(error);
                continue;
            }
            effects.RemoveAt(i);
        }
        if (errors != null) throw new AggregateException("Runtime effect cleanup did not complete cleanly.", errors);
    }
}


public class PlayerEffectBinding : RuntimeEffectBinding
{
    /// <summary>Contribute to a player property until this binding is released.</summary>
    public void Modify<T>(PlayerPropertyKey<T> key, T value)
    {
        RequireOpen();
        var modifier = new Modifier<T>(Player.Properties.GetProperty(key));
        // SetModifier commits before notifying observers, which may throw.
        Own(modifier);
        modifier.Set(value);
    }

    private sealed class Modifier<T> : IDisposable
    {
        private readonly IModifiableProperty<T> property;
        internal Modifier(IModifiableProperty<T> property) => this.property = property;
        internal void Set(T value) => property.SetModifier(this, value);
        public void Dispose() => property.RemoveModifier(this);
    }

    public Player Player { get; }
    internal PlayerEffectBinding(Player player, ItemRuntimeContext runtime) : base(runtime) => Player = player;
}
