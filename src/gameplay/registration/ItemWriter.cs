using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

public sealed class ItemEntries : IContentEntryAdapter<ItemDefinition>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<ItemDefinition>> entries)
    {
        plan.OnRegister(BuiltInFlows.Items, items => {
            foreach (var entry in entries)
            {
                var id = new ResourceId(items.Source, "item", entry.LocalId);
                var item = entry.Create(id);
                if (item == null || !item.Id.Equals(id))
                    throw new InvalidOperationException("Expected the annotated item factory to create " + id);
                items.Register(item);
            }
        });
    }
}

public sealed class CategoryWriter : ContentContext
{
    internal CategoryWriter(ContentContext context) : base(context) { }
    public ItemCategoryDefinition RegisterCategory(string id) => RegisterCategory(new ResourceId(Source, "category", id));
    public ItemCategoryDefinition RegisterCategory(ResourceId id)
    {
        RequireActive();
        var category = Categories.RegisterDefinition(id);
        if (category.NameSource == null)
        {
            var name = Texts.ForSource(id.Source).Bind(id, "name", id.Id.Replace('_', ' '));
            category.NameSource = () => name.Value;
        }
        return category;
    }
}

public sealed class ItemWriter : ContentContext
{
    internal ItemWriter(ContentContext context) : base(context) { }

    /// <summary>Use this display function for components of type T in this registration batch.</summary>
    public void ReplaceInfoBuilder<T>(ComponentInfoBuilder<T> build) where T : class, IItemComponent
    {
        RequireActive();
        Registration.ItemEdits.ReplaceInfoBuilder(new ItemInfoRule<T>(build));
    }

    /// <summary>Build this component's rows using the active display, viewer and host context.</summary>
    public void ReplaceInfoBuilder<T>(ItemInfoBuilder<T> build) where T : class, IItemComponent
    {
        RequireActive();
        Registration.ItemEdits.ReplaceInfoBuilder(new ItemInfoRule<T>(build));
    }

    public void SetSharedComponent<T>(ResourceId target, T component) where T : class, IItemComponent
    {
        RequireActive();
        SetSharedComponent(Items.Get(target), component);
    }
    /// <summary>Install a shared binding on the selected definition, in registration order.</summary>
    public void SetSharedComponent<T>(ItemDefinition target, T component) where T : class, IItemComponent
    {
        this.EnsureCurrent(target);
        Registration.ItemEdits.SetSharedComponent(target, component);
    }

    /// <summary>Withdraw a declared shared binding from subsequent registration reads and assemblies.</summary>
    public bool RemoveSharedComponent<T>(ItemDefinition target) where T : class, IItemComponent
    {
        this.EnsureCurrent(target);
        return Registration.ItemEdits.RemoveSharedComponent<T>(target);
    }

    /// <summary>Bind final item definitions once after registered functions are compiled, before items can be created.</summary>
    public void BindPublishedDefinitions(Action<ItemDefinition> bind)
    {
        RequireActive();
        Registration.FinalItemBindings.Add(bind ?? throw new ArgumentNullException(nameof(bind)));
    }

    public void Register(ItemDefinition definition)
    {
        RequireActive();
        Registration.ItemEdits.Set(definition);
        Record(definition.Id, definition.Id, "Definition");
        foreach (var slot in definition.Handlers) Record(definition.Id, definition.Id, "Slot:" + slot.Key);
    }
    /// <summary>Visit definitions currently declaring this shared capability, regardless of category.</summary>
    public void ForShared<T>(Action<ItemDefinition> edit) where T : class, IItemComponent
    {
        RequireActive();
        Registration.RequireItemSetup();
        Registration.ItemEdits.SelectShared<T>(edit);
    }
    public bool RemoveItem(ResourceId id)
    {
        RequireActive();
        if (!Registration.ItemEdits.Remove(id)) return false;
        Record(id, id, "Definition");
        return true;
    }
}

internal sealed class ItemFlow : IContentFlowHandler<ItemWriter, IItemRegistry>, IContentFlowPublisher, IDisposable
{
    private readonly ItemRegistration edits;
    internal ItemFlow(ItemRegistration edits) { this.edits = edits; }
    public ItemWriter OpenWriter(ContentContext context) => new(context);
    public IItemRegistry Complete() => edits.Items;
    public void Publish(FlowResults results) => edits.Publish();
    public void Dispose() => edits.Dispose();
}
