# 各玩法系统扩展地图

这一页按**“我想扩展哪一块玩法”**整理了全框架的 9 大功能域。每个板块都会给出常见任务、核心入口以及对应的注册流详情页（点进去可查看该板块的顺序依赖图与每个流的写入器、发布结果类型）。

> 大多数玩法扩展遵循相同套路：在 `ContentMod.ConfigureRegistration(plan)` 中调用 `plan.OnRegister(目标流, writer => { ... })`。若新内容依赖物品定义（例如配方引用物品 RID），对应流通常排在 `BuiltInFlows.Items` 之后；若物品装配需要读取物种/基因，则对应流排在 `BuiltInFlows.Items` 之前。

## 1. 运行入口与公共底座

- **常见需求**：登记贴图/数据文件、音效、设置项、文本特效、物品分类、物品定义、战利品表、场景与自定义提示块。
- **入口页**：[运行入口与公共底座](/reference/flows/foundation/)（共含 `Assets`、`Audio`、`Categories`、`Items`、`ShopLoot.Tables`、`Scenes`、`TooltipBlocks` 等核心流）。

## 2. 开局、玩家与特性

- **常见需求**：添加新局开局剧本、自定义难度分区与预设、声明类型化持久化玩家属性键、新增派系与特性（Perk）及其规则策略。
- **入口页**：
  - [开局与难度](/reference/flows/run/newgame)
  - [玩家与派系](/reference/flows/run/player)
  - [特性（Perk）](/reference/flows/run/perks)

## 3. 营养保鲜与医疗

- **常见需求**：将自定义食品接入冷藏保鲜规则，或搭配医疗敷料组件接口制作包扎与消耗品。
- **入口页**：[营养与保鲜](/reference/flows/survival/nutrition)（医疗用品主要通过物品组件如 `IDressingMaterial`、`DressingUseRules` 装配，详见 [IGameItem 能力表](/reference/hosts/game-item)）。

## 4. 化学与液体体系

- **常见需求**：新增化学物质（沸点、冰点、粒径、毒性、欣快度与色值）、液体反应配方、精制设备配方，以及净水污染物粒度与过滤规则。
- **入口页**：
  - [化学与液体底座](/reference/flows/chemistry/)
  - [净水处理](/reference/flows/chemistry/purifier)
- **配合速查**：[化学品与反应目录](/reference/catalog/chemicals)

## 5. 农牧与生物培育

- **常见需求**：注册动植物基因、水培作物与收获规则、鱼类物种与循环水（RAS）处理、动物围栏行为扩展，以及面向浆果分支的酿酒配方。
- **入口页**：
  - [基因底座](/reference/flows/agriculture/genetics)
  - [水培种植](/reference/flows/agriculture/hydroponics)
  - [水产养殖与 RAS](/reference/flows/agriculture/aquaculture)
  - [畜牧养殖](/reference/flows/agriculture/husbandry)
  - [酿酒](/reference/flows/agriculture/wine)

## 6. 机器、制造与拆解回收

- **常见需求**：编写机器说明书与面板分区、新增模块词条与读数器、添加 3D 打印程序/可编程芯片/制瓶机配方/门禁卡程序，以及（`101-rev4` 起）废旧机器拆解布局与压缩回收配方。
- **入口页**：[机器与通用模块](/reference/flows/industry/machines)、[制造与门禁解序](/reference/flows/industry/manufacturing)；在包含拆解与回收的版本中可在 [注册流总览](/reference/flows/) 进一步进入残骸拆解与回收子板块。

## 7. 枪械与战术装备

- **常见需求**：声明装备挂点布局与叠加贴图点位；在 `101-rev4` 起还可按子板块扩展配件口径与改装点位、枪械拆解配方、弹药复装与黑火药配方、护甲定义及枪械专属委托。
- **入口页**：[枪械与战术装备底座](/reference/flows/firearms/)（更多子板块见 [注册流总览](/reference/flows/)）。

## 8. 店铺经营、交易与订单

- **常见需求**：新增夜间服务、柜台安保策略、通缉令、售货机/小卖部/饮水机商品；添加厂商、议价规则、交易反馈、市场事件、易货与地下交易；扩展目视检查图层与鉴定公会档案；添加订单、供货策略、网络升级、电话联系人与电话服务。
- **入口页**：
  - [店面运营与安保](/reference/flows/commerce/shop)
  - [交易、市场与易货](/reference/flows/commerce/trade)
  - [鉴定与目视检查](/reference/flows/commerce/appraisal)
  - [订单、网络与供货](/reference/flows/commerce/orders)

## 9. 外出、剧情与访客

- **常见需求**：新增外出拾荒目的地、地点事件与隐藏储物箱策略；新增顾客、接待画像、常驻访客权重、剧情事件与角色日程。
- **入口页**：
  - [外出与拾荒](/reference/flows/world/scavenging)
  - [剧情与访客](/reference/flows/world/story)
- **配合速查**：[顾客与访客目录](/reference/catalog/customers)、[网络升级、服务、外出与场景](/reference/catalog/world-and-services)
