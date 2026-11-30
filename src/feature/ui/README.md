# 组件信息 UI

信息 builder 接收组件，返回该组件贡献的全部显示内容。其他组件分别提供自己的内容。通过 `ProbablyOverhaul.Presentation.UI` 可以组合文字、进度条、横排和纵排。在文字上指定 `TextEffects.Swing` 可以让这段文字摆动。

下面这个例子给有容量的液体容器换上详情布局。每个使用该布局的实例保有自己的声明。水量改变时更新进度条和读数，动画由 Unity 控件在可见期间播放。

```csharp
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

static void ShowMeter(IGameItem bottle, string qualityLabel)
{
    var liquid = bottle.Get<ILiquidContainer>();
    int capacity = bottle.Get<LiquidCapacity>().Microlitres;
    long shown = -1;
    ItemInfo cached = default;

    ItemInfo Build(ILiquidContainer component)
    {
        long amount = component.Contents.Volume;
        if (amount != shown)
        {
            cached = UI.Column(
                UI.Row(UI.ProgressBar(amount, capacity), UI.Text($"{amount / 1000m:0.###} mL")),
                UI.Text(qualityLabel, TextEffects.Swing)
            ).OnlyIn(ItemInfoView.Details);
            shown = amount;
        }
        return cached;
    }

    bottle.SetInfoBuilder(liquid, Build);
}
```

- 在注册期使用 `ItemWriter.ReplaceInfoBuilder<T>(builder)` 可给匹配的组件设置共享默认函数。构造物品时会绑定最后一个匹配的注册规则。
- 在运行时使用 `bottle.SetInfoBuilder(liquid, builder)` 可替换该物品上指定组件的函数，传入 `null` 恢复构造时绑定的显示。实例替换持续到重设或物品销毁，读档新建的实例使用注册时的默认函数。
- builder 可以直接返回 `UI.Text(name)`。用 `UI.Row(...)` 水平排列，用 `UI.Column(...)` 垂直排列，两者可以嵌套。默认在摘要和详情中都显示，`OnlyIn` 可以指定其中一个视图。

挂载物品的 builder 查询和 uGUI 更新在主线程执行。详情面板每帧查询当前物品的显示组件，复用同一份声明时只比较各条目的输出。文本和进度条是值类型，组合布局会复制子节点并准备纯文本表示。复杂布局应在显示数据变化时重建，缓存时需要涵盖所有影响显示的输入，包括可变化的标签或语言。声明改变时，渲染器按位置复用类型相同的控件，更新成本随受影响布局的子节点数增长。每个可见的摆动文字每帧更新一次旋转。整个显示过程在内存中完成。

## 窗口布局

窗口内容使用 `WindowElement`，在每次打开时挂载到 uGUI。`WindowUI.Row` 和 `Column` 按子项的实际尺寸排版，`WithStyle(new WindowStyle(padding: 2))` 给子项增加内边距，也能设置最小宽高。普通窗口可使用 `ComposedWindow`，有标题栏的物品窗口可返回 `ItemPanelWindow`。机器面板通过 `MachineSection` 组合标题、插槽和操作按钮。修改已有面板时，从父 Builder 取得其公开的子 Builder 并按需组合。

## 文字效果与自定义控件

窗口与物品信息可以共享同一个效果声明。每次挂载文字，效果工厂为当前标签创建一份播放状态。窗口关闭或标签改用其他效果时释放旧状态。

```csharp
WindowUI.Column(
    WindowUI.Text("交易", size: 14),
    WindowUI.Text(line, effect: TextEffect.Typewriter));

UI.Text(itemLabel, effect: TextEffect.Swing);
```

模组可直接实现 `ITextEffect.Start(TMP_Text label)`，并将效果实例传给 `UI.Text` 或 `WindowUI.Text`。需要按名称共享或允许其他模组覆盖时才注册。委托形式 `new TextEffect(label => new MyPlayback(label))` 也可用。`MyPlayback` 实现 `ITextPlayback`，通过 `Tick` 的返回值决定是否还需要下一帧，`Finish` 跳至结束状态，`Dispose` 释放该标签的资源。打字机以 TMP 解析后的字符计数，接受标点及换行时长。已经有 TMP 槽位的美术模板可以调用 `WindowUI.Text(slot, line, effect)`，返回的播放句柄支持立即显示全文。

在注册阶段通过 `BuiltInFlows.TextEffects` 发布具名效果。按依赖顺序可以覆盖已有定义。需要共用该定义的 Builder 在注册结果中取一次 `Effect`，保留引用即可。柜台对话从同一份注册结果读取 `ps::text_effect/typewriter`。

```csharp
// PulseEffect implements ITextEffect and creates a playback for each label.
var pulseId = new ResourceId("my_mod", "text_effect", "pulse");
plan.OnRegister(BuiltInFlows.TextEffects, w =>
    w.Register(new TextEffectDefinition(pulseId, () => new PulseEffect())));
```

注册的店铺场景扩展可以调用 `scene.ReplaceCounterDialogue(context => new MyCounterView(context))`。视图负责显示、选择与跳过动画，`context.Next`、`Choose` 和 `Trade` 回到当前来访的业务入口。用 `WindowUI.Mount(context.Root, element, font)` 挂载声明树，在视图的 `Dispose` 中释放返回的句柄。自绘控件通过 `WindowUI.Custom(mount => …)` 接入，使用 `SetSize` 报告尺寸、`OnClose` 释放外部资源。

播放在 Unity 主线程进行。只有正在播放且可见的文本组件逐帧更新，内置打字机按本帧新显示字符数推进，已完成的效果停更。TMP 在每句开始时生成一次文字网格。物品详情的分列只在内容、字体或可用尺寸变化时重排，列数受可视宽度限制；超过一屏的内容通过滚轮翻页。自定义控件保留纵向滚动。实际帧耗时尚未采样。
