<div style="display: flex; flex-direction: Column; align-items: Center;">
    <h2>ProbablyOverhaul</h2>
    <p>一款<i>ProbablyStolen</i>的模组加载器</p>
</div>

### 简介

*深空当铺：可能是重写的* (*ProbablyOverhaul*)是游戏*深空当铺：可能是偷的* (*ProbablyStolen*)的模组加载器；

与原版加载器不同的是，*深空当铺：可能是重写的*完全重写了游戏的运行时逻辑，并结合使用使用面向对象和组件式思想搭建了截然不同的内部运行框架，进而大幅提升游戏运行时的性能，开放更多注册API，使得外部模组不需要请求更多内部权限即可进行更深入的开发，避免恶意模组混入正常模组索取权限的情况。

> ⚠ 注意
>
> 该项目使用了 人工智能（*Artificial Intelligence*）辅助编写代码，可能在使用中会遇到一些质量问题。请在遇到问题后[提交Issue]()来帮助我们修复此问题

> ⚠ 注意
> 
> 目前该项目仍然处于早期开发阶段，目前开放的API可能在后续有所调整，但新版本仍然会尽量保持旧接口的可使用性。

### 本地化资源

PO 还原原版的物品、剧情和玩法。界面改动和体验修复按已确认的范围实施。

原版文本的 RID 对应关系维护在 [vanilla-map.tsv](assets/i18n/vanilla-map.tsv)。例如，原版 `UI/ui_end_day` 对应 PO 的 `probablystolen::interface/shop:end`。切换到日语时，同一个按钮读取游戏日语表中的这条文本。所选语言缺少该条目时，使用原版英语。安装包内也保留同路径的映射表。启动后的首次绑定会在主线程顺序读取一次文件，切换语言时复用已解析的映射，界面刷新复用已绑定的文本。

成型机的批量输出、库存整理等界面有少量额外的操作文字。原版没有对应条目的文字维护在 [en.csv](assets/i18n/en.csv) 和 [zh-CN.csv](assets/i18n/zh-CN.csv)。两份文件中的键相同，可以据此补充其他语言。
