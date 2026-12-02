# 项目 Contribution 规范

欢迎向 ProbablyOverhaul 提交代码、修复或文档。在开始改代码前，先花两分钟对照一下目录职责、编码约定以及本仓库的构建与测试流程。

---

## 一、仓库目录与职责

核心思路是**通用能力和游戏玩法分开，游戏宿主接入放在适配层**：

| 目录 | 负责什么 | 不能放什么 |
| --- | --- | --- |
| `src/core/` | 通用基础：物品与组件宿主、网格槽位、基础状态保存、注册流程骨架、通用资源 ID、场景宿主 | **不能**出现具体机器名称、游戏日结规则、金钱/声望公式或具体 UI 窗口类型 |
| `src/feature/` | 通用设施：本地化（`I18n`）、设置（`SettingsRegistry`）、资产与音频解码播放、声明式 UI 与分层渲染 | 不绑定具体游戏剧情或某一类商品规则 |
| `src/gameplay/` | 游戏本身的内容与系统：店铺、交易、化学、净水、酿酒、农牧、制造、顾客与剧情（全部通过公开注册入口声明与挂载） | **不能**因为自己是本体玩法就走私有后门，必须让第三方 Mod 也能走同一套入口扩展或覆盖 |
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

需要 **.NET SDK 7.0**（`7.0.401`）以及本机安装好的《Probably Stolen》（也可通过 `-p:GameDir=<目录>` 显式指定）：

```powershell
# 编译独立辅助工程
dotnet build third_party/NVorbis/NVorbis.csproj -c Release
dotnet build generators/ProbablyOverhaul.ContentGenerator.csproj -c Release

# 编译核心框架与游戏内 Mod 包（产物输出在 dist/packages/ProbablyOverhaul）
dotnet build ProbablyOverhaul.csproj -c Release
dotnet build mod/ProbablyOverhaul.Mod.csproj -c Release
```

### 2. 测试分层规范（重要）

本仓库把测试严格分成两类，提 PR 时请放对位置：

- **长期 CI 套件（`checks/<suite>/`）**：
  - `.github/workflows/ci.yml` 默认运行：`resilience`、`item`、`chemical`、`purifier`、`wine`、`agriculture`、`hydroponic`、`manufacturing`、`scenes`、`story`、`systems`、`flows`、`i18n`、`appraisal`。
  - **要求**：长期测试仅用于验证复杂逻辑流程、领域不变式（例如质量守恒、回滚正确性、子物品不丢失）以及合法的极端输入（例如规模放大性能、零电或零速防锁死、缺省配置处理），**禁止在长期 CI 中绑定特定原版版本号的固定天数行程或具体台词顺序**。
- **临时版本测试（`checks/temp-parity/`）**：
  - 如需核对特定原版版本第几天出现的固定角色、固定对话步数或目录数量，应放入 `checks/temp-parity/` 并在文件顶部标注对照版本号（例如 `// TEMP-PARITY: REV13`）。此类测试不纳入长期 CI 流程。

运行单个或全部 CI 套件：

```powershell
dotnet run --project checks/Validation.csproj -c Release -p:CheckSuite=resilience
```

---

## 四、提交流程

1. 修改架构或新增公开接口前，先在对应模块说明中明确职责分工、调用方与存取档兼容方案；
2. 编码与测试补全后，先在本地完整跑通上面列出的全部 CI 验证套件（零警告零错误，不得通过删除或放宽既有断言来通过验证）；
3. 建议由独立审查视角复核逻辑、性能与第三方 Mod 扩展路径；
4. 需要实际确认 UI 排版、鼠标/键盘输入与音效时，将 `dist/packages/ProbablyOverhaul/*` 部署到测试游戏目录完成实机验证后再合并。
