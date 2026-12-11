using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

public interface IKeycardProgram : IItemComponent
{
    ResourceId Output { get; }
    int Work { get; }
}

/// <summary>A chip whose registered program owns its production callbacks.</summary>
public interface IDefinedKeycardProgram : IKeycardProgram
{
    KeycardProgramDefinition Definition { get; }
}

public readonly struct KeycardProcessContext
{
    public Desequencer Machine { get; }
    public IItemFactory Factory { get; }
    public IGameItem SourceCard { get; }
    public ResourceId TargetKeycardId { get; }

    public KeycardProcessContext(Desequencer machine, IItemFactory factory, IGameItem sourceCard, ResourceId targetKeycardId)
    {
        Machine = machine;
        Factory = factory;
        SourceCard = sourceCard;
        TargetKeycardId = targetKeycardId;
    }
}

public readonly struct KeycardProducedContext
{
    public Desequencer Machine { get; }
    public IGameItem ProducedCard { get; }
    public IGameItem SourceCard { get; }
    public ModuleStats ModuleStats { get; }

    public KeycardProducedContext(Desequencer machine, IGameItem producedCard, IGameItem sourceCard, ModuleStats moduleStats)
    {
        Machine = machine;
        ProducedCard = producedCard;
        SourceCard = sourceCard;
        ModuleStats = moduleStats;
    }
}

public sealed class KeycardProgramDefinition : FunctionDefinition
{
    public string Code { get; }
    private CrateLockType access;
    public CrateLockType Access { get => access; set { RequireEditable(); access = value; } }
    private string cardSprite;
    public string CardSprite { get => cardSprite; set { RequireEditable(); cardSprite = value; } }
    private string chipSprite;
    public string ChipSprite { get => chipSprite; set { RequireEditable(); chipSprite = value; } }
    private int cardPrice;
    public int CardPrice { get => cardPrice; set { RequireEditable(); cardPrice = value; } }
    private int chipPrice;
    public int ChipPrice { get => chipPrice; set { RequireEditable(); chipPrice = value; } }
    private int work;
    public int Work { get => work; set { RequireEditable(); work = value; } }
    private int cardRestriction;
    public int CardRestriction { get => cardRestriction; set { RequireEditable(); cardRestriction = value; } }
    private int chipRestriction;
    public int ChipRestriction { get => chipRestriction; set { RequireEditable(); chipRestriction = value; } }
    private ResourceId targetKeycardId;
    public ResourceId TargetKeycardId { get => targetKeycardId; set { RequireEditable(); targetKeycardId = value; } }
    private ResourceId chipItemId;
    public ResourceId ChipItemId { get => chipItemId; set { RequireEditable(); chipItemId = value; } }
    private string cardName;
    public string CardName { get => cardName; set { RequireEditable(); cardName = value; } }
    private string chipName;
    public string ChipName { get => chipName; set { RequireEditable(); chipName = value; } }
    private bool registerCardItem = true;
    public bool RegisterCardItem { get => registerCardItem; set { RequireEditable(); registerCardItem = value; } }
    private bool registerChipItem = true;
    public bool RegisterChipItem { get => registerChipItem; set { RequireEditable(); registerChipItem = value; } }
    public HandlerSlot<Func<KeycardProcessContext, IGameItem>> CreateKeycardHandler { get; }
    public HandlerSlot<Action<KeycardProducedContext>> OnProducedHandler { get; }

    public KeycardProgramDefinition(ResourceId id, string code, CrateLockType access, string cardSprite,
        int cardPrice, int chipPrice, int work, int chipRestriction, int cardRestriction = 1)
        : base(id)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Access = access;
        CardSprite = cardSprite;
        ChipSprite = code + "_module";
        CardPrice = cardPrice;
        ChipPrice = chipPrice;
        Work = work;
        ChipRestriction = chipRestriction;
        CardRestriction = cardRestriction;
        TargetKeycardId = new ResourceId(id.Source, "item", code + "_keycard");
        ChipItemId = new ResourceId(id.Source, "item", "crypto_module_" + code);
        CardName = code + " Keycard";
        ChipName = code + " Crypto Module";
        CreateKeycardHandler = DefineFunction<Func<KeycardProcessContext, IGameItem>>(
            static ctx => ctx.Factory.Create(ctx.TargetKeycardId), "keycard_program/create");
        OnProducedHandler = DefineFunction<Action<KeycardProducedContext>>(
            static _ => { }, "keycard_program/produced");
    }
}

public sealed class KeycardProgram : IDefinedKeycardProgram, ISharableComponent
{
    public ResourceId Output => Definition?.TargetKeycardId ?? output;
    public int Work => Definition?.Work ?? work;
    public KeycardProgramDefinition Definition { get; }
    private readonly ResourceId output;
    private readonly int work;

    public KeycardProgram(ResourceId output, int work)
    {
        this.output = output;
        this.work = work;
    }

    public KeycardProgram(KeycardProgramDefinition definition)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
    }
}

public readonly struct DesequencerProcessContext
{
    public Desequencer Machine { get; }
    public ItemProcessTrigger Trigger { get; }

    public DesequencerProcessContext(Desequencer machine, ItemProcessTrigger trigger)
    {
        Machine = machine;
        Trigger = trigger;
    }
}

public class DesequencerDefinition : WorkstationDefinition
{
    public HandlerSlot<Func<ModuleStats, int>> PowerCostHandler { get; }
    public HandlerSlot<Func<ModuleStats, int>> SpeedHandler { get; }
    public HandlerSlot<Func<DesequencerProcessContext, bool>> ProcessHandler { get; }

    public DesequencerDefinition(ResourceId id, ShapeGrid body, Action<ItemBuilder, WorkstationDefinition> assemble)
        : base(id, body, assemble)
    {
        PowerCostHandler = CreateHandler<Func<ModuleStats, int>>(
            "desequencer/power_cost", static stats => (int)Math.Clamp(10 - 10L * stats.Efficiency / 100, 1, int.MaxValue));
        SpeedHandler = CreateHandler<Func<ModuleStats, int>>(
            "desequencer/speed", static stats => (int)Math.Clamp(33 + 33L * stats.Performance / 100, 0, int.MaxValue));
        ProcessHandler = CreateHandler<Func<DesequencerProcessContext, bool>>(
            "desequencer/process", static ctx => ctx.Machine.RunDefaultProcess());
    }
}

public class Desequencer : ProcessingWorkstation
{
    public const int Chip = 36, Input = 37, Output = 38;
    private ResourceId product;
    private KeycardProgramDefinition runningProgram;
    private readonly IItemRegistry items;
    private readonly IReadOnlyDictionary<ResourceId, KeycardProgramDefinition> programsByOutput;
    private readonly I18n.TextRef modifiedCardName, cardProgress;
    private static readonly ResourceId blank = StockItem.Item("blank_keycard");

    protected Desequencer(WorkstationDefinition def, ItemBuilder b, IItemRegistry items, ItemCategoryDefinition cards, I18n.TextRef ready, I18n.TextRef working,
        I18n.TextRef modifiedCardName, I18n.TextRef cardProgress, IReadOnlyDictionary<ResourceId, KeycardProgramDefinition> programsByOutput = null)
        : base(def,b.Factory,39,(item,i) => i switch
        {
            0 => item.TryGet<IItemPower>(out _), Chip => item.TryGet<IKeycardProgram>(out _),
            Input => item.Categories.Contains(cards) || item.TryGet<IMultiLockKeycard>(out _),
            Output => (item.Categories.Contains(cards) && !item.Definition.Id.Equals(blank)) || item.TryGet<IMultiLockKeycard>(out _),
            _ => Modules.ContainsIndex(i) && item.TryGet<IMachineModule>(out _)
        }, ready, working, true, Modules)
    {
        this.items = items;
        this.programsByOutput = programsByOutput;
        this.modifiedCardName = modifiedCardName;
        this.cardProgress = cardProgress;
        PreferredOutput = FarmPanel.Socket(Output);
        Locked = i => Active && i == Input;
    }

    public bool IsActive => Active;
    public IGameItem InputItem => At(Input);
    protected override bool IsModuleSocket(int index) => index == Chip || base.IsModuleSocket(index);
    protected override int InputPriority(IGameItem item,int slot) => slot == Input ? 2 : slot == Output ? 1 : 0;
    private int ComputeCost(ModuleStats stats) => Definition is DesequencerDefinition def
        ? def.PowerCostHandler.Value(stats)
        : (int)Math.Clamp(10 - 10L * stats.Efficiency / 100, 1, int.MaxValue);
    private int ComputeSpeed(ModuleStats stats) => Definition is DesequencerDefinition def
        ? def.SpeedHandler.Value(stats)
        : (int)Math.Clamp(33 + 33L * stats.Performance / 100, 0, int.MaxValue);
    public override int PowerDraw => ComputeCost(ModuleStats.FromBay(Storage, Modules));

    public override bool ProcessOnce(ItemProcessTrigger trigger) => Definition is DesequencerDefinition def
        ? def.ProcessHandler.Value(new DesequencerProcessContext(this, trigger))
        : RunDefaultProcess();

    public bool RunDefaultProcess()
    {
        if (Busy || At(Input) == null || At(Output) != null) return false;
        var id = product; int required = Required;
        if (!Active)
        {
            if (At(Chip)?.TryGet<IKeycardProgram>(out var chip) != true || chip.Work <= 0 || !items.TryGet(chip.Output, out _)) return false;
            if (At(Input).TryGet<IMultiLockKeycard>(out var pendingMulti) && !pendingMulti.CanWriteOutput(chip.Output)) return false;
            id = chip.Output; required = chip.Work;
        }
        var activeProgram = Active ? runningProgram : ProgramForChip(id);
        var stats = ModuleStats.FromBay(Storage, Modules);
        int speed = ComputeSpeed(stats);
        int cost = ComputeCost(stats);
        if (speed == 0 || !Powered(cost)) return false;
        int next = (int)Math.Min(required, (long)Progress + speed);
        bool finish = next >= required;
        IGameItem result = null;
        Busy = true;
        try
        {
            var sourceCard = At(Input);
            bool isMulti = sourceCard.TryGet<IMultiLockKeycard>(out var multi);
            if (finish && !isMulti)
            {
                result = activeProgram != null
                    ? activeProgram.CreateKeycardHandler.Value(new KeycardProcessContext(this, Factory, sourceCard, id))
                    : Factory.Create(id);
            }
            if (!Draw(cost)) return false;
            product = id; runningProgram = activeProgram; Required = required; Progress = next;
            if (finish)
            {
                if (isMulti)
                {
                    if (multi.CanWriteOutput(id))
                    {
                        bool movedToOutput = false;
                        if (!multi.StaysInInput)
                        {
                            if (!Storage.TryExport(Input, out var moved)) throw new InvalidOperationException("Lost working card.");
                            if (!Storage.TryPutSingle(moved, Output))
                            {
                                Storage.TryPutSingle(moved, Input);
                                throw new InvalidOperationException("Could not deliver keycard.");
                            }
                            movedToOutput = true;
                        }
                        if (!multi.TryRecordWrittenOutput(id))
                        {
                            if (movedToOutput && Storage.TryExport(Output, out var rollback))
                                Storage.TryPutSingle(rollback, Input);
                            result = activeProgram != null
                                ? activeProgram.CreateKeycardHandler.Value(new KeycardProcessContext(this, Factory, sourceCard, id))
                                : Factory.Create(id);
                            activeProgram?.OnProducedHandler.Value(new KeycardProducedContext(this, result, sourceCard, stats));
                            if (!Storage.TryPutSingle(result, Output)) throw new InvalidOperationException("Could not deliver keycard.");
                            result = null;
                        }
                        sourceCard.CustomDescription = null;
                        Progress = Required = 0; runningProgram = null;
                    }
                    else
                    {
                        result = activeProgram != null
                            ? activeProgram.CreateKeycardHandler.Value(new KeycardProcessContext(this, Factory, sourceCard, id))
                            : Factory.Create(id);
                        activeProgram?.OnProducedHandler.Value(new KeycardProducedContext(this, result, sourceCard, stats));
                        if (!Storage.TryPutSingle(result, Output)) throw new InvalidOperationException("Could not deliver keycard.");
                        result = null;
                        sourceCard.CustomDescription = null;
                        Progress = Required = 0; runningProgram = null;
                    }
                }
                else
                {
                    activeProgram?.OnProducedHandler.Value(new KeycardProducedContext(this, result, sourceCard, stats));
                    if (!Storage.TryPutSingle(result, Output)) throw new InvalidOperationException("Could not deliver keycard.");
                    result = null;
                    if (!Storage.TryExport(Input, out var consumed)) throw new InvalidOperationException("Lost working card.");
                    Progress = Required = 0; runningProgram = null; consumed.Destroy();
                }
            }
            else
            {
                if (!isMulti) sourceCard.CustomName = modifiedCardName.Value;
                sourceCard.CustomDescription = cardProgress.Format(Progress, Required);
            }
            ModuleAffixes.AfterRun(Storage, Modules);
            return true;
        }
        finally { result?.Destroy(); Busy = false; MarkDataChanged(); }
    }

    private KeycardProgramDefinition ProgramForChip(ResourceId output)
    {
        if (At(Chip)?.TryGet<IKeycardProgram>(out var chip) == true && chip is IDefinedKeycardProgram { Definition: { } program }
            && program.TargetKeycardId.Equals(output)) return program;
        return programsByOutput?.TryGetValue(output, out var fallback) == true ? fallback : null;
    }

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["required"] = Required; data["progress"] = Progress;
        if (Active)
        {
            data["product"] = product.FullId;
            if (runningProgram != null)
            {
                var content = Owner?.Components.Content;
                if (content?.Contains(BuiltInFlows.KeycardPrograms) == true &&
                    content.Get(BuiltInFlows.KeycardPrograms).TryGet(runningProgram.Id, out var registered) &&
                    ReferenceEquals(registered, runningProgram)) data["program"] = runningProgram.Id.FullId;
                else if (At(Chip)?.TryGet<IKeycardProgram>(out var chip) != true ||
                    chip is not IDefinedKeycardProgram init || !ReferenceEquals(init.Definition, runningProgram))
                    throw new InvalidOperationException("Register the running program in KeycardPrograms before removing its chip: " + runningProgram.Id);
            }
        }
        return data;
    }
    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        int required = (int)data["required"], progress = (int)data["progress"];
        ResourceId id = required == 0 ? default : ResourceId.Parse((string)data["product"]);
        if (required < 0 || progress < 0 || progress > required || required > 0 && !items.TryGet(id, out _)) throw new ArgumentException("Invalid keycard job.");
        KeycardProgramDefinition saved = null;
        if (required > 0 && data["program"] != null)
        {
            var key = ResourceId.Parse((string)data["program"]);
            var content = Owner.Components.Content;
            if (content?.Contains(BuiltInFlows.KeycardPrograms) != true || !content.Get(BuiltInFlows.KeycardPrograms).TryGet(key, out saved)
                || !saved.TargetKeycardId.Equals(id)) throw new ArgumentException("Unknown keycard program: " + key);
        }
        base.ReadData(data, version, operation); Required = required; Progress = progress; product = id;
        runningProgram = required > 0 ? saved ?? ProgramForChip(id) : null;
        if (Active) At(Input)?.Components.NotifyInformationChanged();
    }

    private sealed class KeycardAbsorbTarget : ItemComponent, IItemDropTarget
    {
        public ItemDropHandlers OnDropItem { get; }
        public KeycardAbsorbTarget() => OnDropItem = new ItemDropHandlers(this, Accept, CanAccept);
        private bool CanAccept(IGameItem dropped) =>
            Owner != null && dropped != null && dropped.TryGet<IMultiLockKeycard>(out var multi) && multi.CanAbsorb(Owner);
        private bool Accept(IGameItem dropped) =>
            Owner != null && dropped != null && dropped.TryGet<IMultiLockKeycard>(out var multi) && multi.TryAbsorb(Owner);
    }

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.KeycardPrograms, RegisterVanillaPrograms);
        plan.OnRegister(BuiltInFlows.Items, Register);
    }

    private static void RegisterVanillaPrograms(DefinitionWriter<KeycardProgramDefinition> writer)
    {
        void Add(string code, CrateLockType access, string sprite, int price, int cost, int work, int chipRestriction, int cardRestriction) =>
            writer.Register(new KeycardProgramDefinition(
                new ResourceId(writer.Source, "keycard_program", code),
                code, access, sprite, price, cost, work, chipRestriction, cardRestriction));

        Add("cmd", CrateLockType.Command, "command_keycard", 125, 350, 150, 4, 3);
        Add("sec", CrateLockType.Security, "sec_keycard", 100, 300, 125, 3, 2);
        Add("med", CrateLockType.Medical, "med_card", 75, 250, 100, 2, 1);
        Add("eng", CrateLockType.Engineering, "eng_card", 75, 250, 100, 2, 1);
        Add("sup", CrateLockType.Supply, "sup_card", 40, 200, 75, 1, 1);
        Add("ser", CrateLockType.Service, "ser_card", 40, 200, 75, 1, 1);
    }

    internal static void Register(ItemWriter w)
    {
        var cards = w.Categories.Get(StockItem.Category("access_card"));
        var contraband = w.Categories.Get(StockItem.Category("contraband"));
        var registry = w.Registration.Items;
        var id = StockItem.Item("desequencer");
        var text = w.Texts.ForSource(w.Source);
        var ready = text.Bind(id, "ready", "Ready");
        var working = text.Bind(id, "progress", "Writing card · {0}/{1}");
        var modifiedName = text.Bind(id, "modifiedCardName", "Modified access card");
        var cardProgress = text.Bind(id, "cardProgress", "Writing · {0}/{1}");
        var workCard = new ShopSpriteReference("Items/items_misc", "blank_card_wip");
        var idle = new ShopSpriteReference("Items/items_tool", "desequencer");
        var lit = new ShopSpriteReference("Items/items_tool", "desequencer_r");
        var programs = w.Results.Get(BuiltInFlows.KeycardPrograms);
        var byOutput = new Dictionary<ResourceId, KeycardProgramDefinition>();
        foreach (var programDef in programs) byOutput[programDef.TargetKeycardId] = programDef;

        var def = new DesequencerDefinition(id, ShapeGrid.Rectangle(3, 3), (b, d) =>
        {
            var job = new Desequencer(d, b, registry, cards, ready, working, modifiedName, cardProgress, byOutput);
            job.Bind(b, new(FarmPanel.Socket(0), null, FarmPanel.Battery, FarmPanel.Power), new(Modules, "mech_desequencer_label_module"),
                Socket(Chip, "mech_desequencer_label_chip", "Items/items_tool", "sec_module"), Socket(Input, "mech_desequencer_label_input", "Items/items_misc", "blank_card"),
                Socket(Output, "mech_desequencer_label_output", "Items/items_misc", "sec_keycard"));
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => job.Powered(10) ? lit : idle));
        });
        Register(w, def, "Desequencer", 350, "Items/items_tool", "desequencer");
        Contraband.Mark(def, contraband, 2);

        void DefineCard(ResourceId cardId, string name, string sprite, int price, int level, CrateLockType access = null)
        {
            var key = access == null ? null : new CrateKeycard(access);
            var card = new ItemDefinition(cardId, ShapeGrid.Rectangle(2, 2), b =>
            {
                if (key != null)
                {
                    b.Add<ICrateKeycard>(key);
                    b.Add<IItemDropTarget>(new KeycardAbsorbTarget());
                }
                b.Add<IStolenGoods>(new ItemProvenance());
                var spriteRef = new ShopSpriteReference("Items/items_misc", sprite);
                b.Add<ShopSpriteReference>(spriteRef);
                b.Add<IItemSpriteVariant>(new FarmArtwork(item =>
                    item.Components.InventoryHolder is SlotStorage { Holder: Desequencer machine } &&
                    machine.Active && machine.At(Input) == item ? workCard : spriteRef));
            }) { DefaultName = name, DefaultUnitValue = price };
            card.AddCategory(cards);
            if (level > 0) Contraband.Mark(card, contraband, level);
            w.Register(card);
        }

        DefineCard(StockItem.Item("blank_keycard"), "blank Keycard", "blank_card", 15, 0);
        DefineCard(StockItem.Item("sci_keycard"), "sci Keycard", "sci_card", 100, 2, CrateLockType.Science);

        foreach (var programDef in programs)
        {
            if (programDef.RegisterCardItem && !w.Items.TryGet(programDef.TargetKeycardId, out _))
                DefineCard(programDef.TargetKeycardId, programDef.CardName, programDef.CardSprite, programDef.CardPrice, programDef.CardRestriction, programDef.Access);
            if (programDef.RegisterChipItem && !w.Items.TryGet(programDef.ChipItemId, out _))
            {
                var program = new KeycardProgram(programDef);
                var chip = new ItemDefinition(programDef.ChipItemId, ShapeGrid.Rectangle(2, 1), b =>
                {
                    b.Add<ShopSpriteReference>(new ShopSpriteReference("Items/items_tool", programDef.ChipSprite));
                    b.Add<IKeycardProgram>(program);
                }) { DefaultName = programDef.ChipName, DefaultUnitValue = programDef.ChipPrice };
                if (programDef.ChipRestriction > 0) Contraband.Mark(chip, contraband, programDef.ChipRestriction);
                w.Register(chip);
            }
        }
    }
}
