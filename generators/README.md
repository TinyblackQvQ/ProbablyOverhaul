# 用特性登记 Mod 内容

在 Mod 的项目中照常引用 ProbablyOverhaul，再导入本目录的 `ContentEntries.props`。路径相对于 Mod 的项目文件。使用 `dotnet build` 时，项目会用本机 .NET SDK 的 Roslyn 编译并加载生成器。本仓库 CI 使用 `global.json` 固定的 .NET SDK 10.0.405 验证生成器；源码语言版本为 C# 10，Mod 目标仍是 netstandard2.1。随游戏分发的仍是 Mod DLL 及其运行时依赖。

```xml
<Import Project="../ProbablyOverhaul/generators/ContentEntries.props" />
```

已取得与本机 SDK 相匹配的生成器 DLL 时，也可通过项目的 `<Analyzer Include="路径/ProbablyOverhaul.ContentGenerator.dll" />` 引入。

在 Mod 入口接入一次本程序集生成的清单。可在同一方法中继续声明自有流程，以及需要显式控制的 Register 和 Post 回调。

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Generated;

public sealed class WorkshopMod : ContentMod
{
    public WorkshopMod() : base("workshop") { }
    public override void ConfigureRegistration(RegistrationPlan plan) => ContentEntries.AddTo(plan);
}
```

下列两个声明可以分别放在自己的文件中。同一个适配器接收一组声明，`ItemEntries` 将整组绑定到一次物品 Register 回调。执行时下面两件物品的 ID 分别是 `workshop::item/wrench` 和 `workshop::item/trays/large`。

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

[ContentEntry(typeof(ItemEntries), "wrench")]
public sealed class Wrench : ItemDefinition
{
    public Wrench(ResourceId id) : base(id) { }
}

internal static class Trays
{
    [ContentEntry(typeof(ItemEntries), "trays/large")]
    internal static ItemDefinition Large(ResourceId id) =>
        new(id, builder => builder.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(3, 1))));
}
```

类需要有清单可访问的 `(ResourceId)` 构造函数。静态工厂可接收一个 `ResourceId`，也可无参，返回值需可隐式转换为适配器接收的类型。物品工厂须返回具有声明 ID 的定义。`internal` 成员可供同一程序集的清单调用。

## 接入自定义流程

流程提供方公开一个实现 `IContentEntryAdapter<T>` 的具体类型和可访问的无参构造函数。`T` 是声明的工厂产物。例如种子包流程接收包名和种子数，适配器可以选择 `T = int`。

```csharp
public sealed class SeedPackEntries : IContentEntryAdapter<int>
{
    public void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<int>> entries)
    {
        string source = plan.Source;
        plan.OnRegister(SeedPacksMod.Packs, packs => {
            foreach (var entry in entries)
            {
                var id = new ResourceId(source, "item", entry.LocalId);
                packs.Add(entry.LocalId, entry.Create(id));
            }
        });
    }
}

// 另一个 Mod 在自己的内容目录中声明
internal static class OrchardPacks
{
    [ContentEntry(typeof(SeedPackEntries), "spring")]
    internal static int SpringSeeds() => 3;
}
```

适配器在 `Bind` 中选择流程与阶段，在对应回调内调用工厂，再通过该流程的 writer 提交。按表格生成的条目也可在手写回调中循环提交。

每个启用工具的程序集生成一份内部清单。调用 `AddTo(plan)` 的 Mod 提供本次来源。一个程序集内有多个 Mod 入口时，应由拥有这份清单的入口调用一次。生成器对适配器类型名和组内本地 ID 使用固定的字符串顺序（Ordinal）。同一程序集内同一适配器的重复 ID 会定位到所有冲突声明。不同 Mod 的覆盖沿用流程原有语义。

编译时收集标记并生成直接调用。加载时每个适配器读取本组的只读声明列表；列表和工厂委托可复用，物品定义在每批注册时创建。加载工作量随声明数量增长。游戏帧更新、悬停和物品查询均无需发现特性或扫描程序集。
