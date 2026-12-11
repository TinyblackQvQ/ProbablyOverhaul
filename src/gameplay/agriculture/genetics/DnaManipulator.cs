using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public interface IPlantDnaManipulator : IMachineWorkProgress
{
    bool KeepDisk { get; }
    void SetKeepDisk(bool keep);
}
internal sealed class DnaManipulator : ProcessingWorkstation, IPlantDnaManipulator, IItemContextActions
{
    internal const int TraitDisk = 36, Seed = 37, CopyDisk = 38, Manual = 39;
    internal static readonly SlotGrid Eject = new(40,2,2);
    private bool applying;
    private static readonly ResourceId note = StockItem.Item("postit");
    private int chance;
    private readonly I18n.TextRef chanceText, keepText, ejectText, readyText;
    private IPlantGene selected;
    private readonly IReadOnlyDictionary<ResourceId,I18n.TextRef> geneNames;
    private readonly I18n.TextRef[] planText;
    private int previewVersion, previewTime;
    private Operation preview;
    private enum Message { Seed, Disk, Incompatible, MissingRefill, PrecisionMissing, BothFilters, NoPositive,
        NoNegative, NoTrait, Apply, Stack, Random, Precise, Refill, Work, Kept, Destroyed, NoProgress, ZeroRate, EjectHint, Applying, Extracting, CannotStart }
    private sealed class Operation
    {
        internal IGameItem Seed;
        internal IPlantDnaDisk Disk;
        internal IPlantGeneHost Genome;
        internal IPlantGene Gene, Precision;
        internal bool Apply { get; set; }
        internal bool Stable { get; set; }
        internal bool Positive { get; set; }
        internal bool Negative { get; set; }
        internal ModuleStats Stats;
        internal int Slot { get; set; }
        internal int Cost { get; set; }
        internal int Work { get; set; }
        internal int Chance { get; set; }
        internal int Speed { get; set; }
        internal Message Action { get; set; }
        internal Message? Blocked { get; set; }
        internal bool Eligible(IPlantGene g) => PlantEditing.Extractable(g) && (Precision != null ? Precision == g :
            !(Positive && Negative) && (!Positive || !PlantEditing.IsNegative(g)) && (!Negative || PlantEditing.IsNegative(g)));
    }
    private readonly IReadOnlyDictionary<ResourceId,IPlantGene> genes;
    public bool KeepDisk { get; private set; }
    public void SetKeepDisk(bool keep)
    {
        if (KeepDisk == keep) return;
        KeepDisk = keep; MarkDataChanged();
        Gameplay.ItemSound.Play(Owner, Gameplay.GameAudio.MechanicalClick);
    }
    public bool Cancel()
    {
        Owner.Runtime?.RequireMainThread();
        if (Busy || !Active) return false;
        Progress = Required = chance = 0;
        applying = false;
        selected = null;
        MarkDataChanged();
        Gameplay.ItemSound.Play(Owner, Gameplay.GameAudio.ModuleRemove);
        return true;
    }
    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        bool Owned() => player.HeldItems.Contains(item);
        actions.Add(new ItemContextAction(ItemActionText.Toggle, () => { if (Owned()) SetKeepDisk(!KeepDisk); },Owned));
        if (Owned())
            actions.Add(new ItemContextAction(ItemActionText.Cancel, () =>
            {
                if (!Owned() || !Active) return;
                if (player.Inventory?.Session is { } shop)
                    shop.Get<ShopConfirmations>().RequestConfirmation(ItemActionText.CancelConfirm, Cancel);
                else
                    Cancel();
            }, () => Owned() && Active));
    }
    private DnaManipulator(WorkstationDefinition def, ItemBuilder b, IReadOnlyDictionary<ResourceId,IPlantGene> genes,
        IReadOnlyDictionary<ResourceId,I18n.TextRef> names, I18n.TextRef[] planText,
        I18n.TextRef ready, I18n.TextRef chanceText,I18n.TextRef keepText,I18n.TextRef ejectText) : base(def,b.Factory,44,Accepts,null,null,true,Modules,Eject)
    {
        this.genes = genes; geneNames = names; this.planText = planText;
        this.chanceText = chanceText; this.keepText = keepText; this.ejectText = ejectText; readyText = ready;
        Locked = i => Active && (i == Seed || i == TraitDisk || i == CopyDisk || Modules.ContainsIndex(i) && Plan().Speed > 0);
        PreferredOutput = Eject;
    }
    private static bool Accepts(IGameItem item,int i) => i switch
    {
        0 => item.TryGet<IItemPower>(out _), TraitDisk => item.TryGet<IPlantDnaDisk>(out var disk) && disk.Gene != null,
        Seed => item.TryGet<IPlantGeneHost>(out _) && item.TryGet<IItemHydroponicSeed>(out var seed) && !seed.IsGrowing && item.Components.Contents == null,
        Manual => item.Definition.Id.Equals(note),
        CopyDisk => item.TryGet<IPlantDnaDisk>(out _), _ => Eject.ContainsIndex(i) ? item.TryGet<IPlantDnaDisk>(out _) :
            Modules.ContainsIndex(i) && (item.TryGet<IMachineModule>(out _) || item.TryGet<IPlantDnaModule>(out _))
    };
    public override bool IsSocketSlot(int slot) => !Eject.ContainsIndex(slot) && base.IsSocketSlot(slot);
    protected override int InputPriority(IGameItem item,int slot) => Eject.ContainsIndex(slot) ? 0 : 2;
    public override bool CanPutItem(IGameItem item,int i,int? rotation = null,string side = null)
    {
        if (!base.CanPutItem(item,i,rotation,side)) return false;
        if (i != Seed && i != TraitDisk && i != CopyDisk) return true;
        var target = i == Seed ? item : At(Seed);
        if (target == null) return true;
        var from = i == TraitDisk ? item : At(TraitDisk);
        var to = i == CopyDisk ? item : At(CopyDisk);
        if (from?.TryGet<IPlantDnaDisk>(out var input) == true && !PlantEditing.Compatible(target,input.Gene)) return false;
        return to?.TryGet<IPlantDnaDisk>(out var output) != true || output.Gene == null ||
            PlantEditing.Extractable(output.Gene) && target.Get<IPlantGeneHost>().Rank(output.Gene) != 0;
    }
    private Operation Plan()
    {
        int version = Owner.Components.InformationVersion;
        int now = Environment.TickCount;
        if (preview != null && version == previewVersion && unchecked((uint)(now - previewTime)) < 1000) return preview;
        preview = BuildPlan();
        previewVersion = version;
        previewTime = now;
        return preview;
    }

    private ModuleStats ModuleSettings(Operation plan = null)
    {
        ModuleStats stats = default;
        foreach (var p in Storage.Contents)
        {
            if (!Modules.ContainsIndex(p.OriginIndex)) continue;
            if (p.Item.TryGet<IMachineModule>(out var universal)) stats += universal.Contribution;
            if (!p.Item.TryGet<IPlantDnaModule>(out var module)) continue;
            if (universal == null) stats += module.Contribution;
            if (plan == null) continue;
            switch (module.Mode)
            {
                case PlantModuleMode.Stabilizer: plan.Stable = true; break;
                case PlantModuleMode.PositiveFilter: plan.Positive = true; break;
                case PlantModuleMode.NegativeFilter: plan.Negative = true; break;
                case PlantModuleMode.Precision: plan.Precision ??= module.SelectedGene; break;
            }
        }
        return stats;
    }
    private static int Cost(ModuleStats stats) => (int)Math.Clamp(12 - 12L * stats.Efficiency / 100, 1, int.MaxValue);
    public override int PowerDraw => Cost(ModuleSettings());

    private Operation BuildPlan()
    {
        var plan = new Operation { Seed = At(Seed), Apply = Active ? applying : At(TraitDisk) != null };
        if (plan.Seed == null) { plan.Blocked = Message.Seed; return plan; }
        plan.Genome = plan.Seed.Get<IPlantGeneHost>();
        plan.Slot = plan.Apply ? TraitDisk : CopyDisk;
        if (At(plan.Slot)?.TryGet(out plan.Disk) != true) { plan.Blocked = Message.Disk; return plan; }
        plan.Stats = ModuleSettings(plan);
        plan.Gene = Active ? selected : plan.Disk.Gene;
        plan.Speed = (int)Math.Max(0, (200L + plan.Stats.Performance) / 20);
        if (plan.Speed == 0) { plan.Blocked = Message.NoProgress; return plan; }
        plan.Cost = Cost(plan.Stats);
        long complexity = Math.Clamp((long)plan.Genome.Complexity + plan.Genome.Heat, 0, (int.MaxValue-20)/4);
        plan.Work = (int)(20 + 4*complexity);
        plan.Chance = (int)Math.Clamp(95 - 5*complexity + plan.Stats.Quality/2, 5, 100);
        if (Active) return plan;
        if (plan.Apply)
        {
            if (plan.Gene == null || !PlantEditing.Compatible(plan.Seed, plan.Gene)) plan.Blocked = Message.Incompatible;
            else plan.Action = plan.Genome.Rank(plan.Gene) > 0 ? Message.Stack : Message.Apply;
        }
        else if (plan.Gene != null)
        {
            plan.Action = Message.Refill;
            if (!PlantEditing.Extractable(plan.Gene) || plan.Genome.Rank(plan.Gene) == 0) plan.Blocked = Message.MissingRefill;
        }
        else
        {
            plan.Action = plan.Precision == null ? Message.Random : Message.Precise;
            foreach (var trait in plan.Genome.Traits) if (plan.Eligible(trait.Gene)) return plan;
            plan.Blocked = plan.Precision != null ? Message.PrecisionMissing : plan.Positive && plan.Negative ? Message.BothFilters :
                plan.Positive ? Message.NoPositive : plan.Negative ? Message.NoNegative : Message.NoTrait;
        }
        return plan;
    }

    public override bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy) return false;
        var plan = BuildPlan();
        if (plan.Blocked.HasValue || !Powered(plan.Cost)) return false;
        var seed = plan.Seed;
        var genome = plan.Genome;
        var disk = plan.Disk;
        var gene = plan.Gene;
        int slot = plan.Slot;
        bool apply = plan.Apply;
        Busy = true;
        try
        {
            if (!Draw(plan.Cost)) return false;
            if (!Active)
            {
                Required = plan.Work; chance = plan.Chance;
                selected = gene; applying = apply;
                Gameplay.ItemSound.Play(Owner, Gameplay.GameAudio.ModuleInsert);
            }
            Progress = (int)Math.Min((long)Progress + plan.Speed, Required);
            ModuleAffixes.AfterRun(Storage,Modules);
            if (Progress < Required) return true;
            bool success = GameplayRandom.Current.Next(100) < chance;
            if (!apply && gene == null)
            {
                int count = 0;
                foreach (var trait in genome.Traits) if (plan.Eligible(trait.Gene) && GameplayRandom.Current.Next(++count) == 0) gene = trait.Gene;
            }
            if (apply)
            {
                if (success && PlantEditing.Compatible(seed,gene))
                    genome.SetRank(gene,(int)Math.Min(PlantEditing.MaxRank(gene),(long)genome.Rank(gene) + disk.Rank));
                AddHeat(genome,gene);
                if (success) disk.SpendUse();
            }
            else
            {
                if (success && gene != null && genome.Rank(gene) > 0)
                {
                    int uses = 1;
                    foreach (var innate in genome.InitialTraits) if (innate.Gene == gene) { uses = genome.Rank(gene); break; }
                    if (!disk.TryWrite(gene, disk.Gene == null ? 1 : disk.Rank, uses)) throw new InvalidOperationException("Disk refused the selected trait.");
                    if (plan.Stable) genome.SetRank(gene,genome.Rank(gene)-1);
                }
                if (plan.Stable) AddHeat(genome,gene); else seed.Destroy();
            }
            Gameplay.ItemSound.Play(Owner, success ? Gameplay.GameAudio.Scan : Gameplay.GameAudio.ModuleRemove);
            Progress = Required = 0; selected = null;
            if (!KeepDisk && At(slot) is { } eject)
            {
                for (int y=0; y<Eject.Height; y++)
                    for (int x=0; x<Eject.Width; x++)
                        if (Storage.TryPutGrid(eject,Eject,x,y,eject.Shape.Rotation)) return true;
            }
            return true;
        }
        finally { Busy = false; MarkDataChanged(); }
    }
    protected override void OnDestroyed()
    {
        preview = null;
        base.OnDestroyed();
    }
    private static void AddHeat(IPlantGeneHost genome,IPlantGene gene) =>
        genome.SetHeat((int)Math.Min(int.MaxValue,(long)genome.Heat + 2 + Math.Abs((long)(gene?.Complexity ?? 0))));
    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry((KeepDisk ? keepText : ejectText).Value));
        output.Add(new ItemInfoEntry(planText[(int)Message.EjectHint].Value));
        if (Active)
        {
            output.Add(new ItemInfoEntry(applying && selected != null
                ? planText[(int)Message.Applying].Format(geneNames[selected.Id].Value) : planText[(int)Message.Extracting].Value));
            output.Add(new ItemInfoEntry($"{Progress}/{Required}", Progress, Math.Max(1, Required), null, Presentation.ItemHintStyle.Progress));
            output.Add(new ItemInfoEntry(chanceText.Format(chance)));
            if (Plan().Speed == 0) output.Add(new ItemInfoEntry(ZeroSpeed()));
        }
        else
        {
            var plan = Plan();
            if (plan.Blocked is Message.Seed or Message.Disk)
            {
                output.Add(new ItemInfoEntry(readyText.Value));
                return;
            }
            var gene = plan.Gene ?? plan.Precision;
            string name = gene == null ? "" : geneNames[gene.Id].Value;
            if (plan.Blocked is { } reason)
            {
                string detail = reason == Message.NoProgress ? ZeroSpeed() : planText[(int)reason].Format(name,plan.Seed?.DisplayName);
                output.Add(new ItemInfoEntry(planText[(int)Message.CannotStart].Format(detail)));
            }
            else
            {
                output.Add(new ItemInfoEntry(planText[(int)plan.Action].Format(name)));
                if (!plan.Apply) output.Add(new ItemInfoEntry(planText[(int)(plan.Stable ? Message.Kept : Message.Destroyed)].Value));
                output.Add(new ItemInfoEntry(chanceText.Format(plan.Chance)));
                output.Add(new ItemInfoEntry(planText[(int)Message.Work].Value + " " + plan.Work));
            }
        }
    }
    private string ZeroSpeed() => planText[(int)Message.NoProgress].Value + planText[(int)Message.ZeroRate].Value;
    public override JObject SaveData(IItemFactory factory)
    {
        var data = base.SaveData(factory);
        data["keep"] = KeepDisk; data["required"] = Required; data["progress"] = Progress;
        if (Active) { data["apply"] = applying; data["chance"] = chance; data["gene"] = selected?.Id.FullId; }
        return data;
    }
    public override void ReadData(JObject data,int version,IItemFactory factory)
    {
        int required = (int)data["required"], progress = (int)data["progress"];
        bool apply = required != 0 && (bool)data["apply"], keep = (bool)data["keep"];
        int odds = required == 0 ? 0 : (int)data["chance"];
        string id = (string)data["gene"]; IPlantGene gene = null;
        if (required < 0 || progress < 0 || progress > required || required != 0 && (odds < 5 || odds > 100) ||
            id != null && !genes.TryGetValue(ResourceId.Parse(id),out gene) || apply && gene == null) throw new ArgumentException("Invalid plant DNA job.");
        base.ReadData(data,version,factory); Required = required; Progress = progress; selected = gene; chance = odds; applying = apply; KeepDisk = keep;
    }
    internal static void Register(ItemWriter w,IReadOnlyDictionary<ResourceId,IPlantGene> genes)
    {
        var geneNames = PlantDnaDisk.Register(w,genes);
        foreach (var (suffix,mode) in new[] { ("stabilizer",PlantModuleMode.Stabilizer),("positive_filter",PlantModuleMode.PositiveFilter),
            ("negative_filter",PlantModuleMode.NegativeFilter),("precision",PlantModuleMode.Precision) })
        {
            var moduleDefinition = StockItem.Define(w,"dna_manipulator_module_"+suffix,"DNA "+suffix.Replace('_',' '),mode == PlantModuleMode.Precision ? 1000 : 500,
                "Items/items_module","long_module1",1,4,b =>
                {
                    var module = new PlantModule(mode,genes);
                    b.Add<IPlantDnaModule>(module);
                    if (mode == PlantModuleMode.Precision) b.Add<IItemTargetTool>(module);
                },"module");
            moduleDefinition.WithModuleEffect(w);
            if (mode == PlantModuleMode.Precision)
            {
                var baseName = w.Texts.ForSource(w.Source).Bind(moduleDefinition.Id, "name", moduleDefinition.DefaultName);
                moduleDefinition.NameSource = item => item.Get<IPlantDnaModule>().SelectedGene is { } gene && geneNames.TryGetValue(gene.Id, out var trait)
                    ? baseName.Value + " (" + trait.Value + ")" : baseName.Value;
            }
        }
        var id = StockItem.Item("plant_dna_manipulator");
        var texts = w.Texts.ForSource(w.Source);
        var table = new ResourceId("ps","localization","Mechanic");
        I18n.TextRef Label(string key, string english) => texts.Bind(table,key,english);
        var labels = new I18n.TextRef[(int)Message.CannotStart + 1];
        void Set(Message key, string field, string english) => labels[(int)key] = Label(field,english);
        Set(Message.EjectHint,"mech_dna_eject_hint","Toggle the machine to change this setting.");
        Set(Message.Applying,"mech_dna_status_applying","Applying {0}");
        Set(Message.Extracting,"mech_dna_status_extracting","Extracting a trait");
        Set(Message.CannotStart,"mech_dna_cannot_start","Cannot start: {0}");
        Set(Message.Incompatible,"mech_dna_block_no_effect_on_crop","{0} cannot be applied to {1}.");
        Set(Message.MissingRefill,"mech_dna_block_refill_missing","The seed has no {0} for this disk.");
        Set(Message.PrecisionMissing,"mech_dna_block_precision_missing","The seed lacks the selected trait {0}.");
        Set(Message.BothFilters,"mech_dna_block_both_filters","Remove one of the two extraction filters.");
        Set(Message.NoPositive,"mech_dna_block_no_positive_trait","No positive trait can be extracted.");
        Set(Message.NoNegative,"mech_dna_block_no_negative_trait","No negative trait can be extracted.");
        Set(Message.NoTrait,"mech_dna_block_no_trait","No extractable trait.");
        Set(Message.Apply,"mech_dna_next_apply","Apply {0}");
        Set(Message.Stack,"mech_dna_next_apply_stack","Increase the rank of {0}");
        Set(Message.Random,"mech_dna_next_extract_random","Extract a random trait");
        Set(Message.Precise,"mech_dna_next_extract_trait","Extract {0}");
        Set(Message.Refill,"mech_dna_next_extract_refill","Refill {0}");
        Set(Message.Work,"mech_machine_required_work","Required work");
        Set(Message.Kept,"mech_dna_target_kept","The seed survives extraction.");
        Set(Message.Destroyed,"mech_dna_target_destroyed","Extraction destroys the seed.");
        Set(Message.NoProgress,"mech_machinery_progress_speed","Progress speed: ");
        labels[(int)Message.ZeroRate] = texts.Bind(id,"zero_rate","0/Day");
        var ready = texts.Bind(id,"ready","Ready");
        var chance = texts.Bind(id,"chance","Success chance: {0}%");
        var keep = texts.Bind(id,"keep","Keep disk in socket"); var eject = texts.Bind(id,"eject","Eject disk after processing");
        var idle = new ShopSpriteReference("Items/items_hydroponic_plant","dna_manipulator");
        var running = new ShopSpriteReference("Items/items_hydroponic_plant","dna_manipulator_working");
        var def = new WorkstationDefinition(id,ShapeGrid.Rectangle(3,3),(b,d) =>
        {
            var job = new DnaManipulator(d,b,genes,geneNames,labels,ready,chance,keep,eject);
            job.Bind(b,new(FarmPanel.Socket(0),null,FarmPanel.Battery,FarmPanel.Power),new(Modules,"mech_hydroponic_label_module"),
                Socket(TraitDisk,"mech_dna_label_trait_disk"),Socket(Seed,"mech_dna_label_target"),
                Socket(CopyDisk,"mech_dna_label_blank_disk"),new(FarmPanel.Socket(Manual),"mech_hydroponic_label_note",FarmPanel.Note,FarmPanel.NoteIcon),new(Eject,"mech_dna_label_output"));
            b.Add<IPlantDnaManipulator>(job); b.Add<IItemContextActions>(job);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => job.Active && job.Powered(1) ? running : idle));
        });
        Register(w,def,"Plant DNA Manipulator",1000,"Items/items_hydroponic_plant","dna_manipulator");
    }
}
