import { defineConfig } from 'vitepress'
import { withMermaid } from 'vitepress-plugin-mermaid'
import { readFileSync } from 'node:fs'
import { referenceSidebar } from './reference-sidebar.generated.mjs'
import { docsVars } from './vars.mjs'
import { poEnhancementsPlugin } from './markdown/poEnhancements.mjs'

const glossary = JSON.parse(readFileSync(new URL('./glossary.json', import.meta.url), 'utf8'))

export default withMermaid(defineConfig({
  lang: 'zh-CN',
  title: 'ProbablyOverhaul 手册',
  description: 'ProbablyOverhaul 模组开发手册与 API 参考',
  cleanUrls: true,
  lastUpdated: false,
  markdown: {
    config(md) {
      md.use(poEnhancementsPlugin, { glossary, vars: docsVars })
    }
  },
  vite: {
    optimizeDeps: {
      include: [
        'fastdom',
        'fastdom/extensions/fastdom-promised.js',
        'cytoscape-fcose'
      ]
    },
    resolve: {
      alias: {
        'dayjs/plugin/duration.js': 'dayjs/esm/plugin/duration'
      }
    }
  },
  themeConfig: {
    search: {
      provider: 'local',
      options: {
        translations: {
          button: {
            buttonText: '搜索文档',
            buttonAriaLabel: '搜索文档'
          },
          modal: {
            noResultsText: '没有找到相关内容',
            resetButtonTitle: '清除搜索条件',
            footer: {
              selectText: '选择',
              navigateText: '切换',
              closeText: '关闭'
            }
          }
        }
      }
    },
    outline: {
      level: [2, 3],
      label: '本页目录'
    },
    docFooter: {
      prev: '上一篇',
      next: '下一篇'
    },
    sidebarMenuLabel: '菜单',
    returnToTopLabel: '回到顶部',
    nav: [
      { text: '首页', link: '/' },
      { text: '快速开始', link: '/quickstart/01-setup' },
      { text: '技术文档', link: '/concepts/01-components-and-interfaces' },
      { text: '参考索引', link: '/reference/flows/' },
      { text: '更新日志', link: '/release-notes' },
      { text: '贡献规范', link: '/contributing' }
    ],
    sidebar: {
      '/reference/': referenceSidebar,
      '/': [
        {
          text: '快速开始',
          collapsed: false,
          items: [
            { text: '1. 搭建第一个 Mod 工程', link: '/quickstart/01-setup' },
            { text: '2. 注册第一件物品', link: '/quickstart/02-first-item' },
            { text: '3. 给物品添加能力与扩展原版', link: '/quickstart/03-add-capabilities' },
            { text: '4. 编写悬浮提示与交互窗口', link: '/quickstart/04-ui-and-events' }
          ]
        },
        {
          text: '核心概念',
          collapsed: false,
          items: [
            { text: '组件能力与接口继承', link: '/concepts/01-components-and-interfaces' },
            { text: '内容注册、覆盖与生效流程', link: '/concepts/02-registration-and-lifecycle' }
          ]
        },
        {
          text: '内容资源',
          collapsed: false,
          items: [
            { text: '资源 ID 规范', link: '/resources/index' },
            { text: '使用本地化文本', link: '/resources/localization' },
            { text: '使用图像', link: '/resources/images' },
            { text: '音频系统', link: '/resources/audio' },
            { text: '设置项', link: '/resources/settings' }
          ]
        },
        {
          text: 'UI 与窗口（应用篇）',
          collapsed: false,
          items: [
            { text: '使用声明式 UI', link: '/ui/declarative-ui' }
          ]
        },
        {
          text: '基础能力（通用非玩法）',
          collapsed: false,
          items: [
            { text: '通用基础能力概览', link: '/foundation/index' },
            { text: '悬浮提示与打开窗口', link: '/foundation/tooltip-and-window' },
            { text: '容器、槽位与整理', link: '/foundation/storage-and-slots' },
            { text: '状态持久化与变化通知', link: '/foundation/state-persistence' }
          ]
        },
        {
          text: '玩家与店铺',
          collapsed: true,
          items: [
            { text: '玩家属性、Perk、开局与难度', link: '/player-shop/player-and-perks' },
            { text: '店铺、市场与随身物品', link: '/player-shop/shop-and-market' },
            { text: '外出与地点事件', link: '/player-shop/outings' },
            { text: '夜间服务', link: '/player-shop/night-services' },
            { text: '剧情与日程', link: '/player-shop/story-and-schedule' }
          ]
        },
        {
          text: '玩法系统',
          collapsed: true,
          items: [
            { text: '交易、议价、鉴定与治安', link: '/gameplay/trade' },
            { text: '机器通用能力与模组', link: '/gameplay/machines' },
            {
              text: '化学系统',
              collapsed: true,
              items: [
                { text: '物质、容器与化学反应', link: '/gameplay/chemistry/index' },
                { text: '净水（含瓶子打印机）', link: '/gameplay/chemistry/purifier' }
              ]
            },
            { text: '酿酒', link: '/gameplay/wine' },
            {
              text: '农牧业',
              collapsed: true,
              items: [
                { text: '植物线（植物基因与水培）', link: '/gameplay/agriculture/plants' },
                { text: '动物线（动物基因、RAS 与养殖）', link: '/gameplay/agriculture/animals' }
              ]
            },
            {
              text: '工业制造',
              collapsed: true,
              items: [
                { text: '制造系统概览', link: '/gameplay/manufacturing/index' },
                { text: '熔炉与金属纯度', link: '/gameplay/manufacturing/furnace' },
                { text: '3D 打印机与打印程序', link: '/gameplay/manufacturing/printer' }
              ]
            },
            { text: '枪械系统', link: '/gameplay/firearms' }
          ]
        },
        {
          text: '高级部分',
          collapsed: true,
          items: [
            { text: '生命周期管理', link: '/advanced/lifecycle' },
            { text: '图像渲染管线', link: '/advanced/rendering' },
            { text: 'UI 与窗口内部实现', link: '/advanced/ui-internals' }
          ]
        },
        {
          text: '更新日志与贡献',
          collapsed: false,
          items: [
            { text: '更新日志', link: '/release-notes' },
            { text: '项目 Contribution 规范', link: '/contributing' }
          ]
        }
      ]
    }
  }
}))
