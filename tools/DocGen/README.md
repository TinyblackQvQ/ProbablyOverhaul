# ProbablyOverhaul.DocGen

从当前分支源码与离线加载的 `BaseGameContent` 自动生成 `web/reference/` 参考索引与 `web/.vitepress/reference-sidebar.generated.mjs`：

- `web/reference/flows/`：按 `domain-map.json` 定义的 9 大功能域及子板块分页索引，按 `Flow.Id` 去重别名，附 `Define` 来源与局部顺序图。
- `web/reference/hosts/`：`GameRun`、`Player`、`ShopSession`、`ShopVisit` 与 `IGameItem` 的组件挂载契约表（物品页区分显式注册能力与自动收集被动接口）。
- `web/reference/catalog/`：离线加载 `BaseGameContent` 导出的内置物品、分类、化学品与反应、顾客、开局/难度/特性/玩家属性、网络升级/服务/外出与场景 RID 清单。
- `web/reference/api/`：由 Roslyn 从 `src/{core,base,feature,hosts,gameplay}` 提取的 `public` 类型签名与 XML 文档摘要。

## 用法

在仓库根目录执行（`ManagedDir` 也可通过 `.env` 的 `GAME_DIR` / `MANAGED_DIR` 提供）：

```powershell
dotnet run --project tools/DocGen/DocGen.csproj -c Release -p:ManagedDir="<path-to-Managed>"
```

仅校验现有生成文件是否与源码同步（不写入磁盘，有漂移或残留文件时返回非零退出码）：

```powershell
dotnet run --project tools/DocGen/DocGen.csproj -c Release -p:ManagedDir="<path-to-Managed>" -- --check
```
