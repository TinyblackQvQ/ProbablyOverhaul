# ProbablyOverhaul 文档站（`web/`）

本目录基于 [VitePress](https://vitepress.dev/) 构建。

## 本地预览与构建

在仓库根目录执行：

```powershell
npm --prefix web install
npm --prefix web run docs:dev
```

生成纯静态产物（输出在 `web/.vitepress/dist`）：

```powershell
npm --prefix web run docs:build
```

`web/package-lock.json` 默认指向官方源 `https://registry.npmjs.org/`；如需在本地改用镜像源，可在 `web/.npmrc`（已由 `.gitignore` 忽略）中配置 `registry=...`。
