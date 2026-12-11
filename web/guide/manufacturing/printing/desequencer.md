# 密钥卡解密器

密钥卡解密器（`ps::item/desequencer`，`3×3`，基础价 `350`，违禁品等级 `2`，位于 `ProbablyOverhaul.Manufacturing`）用于将空白或低级门禁卡改写为对应加密模块指定的门禁卡，配方统一注册在 **`BuiltInFlows.KeycardPrograms`**（`ps::flow/keycard_programs`）。

## 槽位布局（共 `39` 格）与公式

| 区域 | 索引 | 接受条件 |
| :--- | :--- | :--- |
| 电池槽 `Battery` | `0` | `IItemPower` |
| 模块仓 `Modules` | `1..35` | `7×5`，`IMachineModule` |
| 解密芯片 `Chip` | `36` | `IKeycardProgram` |
| 输入卡 `Input` | `37` | `access_card` 分类（作业期间锁定；`101-rev4` 同时接受 `IMultiLockKeycard`） |
| 输出卡 `Output` | `38` | 除 `blank_keycard` 外的 `access_card`（`101-rev4` 同时接受 `IMultiLockKeycard`） |

- **单周期耗电**：`PowerDraw = Clamp(10 - 10 * stats.Efficiency / 100, 1, int.MaxValue)`。
- **单周期速度**：`Speed = Clamp(33 + 33 * stats.Performance / 100, 0, int.MaxValue)`。
- `DesequencerDefinition` 公开 `PowerCostHandler`、`SpeedHandler` 与 `ProcessHandler` 三个 `HandlerSlot`。

## 内置 `6` 条解密程序与注册示例

内置 `ps::keycard_program/{ser, sup, med, eng, sec, cmd}` 会自动登记对应 `2×2` 门禁卡（`<code>_keycard`）与 `2×1` 加密模块（`crypto_module_<code>`）：`ser` / `sup`（工时 `75`，卡/芯违禁 `1/1`）、`med` / `eng`（`100`，`1/2`）、`sec`（`125`，`2/3`）、`cmd`（`150`，`3/4`）。

<<< @/../examples/ManufacturingGuide/RegisterKeycardProgram.cs

`101-rev4` 新增 `IsActive`、`InputItem` 与 `IMultiLockKeycard` 支持（检查 `CanWriteOutput`、遵循 `StaysInInput`、写入失败时回退为一次性卡，并保留 `CustomName`）。

## 持久化

`Desequencer` 沿用 `probablystolen::component/workstation_slots`（版本 `1`），附加 `required`、`progress` 及运行中的 `product`、`program`。

## 相关页面

- [破解空白密钥卡](/guide/manufacturing/printing/hacked-keycard)
- [3D 打印机](/guide/manufacturing/printing/printer)
- [查看制造注册流](/reference/flows/industry/manufacturing)
