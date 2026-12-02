# 使用图像

## 一、基本用法（注册本地 PNG 图片）

注册物品图标或机器图标，只需要把 PNG 图片放到自己的 Mod 目录中，然后在 `BuiltInFlows.Assets` 阶段把路径登记上去。框架会在启动加载期间自己解码、创建图标对象，并在游戏主线程中提交给界面。

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

private static readonly ResourceId MySprite = new("myfirstmod", "sprite", "crates/mini");
private static readonly ResourceId MyBgTexture = new("myfirstmod", "texture", "panels/bench");

public override void ConfigureRegistration(RegistrationPlan plan)
{
    plan.OnRegister(BuiltInFlows.Assets, assets =>
    {
        // 路径相对于你这个 Mod 的安装目录（manifest.xml 所在文件夹）
        assets.RegisterSprite(MySprite, "Art/mini_crate.png");
        assets.RegisterTexture(MyBgTexture, "Art/bench_bg.png");
    });

    plan.OnRegister(BuiltInFlows.Items, items =>
    {
        var def = new ItemDefinition(new ResourceId("myfirstmod", "item", "mini_crate"), ShapeGrid.SingleCell, builder =>
        {
            // 把图标和这件物品关联起来
            builder.Add<ShopSpriteReference>(new ShopSpriteReference(MySprite));
        });
        items.Register(def);
    });
}
```

### 覆盖别人注册的图标

同一个 `ResourceId` 只要再次调用 `RegisterSprite` 或 `RegisterTexture`，后一次注册的就会直接替换掉前一次的图（注意依然是**以执行这次注册的 Mod 的安装目录**作为相对路径起点，框架会记下是谁覆盖的）。

### 如果需要代码里直接取图像对象

在内容发布之后（例如进入店铺场景或打开自定义窗口时），可以通过 `AssetCatalog` 读取：

```csharp
Sprite sprite = context.Assets.GetSprite(MySprite);
Texture2D tex = context.Assets.GetTexture(MyBgTexture);
```

---

## 二、接口与内部机制

### `AssetWriter`（`src/feature/assets/AssetCatalog.cs`）

```csharp
public sealed class AssetWriter : ContentContext
{
    public void RegisterSprite(ResourceId id, string path);
    public void RegisterTexture(ResourceId id, string path);
    public void RegisterSprite(ResourceId id, Sprite sprite);
    public void RegisterTexture(ResourceId id, Texture2D texture);
}
```

- 前两个重载接收相对文件路径；后两个重载允许传入内存里已有的 Unity `Sprite` / `Texture2D`。
- 传入的 `id.Kind` 必须分别是 `"sprite"` 或 `"texture"`。

### 后台读取与主线程上传

- **并行读盘**：`PreparingAssets` 阶段中，已声明的本地图片文件会交给最多 `4` 个后台任务并行读取字节，避免卡死游戏主界面。
- **主线程上传**：所有读取完成后，统一在主线程解码图片字节并创建 Unity `Texture2D` 与 `Sprite`。
- **资源清理**：当 Mod 被禁用或 `AssetCatalog.Dispose()` 执行时，未完成的后台读取会被取消，由该目录自行创建出的 Unity 资源对象也会被一起销毁。
- **查询原版既有图集**：通过 `new ResourceId("ps", "sprite", "图集名/精灵名")` 或 `NativeShopSprites` 适配路径可以直接复用原版内置图标（详见高级篇的[图像渲染管线](/advanced/rendering)）。
