using System;
using System.Diagnostics;
using HarmonyLib;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

internal static class Program
{
    static int sink, external;
    static void Observe() => external++;
    static void Measure(string name, int count, Action<int> work)
    {
        long allocation = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++) work(i);
        double ms = (Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
        var bytes = GC.GetAllocatedBytesForCurrentThread()-allocation;
        Console.WriteLine(name+" n="+count+" ms="+ms.ToString("F2")+" bytes="+bytes);
    }
    static void Main()
    {
        using var events = new EventBus(e=>throw e);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[]{new BaseGameContent(liquidSprites:content.Assets)});
        var id = ResourceId.Parse("ps::item/bottled_water");
        var bottles = new IGameItem[64];
        for(int i=0;i<bottles.Length;i++) bottles[i]=content.ItemFactory.Create(id);
        using var targets = new VanillaItemTargets(content.Categories);
        var tooltip = new VanillaItemTooltip(targets);
        Measure("check-subscribers-at-publish",1,i=>{
            if (VanillaItemTooltip.HasSubscribers) throw new Exception("Unexpected old subscriber");
        });
        Measure("PO-only-tooltip-cold",1,i=>tooltip.Append(bottles[0],null));
        Measure("PO-only-tooltips-64",100000,i=>tooltip.Append(bottles[i%64],null));
        var bags = new IGameItem[64];
        for (int i = 0; i < bags.Length; i++) bags[i] = content.ItemFactory.Create(ResourceId.Parse("ps::item/backpack_small"));
        Action<RichTextBuilder,global::GameItem> inspect = (_, item) => { if (item.IsTag("BACKPACK_TAG")) external++; };
        ModHook.OnCreateTooltipLate += inspect;
        Measure("category-first-tooltip", 1, i => tooltip.Append(bags[0],null));
        Measure("category-other-first-tooltips", 63, i => tooltip.Append(bags[i+1],null));
        Measure("category-repeat-tooltip", 100000, i => tooltip.Append(bags[0],null));
        Measure("category-64-tooltips", 100000, i => tooltip.Append(bags[i%64],null));
        var pack = content.Categories.Get(ResourceId.Parse("ps::category/backpack"));
        Measure("category-change-and-tooltip", 2000, i => { bags[0].Categories.Set(pack,(i&1)!=0); tooltip.Append(bags[0],null); });
        if (external != 201064) throw new Exception("Category callback was missed");
        ModHook.OnCreateTooltipLate -= inspect;
        external = 0;
        foreach (var bag in bags) bag.Destroy();
        var getTag = AccessTools.Method(typeof(TagSystem), "GetTag", new[]{typeof(string)});
        if ((Harmony.GetPatchInfo(getTag)?.Owners.Count ?? 0) != 0) throw new Exception("Unused GetTag patched");
        var tags = new TagSystem();
        string key="CURRENT_PART_WATER";
        tags.GetTag(key).Enable().SetInt(10);
        var liquids = bottles[0].Get<ILiquidContainer>();
        var container = (LiquidContainer)liquids;
        var water = liquids.Contents.Catalog.Get(ResourceId.Parse("ps::chemical/water"));
        global::GameItem view=null;
        Measure("native-repeat",100000,i=>sink=tags.GetTag(key).GetInt());
        Measure("install",1,i=>targets.Install());
        Measure("ordinary-native-with-patch",100000,i=>sink=tags.GetTag(key).GetInt());
        Measure("first-bind",1,i=>targets.TryGet(bottles[0],out view));
        Measure("other-first-bindings",63,i=>targets.TryGet(bottles[i+1],out _));
        Measure("bound-live",100000,i=>sink=view.state.GetTag(key).GetInt());
        Measure("round-robin-64",100000,i=>{targets.TryGet(bottles[i%64],out var target);sink=target.state.GetTag(key).GetInt();});
        Measure("bound-readonly",100000,i=>sink=view.GetTagReadonly(key).GetInt());
        Measure("composition-commit-and-reads",2000,i=>{container.SetAmount(water,100+i);sink=view.state.GetTag(key).GetInt();});
        Measure("temperature-only",2000,i=>container.SetTemperature(20+i%2));
        var parallelPatch=new Harmony("po.diagnostic.liquid-other-listener");
        parallelPatch.Patch(AccessTools.Method(typeof(TagSystem),"GetTag",new[]{typeof(string)}),postfix:new HarmonyMethod(typeof(Program),nameof(Observe)));
        Measure("coexisting-postfix",100000,i=>sink=view.state.GetTag(key).GetInt());
        if(external!=100000 || sink!=2099)throw new Exception("coexistence");
        parallelPatch.UnpatchAll(parallelPatch.Id);
        bottles[1].Get<ILiquidContainer>().SetContents(new GameLiquid(container.Contents.Catalog,20));
        Action<global::GameItem,global::GameItem> move = (s,t) => {
            s.state.GetTag(key).valueInt--;
            t.state.GetTag(key).valueInt++;
        };
        Measure("two-container-edit",2000,i=>{
            if(!targets.TryEdit(bottles[i%2],bottles[1-i%2],move))throw new Exception("transfer refused");
        });
        long startAlloc = GC.GetAllocatedBytesForCurrentThread();
        var bytes = new byte[4096];
        Console.WriteLine("alloc calibration: "+(GC.GetAllocatedBytesForCurrentThread()-startAlloc));
        GC.KeepAlive(bytes);
        foreach(var bottle in bottles)bottle.Destroy();
    }
}
