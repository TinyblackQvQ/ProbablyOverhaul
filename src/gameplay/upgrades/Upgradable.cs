using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Upgrades;

/// <summary>A target's upgrade rules. Edit in dependency order during registration, then dispatch against the actual item.</summary>
public interface IUpgradable : IItemComponent
{
    int Count { get; }
    Upgrade GetUpgrade(ResourceId id);
    void Register(ContentContext context, UpgradeDefinition definition);
    bool Remove(ContentContext context, ResourceId id);
    void ReplaceHandler(ContentContext context, ResourceId id, UpgradeHandler handler);
    void SetMaterials(ContentContext context, ResourceId id, IEnumerable<ResourceId> items, IEnumerable<ResourceId> categories);
    void SetDisabled(ContentContext context, ResourceId id, bool disabled);
    void CollectUpgrades(IGameItem material, List<Upgrade> destination);
    bool CanUpgrade(IGameItem target, ResourceId id, IGameItem material);
    bool TryUpgrade(IGameItem target, ResourceId id, IGameItem[] materials);
}

/// <summary>Shared rules for one declared capability. Effects and saved state belong to the actual target.</summary>
public sealed class Upgradable : IUpgradable, ISharableComponent
{
    private readonly ResourceId targetId;
    private readonly List<Upgrade> rules = new();
    private readonly Dictionary<ResourceId, int> indices = new();
    public int Count => rules.Count;

    public Upgradable(SharedItemComponents owner, params UpgradeDefinition[] defaults)
    {
        if (owner == null) throw new ArgumentNullException(nameof(owner));
        targetId = owner.TargetId;
        foreach (var definition in defaults) Set(new Upgrade(definition, owner.Categories));
    }
    public Upgrade GetUpgrade(ResourceId id) => rules[indices[id]];
    private bool Set(Upgrade rule)
    {
        if (indices.TryGetValue(rule.Id, out int index)) { rules[index] = rule; return true; }
        indices.Add(rule.Id, rules.Count);
        rules.Add(rule);
        return false;
    }
    private void RequireEdit(ContentContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.RequireActive();
        if (!context.Items.TryGetShared<IUpgradable>(targetId, out var current) || !ReferenceEquals(current, this))
            throw new InvalidOperationException("Edit the upgrade capability declared by the current item definition.");
    }
    public void Register(ContentContext context, UpgradeDefinition definition)
    {
        RequireEdit(context);
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        bool replaced = Set(new Upgrade(definition, context.Categories));
        context.Record(targetId, definition.Id, "Handler", replaced, this);
    }
    public bool Remove(ContentContext context, ResourceId id)
    {
        RequireEdit(context);
        if (!indices.TryGetValue(id, out int index)) return false;
        rules.RemoveAt(index);
        indices.Remove(id);
        for (int i = index; i < rules.Count; i++) indices[rules[i].Id] = i;
        context.Record(targetId, id, "Handler", true, this);
        return true;
    }
    public void ReplaceHandler(ContentContext context, ResourceId id, UpgradeHandler handler)
    {
        RequireEdit(context);
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        int index = indices[id];
        var old = rules[index];
        rules[index] = new Upgrade(old, handler, old.IsDisabled);
        context.Record(targetId, id, "Handler", true, this);
    }
    public void SetMaterials(ContentContext context, ResourceId id, IEnumerable<ResourceId> items, IEnumerable<ResourceId> categories)
    {
        RequireEdit(context);
        int index = indices[id];
        var old = rules[index];
        var updated = new UpgradeDefinition(id, old.OnUpgrade, old.Available) { IsDisabled = old.IsDisabled };
        updated.UseItems.UnionWith(items);
        updated.UseCategories.UnionWith(categories);
        rules[index] = new Upgrade(updated, context.Categories);
        context.Record(targetId, id, "Materials", true, this);
    }
    public void SetDisabled(ContentContext context, ResourceId id, bool disabled)
    {
        RequireEdit(context);
        int index = indices[id];
        var old = rules[index];
        rules[index] = new Upgrade(old, old.OnUpgrade, disabled);
        context.Record(targetId, id, "Disabled", true, this);
    }
    public void CollectUpgrades(IGameItem material, List<Upgrade> destination)
    {
        if (destination == null) throw new ArgumentNullException(nameof(destination));
        destination.Clear();
        foreach (var rule in rules) if (rule.Matches(material)) destination.Add(rule);
    }
    public bool TryUpgrade(IGameItem target, ResourceId id, IGameItem[] materials)
    {
        if (target?.Lifecycle != ItemLifecycle.Alive || !target.TryGet<IUpgradable>(out var installed) ||
            !ReferenceEquals(installed, this)) return false;
        target.Runtime?.RequireMainThread();
        if (target.MountState == ItemMountState.Mounting || target.MountState == ItemMountState.Unmounting)
            throw new InvalidOperationException("Apply upgrades outside runtime binding transitions.");
        if (!indices.TryGetValue(id, out int index)) return false;
        var rule = rules[index];
        return !rule.IsDisabled && rule.Available?.Invoke(target) != false && rule.OnUpgrade(rule, target, materials);
    }
    public bool CanUpgrade(IGameItem target, ResourceId id, IGameItem material)
    {
        if (target?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(target,material) ||
            !target.TryGet<IUpgradable>(out var installed) || !ReferenceEquals(installed,this) ||
            !indices.TryGetValue(id,out int index)) return false;
        var rule = rules[index];
        return rule.Matches(material) && rule.Available?.Invoke(target) != false;
    }
}
