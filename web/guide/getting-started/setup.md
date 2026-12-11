# 1. 搭建开发环境与第一个工程

这一套起步教程会带你从零做出一个完整的 **店铺补给包模组（`SupplyPack`）**。跟着 6 篇做完，你会亲手完成：

1. 建好标准 C# 类库与推荐的 `[[assetsRoot]]/` 资源目录
2. 注册一件自定义物品 `supplypack::item/field_ration`
3. 配齐图标、音效与自动导入的多语言 CSV
4. 为物品挂上可存档的剩余份数与数值上限修正
5. 做出悬停详情进度条和双击打开的交互窗口
6. 在店铺宿主 `ShopSession` 上挂载自己的扩展服务

> 本章代码均对应仓库内的可编译示例目录 `examples/SupplyPack/`，面向游戏版本 **`[[gameVersion]]`**。

## 环境准备

编写 ProbablyOverhaul 模组使用标准 C# 类库（目标框架 `netstandard2.1`），全程在代码编辑器中完成，无需 Unity 编辑器：

- **.NET SDK 10.0**（输出目标仍为 `netstandard2.1`）
- 已安装的《Probably Stolen》
- 已启用的 **ProbablyOverhaul** 模组包（位于游戏目录 `Mods/ProbablyOverhaul/`）
- 顺手的 C# IDE（Visual Studio、Rider 或 VS Code + C# Dev Kit）

## 推荐目录结构

在本地新建目录 `SupplyPack/`，按如下约定摆放源码与资源：

```text
SupplyPack/
├── SupplyPack.csproj
├── manifest.xml
├── SupplyPackEntry.cs
├── SupplyIds.cs
├── SupplyPackContent.cs
└── assets/
    ├── drawable/       # 精灵与贴图（PNG）
    ├── audio/          # 音效与音乐（OGG / WAV / MP3）
    ├── i18n/           # 多语言 CSV（en.csv、zh-CN.csv 等）
    └── data/           # 自定义配置与数据文件（JSON / TSV）
```

::: tip 为什么统一放进 `assets/`
游戏原生 `ModLoader` 会自动扫描顶层的 `Textures/`、`Sounds/`、`Localization/` 等目录。将 ProbablyOverhaul 模组资源放进 `[[assetsRoot]]/` 可以与原生扫描隔离，避免图像重复解码；同时框架的默认路径重载与翻译自动导入也围绕这套目录展开。
:::

## 第一步：创建 `SupplyPack.csproj`

在目录根部新建 `SupplyPack.csproj`，并把 `<GameDir>` 改成你的本机安装路径：

<CodeMode>
<template #manual>

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>10</LangVersion>
  </PropertyGroup>

  <PropertyGroup>
    <GameDir>PATH_TO_STEAM\steamapps\common\Probably Stolen</GameDir>
    <ManagedDir>$(GameDir)\Probably Stolen_Data\Managed</ManagedDir>
    <FrameworkModDir>$(GameDir)\Mods\ProbablyOverhaul</FrameworkModDir>
  </PropertyGroup>

  <ItemGroup>
    <Reference Include="Assembly-CSharp;Newtonsoft.Json;UnityEngine.CoreModule">
      <HintPath>$(ManagedDir)\%(Identity).dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="ProbablyOverhaul.Runtime">
      <HintPath>$(FrameworkModDir)\ProbablyOverhaul.Runtime.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

</template>
<template #entry>

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>10</LangVersion>
  </PropertyGroup>

  <PropertyGroup>
    <GameDir>PATH_TO_STEAM\steamapps\common\Probably Stolen</GameDir>
    <ManagedDir>$(GameDir)\Probably Stolen_Data\Managed</ManagedDir>
    <FrameworkModDir>$(GameDir)\Mods\ProbablyOverhaul</FrameworkModDir>
  </PropertyGroup>

  <ItemGroup>
    <Reference Include="Assembly-CSharp;Newtonsoft.Json;UnityEngine.CoreModule">
      <HintPath>$(ManagedDir)\%(Identity).dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="ProbablyOverhaul.Runtime">
      <HintPath>$(FrameworkModDir)\ProbablyOverhaul.Runtime.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Analyzer Include="$(FrameworkModDir)\ProbablyOverhaul.ContentGenerator.dll" />
  </ItemGroup>
</Project>
```

在仓库内联编译时，也可将 `<Analyzer ... />` 替换为 `<Import Project="..\..\generators\ContentEntries.props" />`（参考 `examples/SupplyPackEntryStyle/`）。

</template>
</CodeMode>

`<Private>false</Private>` 表示这些程序集在编译期参与检查，打包输出时沿用游戏进程里已加载的版本。

## 第二步：编写 `manifest.xml`

`manifest.xml` 用来向游戏声明模组 ID、入口 DLL，以及对 `tinyblack.probablyoverhaul` 的前置依赖：

<<< @/../examples/SupplyPack/manifest.xml

- `<ID>` 建议采用 `作者名.模组名` 的全局唯一格式。
- `<Prerequisite>tinyblack.probablyoverhaul</Prerequisite>` 确保框架先于你的模组完成初始化。
- `<Capability>files</Capability>` 允许框架从你的模组目录读取 `[[assetsRoot]]/` 下的贴图、音频、翻译与数据文件。

## 第三步：写出模组入口

ProbablyOverhaul 把“游戏启用入口”与“内容提交清单”拆成两个类：

1. **`IMod` 实现类**：游戏启用模组时执行一次，把你的内容包交给框架。

<<< @/../examples/SupplyPack/SupplyPackEntry.cs

2. **`ContentMod` 子类**：声明模组的短来源名（如 `"supplypack"`），并在 `ConfigureRegistration` 中提交注册。你可以随时通过左侧栏顶部的**注册风格**切换全站示例：

<CodeMode>
<template #manual>

<<< @/../examples/SupplyPack/SupplyPackContent.cs#content-mod-shell

</template>
<template #entry>

<<< @/../examples/SupplyPackEntryStyle/SupplyPackMod.cs

`ContentEntries.AddTo(plan)` 会在编译期把同程序集中所有 `[ContentEntry]` 声明汇总进来，并可在同一方法内继续叠加手动 `plan.OnRegister` 回调。详见 [特性生成注册](/guide/recipes/content-entries)。

</template>
</CodeMode>

::: tip 什么时候要传第二个参数 `manifest`
当 `manifest.xml` 中的 `<ID>`（这里是 `example.supplypack`）与 `ContentMod` 使用的短来源名（这里是 `supplypack`）不一致时，调用 `content.Register(new SupplyPackContent(), manifest)` 建立映射，框架随后才能定位你的目录以读取贴图和 `[[i18nDir]]/*.csv`。
:::

## 第四步：编译并放入 `Mods/`

在工程目录执行：

```bash
dotnet build -c Release
```

然后将以下文件复制到 `<GameDir>/Mods/SupplyPack/`：

```text
Mods/SupplyPack/
├── manifest.xml
├── SupplyPack.dll
└── assets/
```

启动游戏并在模组列表中同时启用 **ProbablyOverhaul** 与 **SupplyPack**，若控制台无报错，最小骨架就跑通了。

## 下一章

骨架已经就绪，接下来我们在 [2. 注册你的第一件物品](/guide/getting-started/first-item) 里定义 `ResourceId`，把野战补给包登记进游戏目录。
