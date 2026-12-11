# 配件打印与装配编辑器

枪械配件可同时接入 [打印程序](/guide/manufacturing/printing/programs)（`BuiltInFlows.PrintPrograms`）生成打印芯片，并挂载 `EquipmentAttachment`（位于 `ProbablyOverhaul.Manufacturing`）装配到枪械插槽中。`101-rev4` 在原有插槽偏移基础上新增了分层配置表 **`BuiltInFlows.GunModPlacements`** 与游戏内可视化编辑器 **`GunModEditorWindow`**。

## 注册可打印的枪械配件

配件核心契约由三部分组合：

- `EquipmentAttachment`：指定 `SocketType`（或 `EquipmentSocketKind`）、六维百分比数组 `percent` 与固定值数组 `flat`、可选互斥组 `exclusiveGroup`（如 `EquipmentExclusiveGroups.InternalSprings`），以及适配回调 `fits`（内置 `EquipmentMagazineTypes`：`Light22`、`Heavy10mm`、`CompactAuto`）。
- `IEquipmentFootprint`：使用 `EquipmentFootprints` 预设（`Barrel`、`Magazine`、`CompactMagazine`、`Underbarrel`、`Foregrip`、`RearStock(offset)`）或 `DelegateEquipmentFootprint` 控制装上后的占格变化。
- `EquipmentSuppressor(SuppressionLevel)`：声明消音等级（`None`、`Makeshift`、`Regular`），枪械取所有已装配件中的最高值。

<<< @/../examples/ManufacturingGuide/RegisterPrintedAttachment.cs

## 分层装配表 `GunModPlacementRegistry`（`101-rev4`）

`BuiltInFlows.GunModPlacements`（`ps::flow/gun_mod_placements`）汇总来自原版与各模组的 `GunModPlacement` 与 `GunModGunRule`，按优先级合并（后者覆盖前者）：

1. 原版基线（内嵌 `gun_mod_placements.json`，优先级 `-1`）
2. 已加载模组（按加载顺序；同一模组内 `GunMods/*.json` 文件来源优先于代码提交来源 `GunModPlacementContribution`）
3. 未登记来源的代码贡献

### 关键字段与适配语义

| 类型 | 主要字段 | 说明 |
| :--- | :--- | :--- |
| `GunModPlacement` | `Gun`、`Mod`、`Sprite`、`Atlas`（默认 `"Items/items_mod"`）、`SpriteMod`、`Blocked`、`Flip`、`X`、`Y`、`Orientation`（0..3 逆时针）、`Layer`、`CellsW`、`CellsH`、`CellsX`、`CellsY` | 定义单对 `(枪械, 配件)` 的适配、贴图变换与占格投影；`ToSpriteResourceId()` 返回 `mod_sprite/<SpriteMod>/<Sprite>` 或 `atlas/<EffectiveAtlas>/<Sprite>` |
| `GunModGunRule` | `Gun`、`ListedOnly` | `ListedOnly == true` 时，未出现在表中的配件返回 `GunModFit.No` |
| `GunModPlacementCodec` | `FormatItemKey`、`Parse`、`Serialize` | 物品键规范：原版物品用短 `id`（如 `smg`），模组物品用完整 `FullId` |

`GetFit(gun, mod)` 判定顺序：命中且 `Blocked == true` → `No`；命中且未拦截 → **`Yes`（会在 `EquipmentSockets.FitsSlot` 中直接放行，跳过 `IEquipmentAttachment.Fits`）**；未命中且 `ListedOnly == true` → `No`；其余 → `Unknown`（交回组件默认适配判断）。

## 游戏内装配编辑器（`101-rev4`）

命名空间 `ProbablyOverhaul.Manufacturing.Editor` 提供四个公开组件：

| 类型 | 职责 |
| :--- | :--- |
| `GunModEditorWindow` | 面板入口（`Attach(...)`、`Toggle()`、`Open()`、`Close()`，`1060×1010` 窗口） |
| `GunModEditorState` | 管理探索、试装预览（`18×8` 预览格）、自动保存（`0.8s` 防抖）、重载与舞台数据投影（`SlotOrder`：`stock` / `rail` / `magazine` / `underbarrel` / `barrel` / `special` / `other`） |
| `GunModEditorStage` | 可缩放（`1×..12×`，默认 `4×`，每格 `16` px）拖拽舞台，支持精灵偏移模式与占格编辑模式切换 |
| `GunModEditorPopups` | 兼容矩阵弹窗（单页最多 `10` 把枪）与精灵选择器 |

安全写入路径限制为已加载本地模组的 `<ModsRootPath>/<modFolder>/GunMods/<file>.json`（由 `IsAllowedPath` 校验）。

## 相关页面

- [枪械插槽与外观定位](/guide/manufacturing/firearms/sockets)
- [打印程序](/guide/manufacturing/printing/programs)
- [查看枪械与战术装备注册流（`101-rev4` 含配件与口径子板块）](/reference/flows/firearms/)
