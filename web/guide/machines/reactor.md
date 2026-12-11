# 本地反应堆与升级

离网或备用供能由 **`ps::item/makeshift_reactor`**（`5×3`，离网柜台价 `150`，命名空间 `ProbablyOverhaul.Machines`）与静态辅助类 **`LocalPower`** 管理。

## 基础运行规则

- 初始与最大完整度均为 `100`，基础每晚衰减 `18`；当完整度 **`> 25`** 时提供电力（授予 `LocalPower.Supplying`）。
- 每累计损耗 **`160`** 点完整度产出 `1` 件 `ps::item/nuclear_waste`。
- 完整度归 **`0`** 触发熔毁结局（`ps::ending/reactor`）。
- 投入 `ReactorRepairMaterial`（实现 `IReactorIntegrity` 修补工具）进行维修：内置 `ps::item/junk` 为 `(+30, 上限 -5)`，`ps::item/scrap_metal` 为 `(+60, 上限 0)`。

## `100-rev13` vs `101-rev4` 升级模型

### `100-rev13`（线性升级）

投入 `ps::item/common_electronic` 直接递增 `upgrades`（`0..18`）：`Decay = 18 - upgrades`，`Charge = min(4, 1 + upgrades / 5)`。

### `101-rev4`（`ILocalReactor` + 12 节点升级树 `ReactorUpgradeGraph`）

`101-rev4` 新增公开接口 `ILocalReactor : IReactorIntegrity, IStoredElectricityProvider`、静态升级图 `ReactorUpgradeGraph`（共 `12` 个节点 / `36` 级），以及内置储能（初始 `MaxStoredEnergy = 250`，供电时每晚 `BaseGeneration = 10` kJ；投入 `energy_credit` 或 `energy_credit_ext` 会销毁电池并将容量与电量永久并入反应堆）。`LocalPower` 补充 `DoubledOutput`、`HasStoredEnergy`、`HasDoubledOutput(shop)`、`AvailableStoredEnergy(shop)` 与 `DrawStoredEnergy(shop, amount)`。

- 投入 `ps::item/common_electronic` 获得 `+1` 升级点（上限 `AssignedLevels + UpgradePoints < 36`）；节点在无前置或**任意**一个 `ConnectedFrom` 前置满级时解锁。
- **实时公式**：`Decay = max(0, 18 - sum(Decay))`、`ChargePerNight = 1 + sum(Charge)`、`GenerationPerNight = 10 + sum(Generation)`、`JunkMaxLoss = max(0, 5 - sum(JunkLoss))`、`PowerOutputDoubled = sum(PowerOutput) > 0`。

| 节点 ID | 效果类型 | 最大等级 | 每级增量 | 前置节点 |
| :--- | :--- | :---: | :---: | :--- |
| `integrity_1` → `integrity_4` | `Decay` | `5 / 5 / 5 / 3` | `+1` | 链式递增（`integrity_1` 为根节点） |
| `charge_1` / `charge_2` / `charge_3` | `Charge` | `1 / 1 / 1` | `+1` | 分别接 `integrity_1` / `2` / `3` |
| `generation_1` / `2` / `3` | `Generation` | `3 / 3 / 3` | `+5 / +10 / +20` | 分别接 `charge_1` / `2` / `3` |
| `junk_repair` | `JunkLoss` | `5` | `+1` | `integrity_1` |
| `power_output` | `PowerOutput` | `1` | `+1` | `integrity_4` |

## 持久化

`StateKey = "probablystolen::component/local_reactor"`：`100-rev13` 为版本 `1`（`health`、`capacity`、`upgrades`、`waste`）；`101-rev4` 升级为版本 **`2`**（`health`、`capacity`、`waste`、`points`、`energy`、`maxEnergy`、`nodes`），并自动迁移旧版版本 `1` 存档。

## 相关页面

- [电力与供能](/guide/machines/power)
- [金属材料与纯度](/guide/manufacturing/metals)
- [查看 ILocalReactor 定义](/reference/api/probablyoverhaul-machines#ilocalreactor)
