# 电力与供能

机器消耗电力时面向 **`IItemPower`** 契约（位于 `ProbablyOverhaul.Machines`），不直接绑定具体电池实现；需要跨多个电源原子扣电时使用 `IReservableItemPower` 与 **`PowerSupply.TrySupplyAcross`**。

## 供电契约体系

| 接口 / 类 | 核心成员 | 说明 |
| :--- | :--- | :--- |
| `IItemPower` | `Available`、`CanSupply(amount)`、`TrySupply(amount)`、`TrySupplyUpTo(max)` | 所有电源的统一读取与扣减入口 |
| `IStoredItemPower` / `StoredItemPower` | `Capacity`、`Charge`、`Available` | 一次性蓄电基类（同时实现 `IReservableItemPower` 与存档） |
| `IRechargeablePower` / `ItemPower` | `IsFull`、`Recharge(amount)` | 可充电电池标准实现 |
| `IReservableItemPower` / `PowerReservation` | `ReserveUpTo(max)`、`Commit()`、`Dispose()` | 两阶段预留扣电；`101-rev4` 起 `PowerReservation` 继承自 `Items.ItemResourceReservation` |
| `IRechargeableMachine` / `IMachinePowerDraw` | `Recharge(amount)` / `PowerDraw` | 供外部充电块识别并展示机器单周期耗电 |
| `ICurrentConverter` | `Enabled`、`UnitRate`、`MeteredUnits`、`EfficiencyUpgrades`（`0..5`）、`SetEnabled`、`TryUpgradeEfficiency` | 接入店铺电表 `IShopElectricityAccount` 的电流转换器 |

`PowerSupply.TrySupplyAcross(sources, amount)` 按引用去重后依次在可预留电源上锁定额度，全部满足后再统一 `Commit()` 并延迟派发变更通知；遇到不支持预留的电源时先释放预留并尝试单源整额扣电，失败再恢复预留。

## 内置电池、充电设备与电表转换器

### 电池（均 `1×2`；估值 `baseValue + Charge * valuePercent / 100`，一次性 `33%`，可充 `100%`）

| 物品 RID | 容量 | 空/满基础价 | 特性 |
| :--- | ---: | :---: | :--- |
| `ps::item/energy_credit` | `100` | `10 / 110` | 可充电 |
| `ps::item/energy_credit_dis` | `1000` | `1 / 331` | 一次性，违禁 `1`（`101-rev4` 补齐 7 档电量贴图） |
| `ps::item/energy_credit_ext` | `250` | `30 / 280` | 可充电 |
| `ps::item/energy_credit_breeder` | `100` | `400 / 500` | 可充电，每晚自充 `+4` kJ |
| `ps::item/energy_credit_hyp` | 无总上限 | `2500+` | 每周期输出上限 `12 + 10 * upgrades` kJ（投 `hypertech_electronic` 升级） |

### 充电设备与电费升级（`LocalPower.OffGrid == true` 时隐藏市电升级）

- `ps::item/powerblock`（`2×2`，价 `200`）：每晚为上下左右相邻的 `IRechargeablePower` / `IRechargeableMachine` 充电 `ChargingRules.AdjacentCharge.Value`（默认 `2`）。
- `ps::item/recharger`（`4×2`，价 `150`）：内置 `4×2` 托盘，每晚为槽内每个可充电电池充电 `ChargingRules.TrayCharge.Value`（默认 `3`）。
- `ps::item/current_converter`（`1×2`，价 `300`）：单价公式 `UnitRate = (1.5 - EfficiencyUpgrades * 0.1) * RateMultiplier`（投 `common_electronic` 升级至多 `5` 级，从 `1.5` 降至 `1.0`）。
- 网络升级：`commercial_power`（`350`，充电量 `×2`）、`power_hijack`（`300`，费率 `0.85`）、`power_hijack2`（`600`，`0.75`）、`power_hijack3`（`1000`，`0.50`）。`ChargingRules` 挂载于 `ShopSession`。
- `101-rev4` 变更：外出隐藏储物箱作用域内抑制耗电；未购 `commercial_power` 但拥有反应堆双倍输出时 `powerblock` / `recharger` 充电量翻倍；`IShopElectricityAccount` 新增 `PreviewEnergyOffset` / `ApplyEnergyOffset`（优先抵扣最高单价分段）。

## 持久化（均为版本 `1`）

- `StoredItemPower` / `ItemPower`：`probablystolen::component/item_power`（`charge`）。
- `energy_credit_hyp`：`probablystolen::component/limited_output_cell`（`upgrades`、`value`）。
- `powerblock`：`ps::component/power_block`（`powered`）。
- `current_converter`：`ps::component/current_converter`（`enabled`、`upgrades`、`addedValue`、`period`、`units`）。

## 相关页面

- [本地反应堆与升级](/guide/machines/reactor)
- [工作台与槽位框架](/guide/machines/workstations)
- [查看 IItemPower 定义](/reference/api/probablyoverhaul-machines#iitempower)
