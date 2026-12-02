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
    private sealed class Template
    {
        internal readonly ResourceId Id;
        internal readonly TextRef Title, Flavor;
        internal Template(ResourceId id, I18n.I18n texts)
        {
            Id = id;
            Title = texts.Bind(id, "title");
            Flavor = texts.Bind(id, "flavor");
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
    internal static void Register(ItemWriter writer, params ResourceId[] ids)
    {
        var templates = Array.ConvertAll(ids, id => new Template(id, writer.Texts));
        var note = writer.Items.Get(StockItem.Item("postit"));
        var oldName = note.NameSource;
        note.NameSource = item => item.Get<MachineInstructions>().printed?.Title.Value ?? oldName?.Invoke(item);
        note.Extend(builder =>
        {
            builder.TryGet<IItemFlavorText>(out var original);
            builder.Remove<IItemFlavorText>();
            var manual = new MachineInstructions(templates, original);
            builder.Add<MachineInstructions>(manual);
            builder.Add<IItemFlavorText>(manual);
        });
    }
    internal void Print(ResourceId id)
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
