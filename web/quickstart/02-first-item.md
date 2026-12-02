# 2. 注册第一件物品

接上一篇的 `WorkshopContent`，现在我们来注册一件新物品：**修理扳手（`myfirstmod::item/wrench`）**，给它配上 PNG 图标、名称说明、占格大小、分类和基础价格。

---

## 第一步：准备图片和本地化文本

在你的 Mod 目录下放一张图标文件，例如 `Art/wrench.png`（打包时连同 `MyFirstMod.dll` 和 `manifest.xml` 一起复制进 `Mods/MyFirstMod/Art/wrench.png`）。

所有路径都以你自己的 Mod 安装目录为基准。

### 在 `ConfigureRegistration` 里登记文本和贴图

框架规定了各系统的注册顺序：**资源（贴图、音效）、本地化文本、分类**都比**物品**先执行，所以我们按对应的阶段挂载回调：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace MyFirstMod;

public sealed class WorkshopContent : ContentMod
{
    private static readonly ResourceId WrenchSpriteId =
        new("myfirstmod", "sprite", "wrench_icon");

    private static readonly ResourceId WrenchItemId =
        new("myfirstmod", "item", "wrench");

    public WorkshopContent() : base("myfirstmod") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        // 1. 注册 PNG 图标（框架会在后台线程读取图片文件并交给游戏显示）
        plan.OnRegister(BuiltInFlows.Assets, assets =>
        {
            assets.RegisterSprite(WrenchSpriteId, "Art/wrench.png");
        });

        // 2. 注册多语言文本和物品本身
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            var texts = items.Texts.ForSource(Source);
            texts.Register("en", new Dictionary<string, string>
            {
                ["wrench:name"] = "Workshop Wrench",
                ["wrench:description"] = "A heavy iron wrench used around the counter."
            });
            texts.Register("zh-CN", new Dictionary<string, string>
            {
                ["wrench:name"] = "工坊扳手",
                ["wrench:description"] = "一把结实的铁扳手，平时放在工作台旁边。"
            });

            var nameText = texts.Bind(WrenchItemId, "name");
            var descText = texts.Bind(WrenchItemId, "description");

            // 占格 2x1，装配图像和基础形状
            var def = new ItemDefinition(WrenchItemId, ShapeGrid.Rectangle(2, 1), builder =>
            {
                builder.Add<ShopSpriteReference>(new ShopSpriteReference(WrenchSpriteId));
            })
            {
                DefaultUnitValue = 45,
                NameSource = _ => nameText.Value,
                DescriptionSource = _ => descText.Value
            };

            // 把它放进原版的“工具”分类里（"ps" 会自动转成原版来源 ID）
            var toolCategory = items.Categories.Get(new ResourceId("ps", "category", "tool"));
            def.AddCategory(toolCategory);

            items.Register(def);
        });
    }
}
```

---

## 实现要点说明

1. **命名规则**：所有 ID 均使用 `ResourceId`，写法为 `(来源, 类型, 名字)`，等价于字符串 `"myfirstmod::item/wrench"`。
   - **贴图**类型写 `"sprite"`；
   - **物品**类型写 `"item"`；
   - **原版内容**的来源写 `"ps"`（完整来源名为 `"probablystolen"`，构造时 `"ps"` 会自动规范化）。
2. **占格形状（`ShapeGrid`）**：
   - `ShapeGrid.SingleCell`：1×1 占格；
   - `ShapeGrid.Rectangle(2, 1)`：宽 2 格、高 1 格；
   - 非矩形形状可使用 `new ShapeGrid(width, height, byteArray)`（`1` 表示占用，`0` 表示空位）。
3. **文本绑定（`texts.Bind`）**：
   - 切换界面语言时，`nameText.Value` 会自动解析当前语言对应的文本。
   - 除代码内调用 `Register` 外，也可将本地化表放置于模组目录 `Localization/zh-CN.csv`、`Localization/en.csv`（格式为 `键,文本`），加载器会自动导入。
4. **绑定图标**：
   - 为 `ItemDefinition` 挂载 `ShopSpriteReference` 组件即可提供基础图标；需要随状态变化切换图层时，可使用 [图像渲染管线](/advanced/rendering) 中的状态组件。

---

## 在运行时创建实例

物品注册完成并发布后，只要拿到 `IItemFactory`（例如店铺会话或测试里的工厂），就可以生成实例：

```csharp
IGameItem wrench = factory.Create(new ResourceId("myfirstmod", "item", "wrench"));
```

下一步：[3. 给物品添加能力与扩展原版](/quickstart/03-add-capabilities)
