# 平滑的数学：为什么是指数，不是 Lerp

## 1. 帧率无关性

### 错误写法

```csharp
cam = Vector2.Lerp(cam, player, 0.1f);   // 每帧走 10%
```

每秒走过的比例取决于帧率：

| 帧率 | 每秒剩余比例 | 每秒覆盖 |
|---|---|---|
| 30 fps | 0.9³⁰ = 4.2% | 95.8% |
| 60 fps | 0.9⁶⁰ = 0.18% | 99.82% |
| 120 fps | 0.9¹²⁰ ≈ 3e-6 | 99.9997% |

30fps 和 120fps 的镜头手感**完全不同**。而且它还依赖 `Time.timeScale`，慢动作时镜头会变得极其迟钝。

### 正确写法：指数平滑

连续时间的指数趋近：

```
dx/dt = -k · (x - target)
```

解为：

```
x(t) = target + (x₀ - target) · e^(-k·t)
```

离散化（每帧一步，`α` 是与 `dt` 相关的混合系数）：

```
α = 1 - e^(-k · dt)
x ← x + (target - x) · α
```

这个 `α` 的构造保证了**无论 dt 多大，衰减率都一致**。

### 半衰期参数化（推荐）

直接调 `k` 不直观。用**半衰期** `h`（距离缩到一半所需时间）更好调：

```
k = ln(2) / h
α = 1 - e^(-ln(2) · dt / h) = 1 - 2^(-dt/h)
```

```csharp
float Alpha(float halfLife, float dt) => 1f - Mathf.Pow(2f, -dt / halfLife);
```

**直觉标尺**：

| 半衰期 | 0.1s 后剩余 | 0.3s 后剩余 | 手感 |
|---|---|---|---|
| 0.03 s | 10% | 0.1% | 几乎等于死锁 |
| 0.08 s | 42% | 7% | 紧、干脆（动作游戏常用） |
| 0.15 s | 63% | 25% | 舒适、略带重量 |
| 0.30 s | 79% | 50% | 重、像拖着镜头 |
| 0.60 s | 89% | 71% | 晕 |

---

## 2. 指数平滑 vs SmoothDamp vs 弹簧

三者都"平滑"，但**过冲行为**完全不同，调参直觉也不同。

| | 指数平滑 `expLerp` | `Mathf.SmoothDamp` | 临界阻尼弹簧 |
|---|---|---|---|
| 过冲 | 无 | 无（临界阻尼） | 无（临界阻尼时） |
| 参数 | 半衰期 `h` | `smoothTime` + `maxSpeed` | 刚度 `ω` + 阻尼比 `ζ` |
| 参数语义 | 走完一半距离的时间 | 大约走完的时间（≈ 2.5h） | 自然频率 |
| 速度连续 | 否（目标突变时速度突变） | 是 | 是 |
| 帧率无关 | 是 | 是 | 需半隐式积分 |
| 适用 | 相机、UI | 相机（要 maxSpeed 时） | 需要物理感的物体 |

### SmoothDamp 的内部

```csharp
// Unity Mathf.SmoothDamp 核心（简化）
float omega = 2f / smoothTime;
float x = omega * deltaTime;
float exp = 1f / (1f + x + 0.48f*x*x + 0.235f*x*x*x);
float change = current - target;
float temp = (velocity + omega * change) * deltaTime;
velocity = (velocity - omega * temp) * exp;
current = target + (change + temp) * exp;
```

`smoothTime ≈ 2.5 × 半衰期`。**两者不要混用同一张参数表**——你会得到两套完全不同的手感。

`maxSpeed` 是 SmoothDamp 相对指数平滑的唯一实质优势：可以硬性限制追赶速度，避免传送/重定位时的极端甩镜。

### 临界阻尼弹簧（半隐式）

```csharp
// ζ = 1 临界阻尼，ω = 2π / 期望周期
float omega = 2f * Mathf.PI / period;
float zeta  = 1f;
float f = 1f + 2f * dt * zeta * omega;
Vector2 oo = omega * omega * dt * dt * (target - pos);
Vector2 oo2 = (vel + omega * (target - pos) * dt * zeta) * dt;
vel = (vel - oo2 * ... )   // 见 scripts/CameraMath.cs 的 SpringStep
pos += vel * dt;
```

弹簧的价值在于**速度连续**：目标突然跳变时，镜头是加速过去而不是瞬时获得速度。传送、被击退、镜头受到外力时更自然。

代价是参数不直观，且 `ζ < 1` 会过冲（有人喜欢，但会晕）。

---

## 3. 死区的数学

死区本质是一个**带迟滞的映射**：

```
f(d) = d - clamp(d, -h, h)
```

- `|d| ≤ h`：输出 0（相机不动）
- `d > h`：输出 `d - h`（相机移到让玩家刚好落在边界）
- `d < -h`：输出 `d + h`

这个函数是**分段线性且连续**的，所以在边界处没有跳变——但**导数不连续**（速度突然从 0 变成 1），这就是为什么死区后面还要跟一个短半衰期平滑。

**不要**用 `smoothstep` 做死区软过渡，除非你确实要：它会让玩家在死区边缘时相机开始缓慢漂移，失去"死区"的意义。

### 对角线死区

用切比雪夫距离（`max(|dx|/hx, |dy|/hy)`）得到的死区形状是矩形，但**斜向的实际距离是 √2 倍**。手感上表现为"斜着走更容易推动镜头"。

如果用欧氏距离 + 圆角矩形，则四条边和四个角手感一致。做法：

```
// 分离轴推挤（推荐，最简单且一致）
pushX = push(dx, hx); pushY = push(dy, hy);
// 若想圆角：
if (|dx| > hx && |dy| > hy) { /* 角部用圆形推到圆角半径 */ }
```

大多数游戏用分离轴就够了，玩家感受不到角落差异。

---

## 4. 缓动曲线（切镜用）

线性切镜看起来像传送。切镜需要 `easeInOut`：

```csharp
float EaseInOutCubic(float t) =>
    t < 0.5f ? 4f*t*t*t : 1f - Mathf.Pow(-2f*t + 2f, 3f) / 2f;

float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
```

| 曲线 | 用途 |
|---|---|
| `EaseInOutCubic` | 房间切镜（最常用，起止都柔和） |
| `EaseOutCubic` | 锁定/解除锁定的缩放缓动（进入快、收尾慢） |
| `EaseOutBack` | **不要用**在相机上，回弹会晕 |
| 线性 | 只用于过场动画的匀速轨道镜 |

---

## 5. 抖动（Screen Shake）的正确注入方式

抖动**不是**平滑的一部分。错误做法：

```csharp
cam = expLerp(cam, target + randomOffset, h, dt);  // ✗ 状态被污染
```

正确做法：

```csharp
smoothed = expLerp(smoothed, target, h, dt);   // 干净状态
rendered = smoothed + traumaShake(now);        // 纯呈现层
```

用 **trauma 模型**而不是简单的 `Random.insideUnitCircle * amp`：

```csharp
trauma = Mathf.Clamp01(trauma + added);         // 事件累加
trauma = Mathf.Max(0f, trauma - decayRate * dt); // 线性衰减
float shake = trauma * trauma;                  // 平方 → 小 trauma 几乎不可见
offset = new Vector2(Noise(seed, t) , Noise(seed+1, t)) * maxOffset * shake;
```

用 `trauma²` 让抖动在结尾平滑地消失；用 Perlin noise 而不是 `Random`，避免高频一帧一跳的"电火花"感。

**抖动绝不要影响平滑状态**，否则镜头会永远追不上自己。

---

## 6. 浮点与像素吸附

像素风游戏要吸附到像素网格：

```csharp
float ppu = 16f;
int px = Mathf.RoundToInt(pos.x * ppu);
pos.x = px / ppu;
```

**陷阱**：如果相机的 `orthographicSize` 让每个世界单位不是整数像素，吸附后画面仍会闪烁（纹理采样在像素之间）。正确做法是用 Unity 的 **Pixel Perfect Camera**（`com.unity.2d.pixel-perfect`），它会同时处理正交尺寸、分辨率、以及 URP 的 `cameraPosition` 吸附。

**另一个陷阱**：像素吸附 + 平滑 = 每帧吸附造成的"台阶"感。像素风游戏通常用**更快的平滑**（半衰期 0.05–0.08）+ 像素吸附，让台阶不可见。
