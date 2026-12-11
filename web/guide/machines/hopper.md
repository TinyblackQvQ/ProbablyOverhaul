# 漏斗与物流路由

进料漏斗（`ps::item/intake_hopper`）与出料漏斗（`ps::item/outlet_hopper`，均为 `2×2`，分类 `protected_property`；默认基础价在 `100-rev13` 为 `300`，`101-rev4` 调整为 `100`）用于在玩家持有的不同容器网格之间自动搬运与承接溢出。

## 公开契约（`ProbablyOverhaul.Machines`）

| 接口 | 成员 | 说明 |
| :--- | :--- | :--- |
| `IGridAccessory` | 标记接口 | 允许放进机器输入/输出网格且被漏斗跳过不搬运 |
| `IHopperPort : IGridAccessory` | `IsIntake` | 标识进料口或出料口 |
| `IHopperIntake : IHopperPort` | `OutletItem`、`TryLink(outlet)`、`Order`（`1..15`，默认 `6`）、`KeepPerType`（`0..20`，默认 `0`）、`Run()` | 配对目标出料口、设定执行先后顺序与每种物品的最低保留件数 |
| `IAutoFlushStorage` | `FlushPending()` | 拥有待处理队列的容器（如自动喂食器）实现此接口；漏斗在每次搬运前及成功搬出后自动触发刷新 |

## 路由与调度规则

- 玩家外出（`shop.IsOutside`）或处于重入调用时暂停路由。
- 目标出料口必须为玩家持有、未锁定，且位于不同的 `(Storage, Grid.Start)` 区域。
- 搬运时自动跳过非玩家持有物品、`IGridAccessory`、`!CanExportItem`、被过滤器排除的项（`filterMode`：`0` 全部、`1` 白名单、`2` 黑名单），以及 `101-rev4` 中已锁定的物品（`InventoryOrganization.IsPinned`）。
- **夜间窗口**：在 `CompletedNightPhase` 按 `(Order - 1) / 5 + 1` 分三档（`1..5` 早、`6..10` 中、`11..15` 晚）对应触发，同档按 `InstanceId` 排序。
- **实时触发**：开启 `onAdd` / `onMove` 后入队，每个 `shop.FixedStep` 最多处理 `64` 个端口。
- **溢出钩子**：漏斗会挂载到 `Shop.TryRouteOverflow` 前置位置，熔炉、3D 打印机与拆解机满仓产出会自动经绑定出料口分流。

## 持久化

- 漏斗物品：`probablystolen::component/hopper`（版本 `1`），字段 `order`、`keep`、`filterMode`、`filter`、`onAdd`、`onMove`、`color`（`0..8`）及可选 `outlet`。
- 店铺路由宿主状态：`probablystolen::component/hopper_routes`（字段 `label`）。

## 相关页面

- [仓储协调器](/guide/machines/storage-coordinator)
- [重打包机](/guide/machines/repackager)
- [工作台与槽位框架](/guide/machines/workstations)
- [网格与槽位存储](/guide/foundation/storage)
