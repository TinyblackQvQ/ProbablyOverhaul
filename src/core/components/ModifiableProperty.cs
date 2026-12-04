using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Components;

/// <summary>Read the owner's effective value and manage contributions by source identity.
/// Submit a new contribution when its input changes. Remove it when its source detaches.</summary>
public interface IModifiableProperty<out TValue, in TModifier>
{
    TValue Value { get; }
    void SetModifier(object source, TModifier contribution);
    void RemoveModifier(object source);
}

public interface IModifiableProperty<T> : IModifiableProperty<T, T> { }

/// <summary>Expose this contract when callers may also change the underlying base value.</summary>
public interface IWritableBaseProperty<T, in TModifier> : IModifiableProperty<T, TModifier>
{
    /// <summary>Previous and current effective values after a successful change.</summary>
    event Action<T, T> Changed;
    T BaseValue { get; }
    int ModifierCount { get; }
    void SetBase(T value);
}

public interface IWritableBaseProperty<T> : IWritableBaseProperty<T, T>, IModifiableProperty<T> { }

/// <summary>Per-owner property for immutable values. Supply a pure reducer and validator.
/// Writes run on the owning thread and fold in attachment order; replacing a source retains its position.
/// Reads use the cached result. Validation or reduction failures leave all prior state intact.</summary>
public class ModifiableProperty<T, TModifier> : IWritableBaseProperty<T, TModifier>
{
    private readonly Func<T, T, TModifier, T> rule;
    private readonly Func<T, TModifier, T> combine;
    private readonly Action<T> validate;
    private readonly Action<TModifier> validateContribution;
    private List<(object Source, TModifier Value)> modifiers;
    public T BaseValue { get; private set; }
    public int ModifierCount => modifiers?.Count ?? 0;
    public T Value { get; private set; }
    /// <summary>Previous and current effective values, after a successful change.</summary>
    public event Action<T, T> Changed;

    public ModifiableProperty(T baseValue, Func<T, T, TModifier, T> rule, Action<T> validate = null, Action<TModifier> validateContribution = null)
        : this(baseValue, (Func<T, TModifier, T>)null, validate, validateContribution)
    { this.rule = rule ?? throw new ArgumentNullException(nameof(rule)); }

    protected ModifiableProperty(T baseValue, Func<T, TModifier, T> combine, Action<T> validate, Action<TModifier> validateContribution)
    {
        validate?.Invoke(baseValue);
        this.combine = combine;
        this.validate = validate;
        this.validateContribution = validateContribution;
        BaseValue = Value = baseValue;
    }

    protected virtual void RequireWrite() { }

    private T Apply(T basis, T current, TModifier modifier) => rule != null ? rule(basis, current, modifier) : combine(current, modifier);

    public void SetBase(T value)
    {
        RequireWrite();
        validate?.Invoke(value);
        var effective = value;
        if (modifiers != null)
            foreach (var entry in modifiers) effective = Apply(value, effective, entry.Value);
        validate?.Invoke(effective);
        BaseValue = value;
        Publish(effective);
    }

    public void SetModifier(object source, TModifier contribution) => Modify(source, contribution, false);
    public void RemoveModifier(object source) => Modify(source, default, true);

    private void Modify(object source, TModifier contribution, bool remove)
    {
        RequireWrite();
        if (source == null) throw new ArgumentNullException(nameof(source));
        int index = -1;
        if (modifiers != null)
            for (int i = 0; i < modifiers.Count; i++)
                if (ReferenceEquals(modifiers[i].Source, source)) { index = i; break; }
        if (remove && index < 0) return;
        if (combine == null && rule == null) throw new InvalidOperationException("This property has no modifier rule.");
        if (!remove) validateContribution?.Invoke(contribution);

        var effective = BaseValue;
        if (modifiers != null)
            for (int i = 0; i < modifiers.Count; i++)
                if (!remove || i != index)
                    effective = Apply(BaseValue, effective, i == index ? contribution : modifiers[i].Value);
        if (index < 0) effective = Apply(BaseValue, effective, contribution);
        validate?.Invoke(effective);

        if (remove)
        {
            modifiers.RemoveAt(index);
            if (modifiers.Count == 0) modifiers = null;
        }
        else if (index >= 0) modifiers[index] = (source, contribution);
        else (modifiers ??= new()).Add((source, contribution));
        Publish(effective);
    }

    private void Publish(T value)
    {
        var previous = Value;
        Value = value;
        var changed = Changed;
        if (changed != null && !EqualityComparer<T>.Default.Equals(previous, value)) changed(previous, value);
    }

    protected void VisitModifiers(Action<object, TModifier> read)
    {
        if (modifiers != null)
            foreach (var entry in modifiers) read(entry.Source, entry.Value);
    }
}

public class ModifiableProperty<T> : ModifiableProperty<T, T>, IWritableBaseProperty<T>
{
    public ModifiableProperty(T baseValue, Func<T, T, T> combine, Action<T> validate = null, Action<T> validateContribution = null)
        : base(baseValue, combine, validate, validateContribution) { }

    internal void VisitContributions(Action<object, T> read)
    {
        read(null, BaseValue);
        VisitModifiers(read);
    }
}
