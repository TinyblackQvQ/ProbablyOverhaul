# 项目 Contribution 规范

欢迎向 ProbablyOverhaul 提交代码、修复或文档。在开始改代码前，先花两分钟对照一下目录职责、编码约定以及本仓库的构建与测试流程。

---

## 一、仓库目录与职责

新代码按下表归属。物品与槽位已归入 Base，部分上层宿主仍在迁移中。

| 目录 | 负责什么 | 不能放什么 |
| --- | --- | --- |
| `src/core/` | 框架运行时、组件绑定与生命周期、注册流程、通用资源 ID | 事件总线、场景、窗口、本地化、物品工厂和游戏存档协议 |
| `src/base/` | 物品、库存、网格等游戏公共契约与实现，以及需要物品引用的宿主快照 | 某个玩法或设备专用的规则 |
| `src/feature/` | 通用设施：本地化（`I18n`）、设置（`SettingsRegistry`）、资产与音频解码播放、声明式 UI 与分层渲染 | 不绑定具体游戏剧情或某一类商品规则 |
| `src/hosts/` | 本局、玩家、店铺、剧情等上层宿主的装配和生命周期 | 由具体玩法提供的属性、规则或内容 |
| `src/gameplay/` | 通过公开入口注册的交易、化学、酿酒、农牧、制造、顾客与剧情内容 | 仅本体玩法可调用的注册捷径 |
| `src/adapters/vanilla/` | 原版接入层：读取游戏图集、语言表和预制体，连接游戏加载器、菜单和场景 | 纯适配与转发，不承担核心业务规则计算 |
| `generators/` | 编译期源码生成器：把 `[ContentEntry]` 收集成直接调用列表 | — |

---

## 二、编码与设计原则

1. **新加或恢复玩法时，优先提供第三方模组也可复用的公开路径**
   - 任何物品、机器、窗口、顾客或规则，都要通过公开注册入口装配；运行时直接向实例挂载的接口查询能力，不在代码里按特定名称硬编码判断特例。
   - 若现有公开入口无法表达所需能力，应先设计通用接口再补全实现，避免向无关接口强行附加特例逻辑。
2. **按 PO 的注册流程扩展内容**
   - 第三方模组在 `IMod.OnEnable` 中向 `InstalledGameContent.Register` 提交 `ContentMod`，由各注册流按依赖顺序装配。
3. **订阅组件变更事件时注意写入顺序**
   - 优先在同一件物品内部监听组件变动，用于更新该物品自身的派生信息；
   - 在两件物品之间转移液体或子物品时，操作依次写入两端数据。当一端回调触发时，另一端可能尚未更新，需要依赖两端最终状态的逻辑应当放在发起操作的系统方法完成之后统一处理。
4. **不在高频查询路径引入高开销操作**
   - 避免在每帧更新、悬停检查或格子查询中执行反射、高开销字符串散列计算（如额外引入 SHA256 等非必要摘要算法）或整库扫描；能够在构造或注册阶段预绑定和缓存的数据应预先完成。

---

## 三、从源码构建与本地测试

### 1. 构建主工程与 Mod 发布包

需要 **.NET SDK 10.0.405**（仓库 `global.json` 固定）以及本机安装好的《Probably Stolen》。复制仓库根目录的 `.env.example` 为 `.env` 并填写 `GAME_DIR`（也可通过环境变量 `GAME_DIR` / `MANAGED_DIR` 或 `-p:GameDir=<目录>` / `-p:ManagedDir=<目录>` 显式指定）：

```powershell
# 编译独立辅助工程
dotnet build third_party/NVorbis/NVorbis.csproj -c Release
dotnet build generators/ProbablyOverhaul.ContentGenerator.csproj -c Release

# 编译核心框架与游戏内 Mod 包（产物输出在 dist/packages/ProbablyOverhaul）
dotnet build ProbablyOverhaul.csproj -c Release
dotnet build mod/ProbablyOverhaul.Mod.csproj -c Release
```

### 2. 按层和模块运行测试

测试按被测契约放在 `checks/<层>/<模块>/`。跨模块流程放在 `checks/general/`。单个玩法迁移时，把只需要它及其注册依赖的用例归入对应模块。

- 长期 CI 验证复杂流程、领域不变量和合法的极端输入，启用清单见 `.github/workflows/ci.yml`。
- 固定版本的日期、台词和目录数量对照放在 `checks/general/temp-parity/`，标记目标版本后手动运行。
- 旧契约已经撤销时，可先停用对应套件并记录原因，待模块迁移时决定保留或删除。

在仓库根目录可单独运行组件生命周期或任一已迁移的套件。完整分类与命令见 [checks/README.md](https://github.com/TinyblackQvQ/ProbablyOverhaul/blob/stable/100-rev13/checks/README.md)。

```powershell
dotnet run --project checks/core/components/CoreComponents.csproj -c Release
dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=base/host-state
```

---

## 四、提交流程

1. 修改架构或新增公开接口前，先在对应模块说明中明确职责分工、调用方与存取档兼容方案；
2. 在本地运行受影响的模块及其相关集成检查，修复仍适用的失败断言所揭示的问题；
3. 建议由独立审查视角复核逻辑、性能与第三方 Mod 扩展路径；
4. 需要实际确认 UI 排版、鼠标/键盘输入与音效时，将 `dist/packages/ProbablyOverhaul/*` 部署到测试游戏目录完成实机验证后再合并。

特性对行动的数值和资格分别在挂载时接入该行动，移除时撤销同一来源的贡献。退行性骨关节炎在日历奖励前修改个人搜索上限，并按该上限决定能否搜索。界面、快捷操作和实际结算使用同一个行动判定。
