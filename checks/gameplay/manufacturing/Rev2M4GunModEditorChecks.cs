using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Manufacturing.Editor;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using UnityEngine;
using Directory = System.IO.Directory;
using GunModLoadedMod = ProbablyOverhaul.Manufacturing.GunModLoadedMod;
using GunModPlacement = ProbablyOverhaul.Manufacturing.GunModPlacement;
using GunModPlacementCodec = ProbablyOverhaul.Manufacturing.GunModPlacementCodec;
using GunModPlacementSource = ProbablyOverhaul.Manufacturing.GunModPlacementSource;

internal static class Rev2M4GunModEditorChecks
{
    private sealed class SyntheticUncategorizedMod : ContentMod
    {
        public SyntheticUncategorizedMod() : base("extgun") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                var placements = w.Results.Get(BuiltInFlows.GunModPlacements);
                var body = new ShapeGrid(3, 1, new byte[] { 1, 1, 1 });
                w.Register(new ItemDefinition(new ResourceId("extgun", "item", "proto_carbine"), body,
                    b => b.Add<IItemSockets>(new EquipmentSockets(b.Factory, body, EquipmentSlotSpec.VanillaDefault, placements))));
                w.Register(new ItemDefinition(new ResourceId("extgun", "item", "proto_optic"), ShapeGrid.SingleCell,
                    b => b.Add<IEquipmentAttachment>(new StubAttachment(EquipmentSocketKind.Rail))));
            });
        }
    }

    private sealed class StubAttachment : ItemComponent, IEquipmentAttachment
    {
        public EquipmentSocketKind Socket { get; }
        public ResourceId? ExclusiveGroup => null;
        public StubAttachment(EquipmentSocketKind socket) => Socket = socket;
        public bool Fits(IGameItem equipment) => false;
        public int Percent(EquipmentRating stat) => 0;
        public int Flat(EquipmentRating stat) => 0;
    }

    private sealed class SyntheticEditorEnvironment : IGunModEnvironment
    {
        public string ModsRootPath { get; }
        private readonly GunModLoadedMod[] mods;
        internal int SnapshotReads { get; private set; }
        public IReadOnlyList<GunModLoadedMod> LoadedMods
        {
            get
            {
                SnapshotReads++;
                return mods;
            }
        }

        internal SyntheticEditorEnvironment(string modsRoot, params GunModLoadedMod[] mods)
        {
            ModsRootPath = modsRoot;
            this.mods = mods;
        }

        public string LoadVanillaJson() => null;
        public Sprite FindSprite(string atlas, string spriteMod, string sprite) => null;

        public bool TryDescribeSprite(ResourceId spriteId, out string atlas, out string spriteMod, out string sprite)
        {
            if (GunModPlacementCodec.TryParseSpriteResourceId(spriteId, out atlas, out spriteMod, out sprite))
                return true;
            if (NativeShopSprites.TryResolve(spriteId, out string resolvedAtlas, out string resolvedSprite))
            {
                atlas = string.Equals(resolvedAtlas, GunModPlacementCodec.DefaultAtlas, StringComparison.Ordinal) ? string.Empty : resolvedAtlas;
                spriteMod = string.Empty;
                sprite = resolvedSprite;
                return true;
            }
            atlas = string.Empty;
            spriteMod = string.Empty;
            sprite = string.Empty;
            return false;
        }

        public IReadOnlyList<(string Key, Sprite Sprite)> EnumerateSprites() => Array.Empty<(string, Sprite)>();
    }

    internal static void Run(Action<bool, string> check)
    {
        string order = GunModEditorState.OrderLine(new[]
        {
            ("front_b", 2),
            ("zero_first", 0),
            ("back_far", -3),
            ("back_near", -1),
            ("zero_second", 0)
        });
        check(order == "back_far(-3) < back_near(-1) < GUN < zero_first(0) < zero_second(0) < front_b(2)",
            "OrderLine stably sorts layers around GUN before layer 0");
        check(GunModEditorState.OrderLine(new[] { ("only_back", -1) }) == "only_back(-1) < GUN",
            "OrderLine appends GUN when all overlays sit behind layer 0");

        string[] keys = { "Items/items_mod:rds", "Items/items_mod:rds_mod", "Items/items_mod:rds_view", "bottle_view", "Items/items_mod2:bottle_view", "grip_mod", "laser" };
        check(GunModEditorState.GuessSprite("rds_item", keys) == "Items/items_mod:rds_view", "GuessSprite strips _item and prefers _view");
        check(GunModEditorState.GuessSprite("grip_item", keys) == "grip_mod", "GuessSprite falls back to _mod");
        check(GunModEditorState.GuessSprite("laser", keys) == "laser", "GuessSprite falls back to bare stem");
        check(GunModEditorState.GuessSprite("missing_part", keys) == null, "GuessSprite returns null when absent");

        // Sprite ResourceId reverse parsing helper.
        check(GunModPlacementCodec.TryParseSpriteResourceId(new ResourceId("ps", "sprite", "atlas/Items/items_mod2/scope_view"), out var pa, out var pm, out var ps)
              && pa == "Items/items_mod2" && pm == "" && ps == "scope_view",
            "TryParseSpriteResourceId extracts non-default atlas and sprite name");
        check(GunModPlacementCodec.TryParseSpriteResourceId(new ResourceId("ps", "sprite", "atlas/Items/items_mod/barrel_view"), out pa, out pm, out ps)
              && pa == "" && pm == "" && ps == "barrel_view",
            "TryParseSpriteResourceId normalizes default atlas to empty string");
        check(GunModPlacementCodec.TryParseSpriteResourceId(new ResourceId("ps", "sprite", "mod_sprite/mymod/sight_a"), out pa, out pm, out ps)
              && pa == "" && pm == "mymod" && ps == "sight_a",
            "TryParseSpriteResourceId extracts mod sprite owner and name");

        string tempRoot = Path.Combine(Path.GetTempPath(), "po_gun_mod_editor_" + Guid.NewGuid().ToString("N"));
        string localModA = Path.Combine(tempRoot, "local_pack_a");
        string localModB = Path.Combine(tempRoot, "local_pack_b");
        string workshopModDir = Path.Combine(tempRoot, "workshop_pack");
        Directory.CreateDirectory(localModA);
        Directory.CreateDirectory(localModB);
        Directory.CreateDirectory(workshopModDir);
        try
        {
            using var bus = new EventBus(e => throw e);
            var items = new ItemRegistry();
            var content = new ContentRegistration(items, bus);
            content.Load(new ContentMod[] { new BaseGameContent(), new SyntheticUncategorizedMod() });
            var artwork = content.Results.Get(EquipmentArtwork.Placements);
            var registry = content.Results.Get(BuiltInFlows.GunModPlacements);
            var env = new SyntheticEditorEnvironment(
                tempRoot,
                new GunModLoadedMod("local_pack_a", "Local Pack A", localModA, isLocal: true),
                new GunModLoadedMod("local_pack_b", "Local Pack B", localModB, isLocal: true),
                new GunModLoadedMod("workshop_pack", "Workshop Pack", workshopModDir, isLocal: false));
            registry.AttachEnvironment(env, loadModFolders: true);
            check(env.SnapshotReads == 1, "loading mod folders enumerates one environment snapshot");

            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            setup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice"));
            setup.TrySetSkipIntro(true, true);
            setup.SelectDifficulty(new ResourceId("ps", "difficulty", "normal"));
            using var run = GameRun.Create(setup.CreateRequest(), content);
            var runtime = new ItemRuntimeContext(bus);
            run.Mount(runtime);
            run.Shop.Mount(runtime);

            using var editor = new GunModEditorState(items, run.Shop.ItemFactory, artwork, registry);
            check(editor.Autosave, "Autosave defaults to true matching vanilla");
            editor.Discover();
            check(editor.Guns.Any(g => g.Id == "double_barrel_shotgun") && editor.Guns.Any(g => g.Id == "stinger_smg"),
                "Discover finds firearms including 101-rev2 guns");
            check(editor.Mods.Any(m => m.Id == "scope_variable") && editor.Mods.Any(m => m.Id == "double_barrel_stock"),
                "Discover finds gun mods including 101-rev2 attachments");
            check(editor.Guns.Any(g => g.Id == "extgun::item/proto_carbine") && editor.Mods.Any(m => m.Id == "extgun::item/proto_optic"),
                "Discover includes uncategorized modded equipment preserving full ResourceId source");
            using (var customBody = run.Shop.ItemFactory.Create(ResourceId.Parse("extgun::item/proto_carbine")))
            using (var customPart = run.Shop.ItemFactory.Create(ResourceId.Parse("extgun::item/proto_optic")))
            {
                registry.Register("extgun", new GunModPlacement { Gun = "extgun::item/proto_carbine",
                    Mod = "extgun::item/proto_optic", CellsX = -1, CellsY = 0, CellsW = 1, CellsH = 1 });
                check(customBody.Get<IItemSockets>().Sockets.Any(s => s.TryInstall(customPart)) &&
                      customBody.Get<IItemSockets>().Sockets.Any(s => ReferenceEquals(s.Installed, customPart)),
                    "real sockets use source-qualified placement keys for external items");
            }
            check(editor.TryResolveItemId("extgun::item/proto_carbine", out _), "TryResolveItemId resolves discovered non-vanilla full key");
            check(editor.Targets.Count == 2 && editor.ActiveTarget != null && editor.ActiveTarget.Id == "local_pack_a",
                "Discover exposes only writable local mods as save targets");

            // GuessSpriteForMod inspects item sprite name + atlas rather than bare modId.
            check(editor.GuessSpriteForMod("silencer_makeshift", keys) == "bottle_view",
                "GuessSpriteForMod maps silencer_makeshift via bottle_item sprite in default atlas");

            // Malformed ResourceId extra strings do not throw.
            editor.AddExtraId("custom_future_gun", isGun: true);
            editor.AddExtraId("custom_future_mod", isGun: false);
            editor.AddExtraId("foo::bar", isGun: true);
            check(!editor.TryResolveItemId("foo::bar", out _), "TryResolveItemId rejects malformed :: string without throwing");
            editor.SelectedGun = "foo::bar";
            editor.RebuildStageGun();
            check(editor.StageGun == null && !editor.FitMod("foo::bar"), "RebuildStageGun and FitMod ignore malformed :: IDs safely");

            // FilteredMods respects slot filter and case-insensitive substring query.
            var filtered = editor.FilteredMods(string.Empty, "SCOPE_VAR");
            check(filtered.Count == 1 && filtered[0].Id == "scope_variable", "FilteredMods matches mod id case-insensitively");

            // ProbeBaseline resolves atlas/sprite keys via TryDescribeSprite, sets Blocked, captures slot default LayerOrder, and restores Bypass.
            var rdsBase = editor.ProbeBaseline("handmade_pistol", "rds");
            check(!registry.Bypass, "ProbeBaseline restores registry Bypass flag after probing");
            check(rdsBase.FitsByCode && !rdsBase.CodePlacement.Blocked && rdsBase.Note == string.Empty,
                "ProbeBaseline detects handmade_pistol + rds fits by code with Blocked=false");
            check(rdsBase.CodePlacement.Atlas == "Items/items_mod2" && rdsBase.CodePlacement.Sprite == "rds_view" && rdsBase.CodePlacement.Layer == 10,
                $"ProbeBaseline stores canonical atlas/sprite/default rail layer (got atlas='{rdsBase.CodePlacement.Atlas}' sprite='{rdsBase.CodePlacement.Sprite}' layer={rdsBase.CodePlacement.Layer})");
            var blockedBase = editor.ProbeBaseline("extgun::item/proto_carbine", "extgun::item/proto_optic");
            check(!blockedBase.FitsByCode && blockedBase.CodePlacement.Blocked,
                "ProbeBaseline marks incompatible code pair as Blocked=true");

            // Code-only pair populates ShownRow and CollectStageData.
            editor.SelectedGun = "handmade_pistol";
            editor.SelectedMod = "silencer";
            var codeShown = editor.ShownRow();
            check(codeShown != null && codeShown.HasSprite && !string.IsNullOrEmpty(codeShown.Sprite),
                "ShownRow falls back to code baseline when no table row exists");
            editor.RebuildStageGun();
            var cells = new List<GunModStageCell>();
            var overlays = new List<GunModStageOverlay>();
            editor.CollectStageData(out var codeBody, cells, overlays);
            check(codeBody != null && overlays.Any(o => o.ModId == "silencer" && o.Sprite == null && o.Layer == 40),
                "CollectStageData includes code-only installed attachment with default barrel layer");

            // FitMod preserves existing same-socket attachment when installing an incompatible mod fails.
            editor.SelectedGun = "handmade_pistol";
            editor.SelectedMod = "rds";
            editor.RebuildStageGun();
            check(editor.Signature().Contains("rds", StringComparison.Ordinal), "RebuildStageGun installs compatible rds");
            check(!editor.FitMod("extgun::item/proto_optic", quiet: true) && editor.Signature().Contains("rds", StringComparison.Ordinal),
                "FitMod restores displaced same-socket attachment when incoming mod fails to install");

            // PairState distinguishes table entries vs code entries.
            editor.SelectedGun = "double_barrel_shotgun";
            editor.SelectedMod = "double_barrel_stock";
            int stockState = editor.PairState(editor.SelectedGun, editor.SelectedMod, out bool stockFromTable);
            check(stockFromTable && stockState == 2, "PairState marks vanilla double-barrel stock row as table draw");
            int customState = editor.PairState("custom_future_gun", "custom_future_mod", out bool customFromTable);
            check(!customFromTable && customState == 0, "PairState falls back to code state 0 when unmapped");

            // Copy-on-write editing leaves vanilla row untouched and dirties ActiveTarget.
            var vanillaBefore = registry.VanillaSource?.Find("double_barrel_shotgun", "double_barrel_stock");
            int origX = vanillaBefore?.X ?? 0;
            bool edited = editor.Edit(r => { r.X = origX + 7; r.Y = -3; r.Orientation = 1; r.Flip = true; r.Layer = 2; r.CellsW = 2; r.CellsH = 1; r.CellsX = -2; r.CellsY = 0; }, unscaledTime: 10f);
            check(edited && editor.ActiveTarget.Dirty && editor.TargetRow() != null, "Edit clones row into active target and marks dirty");
            check((registry.VanillaSource?.Find("double_barrel_shotgun", "double_barrel_stock")?.X ?? 0) == origX,
                "Edit does not mutate underlying vanilla placement row");
            check(editor.ShownRow().X == origX + 7 && editor.ShownRow().Layer == 2, "Edit immediately updates effective placement");

            // Shadowed ActiveTarget row stays visible in ShownRow and is flagged in PairLine.
            var targetA = editor.Targets[0].Source;
            var targetB = editor.Targets[1].Source;
            editor.ActiveTarget = targetB;
            editor.Edit(r => r.X = origX + 42, unscaledTime: 10.5f);
            editor.ActiveTarget = targetA;
            check(editor.ShownRow().X == origX + 7 && editor.PairLine().Contains("[shadowed by local_pack_b]", StringComparison.Ordinal),
                "ShownRow displays ActiveTarget row and PairLine reports shadowing source");

            // SaveIfDirty flushes every dirty local mod target, not only ActiveTarget.
            check(targetA.Dirty && targetB.Dirty, "both local mod targets are dirty before SaveIfDirty");
            check(editor.SaveIfDirty() && !targetA.Dirty && !targetB.Dirty && File.Exists(targetA.FilePath) && File.Exists(targetB.FilePath),
                "SaveIfDirty persists all dirty writable targets");
            editor.ActiveTarget = targetB;
            editor.RevertRow(unscaledTime: 11f);
            editor.SaveTarget();
            editor.ActiveTarget = targetA;

            // ReloadTarget restores saved values from disk.
            editor.Edit(r => r.X = origX + 99, unscaledTime: 12f);
            check(editor.ShownRow().X == origX + 99 && editor.ActiveTarget.Dirty, "subsequent Edit mutates target row before reload");
            string savedJson = File.ReadAllText(targetA.FilePath);
            File.WriteAllText(targetA.FilePath, "{");
            var editedRow = editor.TargetRow();
            check(!editor.ReloadTarget() && targetA.Dirty && ReferenceEquals(editor.TargetRow(), editedRow) &&
                  editor.ShownRow().X == origX + 99, "failed reload preserves the live edits");
            File.WriteAllText(targetA.FilePath, savedJson);
            check(editor.ReloadTarget() && !editor.ActiveTarget.Dirty && editor.ShownRow().X == origX + 7,
                "ReloadTarget restores saved values from disk");

            // Stage gun fit/unfit/strip/collect and ReleaseStageGun.
            editor.RebuildStageGun();
            editor.CollectStageData(out var bodyShape, cells, overlays);
            check(bodyShape != null && cells.Any(c => c.Kind == 0) && cells.Any(c => c.Kind == 2 && c.X == -2 && c.Y == 0),
                "CollectStageData emits gun body and selected mod footprint cells");
            check(overlays.Any(o => o.ModId == "double_barrel_stock" && o.Layer == 2 && o.Flip && o.Orientation == 1),
                "CollectStageData emits installed overlay matching edited row");
            editor.UnfitMod("double_barrel_stock");
            check(!editor.Signature().Contains("double_barrel_stock", StringComparison.Ordinal), "UnfitMod removes installed attachment");
            check(editor.FitMod("double_barrel_stock") && editor.Signature().Contains("double_barrel_stock", StringComparison.Ordinal),
                "FitMod reinstalls attachment onto staged gun");
            editor.StripGun();
            check(editor.Signature() == "double_barrel_shotgun", "StripGun clears all installed attachments");
            var releasedGun = editor.StageGun;
            editor.ReleaseStageGun();
            check(editor.StageGun == null && releasedGun.Lifecycle != ItemLifecycle.Alive, "ReleaseStageGun destroys staged gun immediately");
            check(editor.FitMod("double_barrel_stock", quiet: true) && editor.StageGun != null, "FitMod recreates bare stage gun when absent");

            // ClearSprite preserves non-sprite coords; ClearFootprint preserves CellsX/CellsY; Autosave waits 0.8s.
            editor.Autosave = true;
            editor.ClearSprite(unscaledTime: 20f);
            check(!editor.ShownRow().HasSprite && editor.ShownRow().X == origX + 7 && editor.PairState("double_barrel_shotgun", "double_barrel_stock", out _) == 1,
                "ClearSprite drops sprite name while preserving offset fields");
            editor.ClearFootprint(unscaledTime: 20.1f);
            check(!editor.ShownRow().HasFootprint && editor.ShownRow().CellsX == -2, "ClearFootprint zeroes dimensions while preserving origin");
            editor.SetFits(false, unscaledTime: 20.2f);
            check(editor.ShownRow().Blocked && editor.PairState("double_barrel_shotgun", "double_barrel_stock", out _) == 0,
                "SetFits(false) blocks pair in table");
            check(!editor.TickAutosave(20.9f) && editor.ActiveTarget.Dirty, "TickAutosave waits until 0.8s debounce elapses");
            check(editor.TickAutosave(21.1f) && !editor.ActiveTarget.Dirty, "TickAutosave saves once debounce elapses");

            // SetListedOnly credits the owning mod source instead of hardcoding vanilla.
            editor.SelectedGun = "custom_future_gun";
            editor.SelectedMod = "custom_future_mod";
            editor.SetListedOnly(true, unscaledTime: 22f);
            check(editor.IsListedOnly("custom_future_gun") && editor.PairLine().Contains("(local_pack_a)", StringComparison.Ordinal),
                "PairLine reports local mod source for listedOnly blocks");

            // CopyFromGun copies only SelectedMod placement fields (including code fallback) and clears Blocked.
            editor.SelectedGun = "custom_future_gun";
            editor.SelectedMod = "rds";
            check(editor.CopyFromGun("handmade_pistol", unscaledTime: 23f), "CopyFromGun copies code-baseline rds placement to selected gun");
            var copiedRds = registry.Find("custom_future_gun", "rds");
            check(copiedRds != null && !copiedRds.Blocked && copiedRds.Atlas == "Items/items_mod2" && copiedRds.Sprite == "rds_view",
                "CopyFromGun writes canonical sprite fields with Blocked=false");

            // CaptureFromCode and ParityReport field-level diff output.
            editor.SelectedGun = "handmade_pistol";
            editor.SelectedMod = "rds";
            check(editor.CaptureFromCode(unscaledTime: 24f) && editor.TargetRow().Sprite == "rds_view",
                "CaptureFromCode persists canonical baseline row for selected pair");
            editor.Edit(r => r.X = rdsBase.CodePlacement.X + 13, unscaledTime: 24.2f);
            string report = editor.ParityReport();
            check(report.StartsWith("[GunModEditor] Table against code:", StringComparison.Ordinal)
                  && report.Contains("handmade_pistol / rds:", StringComparison.Ordinal)
                  && report.Contains($"x {rdsBase.CodePlacement.X + 13}!={rdsBase.CodePlacement.X}", StringComparison.Ordinal)
                  && report.Contains("only the code places.", StringComparison.Ordinal),
                "ParityReport includes per-field diff details and summary counts");

            // CaptureAll scans all guns x mods and captures blocked and visual/footprint code pairs.
            editor.RevertRow(unscaledTime: 24.4f);
            int captured = editor.CaptureAll(unscaledTime: 24.5f);
            check(captured > 0 && !registry.Bypass && targetA.Placements.Any(p => p.Blocked),
                $"CaptureAll populates remaining baseline entries across all pairs (captured {captured})");

            // Autosave disables itself when saving fails against an un-saveable target path.
            var broken = new GunModPlacementSource { Id = "broken", FilePath = Path.Combine(workshopModDir, "GunMods", "placements.json"), Dirty = true };
            editor.ActiveTarget = broken;
            editor.Autosave = true;
            check(!editor.TickAutosave(100f) && !editor.Autosave, "TickAutosave disables Autosave when save fails");

            // Verify Dispose destroys staged gun cleanly.
            var stagedBeforeDispose = editor.StageGun;
            editor.Dispose();
            check(editor.StageGun == null && (stagedBeforeDispose == null || stagedBeforeDispose.Lifecycle != ItemLifecycle.Alive),
                "Dispose destroys live staged gun");

            // Verify /gunmodeditor console command wiring when callback is supplied or omitted.
            bool open = false;
            var commands = new ShopConsoleCommands(run.Shop, runtime, () => open = !open);
            check(commands.Execute("/help", null).Contains("/gunmodeditor", StringComparison.Ordinal), "/help lists /gunmodeditor");
            commands.Execute("/gunmodeditor", null);
            check(open, "/gunmodeditor opens editor via callback");
            commands.Execute("/gunmodeditor", null);
            check(!open, "/gunmodeditor closes editor via callback");
            bool threwUnavailable = false;
            try { new ShopConsoleCommands(run.Shop, runtime).Execute("/gunmodeditor", null); }
            catch (InvalidOperationException) { threwUnavailable = true; }
            check(threwUnavailable, "/gunmodeditor throws InvalidOperationException when host provides no toggle");
            run.Unmount();
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
