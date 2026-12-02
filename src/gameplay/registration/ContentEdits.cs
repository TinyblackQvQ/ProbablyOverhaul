using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Settings;

namespace ProbablyOverhaul.Content;

public static class ContentEdits
{
    internal static void RequireFunction(this ContentContext context, HandlerSlot slot)
    {
        context.RequireActive();
        if (slot == null) throw new ArgumentNullException(nameof(slot));
        var flow = slot.Flow ?? (slot.Owner is SceneDefinition ? (ContentFlow)BuiltInFlows.Scenes : BuiltInFlows.Items);
        if (!context.Registration.CanEdit(flow) || !context.Registration.IsCurrentFunction(slot))
            throw new InvalidOperationException("Edit a function on its currently registered owner.");
        if (slot.Assembly == null && slot.Owner is ItemDefinition item) item.RequireEditable();
        if (slot.Owner is SceneDefinition scene) scene.RequireEditing();
    }
    public static void ReplaceHandler<T>(this ContentContext context, ItemDefinition definition, HandlerSlot<T> slot, T handler) where T : Delegate
    {
        context.EnsureCurrent(definition);
        definition.RequireEditable();
        ReplaceSlot(context, definition, slot, handler);
    }
    public static void ReplaceHandler<T>(this ContentContext context, SceneDefinition definition, HandlerSlot<T> slot, T handler) where T : Delegate
    {
        context.RequireActive();
        if (!context.Registration.CanEdit(BuiltInFlows.Scenes)) throw new InvalidOperationException("Scenes are not available for editing.");
        if (definition == null || !ReferenceEquals(context.Scenes.Get(definition.Id), definition))
            throw new ArgumentException("Edit the currently registered scene.", nameof(definition));
        ReplaceSlot(context, definition, slot, handler);
    }
    private static void ReplaceSlot<T>(ContentContext context, IContentDefinition definition, HandlerSlot<T> slot, T handler) where T : Delegate
    {
        if (slot == null || !ReferenceEquals(slot.Owner, definition)) throw new ArgumentException("The handler belongs to another definition.", nameof(slot));
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        context.RequireFunction(slot);
        context.Record(definition.Id, definition.Id, "Slot:" + slot.Key, receiver: slot.ConflictReceiver);
        slot.Value = handler;
    }
    internal static void EnsureCurrent(this ContentContext context, ItemDefinition definition)
    {
        context.RequireActive();
        if (!context.Registration.CanEdit(BuiltInFlows.Items)) throw new InvalidOperationException("Items are not available for editing.");
        if (definition == null || !context.Items.TryGet(definition.Id, out var current) || !ReferenceEquals(current, definition))
            throw new ArgumentException("Edit the currently registered definition.", nameof(definition));
    }
    public static void ForItems(this ContentContext context, Action<ItemDefinition> edit, params ResourceId[] targets)
    {
        context.RequireActive();
        context.Registration.RequireItemSetup();
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        foreach (var id in targets) edit(context.Items.Get(id));
    }
    public static void ForCategories(this ContentContext context, Action<ItemDefinition> edit, params ResourceId[] targets)
    {
        context.RequireActive();
        context.Registration.RequireItemSetup();
        context.Registration.ItemEdits.Select(edit, targets);
    }

    public static void ReplaceHandler<T>(this ContentContext context, Setting<T> setting, Action<T> handler)
    {
        context.RequireActive();
        if (!context.Registration.CanEdit(BuiltInFlows.Settings)) throw new InvalidOperationException("Settings are not available for editing in this phase.");
        if (setting == null || !ReferenceEquals(context.Settings.Get(setting.Id), setting)) throw new ArgumentException("Edit the registered setting.", nameof(setting));
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        context.Record(setting.Id, setting.Id, "Setting");
        setting.Application = handler;
    }

    public static void ReplaceHandler(this ContentContext context, ChemicalRecipe recipe, Action<LiquidReaction> handler)
    {
        context.RequireActive();
        if (!context.Registration.CanEdit(BuiltInFlows.ChemicalRecipes))
            throw new InvalidOperationException("Chemical recipes are not available for editing in this phase.");
        if (recipe == null || !context.Chemistry.TryGetRecipe(recipe.Id, out var current) || !ReferenceEquals(current, recipe))
            throw new ArgumentException("Edit the currently registered chemical recipe.", nameof(recipe));
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        context.Record(recipe.Id, recipe.Id, "Handler");
        recipe.Handler = handler;
    }
}
