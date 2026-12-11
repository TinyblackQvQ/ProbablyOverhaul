# 按模块运行测试

测试路径为 `checks/<层>/<模块>/`。归属取决于断言验证的契约。例如，物品工厂恢复组件中的物品引用归 Base，剧情宿主挂起和恢复事件归 Hosts，店铺、交易与持有状态联合变化归 General。

| 目录 | 验证范围 |
| --- | --- |
| `core/` | `registration` 验证注册和激活生命周期。`runtime` 验证 PO 固定时钟、实测 TPS、跨帧余量和分发。这两项与 `components` 都只需要 .NET SDK。 |
| `base/` | `item` 只编译 Core 与 Base 源码，使用 Newtonsoft.Json，直接创建、放置和恢复物品。`host-state` 验证快照中的跨物品引用。 |
| `feature/` | 音频、本地化、渲染等配套服务。 |
| `hosts/` | `run` 检查新局与读档挂载、跨店铺库存引用及组件释放；`shop` 用外部商人和目的地验证店铺隔离、读档与冻结后的回调；`story` 检查订阅寿命与完成事件。 |
| `gameplay/` | `scavenging` 分别装载医疗物品和拾荒规则，核对伤势存读及外部使用钩子。`trade` 单独装配交易工具并检查香水、议价分析与来访快照。每个玩法一个入口。模块迁移后，用该模块和它声明的依赖装配测试。 |
| `adapters/` | 游戏接入，例如从已安装游戏读取物品文本。 |
| `general/` | 跨模块集成、原版对照和实机检查。现有 `item`、`flows` 和 `scenes` 都会装配多个玩法，随各模块迁移逐项拆分。 |

从仓库根目录运行一个模块。使用共享验证工程的套件以完整目录名选择，编译产物和还原缓存按套件隔离。游戏依赖取自本机安装，可用 `-p:GameDir="<游戏目录>"` 指定。

```powershell
dotnet run --project checks/core/components/CoreComponents.csproj -c Release
dotnet run --project checks/core/registration/CoreRegistration.csproj -c Release
dotnet run --project checks/core/runtime/CoreRuntime.csproj -c Release
dotnet run --project checks/base/item/BaseItems.csproj -c Release
dotnet build checks/general/layers/Layers.csproj -c Release -p:Layer=Feature
dotnet build checks/general/layers/Layers.csproj -c Release -p:Layer=Hosts
dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=hosts/shop
dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=base/host-state
dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=gameplay/machines
dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=gameplay/network
dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=gameplay/hydroponic
```

`RunChecks` 启动本次构建生成的程序集，首行打印套件名及产物路径。独立工程和需要启动参数的实机探针使用各自的入口。安装资源及实机核对见[实机检查说明](general/playtest-audit/README.md)。

**启用与停用。** [CI 配置](../.github/workflows/ci.yml)列出长期检查。固定 REV13 排期、台词和目录数量的 `general/story-rev13`、`general/temp-parity` 只在核对对应版本时手动运行。停用旧套件时保留源码，在其 README 记下失效的契约或基线，并从自动运行清单移出。待所属模块迁移，再决定迁移哪些断言或删除套件。仍符合现行契约的失败继续作为回归处理。


核对 101-rev4 的固定目录、数值、资源与原版布局时，从仓库根运行 `dotnet build checks/Validation.csproj -c Release -m:1 -t:RunChecks -p:CheckSuite=general/temp-parity/rev4`，使用该版本的 Managed 引用。
