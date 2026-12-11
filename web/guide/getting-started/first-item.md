# 2. 注册你的第一件物品

在 ProbablyOverhaul 中，所有内容（物品、贴图、音效、分类、配方、顾客等）都遵循同一套节奏：

1. 先给内容分配一个稳定的 `ResourceId`（简称 `RID`）。
2. 在 `ConfigureRegistration(RegistrationPlan plan)` 里选择对应的注册流。
3. 在回调中使用该流提供的专用写入器提交定义。

当前游戏版本 **`[[gameVersion]]`** 共开放 **`[[counts.flows]]`** 个有序注册流，这一章我们先接触最常用的 3 个：`BuiltInFlows.Assets`、`BuiltInFlows.Categories` 和 `BuiltInFlows.Items`。

## 第一步：集中定义 `ResourceId`

`ResourceId` 由三段组成：`new ResourceId(source, kind, id)`，写成文本就是 `source::kind/id`。建议新建 `SupplyIds.cs` 把所有常量放在一起，避免到处手敲字符串：

<<< @/../examples/SupplyPack/SupplyIds.cs

- `source`：你的模组短来源名（如 `"supplypack"`），内置游戏来源 `[[vanillaSource]]` 简写为 `ps`（文本前缀 `[[vanillaPrefix]]`）。
- `kind`：资源类型，写入器会在注册时校验（例如物品必须为 `"item"`，精灵必须为 `"sprite"`）。
- `id`：来源内的唯一名称，允许用 `/` 按子目录分组（如 `"items/field_ration"`）。

## 第二步：注册自定义分类

分类阶段在物品阶段之前执行。调用 `categories.RegisterCategory` 登记自己的分类 `supplypack::category/shift_supply`：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-category

框架会自动把分类的显示名绑定到本地化键 `category/shift_supply:name`，在未提供译文时回退为去下划线后的英文名。

## 第三步：注册物品定义

现在把 `supplypack::item/field_ration` 提交到 `BuiltInFlows.Items`：

<CodeMode>
<template #manual>

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-items

</template>
<template #entry>

内容数量较多时，直接把每件物品拆成独立文件并用 `[ContentEntry]` 标注，来源名与 `kind`（`"item"`）由 `ItemEntries` 自动拼装为 `supplypack::item/field_ration`：

<<< @/../examples/SupplyPackEntryStyle/FieldRationItem.cs

也可以用静态工厂方法把同类简单物品放在同一个静态类中：

<<< @/../examples/SupplyPackEntryStyle/SupplyItems.cs

需要在注册时访问 `ItemWriter`（如绑定分类、本地化或共享精灵）时，可继续手写 `plan.OnRegister`，或编写一个接收 `Action<ItemWriter, ResourceId>` 的自定义适配器，详见 [特性生成注册](/guide/recipes/content-entries)。

</template>
</CodeMode>

逐段拆开看手动注册回调中发生了什么：

- **定义与实例工厂**：`new ItemDefinition(id, ShapeGrid.Rectangle(2, 1), builder => ...)` 描述这是一件占格 **2×1** 的物品。每次游戏真正创建一件新补给包（或读档还原它）时，都会执行一次 `builder` 回调，为该实例装上独立组件。
- **名称与基础价**：`DefaultName` 与 `DefaultUnitValue` 给出默认英文名与基础价值；`NameSource` 指向 `TextRef`，读取 `.Value` 时实时返回当前语言文本。
- **加入分类**：`items.Categories.Get(SupplyIds.SupplyCategory)` 取出上一步登记好的分类并挂到物品定义上。
- **共享组件**：`items.SetSharedComponent(...)` 挂载的是所有补给包实例**共用一份**的只读数据（例如这里的图标引用 `ShopSpriteReference`），省去每个实例重复分配。

::: warning 别把物品实例放进字段里复用
每个可持有可变状态的组件实例（例如这里的 `FieldRationCharge`）都必须在 `builder => { ... }` 回调内 `new` 一份，交给单个物品独占。多个实例共享的状态无关对象才实现 `ISharableComponent` 并通过 `SetSharedComponent` 注册。
:::

## 在 `reference/` 中核对内置 ID

想给自己的物品挂上原版已有分类（比如 `food`、`medical`、`contraband`），或仿照某件原版物品的组件组合时，直接查阅：

- [内置物品目录](/reference/catalog/items)：共 `[[counts.items]]` 件内置物品，支持按 RID、名称、分类与公开能力筛选并一键复制 ID。
- [物品分类目录](/reference/catalog/categories)：查看全部 `[[counts.categories]]` 个内置分类。

## 这一步完成了什么

- 用 `SupplyIds` 统一管理模组与原版的 `ResourceId`。
- 理解了 `ItemDefinition`（共享配方）与 `builder`（逐实例装配）的分工。
- 将 `supplypack::item/field_ration` 与分类、图标引用和本地化句柄串联起来。

## 下一章

物品已经引用了贴图 `SupplyIds.RationSprite` 和多语言词条，接下来到 [3. 贴图、音效与多语言](/guide/getting-started/assets-and-i18n) 把资源文件放到位并接上 `[[i18nDir]]/*.csv` 自动导入。
