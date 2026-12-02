i18n feature：内部核心与游戏适配

本模块在 originalDesign 内独立编译，尚未接入发行工程、安装目录或游戏启动。
开发顺序：先完成 Core 并运行其约定检查，之后才编写 native 适配与真实旧 API 对照。

内部模型
  ResourceId 位于 `src/core/resources`，供各模块共享。
  例如 example::item/example_item；ps 在注册时归一化为 probablystolen。
  同类实例共享资源定义，i18n 不持有物品实例或处理用户输入的 customName。

  I18n -> 来源 TextCatalog -> 各语言的 Dictionary<局部文本键, 文本>。
  TextRef 在定义注册时绑定来源与局部键，命中读取只查询已绑定词表。
  完整键解析、别名处理和字符串组合只在注册/Bind 执行，不在悬停读取时执行。
  当前/默认语言都不存在时返回已准备好的完整键；空文本是合法值，不触发回退。

  var texts = new I18n("en");
  var itemId = new ResourceId("example", "item", "example_item");
  var title = texts.Bind(itemId, "title");
  texts.ForSource(itemId.Source).Register("en", new Dictionary<string,string> {
      ["item/example_item:title"] = "Example item"
  });
  string displayed = title.Value;

  Register 默认合并词条，replace:true 替换该来源的完整语言表；输入数据复制为模块所有。
  多次注册完毕后调用一次 Publish()，不要逐词条通知。
  Format 是新核心的 .NET 复合格式化接口，不承诺解释原版 Smart String 语法。

通知
  挂载根节点实现 ILanguageRoot，使用 MountRoot 注册，卸载时 Dispose 返回的注册句柄。
  注册根时同步一次当前语言；切换语言先更新所有来源的当前词表引用，再通知各根一次。
  根负责沿自己的子树传播，i18n 不持有整个物品树，不让每件物品分别订阅全局事件。
  root.OnLanguageChanged 负责文字及相应布局，不修改物品业务状态。

原版资源输入（Unity 平台）
  var vanilla = new VanillaLocalizationSource(texts);
  var backpackTitle = vanilla.BindVanilla(new ResourceId("ps", "item", "backpack_small"),
      "title", "Item", "item_backpack_small_name");
  vanilla.FollowGameLocale();

旧 Mod 资源输入（原版适配工程）
  输入优先使用公开 ModHook.OnModAssetsLoaded，从原版已经解析好的 LoadedMod.Localization 导入。
  原版保护 ModLoader，实际 ModScanner 会拒绝对它反射或打补丁，因此没有覆写该加载器。
  CSV 仍按原版 Localization/<locale>.csv 约定，由原版读取。模块没有 File/Directory 调用。
  ImportMod 将加载器提供的每张表作为该来源/语言的完整输入；内置语言可直接由内存 Register 提供。

  原版固定文本通过 StringDatabase.GetTableAsync 获取内存表；不自行打开资源文件。
  初始默认语言与目标语言均准备好后，只发布一次语言变更。
  初次使用某语言时导入原版现有的 14 张表，之后切回已加载语言直接选表。
  原版条目同时登记在 probablystolen::localization/<表名>:<原键>；物品字段通过 BindVanilla 明确绑定。
  不能从旧译文反推键，也不根据物品 ID 猜原版条目名。
  现有 LocHelper/Unity Smart String 查询没有被替代；带参数原版模板仍走其原查询路径。

旧 Mod 查询兼容
  只改写 ModHelper.GetLocalized 方法体，调用独立 LegacyModText，不给每次查询添加状态观察钩子。
  来源索引在 Attach、资源完成事件、原版信任状态通知或显式 RefreshRegistry 时更新。
  查询为索引定位 Mod，再访问原版实时语言字典；原有大小写、回退、警告、格式化及异常语义保留。
  外层其他 Mod 的正常前后缀仍由 Harmony 执行。Dispose 实际撤销补丁并解除事件订阅。

仍需由相关系统接入的边界
  挂载根的真实子树传播、物品定义注册和存档迁移属于之后的 GameItem 实现；当前只提供接口。
  未来加载器在实际增删注册成员后调用 RefreshRegistry；原版 ForgetMod 在删除前发出状态事件，
  因此删除后的精确刷新尚需加载器交互点接入，不能声称所有热卸载场景已验证。
  旧字典原地修改对 LegacyModText 立即可见；新核心的导入表是快照，修改后需 ImportMod 和一次 Publish。
  不扫描词表兜底；缺少写入通知时，新核心最长可陈旧至下一次显式导入/重新启动，并非定时数秒刷新。

成本与生命周期
  核心普通命中：一次局部键哈希查找；缺失时再查默认语言。无拆分、反射、树扫描、文件 I/O。
  注册在调用线程执行，游戏接入必须在主线程；分配与本次输入词条数线性增长。
  原版表回调在主线程按单张表导入，成本 O(词条数 + 该表关联绑定数)，只发生于首次加载语言。
  后注册原版绑定按已导入语言数做直接键查询，不遍历全量词条。
  语言切换核心成本 O(来源数 + 根数 + 各根自行传播的节点数)，不发生在每帧更新中。
  旧 API 正常查询无列表复制；公开注册表只在生命周期边界读取一次，刷新索引为 O(Mod 数)。
  表数据持有至 RemoveSource/RemoveLanguage/I18n.Dispose；空来源对象保留至服务 Dispose 以支持原绑定重注册。
  Unity 宿主 Dispose VanillaLocalizationSource，停止跟随语言并释放输入及绑定；拥有者随后 Dispose 核心。旧 GameI18n 为其调用者提供原有 BindVanilla/FollowGameLocale 入口，并负责撤销旧 Mod 接入。无后台线程、计时器或默认调试输出。
  原版导入单次工作量由一张表的实际大小约束，没有实测首次导入及真实物品树传播耗时。

验证
  CoreChecks：独立核心约定与根传播检查；桌面 .NET 200000 次绑定读取分配 0 字节。
  CompatibilityChecks：游戏自带 Mono 中，先执行真实未改写 A 保存输出，再安装 B；同输入及注册状态对照。
  覆盖 13 组 GetLocalized 输入，比较返回值、异常类型及警告；CSV 实际加载状态和日志也相同。
  Mono 测量含 50 个 Mod、50000 次查询，结果见 Design/i18n-implementation-20261112/compatibility-result.txt。
  该 Mono 的分配计数器未通过分配探针核对，所以不报告其分配量；上述 0 字节仅指桌面核心检查。
  拆分前的实际 ModScanner 扫描结果及 A/B 对照保留在历史取证中。拆分后已编译 Unity 平台和旧适配工程，未重新执行历史场景原型验收。
  没有启动游戏验证 Unity 的异步表加载、真实挂载树或实机帧率；这些不以离线结果代替。
