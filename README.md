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

项目自带的翻译文件放在 `assets/i18n/`。菜单、店铺提示等界面文字在 `en.csv` 和 `zh-CN.csv` 中按同名键维护。构建 `mod/ProbablyOverhaul.Mod.csproj` 时会生成原版加载器读取的 `Localization/` 目录，其中 `zh`、`zh-CN` 和 `zh-Hans` 共用这份简体中文译文。
