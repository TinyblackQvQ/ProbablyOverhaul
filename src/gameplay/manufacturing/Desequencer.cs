using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

public interface IKeycardProgram : IItemComponent
{
    ResourceId Output { get; }
    int Work { get; }
}
internal sealed class KeycardProgram : IKeycardProgram, ISharableComponent
{
    public ResourceId Output { get; }
    public int Work { get; }
    internal KeycardProgram(ResourceId output, int work) { Output = output; Work = work; }
}

internal sealed class Desequencer : ProcessingWorkstation
{
    internal const int Chip = 36, Input = 37, Output = 38;
    private ResourceId product;
    private readonly IItemRegistry items;
    private readonly I18n.TextRef modifiedCardName, cardProgress;
    internal static readonly (string Code, CrateLockType Access, string Sprite, int Price, int Cost, int Work, int Restriction)[] Programs = {
        ("cmd", CrateLockType.Command, "command_keycard", 125, 350, 150, 4),
        ("sec", CrateLockType.Security, "sec_keycard", 100, 300, 125, 3),
        ("med", CrateLockType.Medical, "med_card", 75, 250, 100, 2),
        ("eng", CrateLockType.Engineering, "eng_card", 75, 250, 100, 2),
        ("sup", CrateLockType.Supply, "sup_card", 40, 200, 75, 1),
        ("ser", CrateLockType.Service, "ser_card", 40, 200, 75, 1)
    };
    private static readonly ResourceId blank = StockItem.Item("blank_keycard");
    private Desequencer(WorkstationDefinition def, ItemBuilder b, IItemRegistry items, ItemCategoryDefinition cards, I18n.TextRef ready, I18n.TextRef working,
        I18n.TextRef modifiedCardName, I18n.TextRef cardProgress)
        : base(def,b.Factory,39,(item,i) => i switch
        {
            0 => item.TryGet<IItemPower>(out _), Chip => item.TryGet<IKeycardProgram>(out _),
            Input => item.Categories.Contains(cards), Output => item.Categories.Contains(cards) && !item.Definition.Id.Equals(blank),
            _ => Modules.ContainsIndex(i) && item.TryGet<IMachineModule>(out _)
        }, ready, working, true, Modules)
    {
        this.items = items;
        this.modifiedCardName = modifiedCardName;
        this.cardProgress = cardProgress;
        PreferredOutput = FarmPanel.Socket(Output);
        Locked = i => Active && i == Input;
    }
    protected override bool IsModuleSocket(int index) => index == Chip || base.IsModuleSocket(index);
    protected override int InputPriority(IGameItem item,int slot) => slot == Input ? 2 : slot == Output ? 1 : 0;
    private static int Cost(ModuleStats stats) => (int)Math.Clamp(10 - 10L * stats.Efficiency / 100, 1, int.MaxValue);
    public override int PowerDraw => Cost(ModuleStats.FromBay(Storage, Modules));
    public override bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy || At(Input) == null || At(Output) != null) return false;
        var id = product; int required = Required;
        if (!Active)
        {
            if (At(Chip)?.TryGet<IKeycardProgram>(out var chip) != true || chip.Work <= 0 || !items.TryGet(chip.Output,out _)) return false;
            id = chip.Output; required = chip.Work;
        }
        var stats = ModuleStats.FromBay(Storage, Modules);
        int speed = (int)Math.Clamp(33 + 33L * stats.Performance / 100,0,int.MaxValue);
        int cost = Cost(stats);
        if (speed == 0 || !Powered(cost)) return false;
        int next = (int)Math.Min(required,(long)Progress+speed);
        bool finish = next >= required;
        IGameItem result = null;
        Busy = true;
        try
        {
            if (finish) result = Factory.Create(id);
            if (!Draw(cost)) return false;
            product = id; Required = required; Progress = next;
            if (finish)
            {
                if (!Storage.TryPutSingle(result,Output)) throw new InvalidOperationException("Could not deliver keycard.");
                result = null;
                if (!Storage.TryExport(Input,out var consumed)) throw new InvalidOperationException("Lost working card.");
                Progress = Required = 0; consumed.Destroy();
            }
            else
            {
                var card = At(Input);
                card.CustomName = modifiedCardName.Value;
                card.CustomDescription = cardProgress.Format(Progress,Required);
            }
            ModuleAffixes.AfterRun(Storage,Modules);
            return true;
        }
        finally { result?.Destroy(); Busy = false; MarkDataChanged(); }
    }
    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["required"] = Required; data["progress"] = Progress;
        if (Active) data["product"] = product.FullId;
        return data;
    }
    public override void ReadData(JObject data,int version,IItemFactory operation)
    {
        int required = (int)data["required"], progress = (int)data["progress"];
        ResourceId id = required == 0 ? default : ResourceId.Parse((string)data["product"]);
        if (required < 0 || progress < 0 || progress > required || required > 0 && !items.TryGet(id,out _)) throw new ArgumentException("Invalid keycard job.");
        base.ReadData(data,version,operation); Required = required; Progress = progress; product = id;
        if (Active) At(Input)?.Components.NotifyInformationChanged();
    }
    internal static void Register(ItemWriter w)
    {
        var cards = w.Categories.Get(StockItem.Category("access_card"));
        var registry = w.Registration.Items;
        var id = StockItem.Item("desequencer");
        var text = w.Texts.ForSource(w.Source);
        var ready = text.Bind(id,"ready","Ready"); var working = text.Bind(id,"progress","Writing card · {0}/{1}");
        var modifiedName = text.Bind(id,"modifiedCardName","Modified access card");
        var cardProgress = text.Bind(id,"cardProgress","Writing · {0}/{1}");
        var workCard = new ShopSpriteReference("Items/items_misc","blank_card_wip");
        var idle = new ShopSpriteReference("Items/items_tool","desequencer");
        var lit = new ShopSpriteReference("Items/items_tool","desequencer_r");
        var def = new WorkstationDefinition(id,ShapeGrid.Rectangle(3,3),(b,d) =>
        {
            var job = new Desequencer(d,b,registry,cards,ready,working,modifiedName,cardProgress);
            job.Bind(b, new(FarmPanel.Socket(0),null,FarmPanel.Battery,FarmPanel.Power),new(Modules,"mech_desequencer_label_module"),
                Socket(Chip,"mech_desequencer_label_chip","Items/items_tool","sec_module"), Socket(Input,"mech_desequencer_label_input","Items/items_misc","blank_card"),
                Socket(Output,"mech_desequencer_label_output","Items/items_misc","sec_keycard"));
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => job.Powered(10) ? lit : idle));
        });
        Register(w,def,"Desequencer",350,"Items/items_tool","desequencer");
        Contraband.Mark(def,w.Categories.Get(StockItem.Category("contraband")),2);
        void Card(string code,string sprite,int price,int level, CrateLockType access = null)
        {
            var key = access == null ? null : new CrateKeycard(access);
            var card = StockItem.Define(w,code+"_keycard",code+" Keycard",price,"Items/items_misc",sprite,2,2,
                b =>
                {
                    if (key != null) b.Add<ICrateKeycard>(key);
                    b.Add<IStolenGoods>(new ItemProvenance());
                    b.TryGet<ShopSpriteReference>(out var original);
                    b.Add<IItemSpriteVariant>(new FarmArtwork(item =>
                        item.Components.InventoryHolder is SlotStorage { Holder: Desequencer machine } &&
                        machine.Active && machine.At(Input) == item ? workCard : original));
                },"access_card");
            if (level > 0) Contraband.Mark(card,w.Categories.Get(StockItem.Category("contraband")),level);
        }
        Card("blank","blank_card",15,0); Card("sci","sci_card",100,2,CrateLockType.Science);
        foreach (var (code,access,sprite,price,cost,work,restriction) in Programs)
        {
            Card(code,sprite,price,code == "cmd" ? 3 : code == "sec" ? 2 : 1, access);
            var program = new KeycardProgram(StockItem.Item(code+"_keycard"),work);
            var chip = StockItem.Define(w,"crypto_module_"+code,code+" Crypto Module",cost,"Items/items_tool",code+"_module",2,1,
                b => b.Add<IKeycardProgram>(program));
            Contraband.Mark(chip,w.Categories.Get(StockItem.Category("contraband")),restriction);
        }
    }
}
