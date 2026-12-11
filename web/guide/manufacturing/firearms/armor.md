# 防弹护甲与插板

护甲耐久与属性位于 `ProbablyOverhaul.Shop`。`100-rev13` 提供基础 `IArmorCondition` / `ArmorCondition`；`101-rev4` 扩充了 `Protection` / `Resilience` 属性、受损贴图分级（`ArmorDamageSprites`）、单格插板背心（`IArmorCarrier` / `ArmorPlateCarrier`）以及数据驱动注册流 **`BuiltInFlows.ArmorDefinitions`**（`ps::flow/armor_definitions`）。

## 属性、估值与有效叠加

- **基础估值公式**：`UnitValue = DefaultUnitValue + (Remaining + Capacity) * Efficiency / 100`（仅计算本体；背心内插板通过 `ITradeContents` 单独计价）。
- **有效属性（`101-rev4` 背心 + 插板）**：
  - `EffectiveRemaining`、`EffectiveCapacity`、`EffectiveAccuracyModifier`、`EffectiveDodgeModifier` 为本体与插板直接相加。
  - `EffectiveEfficiency`、`EffectiveMitigation`、`EffectiveProtection`、`EffectiveResilience` 相加后钳位至 `MaxCombinedPercent`（`100`）。
- **受损贴图阈值（`ArmorDamageSprites.Resolve`）**：`<= 25%` 显示 `VeryDamaged`，`<= 50%` 显示 `Damaged`，其余显示 `Normal`。
- 当 `(Effective)Capacity <= 0`、`ShowInTooltip == false` 或物品带有 `ps::category/backpack` 分类时隐藏护甲提示栏。

## 注册插板或背心（`101-rev4`）

```csharp
// 101-rev4
plan.OnRegister(BuiltInFlows.ArmorDefinitions, armors =>
{
    armors.Register(new ArmorItemDefinition(
        new ResourceId("mymod", "armor", "ceramic_plate"),
        new ResourceId("mymod", "item", "ceramic_plate"))
    {
        DefaultName = "Ceramic Plate",
        BaseSprite = "titan_armor",
        DefaultUnitValue = 200,
        Capacity = 110,
        Efficiency = 18,
        Mitigation = 5,
        Protection = 2,
        AccuracyModifier = -2,
        DodgeModifier = -3,
        IsPlate = true
    });
});
```

- 将 `IsPlate = true` 设为插板（自动挂载 `ArmorPlateMarker.Instance`）；将 `IsCarrier = true` 设为背心（自动挂载单槽 `ArmorPlateCarrier`，仅接受 `IArmorPlate` 且阻止循环嵌套）。

## 内置护甲与插板清单

- **全版本既有补丁**：`ps::item/armor_lining`（`3×3`，价 `60`，容量 `100`，效率 `4`；`101-rev4` 补充受损贴图）、`backpack_medium_military`（容量 `200`，效率 `5`，减伤 `50`，命中 `-3`，闪避 `-2`）、`backpack_large_military`（容量 `200`，效率 `10`，减伤 `50`，命中 `-4`，闪避 `-3`）。
- **`101-rev4` 新增插板（`3×3`）**：`armor_titan10`（144 / 100 / eff 15）、`armor_titan10l`（120 / 80 / eff 10）、`armor_titan10h`（228 / 150 / eff 20 / mit 5 / prot 3）、`armor_titan10s`（384 / 125 / eff 18 / mit 5 / prot 1）、`armor_titan9`（180 / 65 / eff 30 / prot 3）。
- **`101-rev4` 新增背心（`3×4`）**：`armor_vest_edc`（基础价 `150`，容量 `80`，效率 `8`）。

## 持久化

- `ArmorCondition`：`probablystolen::component/armor_condition`（版本 `1`），字段 `remaining`、`capacity`。
- `ArmorPlateCarrier`（`101-rev4`）：`ps::component/armor_plate_carrier`（版本 `1`），字段 `plate`（物品快照或 `null`）。

## 相关页面

- [枪械插槽与外观定位](/guide/manufacturing/firearms/sockets)
- [查看枪械与战术装备注册流（`101-rev4` 含护甲子板块）](/reference/flows/firearms/)
