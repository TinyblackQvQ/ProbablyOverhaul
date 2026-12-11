# 3. 贴图、音效与多语言

这一章把上一章引用到的外部文件补齐：精灵贴图、音效、自定义数据与多语言 CSV。

所有路径都以**模组根目录**（`manifest.xml` 所在文件夹）为起点。如果使用了多版本构建目录 `ActiveBuild`，放入构建子目录中的同名相对路径会自动覆盖根目录文件。

## 约定目录一览

| 资源类型 | 推荐目录 | 登记方式 |
| :--- | :--- | :--- |
| 精灵与贴图（PNG） | `[[drawableDir]]/` | 在 `BuiltInFlows.Assets` 中调用 `RegisterSprite` / `RegisterTexture` |
| 音效与音乐 | `[[audioDir]]/` | 在 `BuiltInFlows.Audio` 中调用 `RegisterSound` |
| 多语言 CSV | `[[i18nDir]]/` | 放入 `<locale>.csv`，框架启用时自动导入 |
| 自定义配置与数据 | `[[dataDir]]/` | 在 `BuiltInFlows.Assets` 中调用 `RegisterFile` |

## 注册图像与数据文件

在 `BuiltInFlows.Assets` 阶段通过 `AssetWriter` 登记文件：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-assets

三种写法各司其职：

- **单参数约定重载**：`assets.RegisterSprite(SupplyIds.RationSprite)` 自动映射到 `[[drawableDir]]/<id>.png`。因为 `RationSprite` 的 `id` 是 `items/field_ration`，对应文件就是 `assets/drawable/items/field_ration.png`。`RegisterTexture(id)` 规则相同。
- **双参数显式路径**：需要自定义文件名或目录时，直接传入相对路径（例如 `"assets/drawable/custom_ration.png"`）。
- **别名复用**：`assets.RegisterAlias(alias, target)` 让两个 `ResourceId` 指向同一份已上传资源，省去重复解码和显存占用。
- **数据文件**：`assets.RegisterFile(id, path)` 登记 JSON、TSV 等原始文件，后续通过 `AssetCatalog.OpenRead(id)` 打开流读取。

::: tip 图像加载时机
在 `Assets` 阶段提交的是声明，框架随后在后台任务中并行读取文件字节，并在主线程解码上传为 Unity `Texture2D` 与 `Sprite`。如果你在开发时漏放了图片，发布阶段日志会直接报出对应的 `ResourceId` 和路径。
:::

## 注册音效

音频存在 `.ogg`、`.wav`、`.mp3` 等多种扩展名，因此在 `BuiltInFlows.Audio` 中直接传入完整相对路径：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-audio

`RegisterSound` 的第三个可选参数为 `AudioLoadMode`（默认 `AudioLoadMode.Auto`），短促交互音效可直接省略。

## 添加多语言翻译

### 方式 A：放 CSV 文件自动导入（推荐）

把 `<locale>.csv` 放到 `[[i18nDir]]/` 目录下即可，框架在加载模组时按文件名自动规范化语言代码（例如 `zh-CN`、`zh_Hans` 映射到中文，`en-US` 映射到英文）并导入到你的 `TextCatalog` 中。

简体中文 `assets/i18n/zh-CN.csv`：

<<< @/../examples/SupplyPack/assets/i18n/zh-CN.csv

英文 `assets/i18n/en.csv`：

<<< @/../examples/SupplyPack/assets/i18n/en.csv

CSV 格式要点：

- 采用 UTF-8 编码，每行两列：`本地键名,译文`。
- 本地键名对应 `ResourceId` 去掉来源前缀后的 `<kind>/<id>:<field>`，例如 `item/field_ration:name`。
- 译文包含逗号或双引号时用双引号包裹，内部双引号写成 `""`；换行写成字面量 `\n`。
- 多处同时提供同一键时，生效优先级从高到低为：`ActiveBuild/assets/i18n/*.csv` → `assets/i18n/*.csv` → 原生 `Localization/`。不同键自动合并保留。

### 方式 B：在代码中注册兜底文本

条目很少、或者希望在脱离 CSV 文件时仍保有默认文案时，可以直接调用 `TextCatalog.Register`：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-texts-code

### 用 `TextRef` 绑定并在切换语言时即时生效

绑定 `TextRef` 后保存句柄本身，读取 `.Value`（或调用 `.Format(...)` 填入占位符）即可始终得到当前激活语言的文本：

```csharp
TextRef remaining = texts.Bind(new ResourceId("supplypack", "ui", "ration"), "remaining", "Servings left: {0} / {1}");
string line = remaining.Format(3, 4);
```

查找顺序为：**当前激活语言 → 默认语言（`en`）→ 绑定时传入的 `fallback` → 本地键名**。

## 下一章

资源与译文已经准备完毕，接下来进入 [4. 编写物品组件与存档状态](/guide/getting-started/components-and-state)，深入拆解 `FieldRationCharge` 的契约设计与存档序列化。
