# ProbablyOverhaul 文档站（`web/`）

本目录基于 [VitePress](https://vitepress.dev/) 构建，可直接托管到 **Cloudflare Pages** 或 **GitHub Pages**。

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

## Cloudflare Pages 部署设置

- **Root directory（根目录）**：`web`
- **Build command（构建命令）**：`npm run docs:build`
- **Build output directory（输出目录）**：`.vitepress/dist`

## GitHub Pages 部署说明

如果通过 GitHub Actions 发布到 GitHub Pages，可将仓库中的 `web` 设为工作目录执行 `npm ci && npm run docs:build`，再上传 `web/.vitepress/dist`。
