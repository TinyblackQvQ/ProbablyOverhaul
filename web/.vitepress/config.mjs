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
  mermaid: {
    flowchart: {
      wrappingWidth: 260,
      padding: 16
    }
  },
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
      { text: '教程', link: '/guide/getting-started/setup', activeMatch: '^/(guide|gameplay|player-shop|resources|ui|foundation|concepts|quickstart)/' },
      { text: '参考索引', link: '/reference/flows/', activeMatch: '^/reference/' },
      { text: '框架原理', link: '/advanced/lifecycle', activeMatch: '^/(advanced|contributing)' }
    ],
    sidebar: {
      '/reference/': referenceSidebar,
      '/advanced/': [
        {
          text: '框架内部与贡献',
          collapsed: false,
          items: [
            { text: '生命周期管理', link: '/advanced/lifecycle' },
            { text: '图像渲染管线', link: '/advanced/rendering' },
            { text: 'UI 与窗口内部实现', link: '/advanced/ui-internals' },
            { text: '贡献规范', link: '/contributing' }
          ]
        }
      ],
      '/contributing': [
        {
          text: '框架内部与贡献',
          collapsed: false,
          items: [
            { text: '生命周期管理', link: '/advanced/lifecycle' },
            { text: '图像渲染管线', link: '/advanced/rendering' },
            { text: 'UI 与窗口内部实现', link: '/advanced/ui-internals' },
            { text: '贡献规范', link: '/contributing' }
          ]
        }
      ],
      '/': [
        {
          text: '起步教程（从零写一个 Mod）',
          collapsed: false,
          items: [
            { text: '1. 搭建环境与第一个工程', link: '/guide/getting-started/setup' },
            { text: '2. 注册你的第一件物品', link: '/guide/getting-started/first-item' },
            { text: '3. 贴图、音效与多语言', link: '/guide/getting-started/assets-and-i18n' },
            { text: '4. 编写物品组件与存档状态', link: '/guide/getting-started/components-and-state' },
            { text: '5. 悬浮提示与交互窗口', link: '/guide/getting-started/tooltips-and-windows' },
            { text: '6. 宿主服务与事件协作', link: '/guide/getting-started/events-and-hosts' }
          ]
        },
        {
          text: '核心概念与常见用法',
          collapsed: false,
          items: [
            { text: '架构与生命周期速览', link: '/guide/architecture' },
            { text: '特性生成注册', link: '/guide/recipes/content-entries' },
            { text: '扩展与修改原版物品', link: '/guide/recipes/items-and-patching' },
            { text: '各玩法系统扩展地图', link: '/guide/recipes/extending-gameplay' }
          ]
        },
        {
          text: '基础能力专题',
          collapsed: true,
          items: [
            { text: '通用基础能力概览', link: '/foundation/index' },
            { text: '悬浮提示与打开窗口', link: '/foundation/tooltip-and-window' },
            { text: '声明式 UI', link: '/ui/declarative-ui' },
            { text: '容器、槽位与整理', link: '/foundation/storage-and-slots' },
            { text: '状态持久化与变化通知', link: '/foundation/state-persistence' },
            { text: '设置项', link: '/resources/settings' }
          ]
        },
        {
          text: '玩家与店铺专题',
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
          text: '玩法系统专题',
          collapsed: true,
          items: [
            { text: '交易、议价、鉴定与治安', link: '/gameplay/trade' },
            { text: '机器通用能力与模组', link: '/gameplay/machines' },
            {
              text: '化学系统',
              collapsed: false,
              items: [
                { text: '容器', link: '/guide/chemistry/containers' },
                { text: '化学物质', link: '/guide/chemistry/chemicals' },
                {
                  text: '化学反应',
                  collapsed: false,
                  items: [
                    { text: '物品转换', link: '/guide/chemistry/reactions/item-conversion' },
                    { text: '热交换反应', link: '/guide/chemistry/reactions/thermal' },
                    { text: '配方反应', link: '/guide/chemistry/reactions/recipes' }
                  ]
                },
                {
                  text: '化学机器',
                  collapsed: false,
                  items: [
                    { text: '搅拌机', link: '/guide/chemistry/machines/blender' },
                    { text: '加热板', link: '/guide/chemistry/machines/heating-plate' },
                    { text: '蒸发器', link: '/guide/chemistry/machines/evaporator' },
                    { text: '成型机', link: '/guide/chemistry/machines/finisher' }
                  ]
                },
                {
                  text: '净水',
                  collapsed: false,
                  items: [
                    { text: '物质孔径', link: '/guide/chemistry/purifier/particle-size' },
                    { text: '过滤器', link: '/guide/chemistry/purifier/filters' },
                    { text: '水分收集器', link: '/guide/chemistry/purifier/moisture-farm' },
                    { text: '净水器', link: '/guide/chemistry/purifier/purifier-machine' }
                  ]
                }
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
        }
      ]
    }
  }
}))
