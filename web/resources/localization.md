# 使用本地化文本

PO 本体恢复 REV13 文本时，框架资源字段按原版命名规则或 `assets/i18n/vanilla-map.tsv` 取值。多个字段可以共用同一原版词条。`assets/i18n/<语言>.csv` 只补该语言缺失的文案，已有原文的字段直接使用该语言的原版文本。

## 一、基本用法（文本注册与切换语言）

写 Mod 时有两种放多语言文案的办法，小段代码里可以直接写字典，条数多了直接放 CSV 文件。

### 方法 1：在注册回调里绑定并提交文本

```csharp
var itemId = new ResourceId("myfirstmod", "item", "energy_bar");

plan.OnRegister(BuiltInFlows.Items, items =>
{
    var catalog = items.Texts.ForSource(Source);
    catalog.Register("en", new Dictionary<string, string>
    {
        ["energy_bar:name"] = "Energy Bar",
        ["energy_bar:description"] = "Restores stamina during long shifts."
    });
    catalog.Register("zh-CN", new Dictionary<string, string>
    {
        ["energy_bar:name"] = "能量棒",
        ["energy_bar:description"] = "长时间守店时补充体力。"
    });

    // 绑定出一个 TextRef 引用，读取 .Value 时会自动取当前语言
    TextRef name = catalog.Bind(itemId, "name", fallback: "Energy Bar");
    TextRef desc = catalog.Bind(itemId, "description");
});
```

注意在 `TextCatalog.Register` 里写的键名格式是 **`本地资源名:字段名`**（或者使用 `itemId` 对应的本地路径），`catalog.Bind(itemId, "name")` 会把 `myfirstmod::item/energy_bar` 与字段 `"name"` 关联到同一条本地化条目。

### 方法 2：放 CSV 文件自动导入

在你的 Mod 安装目录下建 `Localization/` 文件夹：

```text
Mods/MyFirstMod/Localization/
  ├── en.csv
  └── zh-CN.csv
```

两列格式即可（带表头或键值对）：

```csv
item/energy_bar:name,能量棒
item/energy_bar:description,长时间守店时补充体力。
```

### 在对话框、右键动作等场合使用 `DialogueText`

游戏内的菜单按钮、NPC 对话和夜报普遍接收 `DialogueText`（位于 `ProbablyOverhaul.Dialogue`）。你可以把 `TextRef` 直接隐式转成 `DialogueText`，也可以传带格式占位符的键：

```csharp
TextRef notify = catalog.Bind(new ResourceId("myfirstmod", "ui", "paid"), "msg", "Paid {0} credits");
DialogueText line = notify; // 隐式转换
```

---

## 二、接口与内部构造

### `TextRef` 与 `TextCatalog`（`src/feature/i18n/TextRef.cs`、`src/feature/i18n/TextCatalog.cs`）

```csharp
public sealed class TextRef
{
    public string LocalKey { get; }
    public string FullKey { get; }
    public string Value { get; }
    public string Format(params object[] arguments);
}

public sealed class TextCatalog : ITextLookup
{
    public string Source { get; }
    public TextRef Bind(ResourceId resource, string field);
    public TextRef Bind(ResourceId resource, string field, string fallback);
    public void Register(string locale, IEnumerable<KeyValuePair<string, string>> texts, bool replace = false);
    public bool TryGet(string localKey, out string value);
    public string Get(string localKey);
    public void RemoveLanguage(string locale);
}
```

- `TextRef` 保存对本地化词条的动态查找引用，而非初始化时拷贝出的固定字符串；读取 `Value` 时会即时按当前激活语言查表，切换语言后无需重建 `TextRef` 实例。
- 查找顺序为：**当前选定语言 → 默认语言（`"en"`）→ 注册时提供的 `fallback` → 本地键名本身**。

### `I18n` 与语言切换通知（`src/feature/i18n/I18n.cs`、`ILanguageRoot.cs`）

```csharp
public sealed class I18n : IDisposable
{
    public string DefaultLocale { get; }
    public string Locale { get; private set; }
    public int Revision { get; private set; }

    public TextCatalog ForSource(string source);
    public TextRef Bind(ResourceId resource, string field);
    public TextRef Bind(string fullKey);
    public bool SetLocale(string locale);
    public void Publish();
    public IDisposable MountRoot(ILanguageRoot root);
}
```

- 如果你的 UI 控件自己缓存了翻译后的文本，可以让界面根对象实现 `ILanguageRoot` 并通过 `MountRoot(this)` 挂载；玩家在菜单里切语言时，框架会调用 `OnLanguageChanged(LanguageChange change)` 通知你清除缓存。
- 记得不再使用时销毁 `MountRoot` 返回的 `IDisposable` 句柄（比如在窗口关闭回调里调用 `.Dispose()`）。
