# 设置项

## 一、基本用法（在游戏设置页面添加配置项）

如果你希望玩家能在游戏设置页面开启或调整你提供的功能（例如布尔开关、倍率数值或枚举选项），在 `BuiltInFlows.Settings` 阶段注册即可。

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;

public sealed class WorkshopContent : ContentMod
{
    public static readonly ResourceId AutoCleanId =
        new("myfirstmod", "setting", "auto_clean");

    private Setting<bool> autoCleanSetting;

    public WorkshopContent() : base("myfirstmod") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Settings, settings =>
        {
            var group = settings.RegisterSettingGroup("general");

            autoCleanSetting = settings.RegisterSetting(
                id: "auto_clean",
                defaultValue: false,
                apply: enabled =>
                {
                    // 当设置启动加载或玩家在设置界面点保存生效时执行
                    WorkshopConfig.AutoClean = enabled;
                },
                group: group,
                requiresRestart: false);
        });
    }
}
```

### 将默认开关设为 `false`

为现有玩法新增会调整机制的开关项（如加快机器运行速度或改变原有放置习惯）时，建议将默认值设为 `false`，由玩家在设置页面中按需开启，避免在未通知的情况下改变常规游戏体验。

### 运行时读取或修改设置

拿到注册出来的 `Setting<T>` 或通过 `SettingsRegistry` 按 `ResourceId` 查询：

```csharp
// 读取当前已生效的值
bool current = autoCleanSetting.AppliedValue;

// 也可以修改配置值并应用保存
autoCleanSetting.SetValue(true);
registry.ApplyChanges();
```

---

## 二、核心 API 与数据结构

### `SettingsWriter`（`src/gameplay/registration/SettingsWriter.cs`）

```csharp
public sealed class SettingsWriter : ContentContext
{
    public SettingGroup RegisterSettingGroup(string id, SettingGroup parent = null, TextRef label = null);
    public SettingGroup RegisterSettingGroup(ResourceId id, SettingGroup parent = null, TextRef label = null);
    public Setting<T> Register<T>(Setting<T> setting);
    public Setting<T> RegisterSetting<T>(
        string id,
        T defaultValue,
        Action<T> apply = null,
        SettingGroup group = null,
        bool requiresRestart = false,
        Func<T, bool> validate = null,
        T[] allowedValues = null,
        SettingCodec<T> codec = null);
    public Setting<T> RegisterEnumSetting<T>(
        string id,
        T defaultValue,
        T[] allowedValues,
        Action<T> apply = null,
        SettingGroup group = null,
        bool requiresRestart = false) where T : struct, Enum;
}
```

### `Setting<T>` 与 `SettingsRegistry`（`src/feature/settings/Setting.cs`、`SettingsRegistry.cs`）

- **`Setting<T>`**：
  - `DefaultValue`：默认值
  - `ConfiguredValue`：玩家在界面上改过但尚未点生效的值
  - `AppliedValue`：当前正在生效的值
  - `HasPendingChange` / `NeedsRestart`：是否有未提交修改、是否需要重启
  - `Changed` / `Applied` 事件：值变更或生效时触发
- **`SettingsRegistry`**：
  - `HasStartupApplied`：启动阶段设置是否已应用
  - `EnsureStartupApplied()` / `ApplyStartup()` / `ApplyChanges()`：应用启动配置与保存运行时改动（注意独立宿主场景中也应确保启动设置已先应用，再调用 `ApplyChanges()`）
  - `SaveData()` / `ReadData(JObject)`：把全部配置序列化进或读出 JSON

### 内置编解码器与原版选项菜单映射

框架已经内置了常用基础类型的 JSON 编解码器（`SettingCodecs.Boolean`、`Integer`、`Decimal`、`Float`、`Double`、`Text`、`Enum<T>`）。如果需要保存不可变自定义结构，可以自行构造 `SettingCodec<T>` 传给 `RegisterSetting`。
