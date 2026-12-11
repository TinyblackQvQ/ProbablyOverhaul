---
layout: home

hero:
  name: ProbablyOverhaul
  text: 一步步编写你的模组
  tagline: 从零构建第一个可运行模组，再按场景与功能域查阅完整参考索引。
  actions:
    - theme: brand
      text: 开始教程
      link: /guide/getting-started/setup
    - theme: alt
      text: 玩法扩展地图
      link: /guide/recipes/extending-gameplay
    - theme: alt
      text: 参考索引
      link: /reference/flows/

features:
  - title: 6 步做出完整模组
    details: 围绕官方可编译示例 SupplyPack，从建工程、注册物品、配资源多语言，一路写到存档状态、提示栏与交互窗口。
  - title: 约定优先的资源目录
    details: 统一将资源放进 assets/（drawable、audio、i18n、data），支持单参数默认贴图路径与多语言 CSV 自动导入，也随时允许显式路径。
  - title: 组合式宿主与组件
    details: 用精确接口契约向 GameRun、Player、ShopSession、ShopVisit 与 IGameItem 挂载能力，模组之间安全叠加、互不抢占基类。
  - title: 可筛选的完整参考索引
    details: 按 9 大功能域分页整理全部注册流、宿主公开契约、带搜索与分页的内置物品清单以及公开 API 签名。
---

## 30 秒预览：注册一件带自定义能力的物品

下面是一个真实参与编译的片段（节选自 `examples/SupplyPack/`）——先集中声明 `ResourceId`，再在 `BuiltInFlows.Items` 阶段提交物品定义与组件：

<<< @/../examples/SupplyPack/SupplyIds.cs#resource-ids

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-items

准备好动手了吗？直接前往 [1. 搭建开发环境与第一个工程](/guide/getting-started/setup)。
