# 特性生成注册

当模组包含几十件物品、化学物质或基因定义时，把全部注册调用塞进同一个 `ContentMod` 文件会让入口迅速膨胀。ProbablyOverhaul 配套提供了编译期源码生成器 `ProbablyOverhaul.ContentGenerator`：你可以用 `[ContentEntry(typeof(适配器), "本地ID")]` 把每个定义分散到各自的文件中，入口只需调用一行 `ContentEntries.AddTo(plan)`。

你可以随时通过左侧栏顶部的**注册风格**切换按钮，在教程页面的**手动注册**与**特性生成**写法间同步切换；两种方式可在同一个 `ConfigureRegistration(RegistrationPlan plan)` 中自由混用。

> 本页完整可编译工程位于 `examples/SupplyPackEntryStyle/`。

## 两种写法怎么选

| 场景 | 推荐写法 | 原因 |
| :--- | :--- | :--- |
| 内容数量少、或按配置表循环批量生成 | 手动注册 `plan.OnRegister` | 直接写循环与局部共享变量，结构最紧凑 |
| 需要修改已有内容（`OnPostRegister`）或调整流顺序 | 手动注册 `plan.OnPostRegister` | 显式控制依赖阶段与先后关系 |
| 同类物品 / 化学物质 / 基因很多，希望一物一文件 | 特性生成 `[ContentEntry]` | 新增文件即可自动接入清单，免去反复编辑总入口 |

## 第一步：在 `.csproj` 中启用生成器

使用独立编译工程时，将生成器 DLL 作为 `<Analyzer>` 加入项目（源码语言版本为 C# 10，输出目标仍为 `netstandard2.1`，随模组发布的仍是模组 DLL 本身）：

```xml
<ItemGroup>
  <Analyzer Include="$(FrameworkModDir)\ProbablyOverhaul.ContentGenerator.dll" />
</ItemGroup>
```

在仓库内联编译时，直接导入 `generators/ContentEntries.props`：

```xml
<Import Project="..\..\generators\ContentEntries.props" />
```

## 第二步：在 `ContentMod` 中接入生成清单

调用 `ProbablyOverhaul.Generated.ContentEntries.AddTo(plan)`，把当前程序集中声明的全部条目按当前模组的 `Source` 绑定到注册计划：

<<< @/../examples/SupplyPackEntryStyle/SupplyPackMod.cs

同一方法内可以继续编写常规的 `plan.OnRegister(...)` 与 `plan.OnPostRegister(...)`。当一个程序集包含多个 `ContentMod` 入口时，由负责该批内容的入口调用一次 `AddTo(plan)`。

## 第三步：声明内容条目

`[ContentEntry(typeof(TAdapter), localId)]` 支持两种声明形式（同程序集内的 `internal` 类型与静态方法同样会被收集）：

### 1. 类型构造函数形式

类型需提供可访问的 `(ResourceId)` 构造函数：

<<< @/../examples/SupplyPackEntryStyle/FieldRationItem.cs

上例在 `Source = "supplypack"` 下会自动生成 `supplypack::item/field_ration`。

### 2. 静态工厂方法形式

静态方法可接收一个 `ResourceId` 参数或无参数，返回值可隐式转换为适配器声明的目标类型 `T`：

<<< @/../examples/SupplyPackEntryStyle/SupplyItems.cs

使用 `ItemEntries` 时，工厂返回的 `ItemDefinition.Id` 必须与传入的 `id` 一致。

## 内置适配器

框架当前内置 `3` 个即用适配器：

| 适配器类型 | 命名空间 | 工厂产物类型 `T` | 绑定注册流 | 拼装出的 `ResourceId` |
| :--- | :--- | :--- | :--- | :--- |
| `ItemEntries` | `ProbablyOverhaul.Content` | `ItemDefinition` | `BuiltInFlows.Items` | `<source>::item/<localId>` |
| `PlantGeneEntries` | `ProbablyOverhaul.Agriculture` | `IPlantGene` | `AgricultureFlows.PlantGenes` | `<source>::plant_gene/<localId>` |
| `AnimalGeneEntries` | `ProbablyOverhaul.Agriculture` | `IAnimalGene` | `AgricultureFlows.AnimalGenes` | `<source>::animal_gene/<localId>` |

## 为其他注册流编写自定义适配器

任何注册流都可以通过实现 `IContentEntryAdapter<T>`（并提供可访问的无参构造函数）接入 `[ContentEntry]`。如果条目的构建过程需要访问注册流写入器（例如 `ChemicalWriter` 或 `ItemWriter.Chemistry`），直接把 `T` 设为 `Action<TWriter, ResourceId>` 即可。

### 示例 A：化学物质适配器 `ChemicalEntries`

<<< @/../examples/SupplyPackEntryStyle/ChemicalEntries.cs

随后在任意文件中登记化学物质：

<<< @/../examples/SupplyPackEntryStyle/HerbalSapEntry.cs

### 示例 B：转发 `ItemWriter` 的 `ItemSetupEntries`

内置 `ItemEntries` 只向工厂传入 `ResourceId`；装配容器、读取分类或挂载共享组件需要访问 `ItemWriter` 时，可以定义如下轻量适配器：

<<< @/../examples/SupplyPackEntryStyle/ItemSetupEntries.cs

容器条目即可直接读取 `items.Chemistry` 并挂载 `ILiquidCapacity`：

<<< @/../examples/SupplyPackEntryStyle/RawBeakerEntry.cs

## 排序规则、冲突检查与运行时开销

- **确定性顺序**：生成代码在编译期按适配器类型名与本地 ID 的 `Ordinal` 顺序静态展开，每次加载顺序一致。
- **重复 ID 诊断**：同一程序集、同一适配器下声明了重复的 `localId` 时，编译阶段直接报错并定位到所有冲突位置；跨模组的覆盖语义与对应注册流一致。
- **编译期绑定**：条目收集与委托绑定在编译期完成，加载阶段按声明数量线性注册，游戏每帧更新、悬停提示与物品查询阶段直接沿用已冻结的注册表，零反射扫描。

## 相关页面

- [1. 搭建环境与第一个工程](/guide/getting-started/setup)
- [2. 注册你的第一件物品](/guide/getting-started/first-item)
- [注册流总览](/reference/flows/)
