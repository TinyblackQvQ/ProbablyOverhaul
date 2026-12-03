using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Content;

/// <summary>Callback scope and shared services. Each flow supplies its own writer.</summary>
public class ContentContext : FunctionWriter
{
    internal ContentRegistration Registration { get; }
    private readonly ContentContext scope;
    public string Source { get; }
    public IItemRegistry Items => Registration.CurrentItems;
    public AssetCatalog Assets => Registration.Assets;
    public CategoryRegistry Categories => Registration.Categories;
    public SceneRegistry Scenes => Registration.Scenes;
    public IEventBus Events => Registration.Events;
    public SettingsRegistry Settings => Registration.Settings;
    public I18n.I18n Texts => Registration.Texts;
    public ChemicalCatalog Chemicals => Registration.Chemicals;
    public ChemicalScheduler Chemistry => Registration.Chemistry;
    public NewGameCatalog NewGame => Registration.NewGame;
    public PerkRegistry Perks => Registration.Perks;
    public ShopCatalog Shop => Registration.Shop;
    public WineRecipeCatalog WineRecipes => Registration.WineRecipes;

    internal ContentContext(ContentRegistration registration, string source) { Registration = registration; Source = source; scope = this; }
    protected ContentContext(ContentContext caller)
    {
        if (caller == null) throw new ArgumentNullException(nameof(caller));
        Registration = caller.Registration;
        Source = caller.Source;
        scope = caller.scope;
    }
    /// <summary>Attach per-shop components after construction, before scenario setup or snapshot restoration.</summary>
    public void OnShopCreated(Action<ShopSession> assemble)
    {
        RequireActive();
        Shop.OnShopCreated(assemble ?? throw new ArgumentNullException(nameof(assemble)));
    }

    public FlowResults Results => Registration.Results;

    /// <summary>Use this in custom writers before each mutation; a retained writer expires when its callback returns.</summary>
    public sealed override void RequireActive()
    {
        if (!Registration.OnLoadThread || !ReferenceEquals(Registration.ActiveContext, scope))
            throw new InvalidOperationException("Write on the loading thread during the active registration callback.");
    }
    internal void Record(ResourceId owner, ResourceId target, string operation, bool replacesDefault = false, object receiver = null) =>
        Registration.Record(owner, target, operation, Source, replacesDefault, receiver);
    internal override FunctionBatch Functions => Registration.Functions;
    internal override ContentFlow CurrentFunctionFlow => Registration.CurrentFlow;
    internal override void RequireFunction(HandlerSlot slot)
    {
        RequireActive();
        if (slot == null) throw new ArgumentNullException(nameof(slot));
        var flow = slot.Flow ?? (slot.Owner as FunctionDefinition)?.OwningFlow ?? (slot.Owner is SceneDefinition ? (ContentFlow)BuiltInFlows.Scenes : BuiltInFlows.Items);
        if (!Registration.CanEdit(flow) || !Registration.IsCurrentFunction(slot))
            throw new InvalidOperationException("Edit a function on its currently registered owner.");
        if (slot.BindingOwner == null && slot.Owner is ItemDefinition item) item.RequireEditable();
        if (slot.Owner is SceneDefinition scene) scene.RequireEditing();
    }
    internal override void RecordReplacement(HandlerSlot slot) =>
        Record(slot.DiagnosticOwner, slot.DiagnosticOwner, "Slot:" + slot.Key, receiver: slot.ConflictReceiver);
}
