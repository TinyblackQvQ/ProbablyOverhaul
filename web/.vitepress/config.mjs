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
            { text: '生成式注册', link: '/guide/recipes/content-entries' },
            { text: '扩展与修改原版物品', link: '/guide/recipes/items-and-patching' },
            { text: '各玩法系统扩展地图', link: '/guide/recipes/extending-gameplay' }
          ]
        },
        {
          text: '基础能力专题',
          collapsed: true,
          items: [
            { text: '悬浮提示', link: '/guide/foundation/tooltips' },
            { text: '交互窗口', link: '/guide/foundation/windows' },
            { text: '工具交互与右键菜单', link: '/guide/foundation/interactions' },
            { text: '声明式 UI', link: '/ui/declarative-ui' },
            { text: '网格与槽位存储', link: '/guide/foundation/storage' },
            { text: '状态持久化', link: '/guide/foundation/persistence' },
            { text: '变化通知', link: '/guide/foundation/notifications' },
            { text: '设置项', link: '/resources/settings' }
          ]
        },
        {
          text: '玩家与店铺专题',
          collapsed: true,
          items: [
            {
              text: '玩家与开局',
              collapsed: true,
              items: [
                { text: '开局剧本', link: '/guide/player-shop/scenarios' },
                { text: '难度系统', link: '/guide/player-shop/difficulty' },
                { text: '玩家属性', link: '/guide/player-shop/player-properties' },
                { text: '特性', link: '/guide/player-shop/perks' },
                { text: '随身背包与手持槽', link: '/guide/player-shop/inventory' }
              ]
            },
            {
              text: '店铺与市场',
              collapsed: true,
              items: [
                { text: '店铺会话与区域', link: '/guide/player-shop/shop-session' },
                { text: '市场日历与事件', link: '/guide/player-shop/market-calendar' },
                { text: '掉落表与货箱', link: '/guide/player-shop/loot-tables' },
                { text: '夜间服务', link: '/player-shop/night-services' }
              ]
            },
            {
              text: '外出与探索',
              collapsed: true,
              items: [
                { text: '外出地点', link: '/guide/player-shop/destinations' },
                { text: '外出事件与拾荒', link: '/guide/player-shop/outing-events' }
              ]
            },
            {
              text: '剧情与顾客',
              collapsed: true,
              items: [
                { text: '顾客定义与来访', link: '/guide/player-shop/customers' },
                { text: '剧情事件与日程', link: '/guide/player-shop/story-events' }
              ]
            }
          ]
        },
        {
          text: '玩法系统专题',
          collapsed: false,
          items: [
            {
              text: '农业',
              collapsed: true,
              items: [
                { text: '植物基因', link: '/guide/agriculture/plant-genes' },
                { text: '水培作物', link: '/guide/agriculture/crops' },
                { text: '水培机与营养液', link: '/guide/agriculture/hydroponics-machine' },
                { text: 'DNA 光盘与基因仪', link: '/guide/agriculture/gene-tools' },
                {
                  text: '酿酒',
                  collapsed: true,
                  items: [
                    { text: '酒液与原料', link: '/guide/agriculture/wine/ingredients' },
                    { text: '酿酒配方', link: '/guide/agriculture/wine/recipes' },
                    { text: '酒瓶与酒架', link: '/guide/agriculture/wine/bottles-and-racks' }
                  ]
                }
              ]
            },
            {
              text: '畜牧业',
              collapsed: true,
              items: [
                { text: '动物基因', link: '/guide/livestock/animal-genes' },
                { text: '围栏与移动规则', link: '/guide/livestock/enclosures' },
                { text: '繁殖与血清', link: '/guide/livestock/breeding' },
                { text: '饲料设备', link: '/guide/livestock/feeding' },
                { text: '屠宰与收获处理', link: '/guide/livestock/processing' },
                {
                  text: '水产养殖',
                  collapsed: true,
                  items: [
                    { text: '鱼种与鱼苗', link: '/guide/livestock/aquaculture/species' },
                    { text: '循环水养殖机', link: '/guide/livestock/aquaculture/ras' }
                  ]
                }
              ]
            },
            {
              text: '化学系统',
              collapsed: true,
              items: [
                { text: '容器', link: '/guide/chemistry/containers' },
                { text: '化学物质', link: '/guide/chemistry/chemicals' },
                {
                  text: '化学反应',
                  collapsed: true,
                  items: [
                    { text: '物品转换', link: '/guide/chemistry/reactions/item-conversion' },
                    { text: '热交换反应', link: '/guide/chemistry/reactions/thermal' },
                    { text: '配方反应', link: '/guide/chemistry/reactions/recipes' }
                  ]
                },
                {
                  text: '化学机器',
                  collapsed: true,
                  items: [
                    { text: '搅拌机', link: '/guide/chemistry/machines/blender' },
                    { text: '加热板', link: '/guide/chemistry/machines/heating-plate' },
                    { text: '蒸发器', link: '/guide/chemistry/machines/evaporator' },
                    { text: '成型机', link: '/guide/chemistry/machines/finisher' }
                  ]
                },
                {
                  text: '净水',
                  collapsed: true,
                  items: [
                    { text: '物质孔径', link: '/guide/chemistry/purifier/particle-size' },
                    { text: '过滤器', link: '/guide/chemistry/purifier/filters' },
                    { text: '水分收集器', link: '/guide/chemistry/purifier/moisture-farm' },
                    { text: '净水器', link: '/guide/chemistry/purifier/purifier-machine' }
                  ]
                }
              ]
            },
            {
              text: '制造',
              collapsed: true,
              items: [
                { text: '金属材料与纯度', link: '/guide/manufacturing/metals' },
                { text: '熔炉', link: '/guide/manufacturing/furnace' },
                {
                  text: '3D 打印',
                  collapsed: true,
                  items: [
                    { text: '打印程序', link: '/guide/manufacturing/printing/programs' },
                    { text: '可编程打印芯片', link: '/guide/manufacturing/printing/programmable-chips' },
                    { text: '3D 打印机', link: '/guide/manufacturing/printing/printer' },
                    { text: '瓶子打印机', link: '/guide/manufacturing/printing/bottle-printer' },
                    { text: '配件打印与装配编辑器', link: '/guide/manufacturing/printing/gun-mods' },
                    { text: '密钥卡解密器', link: '/guide/manufacturing/printing/desequencer' },
                    { text: '破解空白密钥卡', link: '/guide/manufacturing/printing/hacked-keycard' }
                  ]
                },
                {
                  text: '回收与拆解',
                  collapsed: true,
                  items: [
                    { text: '回收机', link: '/guide/manufacturing/recycling/recycler' },
                    { text: '自动拆解机', link: '/guide/manufacturing/recycling/deconstructor' },
                    { text: '材料压块工具', link: '/guide/manufacturing/recycling/compactors' },
                    { text: '废旧机器打捞', link: '/guide/manufacturing/recycling/salvage' }
                  ]
                },
                {
                  text: '枪械与战术装备',
                  collapsed: true,
                  items: [
                    { text: '枪械插槽与外观定位', link: '/guide/manufacturing/firearms/sockets' },
                    { text: '弹药复装', link: '/guide/manufacturing/firearms/reloading' },
                    { text: '枪械拆解', link: '/guide/manufacturing/firearms/disassembly' },
                    { text: '枪械订单与许可芯片', link: '/guide/manufacturing/firearms/orders-and-permits' },
                    { text: '防弹护甲与插板', link: '/guide/manufacturing/firearms/armor' }
                  ]
                }
              ]
            },
            {
              text: '机器与自动化',
              collapsed: true,
              items: [
                { text: '工作台与槽位框架', link: '/guide/machines/workstations' },
                { text: '电力与供能', link: '/guide/machines/power' },
                { text: '本地反应堆与升级', link: '/guide/machines/reactor' },
                { text: '机器模块与词缀', link: '/guide/machines/modules' },
                { text: '漏斗与物流路由', link: '/guide/machines/hopper' },
                { text: '仓储协调器', link: '/guide/machines/storage-coordinator' },
                { text: '重打包机', link: '/guide/machines/repackager' }
              ]
            },
            {
              text: '交易与柜台',
              collapsed: true,
              items: [
                { text: '物品交易与定价', link: '/guide/trade/pricing' },
                { text: '议价', link: '/guide/trade/bargaining' },
                { text: '以物易物', link: '/guide/trade/barter' },
                { text: '物品鉴定', link: '/guide/trade/appraisal' },
                { text: '柜台治安与违禁品', link: '/guide/trade/security' },
                { text: '通缉公告与抓捕', link: '/guide/trade/wanted' }
              ]
            }
          ]
        }
      ]
    }
  }
}))
