---
layout: home

hero:
  name: ProbablyOverhaul
  text: 模组开发指南
  tagline: 公开注册流程、组件接口、玩法扩展与运行时内部说明。
  actions:
    - theme: brand
      text: 快速开始
      link: /quickstart/01-setup
    - theme: alt
      text: 技术文档
      link: /concepts/01-components-and-interfaces
    - theme: alt
      text: 更新日志
      link: /release-notes

features:
  - title: 完全重置的运行时框架
    details: 将核心逻辑与 Unity 场景树拆分，物品、容器、店铺与化学系统均可在独立运行时宿主中运行。
  - title: 强规范组件式实现
    details: 通过 IComponentHost、ItemBuilder 与能力接口严格约束对象装配、生命周期挂载、持久化及帧更新。
  - title: 更丰富的注册入口
    details: 提供 ContentMod 与 BuiltInFlows 19 个有序注册阶段，覆盖物品、配方、顾客、剧情、设置、场景与 UI 扩展。
  - title: 外部模组安全性检查
    details: 在加载与注册期校验 ResourceId 类型、资产相对路径、调用线程、定义冻结状态与无状态组件规范。
---
