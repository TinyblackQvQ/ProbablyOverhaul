# 原版与 PO 悬停全文对照

这是开发用 Run Check 的独立构建，模组 ID 为 `tinyblack.probablyoverhaul.runcheck`。从仓库根执行

```powershell
dotnet build experiments/tooltip-parity/TooltipParity.csproj -c Release
```

构建产物在 `dist/packages/ProbablyOverhaulTooltipParityRunCheck/`。在测试安装中使用这一份 Run Check 和对应版本的 PO，通过游戏正常启用模组。Run Check 的两个构建使用同一个模组 ID，同一测试安装只启用一个。启动游戏时添加 `-po-tooltip-parity`，选择目标语言，正常进入 PO 商店。入口每进程执行一次。等待日志出现 `[PO.TooltipParity] complete`。换语言后重新启动即可产生独立报告。

报告位于游戏持久化数据下的 `ModData/tinyblack.probablyoverhaul.runcheck/tooltip-parity/`。文件名包含 UTC 时间。`status` 为 `complete` 时才表示走完整个目录。离开场景或停用模组时会尽可能保存 `interrupted` 报告。初始化异常、两侧语言不一致、采集中切换语言或跨天会生成 `failed` 报告。工具使用独立临时槽，样品依照两端正常工厂申请实例编号，读取后销毁。工具不调用交易、存档或店主库存的增删接口。

每条记录带有规范的 PO 物品 ID、原版目录键和两次工厂抽样的原文。`native.raw` 来自安装的 `GameItemElement.GetTooltip().nakedText`。物品进入一个私有 `GameSlotInventory` 后读取，以执行需要父槽的专属正文。`po.raw` 来自同一安装下正式 `ShopItemTooltip.Show(Details)` 挂载的 TMP 正文。多列仅记录一次，定制行另存实际启用的 TMP 标签。图片和几何控件的外观需要另外做视觉检查。

`same-text` 表示两组全文均通过比较。`different-sampled-text` 表示两组中出现差异且各侧在两次采样中保持同文。`different-variable-default` 表示有差异且至少一侧两次默认工厂产物的可见文本不同。`variableDefaultSides` 标记证据落在哪一侧。两次采样无法排除低概率变化，也不能推定两套工厂在相同种子下生成同一组词缀、品质或价格。`firstDifference` 是该组两侧 `visible` 中的 UTF-16 偏移。比对忽略已知排版标记和换行，可识别中日韩长词断行，保留正文的顺序、字词、数值、标点和内联图标。段落布局请对照 `raw`。

`missing-native`、`missing-po` 表示某侧目录缺项。`capture-error` 的详情在对应样本的 `error`，包括真实工厂、原版资源或挂载入口出错。单侧缺项也保留现有一侧的取文错误。`native-hover-disabled` 标记原版通常不向玩家显示提示的物品。来自外部程序集的原版工厂单列为 `external-native-factory`。

对照场景为默认有货权的单件样本、专用中性槽和独立 PO 持有索引。报告记录当前语言、已启用模组、程序集版本标识、原版开发模式、访客、许可证、世界事件和扫描仪。`contextQualified` 表示原版全局状态可能额外贡献文字。原版悬停入口、基础正文方法或富文本构建方法若有 Harmony 补丁，报告会列明并终止。原版物品自定义工厂或其他辅助方法中的第三方改动仍依赖测试安装的模组配置。

采集在 Unity 主线程运行，每帧最多一对工厂实例和悬停构建，每个 ID 两组。报告的保留量随总文本长度线性增长，结束时写入一次并释放。Unity 随机状态及原版 `RNG.random`、PO 玩法随机源按单次调用隔离，其他工厂内自有随机源仍可能变化。耗时、内存峰值和帧时间需在目标安装中测量。
