# camera-feel-2d

**A DSH Skill + drop-in Unity C# toolkit for 2D camera feel — the 8-level ladder from
"dead-locked" to "dual-target framing", with the math, the failure modes, and working code.**

一套面向 Unity 2D 的镜头手感工具箱 + DSH Skill：把「跟随、缓动、死区、切房间、前瞻、重点引力、
瞄准偏移、双目标同框」八级镜头做成可直接装配的组件，并附上帧率无关的平滑数学、失败模式和参数起点。

---

## 八级阶梯

| 级 | 名称 | 一句话 | 组件 |
|---|---|---|---|
| 1 | 死锁跟随 | 镜头钉在玩家身上，僵硬但可读 | `CameraFollow2D`（`SmoothingMode.Lock`） |
| 2 | 平滑缓动 | 帧率无关的指数缓动 | `CameraFollow2D`（`Exponential`） |
| 3 | 中心死区 | 玩家在小框内晃动时镜头不动 | `CameraFollow2D`（`DeadZone`） |
| 4 | 逐房间切镜 | 进房间硬切 / 软移，且不出墙 | `CameraRooms` + `CameraBounds2D` |
| 5 | 视野前瞻 | 朝运动方向偏移，把「要去的地方」提前给出来 | `CameraLookAhead` |
| 6 | 重点引力 | 加权吸引到道具 / 目标点，且永不脱焦 | `CameraPointOfInterest` |
| 7 | 瞄准偏移 | 向准星 / 右摇杆偏移，看得见准心指向 | `CameraAimOffset` |
| 8 | 双目标同框 | 玩家与锁定目标同时在画面内，并带拉远抑制 | `CameraDualTarget` |

每一级都是**可选叠加**的独立组件，不想要就不挂，挂了也不会互相打架
（`CameraFollow2D` 统一合并所有修正量并统一夹取）。

![八级镜头滞后特征](docs/camera-trails.png)

上图是同一段玩家运动（向右匀速 → 急停 → 冲刺）在八种策略下的**镜头滞后曲线**
（镜头位置 − 玩家位置）。这是调参时最该盯住的一条曲线：1 级是一条压在 0 上的直线，
2 级在加减速时溢出又回落，3 级是带平台的方波，4 级是过门瞬间的阶跃，5 级整条线在 0
之下（镜头领先），6/8 级受目标牵引，7 级是恒定偏置叠加速度滞后。

> 灵感来源：抖音《好游戏镜头丝滑的秘密 从1级到8级越看越上头》（进击的小强）。
> 这里的实现是按每一级的**机制**重写的通用方案，不是对原视频工程的复刻。

---

## 三条硬规则

1. **帧率无关，永远。** 所有平滑都必须写成 `α = 1 - 2^(-dt/halfLife)` 的形式，
   或者直接用 `CameraMath.ExpLerp`。`Vector2.Lerp(a, b, 0.1f)` 在 30fps 和 144fps 下
   是两种手感——这是 2D 镜头最常见、也最难事后察觉的 bug。
2. **前瞻、引力、瞄准偏移必须有独立的、更慢的平滑。** 用跟随的 half-life 去平滑前瞻，
   等于把前瞻变成抖动的放大器。
3. **任何偏移都要有上限，且以「半个视口」为单位**，不要用世界单位。窗口比例一变，
   世界单位的偏移量就全错了。

---

## 快速开始（Unity 2021.3+，内置渲染管线 / URP 均可）

1. 把 `scripts/` 整个目录拷进 `Assets/`。
2. 相机上挂 `CameraFollow2D`，把 `target` 指向玩家。
3. 按需要叠加其余组件（第 5–8 级各一个），参数从下面的起点表开始。
4. 选中相机，挂上 `CameraFollow2DDebug` —— 死区、前瞻、引力半径、边界全部可视化。

```csharp
using CameraFeel;

public class GameBootstrap : MonoBehaviour
{
    [SerializeField] CameraFollow2D rig;
    [SerializeField] Transform player;

    void Start()
    {
        rig.target = player;
        rig.SnapToTarget();     // 出生瞬间直接对位，不要开场扫镜
    }

    public void OnCheckpoint(Vector2 point)
    {
        player.position = point;
        rig.SnapTo(point);      // 传送必须硬切，绝不能平滑
    }
}
```

详细装配与逐级原理见：

- [`SKILL.md`](SKILL.md) — 决策树、流水线、最小实现、反模式
- [`references/01-levels.md`](references/01-levels.md) — 八级机制与失败模式
- [`references/02-smoothing-math.md`](references/02-smoothing-math.md) — 平滑数学推导
- [`references/03-advanced.md`](references/03-advanced.md) — 边界、传送、缩放、分屏
- [`references/04-tuning.md`](references/04-tuning.md) — 参数表与症状诊断树
- [`references/05-unity-integration.md`](references/05-unity-integration.md) — Cinemachine 对照、报错表
- [`scripts/README.md`](scripts/README.md) — 每个组件的 API

---

## 参数起点

| 品类 | `halfLife` | `deadZoneFraction` | 前瞻 `maxOffsetFraction` | 备注 |
|---|---|---|---|---|
| 平台跳跃 | 0.05–0.08 | 0.10 | 0.20 | 前瞻比跟随快一档，落地才不飘 |
| 俯视角动作 | 0.08–0.12 | 0.14 | 0.15 | 死区要够大，否则射击时画面在晃 |
| 双摇杆射击 | 0.10 | 0.18 | 0.10 | 优先保证瞄准偏移，前瞻让位 |
| 银河城 | 0.08 | 0.12 | 0.15 | 房间切镜必须硬切或 ≤0.3s |
| 叙事 / 探索 | 0.20–0.30 | 0.20 | 0.10 | 慢是风格，不是迟钝 |

---

## 反模式

- 用 `Lerp(a, b, 0.1f)` 当平滑 —— 帧率相关，必错。
- 把相机放进 `Update` 而玩家在 `FixedUpdate` 移动 —— 抖动。相机一律 `LateUpdate`。
- 传送 / 重生也走平滑 —— 镜头会横穿整张地图。用 `SnapTo`。
- 前瞻不夹上限 —— 一次冲刺把镜头甩出画面。
- 瞄准偏移权重设为 1.0 —— 玩家被推到屏幕边缘，游戏不可读。
- 锁定目标不做拉远抑制 —— 远处 Boss 会把玩家缩成一个像素。用 `maxZoomOut` 或屏幕外指示器。

---

## 许可

MIT，见 [LICENSE](LICENSE)。代码可直接商用，不必署名。
