using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

// A printed post-it keeps its template with the paper when removed, sold, saved or renamed.
internal sealed class MachineInstructions : ItemComponent, IItemFlavorText, IOptionalItemStateComponent
{
    private sealed class Template : ISharableComponent
    {
        internal readonly ResourceId Id;
        internal readonly TextRef Title, Flavor, Description;
        internal Template(ResourceId id, I18n.I18n texts, bool hasDescription)
        {
            Id = id;
            Title = texts.Bind(id, "title");
            Flavor = texts.Bind(id, "flavor");
            if (hasDescription) Description = texts.Bind(id, "description");
        }
    }
    private readonly Template[] templates;
    private readonly IItemFlavorText blank;
    private Template printed;
    private MachineInstructions(Template[] templates, IItemFlavorText blank)
    {
        this.templates = templates;
        this.blank = blank;
    }
    internal static void Register(ItemWriter writer)
    {
        Template For(string machine, string name, bool description = false)
        {
            var template = new Template(new ResourceId("ps","machine_manual",name), writer.Texts, description);
            writer.Items.Get(StockItem.Item(machine)).Extend(b => b.Add<Template>(template));
            return template;
        }
        var templates = new[] {
            For("printer","printer",true), For("evaporator","evaporator"), For("hydroponic","hydroponic",true),
            For("water_purifier","water_purifier",true), For("moisture_farm","moisture_farm",true),
            For("furnace","furnace",true), For("plant_dna_manipulator","dna_manipulator",true),
            For("security_alarm","alarm"), For("wine_rack","age_well"), For("mirage_projector","projector")
        };
        var note = writer.Items.Get(StockItem.Item("postit"));
        var oldName = note.NameSource;
        var oldDescription = note.DescriptionSource;
        note.NameSource = item => item.Get<MachineInstructions>().printed?.Title.Value ?? oldName?.Invoke(item);
        note.DescriptionSource = item => item.Get<MachineInstructions>().printed?.Description?.Value ?? oldDescription?.Invoke(item);
        note.Extend(builder =>
        {
            builder.TryGet<IItemFlavorText>(out var original);
            builder.Remove<IItemFlavorText>();
            var manual = new MachineInstructions(templates, original);
            builder.Add<MachineInstructions>(manual);
            builder.Add<IItemFlavorText>(manual);
        });
    }
    internal static void Install(IItemFactory factory, IGameItem machine)
    {
        var template = machine.Get<Template>();
        StockItem.Fill(factory, machine.Get<IWorkstationAccess>(), "postit", 1, item =>
        {
            var note = item.Get<MachineInstructions>();
            note.printed = template;
            note.MarkDataChanged();
        });
    }
    private void Print(ResourceId id)
    {
        foreach (var template in templates)
            if (template.Id.Equals(id))
            {
                printed = template;
                MarkDataChanged();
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
    public void ReadData(JObject data,int version)
    {
        if (version != 1 || data?["template"]?.Type != JTokenType.String) throw new ArgumentException("Invalid machine instruction sheet.");
        Print(ResourceId.Parse((string)data["template"]));
    }
}
