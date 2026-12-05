using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public sealed class MachineManualDefinition : FunctionDefinition
{
    public ResourceId? TargetMachineId { get; set; }
    public TextRef Title { get; set; }
    public TextRef Flavor { get; set; }
    public TextRef Description { get; set; }
    public HandlerSlot<Action<IGameItem>> InstallNoteHandler { get; }

    public MachineManualDefinition(ResourceId id, ResourceId? targetMachineId, TextRef title, TextRef flavor, TextRef description = null)
        : base(id)
    {
        TargetMachineId = targetMachineId;
        Title = title ?? throw new ArgumentNullException(nameof(title));
        Flavor = flavor ?? throw new ArgumentNullException(nameof(flavor));
        Description = description;
        InstallNoteHandler = DefineFunction<Action<IGameItem>>(static _ => { }, "machine_manual/install_note");
    }
}

public sealed class MachineManualCatalog
{
    private readonly IReadOnlyDictionary<ResourceId, MachineManualDefinition> entries;
    public IReadOnlyList<MachineManualDefinition> Entries { get; }

    internal MachineManualCatalog(IReadOnlyDictionary<ResourceId, MachineManualDefinition> entries)
    {
        this.entries = new ReadOnlyDictionary<ResourceId, MachineManualDefinition>(entries.ToDictionary(p => p.Key, p => p.Value));
        Entries = Array.AsReadOnly(entries.Values.ToArray());
    }

    public bool TryGet(ResourceId id, out MachineManualDefinition manual) => entries.TryGetValue(id, out manual);
}

public sealed class MachineManualBinding : ISharableComponent
{
    public MachineManualDefinition Manual { get; }
    public MachineManualBinding(MachineManualDefinition manual) =>
        Manual = manual ?? throw new ArgumentNullException(nameof(manual));
}

// A printed post-it keeps its template with the paper when removed, sold, saved or renamed.
public sealed class MachineInstructions : ItemComponent, IItemFlavorText, IOptionalItemStateComponent
{
    private readonly MachineManualCatalog catalog;
    private readonly IItemFlavorText blank;
    private MachineManualDefinition printed;

    private MachineInstructions(MachineManualCatalog catalog, IItemFlavorText blank)
    {
        this.catalog = catalog;
        this.blank = blank;
    }

    internal static void RegisterVanillaManuals(DefinitionWriter<MachineManualDefinition> writer)
    {
        void Define(string machine, string name, bool description = false)
        {
            var id = new ResourceId(writer.Source, "machine_manual", name);
            var title = writer.Texts.Bind(id, "title");
            var flavor = writer.Texts.Bind(id, "flavor");
            var desc = description ? writer.Texts.Bind(id, "description") : null;
            writer.Register(new MachineManualDefinition(id, StockItem.Item(machine), title, flavor, desc));
        }

        Define("printer", "printer", true);
        Define("evaporator", "evaporator");
        Define("hydroponic", "hydroponic", true);
        Define("water_purifier", "water_purifier", true);
        Define("moisture_farm", "moisture_farm", true);
        Define("furnace", "furnace", true);
        Define("plant_dna_manipulator", "dna_manipulator", true);
        Define("security_alarm", "alarm");
        Define("wine_rack", "age_well");
        Define("mirage_projector", "projector");
    }

    public static void BindTo(ItemDefinition machine, MachineManualDefinition manual)
    {
        if (machine == null) throw new ArgumentNullException(nameof(machine));
        if (manual == null) throw new ArgumentNullException(nameof(manual));
        var binding = new MachineManualBinding(manual);
        machine.Extend(b =>
        {
            b.Remove<MachineManualBinding>();
            b.Add<MachineManualBinding>(binding);
        });
    }

    internal static void Register(ItemWriter writer)
    {
        var catalog = writer.Results.Get(BuiltInFlows.MachineManuals);
        foreach (var manual in catalog.Entries)
            if (manual.TargetMachineId is { } targetId && writer.Items.TryGet(targetId, out var machine))
                BindTo(machine, manual);

        var note = writer.Items.Get(StockItem.Item("postit"));
        var oldName = note.NameSource;
        var oldDescription = note.DescriptionSource;
        note.NameSource = item => item.Get<MachineInstructions>().printed?.Title.Value ?? oldName?.Invoke(item);
        note.DescriptionSource = item => item.Get<MachineInstructions>().printed?.Description?.Value ?? oldDescription?.Invoke(item);
        note.Extend(builder =>
        {
            builder.TryGet<IItemFlavorText>(out var original);
            builder.Remove<IItemFlavorText>();
            var manual = new MachineInstructions(catalog, original);
            builder.Add<MachineInstructions>(manual);
            builder.Add<IItemFlavorText>(manual);
        });
    }

    public static void Install(IItemFactory factory, IGameItem machine)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        if (machine == null) throw new ArgumentNullException(nameof(machine));
        var manual = machine.Get<MachineManualBinding>().Manual;
        StockItem.Fill(factory, machine.Get<IWorkstationAccess>(), "postit", 1, item =>
        {
            var note = item.Get<MachineInstructions>();
            note.Print(manual);
            manual.InstallNoteHandler.Value(item);
        });
    }

    public MachineManualDefinition Printed => printed;

    public void Print(MachineManualDefinition manual)
    {
        printed = manual ?? throw new ArgumentNullException(nameof(manual));
        MarkDataChanged();
    }

    private void Print(ResourceId id)
    {
        if (catalog.TryGet(id, out var manual))
        {
            Print(manual);
            return;
        }
        throw new ArgumentException("Unknown machine instruction template: " + id);
    }

    public string Text => printed?.Flavor.Value ?? blank?.Text;
    public bool HasStoredState => printed != null;
    public void ResetState() { printed = null; MarkDataChanged(); }
    public string StateKey => "probablystolen::component/machine_instructions";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["template"] = printed.Id.FullId };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["template"]?.Type != JTokenType.String) throw new ArgumentException("Invalid machine instruction sheet.");
        Print(ResourceId.Parse((string)data["template"]));
    }
}
