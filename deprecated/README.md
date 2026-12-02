# REV13 旧模组兼容研究归档

2026-12-02 归档。研究目标是让按 REV13 API 编写的模组在 PO 中原样使用。旧工厂可以直接读写公开字典，物品回调还可以持有原生实例、访问 Tag 或调用原版业务。一次目录注册成功，只能证明条目存在。要判断实际玩法是否可用，需要追到回调执行后的物品、容器和存档状态。

- [端点调查](docs/vanilla-api/index.md)按签名记录当时的适配程度。[可行性评估](docs/rev13-mod-registration-assessment.md)记录了各类注册入口的限制。
- [适配源码](src/adapters/vanilla)保存了旧物品工厂、Tag、工具委托、Tooltip、语言查询、设置和局内数据的处理。[宿主快照](src/adapters/vanilla/loader/InstalledGameContent.cs)保留了归档前的接线。
- [五组兼容对照](checks/compatibility)保存了原版与适配实现的比较。[Tag 实验](experiments/rev13-tag-feasibility)包含调用清单、探针和当时的测量记录。
- [场景原型](experiments/scene-prototype)和[设置原型](experiments/settings-prototype)保存了游戏内注册和替换工厂的试验。

这些文件按研究时的目录结构存放，包含提交 `1513b7f` 之后尚在工作区的修改。端点表和运行命令描述归档时的实验环境。正式构建使用项目根目录的 `src/` 和 `assets/`。现在的扩展入口是 `InstalledGameContent.Register(ContentMod)`，带包资源的模组也可使用接收 `ModManifest` 的重载。
