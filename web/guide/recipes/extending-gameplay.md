# 各玩法系统扩展地图

按业务线快速定位对应的单主题教程与注册流参考索引。

> 大多数扩展在 `ContentMod.ConfigureRegistration(plan)` 中使用注册式 `plan.OnRegister(目标流, writer => ...)` 接入；`ItemEntries`、`PlantGeneEntries` 与 `AnimalGeneEntries` 同时支持 [生成式注册](/guide/recipes/content-entries)。

## 农业（含酿酒）

- **教程**：[植物基因](/guide/agriculture/plant-genes) → [水培作物](/guide/agriculture/crops) → [水培机与营养液](/guide/agriculture/hydroponics-machine) → [DNA 光盘与基因仪](/guide/agriculture/gene-tools)
- **酿酒**：[酒液与原料](/guide/agriculture/wine/ingredients) → [酿酒配方](/guide/agriculture/wine/recipes) → [酒瓶与酒架](/guide/agriculture/wine/bottles-and-racks)
- **参考索引**：[基因底座](/reference/flows/agriculture/genetics)、[水培种植](/reference/flows/agriculture/hydroponics)、[酿酒](/reference/flows/agriculture/wine)

## 畜牧业（含水产养殖）

- **教程**：[动物基因](/guide/livestock/animal-genes) → [围栏与移动规则](/guide/livestock/enclosures) → [繁殖与血清](/guide/livestock/breeding) → [饲料设备](/guide/livestock/feeding) → [屠宰与收获处理](/guide/livestock/processing)
- **水产养殖**：[鱼种与鱼苗](/guide/livestock/aquaculture/species) → [循环水养殖机](/guide/livestock/aquaculture/ras)
- **参考索引**：[基因底座](/reference/flows/agriculture/genetics)、[畜牧养殖](/reference/flows/agriculture/husbandry)、[水产养殖与 RAS](/reference/flows/agriculture/aquaculture)

## 化学与净水

- **教程**：[容器](/guide/chemistry/containers) → [化学物质](/guide/chemistry/chemicals) → 化学反应（[物品转换](/guide/chemistry/reactions/item-conversion)、[热交换反应](/guide/chemistry/reactions/thermal)、[配方反应](/guide/chemistry/reactions/recipes)）→ 化学机器（[搅拌机](/guide/chemistry/machines/blender)、[加热板](/guide/chemistry/machines/heating-plate)、[蒸发器](/guide/chemistry/machines/evaporator)、[成型机](/guide/chemistry/machines/finisher)）→ 净水（[物质孔径](/guide/chemistry/purifier/particle-size)、[过滤器](/guide/chemistry/purifier/filters)、[水分收集器](/guide/chemistry/purifier/moisture-farm)、[净水器](/guide/chemistry/purifier/purifier-machine)）
- **参考索引**：[化学与液体底座](/reference/flows/chemistry/)、[净水处理](/reference/flows/chemistry/purifier)、[化学品与反应目录](/reference/catalog/chemicals)

## 制造（含 3D 打印、回收与枪械）

- **冶炼**：[金属材料与纯度](/guide/manufacturing/metals) → [熔炉](/guide/manufacturing/furnace)
- **3D 打印与门禁**：[打印程序](/guide/manufacturing/printing/programs)、[可编程打印芯片](/guide/manufacturing/printing/programmable-chips)、[3D 打印机](/guide/manufacturing/printing/printer)、[瓶子打印机](/guide/manufacturing/printing/bottle-printer)、[配件打印与装配编辑器](/guide/manufacturing/printing/gun-mods)、[密钥卡解密器](/guide/manufacturing/printing/desequencer)、[破解空白密钥卡](/guide/manufacturing/printing/hacked-keycard)
- **回收与拆解（`101-rev4`）**：[回收机](/guide/manufacturing/recycling/recycler)、[自动拆解机](/guide/manufacturing/recycling/deconstructor)、[材料压块工具](/guide/manufacturing/recycling/compactors)、[废旧机器打捞](/guide/manufacturing/recycling/salvage)
- **枪械与战术装备**：[枪械插槽与外观定位](/guide/manufacturing/firearms/sockets)、[弹药复装](/guide/manufacturing/firearms/reloading)、[枪械拆解](/guide/manufacturing/firearms/disassembly)、[枪械订单与许可芯片](/guide/manufacturing/firearms/orders-and-permits)、[防弹护甲与插板](/guide/manufacturing/firearms/armor)
- **参考索引**：[制造与门禁解序](/reference/flows/industry/manufacturing)、[枪械与战术装备](/reference/flows/firearms/)

## 机器与自动化

- **教程**：[工作台与槽位框架](/guide/machines/workstations)、[电力与供能](/guide/machines/power)、[本地反应堆与升级](/guide/machines/reactor)、[机器模块与词缀](/guide/machines/modules)、[漏斗与物流路由](/guide/machines/hopper)、[仓储协调器](/guide/machines/storage-coordinator)、[重打包机](/guide/machines/repackager)
- **参考索引**：[机器与通用模块](/reference/flows/industry/machines)

## 交易与柜台

- **教程**：[物品交易与定价](/guide/trade/pricing)、[议价](/guide/trade/bargaining)、[以物易物](/guide/trade/barter)、[物品鉴定](/guide/trade/appraisal)、[柜台治安与违禁品](/guide/trade/security)、[通缉公告与抓捕](/guide/trade/wanted)
- **参考索引**：[店面运营与安保](/reference/flows/commerce/shop)、[交易、市场与易货](/reference/flows/commerce/trade)、[鉴定与目视检查](/reference/flows/commerce/appraisal)、[订单、网络与供货](/reference/flows/commerce/orders)

## 玩家、店铺与外出剧情

- **玩家与开局**：[开局剧本](/guide/player-shop/scenarios)、[难度系统](/guide/player-shop/difficulty)、[玩家属性](/guide/player-shop/player-properties)、[特性](/guide/player-shop/perks)、[随身背包与手持槽](/guide/player-shop/inventory)
- **店铺与市场**：[店铺会话与区域](/guide/player-shop/shop-session)、[市场日历与事件](/guide/player-shop/market-calendar)、[掉落表与货箱](/guide/player-shop/loot-tables)、[夜间服务](/player-shop/night-services)
- **外出与剧情**：[外出地点](/guide/player-shop/destinations)、[外出事件与拾荒](/guide/player-shop/outing-events)、[顾客定义与来访](/guide/player-shop/customers)、[剧情事件与日程](/guide/player-shop/story-events)
- **参考索引**：[开局与难度](/reference/flows/run/newgame)、[外出与拾荒](/reference/flows/world/scavenging)、[剧情与访客](/reference/flows/world/story)、[营养与保鲜](/reference/flows/survival/nutrition)
