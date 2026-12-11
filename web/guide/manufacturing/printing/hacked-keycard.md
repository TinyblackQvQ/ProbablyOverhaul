# 破解空白密钥卡

> 本功能为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Manufacturing`）。

破解空白密钥卡（`ps::item/hacked_blank_keycard`，`2×2`，基础价 `400`，分类 `tool`、`protected_property`）实现 `IReservableKeycard`（继承 `IMultiLockKeycard`），用于吸收一次性门禁卡充能、按锁型扣除使用次数（精确匹配优先于 `Command`），并可直接放入 [密钥卡解密器](/guide/manufacturing/printing/desequencer) 输入或输出槽复用。

## 契约隔离

`HackedKeycard` 实现 `IMultiLockKeycard` 而非一次性 `ICrateKeycard`，因此不会被当作单次消耗卡销毁，也不会被废旧机器读卡器接收。

## `IMultiLockKeycard` 常用成员

| 成员 | 说明 |
| :--- | :--- |
| `Charges` / `GetCharges(lockType)` / `GetCharges(lockId)` | 查询各门禁级别剩余次数 |
| `StaysInInput` / `SetStaysInInput(bool)` | 控制解密器完成后是否留在输入槽 |
| `CanOpen` / `TryConsumeFor` / `TryConsumeExact` | 校验并扣除一次对应锁型充能 |
| `CanAbsorb` / `TryAbsorb` | 吸收一次性门禁卡充能 |
| `CanWriteOutput` / `TryRecordWrittenOutput` | 将解密器写入的新权限记入卡内充能 |

## 映射注册流（`BuiltInFlows.KeycardLockMappings`）

内置 `7` 条 `KeycardLockMappingDefinition`（顺序 `0..6`：`ser`、`sup`、`med`、`eng`、`sci`、`sec`、`cmd`）；自定义 `BuiltInFlows.KeycardPrograms` 中未显式映射的门禁卡会在 `BuiltInFlows.Items` 的 `OnPostRegister` 阶段自动补入目录。

## 持久化

`HackedKeycard`：`ps::component/hacked_keycard`（版本 `1`），字段 `charges`（锁 ID 到正整数次数映射）与 `staysInInput`。

## 相关页面

- [密钥卡解密器](/guide/manufacturing/printing/desequencer)
- [以物易物](/guide/trade/barter)
- [查看制造注册流](/reference/flows/industry/manufacturing)
