# 枪械插槽与外观定位

枪械的可装卸配件体系（位于 `ProbablyOverhaul.Manufacturing`）拆为两层核心注册流：**插槽布局 `EquipmentSockets.Layouts`**（`ps::flow/equipment_socket_layouts`）与**贴图偏移 `EquipmentArtwork.Placements`**（`ps::flow/equipment_artwork_placements`）。`101-rev4` 另增分层配置表 `BuiltInFlows.GunModPlacements`（见 [配件打印与装配编辑器](/guide/manufacturing/printing/gun-mods)）。

## 默认 8 槽位布局（`EquipmentSlotSpec.VanillaDefault`）

| 索引 | `SocketType` | `ShiftBody` | `LayerOrder` | `AllowDuplicateDefinition` |
| :---: | :--- | :---: | :---: | :---: |
| `0` | `ps::equipment_socket/stock` | `true` | `-10` | `false` |
| `1` | `ps::equipment_socket/rail` | `false` | `10` | `false` |
| `2` | `ps::equipment_socket/magazine` | `false` | `20` | `false` |
| `3` | `ps::equipment_socket/underbarrel` | `false` | `30` | `false` |
| `4` | `ps::equipment_socket/barrel` | `false` | `40` | `false` |
| `5..7` | `ps::equipment_socket/special` | `false` | `50` | `false` |

自定义槽位可通过 `EquipmentSlotSpec` 指定自定义 `ResourceId` 槽位类型（`Kind == "equipment_socket"`），并用 `WithSocketTypes`、`WithCategories`、`WithItems`、`WithAnchor(x, y)` 细化准入与锚点。

## 注册插槽布局与贴图偏移

<<< @/../examples/ManufacturingGuide/RegisterGunLayout.cs

## 属性评分与翻新公式

- **品级（`EquipmentGrade`）**：`Poor`（`-25%`）、`Fair`（`-12%`）、`Good`（`0%`）、`Excellent`（`+12%`）、`New`（`+25%`）。
- **六项属性（`EquipmentRating`）**：`Firepower`、`Style`、`Reliability`、`Recoil`、`Ergonomics`、`Accuracy`。
  1. `printed = ratings[stat] * (100 + qualityBonus) / 100`（整数截断）。
  2. `final = Truncate(printed * (100 + ((int)Grade - 2) * 15 + sumPercent) / 100) + sumFlat`。
- **近战打印品级（`MeleeEquipment.FinishPrint`）**：`score = quality + rng.Next(20, 31)`，`<25` 为 `Poor`、`<60` 为 `Fair`、`<90` 为 `Good`，其余为 `Excellent`。
- **零件翻新（`EquipmentRepair`）**：当 `Grade < Excellent` 时投入 `IAssemblyPart` 尝试提升；`BaseRefurbishChance = min(100, accumulated + chancePerPart)`。`101-rev4` 将类改为非 `sealed`，暴露可修正属性 `ChancePerPart`，并在掷骰时叠加场景内玩家所持最高 `IFirearmRefurbishBonus`（失败时仅累计 `BaseRefurbishChance`，工具加成不存入累计值）。

## 占格扩张与贴图查找优先级

- 占格按两轮投影：先计算非 `ShiftBody` 槽位，再计算 `ShiftBody` 槽位。常用辅助见 `EquipmentFootprints`（`Barrel`、`Magazine`、`CompactMagazine`、`Underbarrel`、`Foregrip`、`RearStock`、`Create`）。`101-rev4` 中若 `(gun, mod)` 命中 `GunModPlacement` 行且定义了 `CellsW > 0 && CellsH > 0`，则改用表内占格。
- 1 格等于 **`16` 精灵像素**。配件覆盖图层查找顺序：
  1. `GunModPlacementRegistry.Find(gunKey, modKey)`（`101-rev4`；命中但无精灵时直接隐藏，不再回退）
  2. `EquipmentArtworkCatalog.TryGetPlacement(partId, bodyId)`
  3. `IEquipmentAttachmentOverlay.TryGetOverlay(body, slot)`
  4. `IEquipmentAttachmentArtwork.TryLocate(bodyId)`
  5. `EquipmentArtworkCatalog.TryGetDefault(partId)`（叠加 `slot.Anchor`）
- `EquipmentSockets` 为非 `sealed` 的 `public class`，子类可重写 `FitsSlot`。`101-rev4` 为 `EquipmentAssembly.AttachFirearm` 额外自动挂载 `IEquipmentGrowthProbe`、`FirearmDisassembly` 与 `PrintMaterialRecord`。

## 内置带插槽枪械

基础内置：`printed_gun`、`handmade_pistol`、`heavy_handmade_pistol`、`glock_receiver`、`smg`、`shotgun`（`revolver` 不挂载 `EquipmentSockets`）。`101-rev4` 新增 `double_barrel_shotgun`、`stinger_smg`、`decker_smg` 及 `scope_variable`、`scope_compact`、`sight_ar_reflex`、`grip_express`、`double_barrel_stock`、`double_barrel_pistol_grip` 等配件。

## 持久化

| 组件 | `StateKey` | 版本 | 字段 |
| :--- | :--- | :---: | :--- |
| `EquipmentSockets` | `probablystolen::component/equipment_sockets` | `1` | `rotation`、`flipped`、`parts: [{ slot, item }]` |
| `EquipmentRepair` | `probablystolen::component/equipment_repair` | `1` | `accumulated`（`0..100`） |
| `Equipment` / `MeleeEquipment` / `RatedEquipment` / `EquipmentFrame` | `probablystolen::component/equipment_grade` | `1` | `grade`（`0..4`）、`printQuality` |

## 相关页面

- [配件打印与装配编辑器](/guide/manufacturing/printing/gun-mods)
- [枪械拆解](/guide/manufacturing/firearms/disassembly)
- [枪械订单与许可芯片](/guide/manufacturing/firearms/orders-and-permits)
- [查看枪械与插槽注册流](/reference/flows/firearms/)
