# 材料压块工具

> 本系统为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Recycling`）。

注册流 **`BuiltInFlows.MaterialCompactorKinds`**（`ps::flow/material_compactor_kinds`）通过 `MaterialCompactorKindDefinition` 声明“压块工具 → 散料 → `3×3` 压缩包（默认 `maxStack = 20`）”的映射关系。

## 压缩包契约（`CompactedMaterialStack`）

所有压缩包实现 `IWritableMaterialStack : IReservableMaterialUnits : IMaterialUnitSource`，累计保存内部散料的 `UnitValue`，可直接放进 [熔炉](/guide/manufacturing/furnace) 与 [3D 打印机](/guide/manufacturing/printing/printer) 按单位原子扣耗；直接使用压缩包可取出 `1` 份散料，归零时自动销毁。

## 内置 `3` 把工具与 `6` 种压缩映射

三把内置工具均为无电 `3×3`、基础价 `300`、内部 `6×3`（`18` 格），同时附带对应 `OutingTool` 标签（提供拾荒加成）：

| 工具类与 RID | 对应工具角色 | 收纳与压缩映射（`material_compactor_kind`） | 附加行为 |
| :--- | :--- | :--- | :--- |
| `ScrapCompactor`（`ps::item/scrap_compactor`） | `welder` | `scrap_metal` → `compacted_scrap_metal`；`junk` → `compacted_junk`（均支持对目标使用） | 拆解废旧机器外壳、撬开检修盖板、切割结构板 |
| `PartsOrganizer`（`ps::item/parts_organizer`） | `screwdriver` | `common_electronic` → `common_electronic_tray`（可手添/对目标使用）；`nuts_metal` → `screw_box`（可手添） | 兼作 `screwdriver` 触发 `ISalvageTarget` |
| `WireSpooler`（`ps::item/wire_spooler`） | `wire_cutter` | `wire` → `wire_spool`（可手添）；`printer_plastic` → `filament_spool`（可手添，附 `gunsmith_supply` 分类） | 可切换整串剪线或单根剪线（`SingleWireMode`） |

## 持久化（均为版本 `1`）

- `CompactedMaterialStack`：`ps::component/compacted_material`（`count`、`unitValue`）。
- `MaterialCompactorTool`：`probablystolen::component/workstation_slots`（`WireSpooler` 开启单根模式时写入 `singleWire: true`）。

## 相关页面

- [自动拆解机](/guide/manufacturing/recycling/deconstructor)
- [废旧机器打捞](/guide/manufacturing/recycling/salvage)
- [熔炉](/guide/manufacturing/furnace)
- [查看注册流总览（`101-rev4` 含回收与压缩子板块）](/reference/flows/)
