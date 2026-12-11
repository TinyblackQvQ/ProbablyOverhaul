# 枪械拆解

> 本系统为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Manufacturing`）。

枪械可通过普通螺丝刀或精密工具拆解为零件与原料，所有已安装配件会先完整卸下并随拆解产物一并经 `session.RestoreItems(batch)` 返还给玩家。

## 工具与无损规则

| 工具 RID | 占格 / 价 | 触发契约 | 模式 | 附带被动效果 |
| :--- | :---: | :--- | :---: | :--- |
| `ps::item/screwdriver` | 原版工具 | `ISalvageTarget` | 普通拆解（`lossless = false`） | — |
| `ps::item/precision_tool` | 3×2 / 100 | `IDisassemblableFirearm` | 无损拆解（`lossless = true`） | 场景内持有时翻新成功率 `+20%`（取最高，不叠加） |
| `ps::item/precision_tool_adv` | 3×2 / 300 | `IDisassemblableFirearm` | 无损拆解（`lossless = true`） | 场景内持有时翻新成功率 `+50%`（取最高，不叠加） |

拆解前置条件：枪械与工具均存活、属于同一 `Player` 且存在活跃 `ShopSession`。

## 无损额外返还公式

`FirearmDisassemblyRecipe.ComputeLosslessExtra(gun)`：

- 未配置 `LosslessMaterialId` 或 `LosslessExtraCount <= 0` 时返回 `0`。
- 若枪械未携带 `IPrintMaterialRecord`（非 3D 打印来源），直接返回 `LosslessExtraCount`。
- 否则计算 `used = record.GetCount(matId)`（当 `matId` 为 `ps::item/scrap_metal` 时，每根 `ps::item/metal_ingot` 折算 `2` 份废铁），返回 `max(0, LosslessExtraCount + used - LosslessRecipeCount)`。

## 注册拆解配方（`BuiltInFlows.FirearmDisassemblyRecipes`）

查找时先匹配 `FirearmDisassembly.RecipeIdFor(firearmId)`（`<source>::firearm_disassembly/<id>`），再按 `FirearmId` 线性匹配。冻结前可通过 `ResolveYields`（`HandlerSlot`）动态增删产物列表。

```csharp
// 101-rev4
plan.OnRegister(BuiltInFlows.FirearmDisassemblyRecipes, recipes =>
{
    recipes.Register(new FirearmDisassemblyRecipe(
        id: new ResourceId("mymod", "firearm_disassembly", "carbine"),
        firearmId: myCarbineId,
        baseYields: new[] { (new ResourceId("ps", "item", "gun_part"), 3) },
        losslessMaterialId: FirearmDisassemblyRecipe.ScrapMetalId,
        losslessExtraCount: 1,
        losslessRecipeCount: 4));
});
```

## 内置 `12` 条拆解配方

- 打印 / 自制类（支持无损返还 `+1`）：`printed_gun`（`1` 塑料）、`handmade_pistol`（`1` 零件 + `1` 废铁）、`heavy_handmade_pistol`（`1` 零件 + `2` 废铁）、`heavy_handmade_pistol_s`（`2` 零件 + `2` 废铁）、`double_barrel_shotgun`（`1` 零件 + `2` 废铁）、`stinger_smg`（`1` 零件 + `3` 废铁）、`decker_smg`（`1` 零件 + `4` 废铁）。
- 成品军规类：`glock_receiver`（`4` 零件）、`revolver_short_tac`（`5` 零件）、`revolver`（`5` 零件）、`smg`（`6` 零件）、`shotgun`（`7` 零件）。

`FirearmDisassembly` 自身无持久化数据；打印来源原料份额由 `PrintMaterialRecord` 保存在 `ps::component/print_material_record`（版本 `1`）。

## 相关页面

- [枪械插槽与外观定位](/guide/manufacturing/firearms/sockets)
- [金属材料与纯度](/guide/manufacturing/metals)
- [自动拆解机](/guide/manufacturing/recycling/deconstructor)
- [材料压块工具](/guide/manufacturing/recycling/compactors)
- [查看枪械与战术装备注册流（`101-rev4` 含拆解子板块）](/reference/flows/firearms/)
