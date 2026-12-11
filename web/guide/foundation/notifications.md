# 变化通知

组件状态提交变更后，通过物品组件容器 `ItemComponents` 对外发布通知，驱动悬浮提示、交互窗口及同物品派生组件（如外观贴图或估值）刷新。

## 关键成员

| 类型 | 成员 | 说明 |
| :--- | :--- | :--- |
| `ItemComponent` | `MarkDataChanged()` | 继承 `ItemComponent` 时的快捷受保护方法，通知所属物品数据已更新 |
| `ItemComponent` | `OnCreated()` / `OnDestroyed()` | 物品实例创建完成与销毁时的生命周期钩子 |
| `ItemComponents` | `InformationVersion` | 每次发布信息变更后递增的整数版本号，适合缓存命中判定 |
| `ItemComponents` | `InformationChanged` | 信息变更事件；窗口 `WindowChanges` 通常直接订阅它 |
| `ItemComponents` | `NotifyInformationChanged()` | 手动触发一次 `InformationChanged` 并推进 `InformationVersion` |
| `ItemComponents` | `TryGet<T>` / `Get<T>` | 按精确契约类型查询同物品上的其他组件 |

## 在窗口或派生组件中订阅

```csharp
WindowChanges onChanged = (mount, invalidate) =>
{
    item.Components.InformationChanged += invalidate;
    mount.OnClose(() => item.Components.InformationChanged -= invalidate);
};
```

## 编写回调的三条约定

1. **优先监听同一件物品内的变化**：由同物品上的另一个组件订阅 `InformationChanged` 或 `Changed`，更新本物品自身的价格、状态行或贴图层次。
2. **在操作返回后再读取跨物品最终状态**：倒液（`LiquidTransfer.Pour`）或跨容器转移物品会按顺序逐端写入；来源端发出通知时，目标端可能尚未写入完成，读取两端结果的逻辑应放在发起调用返回之后。
3. **随生命周期退订**：外部对象或窗口订阅 `Changed` / `InformationChanged` 后，在 `mount.OnClose` 或 `OnDestroyed` 中解除订阅。

## 相关页面

- [状态持久化](/guide/foundation/persistence)
- [悬浮提示](/guide/foundation/tooltips)
- [交互窗口](/guide/foundation/windows)
