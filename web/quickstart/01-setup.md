# 1. 搭建第一个 Mod 工程

ProbablyOverhaul 模组使用标准 C# 类库（目标框架 `netstandard2.1`）编写，不需要安装 Unity 编辑器。

你需要准备：
- 仓库 `global.json` 指定的 **.NET 10 SDK**（Mod 仍以 `netstandard2.1` 为目标，验证程序使用 `net10.0`）
- 本机安装好的《Probably Stolen》
- 已安装的 **ProbablyOverhaul** 模组包（位于游戏目录的 `Mods/ProbablyOverhaul/`）

---

## 第一步：建立类库项目

新建一个目录（例如 `MyFirstMod`），在里面创建 `MyFirstMod.csproj`：

游戏和 `ProbablyOverhaul` 运行时程序集已在主进程中加载，以上引用均需设置 `<Private>false</Private>`，编译时仅作编译期引用而不随 Mod 重复输出 DLL 副本。

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>10</LangVersion>
  </PropertyGroup>

  <PropertyGroup>
    <!-- 修改为本机实际安装目录 -->
    <GameDir>F:\Steam\steamapps\common\Probably Stolen</GameDir>
    <ManagedDir>$(GameDir)\Probably Stolen_Data\Managed</ManagedDir>
    <FrameworkModDir>$(GameDir)\Mods\ProbablyOverhaul</FrameworkModDir>
  </PropertyGroup>

  <ItemGroup>
    <!-- 仅作编译期引用，不随 Mod 打包 -->
    <Reference Include="Assembly-CSharp">
      <HintPath>$(ManagedDir)\Assembly-CSharp.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="Newtonsoft.Json">
      <HintPath>$(ManagedDir)\Newtonsoft.Json.dll</HintPath>
      <Private>false</Private>
    </Reference>

    <!-- 引用 ProbablyOverhaul 运行时程序集 -->
    <Reference Include="ProbablyOverhaul.Runtime">
      <HintPath>$(FrameworkModDir)\ProbablyOverhaul.Runtime.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

---

## 第二步：写模组清单 `manifest.xml`

在项目根目录创建 `manifest.xml`，声明你的模组 ID，并把 `tinyblack.probablyoverhaul` 写成前置依赖：

```xml
<?xml version="1.0" encoding="utf-8"?>
<Manifest>
  <ID>yourname.myfirstmod</ID>
  <Name>MyFirstMod</Name>
  <Author>YourName</Author>
  <ModVersion>0.1.0</ModVersion>
  <Description>我的第一个 ProbablyOverhaul 模组。</Description>
  <Prerequisites>
    <Prerequisite>tinyblack.probablyoverhaul</Prerequisite>
  </Prerequisites>
  <Assemblies>
    <Assembly>MyFirstMod.dll</Assembly>
  </Assemblies>
  <Capabilities>
    <Capability>files</Capability>
  </Capabilities>
</Manifest>
```

---

## 第三步：写出 Mod 入口与内容注册类

在 ProbablyOverhaul 中，把游戏里的启用回调（`IMod.OnEnable`）和内容注册类（`ContentMod`）分开来写：

新建 `MyFirstModEntry.cs`：

```csharp
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;

namespace MyFirstMod;

// 1. 这是游戏加载模组时调用的入口
public sealed class MyFirstModEntry : IMod
{
    public void Init(ModManifest manifest) { }

    public void OnEnable()
    {
        // 从框架服务里取出内容注册器，把自己的 ContentMod 交上去
        var content = ModHelper.Lookup<InstalledGameContent>(
            InstalledGameContent.ModId,
            InstalledGameContent.ServiceKey);

        content.Register(new WorkshopContent());
    }

    public void OnDisable() { }
}

// 2. 这是专门负责“向框架提交物品、配方、角色等内容”的类
public sealed class WorkshopContent : ContentMod
{
    // 第一个参数是你的短来源名，注意全局唯一、全小写
    public WorkshopContent() : base("myfirstmod") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        // 下一篇教程会在这里注册物品和能力
    }
}
```

## 第四步：编译并放到游戏里测试

执行：

```powershell
dotnet build -c Release
```

把编译出的 `bin/Release/netstandard2.1/MyFirstMod.dll` 和 `manifest.xml` 复制到：

```text
<游戏目录>\Mods\MyFirstMod\
  ├── manifest.xml
  └── MyFirstMod.dll
```

打开游戏，在模组管理里同时启用 **ProbablyOverhaul** 与 **MyFirstMod** 并按提示重启。没有报错，就说明骨架已经通了。

---

## 进阶可选：使用特性 `[ContentEntry]` 自动收集注册项

当物品与配方数量较多时，可引入框架源码生成器，免去在 `ConfigureRegistration` 中逐条手写注册调用：

1. 在 `.csproj` 中导入 `ContentEntries.props`（或引用 `ProbablyOverhaul.ContentGenerator.dll`）：
   ```xml
   <Import Project="路径/ProbablyOverhaul/generators/ContentEntries.props" />
   ```
2. 在 `ConfigureRegistration` 中添加 `ContentEntries.AddTo(plan);`（位于 `ProbablyOverhaul.Generated` 命名空间）。
3. 将 `[ContentEntry(typeof(ItemEntries), "wrench")]` 标注在对应类或工厂方法上，编译时将自动收集注册入口。

入门阶段建议优先在 `ConfigureRegistration` 中显式注册以便梳理流程。

下一步：[2. 注册第一件物品](/quickstart/02-first-item)
