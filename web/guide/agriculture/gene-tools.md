# DNA 光盘与基因仪

植物基因的查看、提取与写入围绕四类物品协作：`ps::item/plant_dna_disk`（光盘）、`ps::item/plant_dna_manipulator`（植物 DNA 操纵仪）、`ps::item/gene_scanner`（基因扫描仪）与 `ps::item/plant_analyser`（植物分析仪），公开接口均位于 `ProbablyOverhaul.Agriculture`。

## 植物 DNA 操纵仪（`ps::item/plant_dna_manipulator`）

`3×3`，基础价 `1000`，公开契约 `IPlantDnaManipulator : IMachineWorkProgress`（额外暴露 `KeepDisk` 与 `SetKeepDisk(bool)`）。

### 槽位布局（共 `44` 格）

| 区域 | 索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 电池槽 | `0` | 单槽 | `IItemPower` |
| 模块仓 `Modules` | `1..35` | `7×5` | `IMachineModule` 或 `IPlantDnaModule`（作业中且 `Speed > 0` 时锁定） |
| 写入源光盘 | `36` | 单槽 | 已刻录 `IPlantDnaDisk`（`Gene != null`）；放入时优先进入**写入模式** |
| 目标种子 | `37` | 单槽 | `IPlantGeneHost` 且未在生长（`IsGrowing == false`）的空容器物品 |
| 输出 / 补充光盘 | `38` | 单槽 | 空白或同基因同等级 `IPlantDnaDisk`（提取模式） |
| 便签槽 | `39` | 单槽 | `ps::item/postit` |
| 弹出盘 `Eject` | `40..43` | `2×2` | 完成后弹出光盘（`KeepDisk == true` 时保留在原槽） |

作业启动后锁定槽位 `36..38`。

### 核心公式

记 `complexity = Clamp(genome.Complexity + genome.Heat, 0, (int.MaxValue - 20) / 4)`：

- **耗电**：`Clamp(12 - 12 * stats.Efficiency / 100, 1, int.MaxValue)`
- **单周期速度**：`max(0, (200 + stats.Performance) / 20)`（基础 `10`）
- **总工时 `Required`**：`20 + 4 * complexity`
- **成功率 `Chance`（开工作业时锁定）**：`Clamp(95 - 5 * complexity + stats.Quality / 2, 5, 100)`%
- **热量累加**：无论成功或失败均累加 `2 + |gene.Complexity|`（写入与带稳定器的提取均加热；无稳定器提取直接销毁种子）

提取成功时，若目标基因属于 `InitialTraits`，写入光盘的使用次数等于其当前 `Rank`，否则为 `1`（空白盘等级写为 `1`，非空盘补充 `uses`）。安装稳定器后，种子上被提取基因等级减 `1`。

### DNA 操纵仪专用模块（`IPlantDnaModule`，均 `1×4`）

| 物品 RID | 基础价 | `Mode` | 三维修正 `(P, E, Q)` | 作用 |
| :--- | ---: | :--- | :---: | :--- |
| `ps::item/dna_manipulator_module_stabilizer` | `500` | `Stabilizer` | `(-50, -25, 0)` | 提取后保留种子（基因降 1 级并增加热量） |
| `ps::item/dna_manipulator_module_positive_filter` | `500` | `PositiveFilter` | `(0, -25, 0)` | 仅抽选正面基因 |
| `ps::item/dna_manipulator_module_negative_filter` | `500` | `NegativeFilter` | `(0, -25, 0)` | 仅抽选负面基因（无精准模块时与正面过滤同时安装会互斥阻塞） |
| `ps::item/dna_manipulator_module_precision` | `1000` | `Precision` | `(-75, -75, 0)` | 对已刻录光盘使用可绑定 `SelectedGene`，定向提取 |

## 光盘、扫描仪与分析仪契约

| 物品 RID | 占格 / 价 | 公开接口 | 核心成员 |
| :--- | :---: | :--- | :--- |
| `ps::item/plant_dna_disk` | 2×1 / 140 | `IPlantDnaDisk` | `Gene`、`Rank`、`Uses`、`TryWrite(gene, rank, uses)`、`SpendUse()`（归零销毁光盘） |
| `ps::item/gene_scanner` | 2×3 / 500 | `IGeneScanner` | `Enabled`、`SetEnabled(bool)`；静态 `GeneScanner.Readout`（`HeldItemEffect`，其他自定义工具也可授予该效果以解锁基因提示） |
| `ps::item/plant_analyser` | 2×3 / 200 | `IPlantAnalyser` | `Sample`（弱引用当前未生长的种子 `IGameItem`，不持久化） |

## 持久化

- **操纵仪**：`probablystolen::component/workstation_slots`（v1），附加 `keep`、`required`、`progress`，运行中额外保存 `apply`、`chance`、`gene`。
- **光盘**：`ps::component/plant_dna_disk`（v1），字段 `gene`、`rank`、`uses`。
- **精准模块**：`ps::component/plant_module`（v1），字段 `selected`。
- **基因扫描仪**：`ps::component/gene_scanner`（v1），字段 `enabled`。

## 相关页面

- [植物基因](/guide/agriculture/plant-genes)
- [动物基因](/guide/livestock/animal-genes)
- [查看 IPlantDnaDisk 定义](/reference/api/probablyoverhaul-agriculture#iplantdnadisk)
