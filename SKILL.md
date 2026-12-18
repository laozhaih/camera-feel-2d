---
name: camera-feel-2d
description: Use when building, reviewing or tuning a 2D game camera — top-down / 4-direction / isometric follow cameras, camera smoothing and dead zones, room-to-room camera transitions, look-ahead, point-of-interest framing, aim or mouse offset, dual-target framing (player + enemy on screen), screen-bounds clamping, pixel snapping and screen shake — or when a camera "feels" wrong (jittery, laggy, seasick, snaps too hard, drifts off the player). 中文：2D 镜头跟随、相机平滑、死区、切镜、视野前瞻、重点引力、瞄准偏移、双目标同框、边界夹取、像素吸附、镜头抖动与手感调参。
---

# 2D 相机手感（camera feel）

镜头手感不是"加个 Lerp"，而是一条**目标→平滑→约束→呈现**的流水线。绝大多数"镜头不丝滑"的 bug 都来自把这几层混在一起写。

## 先选级数，再写代码

八级阶梯，每一级都是在上一级上加**一层**。**不要跳级**——先用最低能满足需求的级别，手感不对时再往上加一级，否则你会得到一堆互相打架的平滑。

| 级 | 名称 | 机制 | 解决的问题 | 何时用 |
|---|---|---|---|---|
| 1 | 死锁跟随 | `cam = player` | 无 | 只做原型、或需要绝对精确对位的玩法（音游、网格解谜） |
| 2 | 平滑缓动 | 指数平滑到 `player` | 硬跳、抖动放大 | **默认起点**。90% 的 2D 游戏在这一级就够 |
| 3 | 中心死区 | 玩家在中心矩形内时相机不动 | 微操时画面跟着呼吸 | 需要精确走位、瞄准、站桩输出 |
| 4 | 逐房间切镜 | 房间边界决定取景框，跨房间时缓动切镜 | 相机穿墙、露黑边 | 房间制地牢（以撒 / 元气骑士 / 挺进地牢） |
| 5 | 视野前瞻 | 目标 = 玩家 + clamp(速度 × 前瞻时间, 半径) | 跑动时看不到前方 | 高速移动、弹幕躲避 |
| 6 | 重点引力 | 视野内高价值目标把镜头拉一点 | 宝箱/敌人/掉落被边缘裁掉 | 有强交互对象的探索玩法 |
| 7 | 瞄准偏移 | 目标 = 玩家 + clamp(准星 − 玩家, 半径) × 权重 | 射击时看不到弹道终点 | 双摇杆 / 鼠标射击 |
| 8 | 双目标同框 | 取景 = 玩家与锁定目标的加权中点，必要时拉远 | 打 boss 时看不到 boss | 有锁定系统的动作游戏 |

> 级别是可叠加的**图层**，不是互斥选项：5+6+7 可以同时开。唯一互斥的是平滑模式（1/2/3 三选一）。

![八级镜头滞后特征](docs/camera-trails.png)

上图是同一段玩家运动在八种策略下的**镜头滞后曲线**（镜头位置 − 玩家位置）。调参时盯这一条线：
1 级压在 0 上；2 级在加减速时溢出再回落；3 级是带平台的方波；4 级在过门瞬间阶跃；
5 级整条线在 0 之下（镜头领先）；6/8 级被目标牵引；7 级是恒定偏置叠加速度滞后。

详细机制、伪代码、失败模式见 [`references/01-levels.md`](references/01-levels.md)。

## 流水线顺序（这条顺序不能改）

```
1. 读玩家位置（渲染位置，不是物理位置）
2. base = player
3. base += 观感偏置   ← 前瞻 / 重点引力 / 瞄准偏移 / 双目标中点（都可叠加）
4. smoothed = 平滑(base)          ← 死区 或 指数平滑 或 弹簧
5. smoothed = 边界夹取(smoothed)  ← 房间边界、地图边界
6. smoothed = 像素吸附(smoothed)  ← 仅像素风
7. 渲染位置 = smoothed + 抖动偏移  ← 抖动必须在最后，且不回灌状态
```

两个最常见的错误：

- **先夹取再平滑**：镜头会被边界"吸住"再滑出去，墙角处出现橡皮筋。必须"先平滑再夹取"。
- **抖动写进平滑状态**：镜头会永远追不上自己，产生低频漂移。抖动是纯呈现层，每帧从干净状态重算。

## 最小可用实现

```csharp
// LateUpdate，且必须在玩家移动之后
float t = 1f - Mathf.Exp(-Mathf.Log(2f) * dt / halfLife); // halfLife 秒走完一半距离
smoothed = Vector2.Lerp(smoothed, target, t);
transform.position = ClampToBounds(smoothed);
```

**永远不要写 `Lerp(a, b, 0.1f)`** —— 那是帧率相关的，120fps 下比 60fps 快一倍。指数形式才是帧率无关的。推导与等价形式见 [`references/02-smoothing-math.md`](references/02-smoothing-math.md)。

## 参数起点（可直接抄）

| 参数 | 典型值 | 说明 |
|---|---|---|
| `halfLife`（平滑半衰期） | 0.06 – 0.15 s | < 0.05 基本等于死锁；> 0.25 开始晕 |
| 死区半宽 | 视口的 12% – 20% | 按**屏幕比例**算，不要按世界单位 |
| 前瞻时间 | 0.12 – 0.30 s | 乘以最高速度后要 clamp |
| 前瞻最大偏移 | 视口的 15% – 25% | 没 clamp 就会跑到画面外 |
| 重点引力半径 | 视口的 35% – 50% | 引力权重按 `smoothstep` 衰减到 0 |
| 瞄准最大偏移 | 视口的 20% – 30% | 权重 0.5–0.7，不要 1.0 |
| 双目标拉远上限 | 视口 × 1.4 | 超过就不拉远，改为"目标出画提示" |
| 切镜时长 | 0.18 – 0.35 s | 用 ease-in-out，不要线性 |

按品类选参数的完整表见 [`references/04-tuning.md`](references/04-tuning.md)。

## 三条硬规则

1. **相机在 `LateUpdate`，读渲染位置。** 玩家用 `Rigidbody2D` + `Interpolation` 时，`transform.position` 在 `LateUpdate` 已经是插值后的渲染位置；用 `FixedUpdate` 里的位置做相机输入必然抖。
2. **平滑状态是相机的私有变量。** 不要从 `transform.position` 反推上一帧位置——边界夹取和抖动会把状态污染掉。
3. **每个"加偏移"的模块都要有独立的、更慢的平滑。** 玩家位移用 0.1s 平滑，瞄准偏移用 0.25–0.4s，否则快速甩鼠标时画面会抽。

## Unity 落地

可直接拖进工程的组件在 [`scripts/`](scripts/)：

| 文件 | 对应级 | 用途 |
|---|---|---|
| `CameraFollow2D.cs` | 1/2/3 | 主控。平滑模式 + 死区 + 模块调度 |
| `CameraMath.cs` | — | 指数平滑、死区推挤、弹簧、缓动曲线 |
| `CameraBounds2D.cs` | 4 | 边界夹取，房间小于视口时居中 |
| `CameraRooms.cs` | 4 | 房间检测 + 跨房间缓动切镜 |
| `CameraLookAhead.cs` | 5 | 速度前瞻 |
| `CameraPointOfInterest.cs` | 6 | 重点目标引力 |
| `CameraAimOffset.cs` | 7 | 准星 / 右摇杆偏移 |
| `CameraDualTarget.cs` | 8 | 双目标中点 + 自动拉远 |
| `CameraFollow2DDebug.cs` | — | Gizmo 可视化死区、前瞻、引力半径 |

装配步骤、Cinemachine 对照、像素完美相机与物理插值的坑见 [`references/05-unity-integration.md`](references/05-unity-integration.md)。

## 反模式清单

诊断"镜头手感不对"时按顺序排除：

- 抖动 → 读了物理位置而非渲染位置；相机写在 `Update`；用了帧率相关的 `Lerp` 常数。
- 橡皮筋 / 墙角打滑 → 先夹取后平滑；死区用世界单位且没随缩放更新。
- 晕 → 半衰期太长；前瞻没 clamp；多个模块都用长平滑且在打架。
- 切镜"啪"一下 → 切镜时仍在跑常规平滑，两个平滑源抢同一个字段。
- 目标被裁 → 只有画框没有前瞻/引力；或边界夹取用错了房间。
- 像素风抖动 → 没做像素吸附，或者相机位置在非整数像素上又被屏占比缩放。

## 别做的事

- 不要为了"丝滑"给相机加 `Time.deltaTime` 的平方项或二阶平滑——那是过冲的来源，除非你确实要弹簧手感。
- 不要在死区里再叠一层平滑：死区本身已经是"不动的平滑"。
- 不要用 `SmoothDamp` 调"更快"——它的 `smoothTime` 是到达时间不是半衰期，调参直觉完全不同，两者别混用同一个参数表。
- 不要给镜头加呼吸式缩放（idle zoom）除非玩法需要；它是晕动症的头号来源之一。
