# 八级镜头阶梯：机制、伪代码与失败模式

每一级都是在上一级之上**新增一层**。本文按"要解决什么问题"组织，而不是按代码组织。

---

## 级 1 · 死锁跟随 (Hard Lock)

相机中心 = 玩家位置，零延迟。

```
cam.position = player.position
```

**优点**：零延迟，输入到画面的映射绝对精确。
**缺点**：玩家每个方向的抖动 1:1 放大到全画面；`FixedUpdate` 物理位移会造成明显阶梯。

**适合**：原型期、音游、网格解谜、需要像素级对位的关卡编辑器。
**不适合**：任何需要长时间游玩的动作游戏——它是晕动症最强的配置。

---

## 级 2 · 平滑缓动 (Smooth / Exponential)

相机以指数方式追赶玩家。

```
halflife = 0.10s
t = 1 - exp(-ln2 * dt / halflife)
cam = lerp(cam, player, t)
```

**关键性质**：`t` 只依赖 `dt`，帧率无关；追赶速度与距离成正比，所以永远不会有"最后一段爬行"。

**为什么不用 `lerp(cam, player, 0.1)`**：60fps 下每帧走 10%，120fps 下每帧也走 10%，一秒内走过的比例分别是 `1-0.9^60 = 99.8%` 和 `1-0.9^120 = 99.9997%`——手感完全不同。

**半衰期的直觉**：半衰期 = 距离缩到一半所需时间。0.1s 意味着 0.3s 后还剩 12.5%。人眼能察觉 0.4s 以上的滞后。

**失败模式**：
- 半衰期 > 0.25s → 玩家会觉得"角色在冰上滑"，尤其在需要精确走位时。
- 追赶速度不设上限 → 冲刺/传送时镜头会甩出一段夸张的移动。传送请显式 `Snap()`。

---

## 级 3 · 中心死区 (Dead Zone)

玩家在一个以相机中心为心的小矩形内移动时，相机完全不动；越过边界后相机只移动**刚好够让玩家回到边界上**的距离。

```
delta = player - cam
pushX = delta.x > halfW ? delta.x - halfW : (delta.x < -halfW ? delta.x + halfW : 0)
pushY = 同理
cam += (pushX, pushY)
```

**为什么有效**：把玩家的微操抖动吸收掉，画面保持稳定；只有持续位移才推动画面。

**死区尺寸**：按**视口比例**算（如 16% × 12%），不要写死世界单位——否则缩放/分辨率一变就失效。

**死区+平滑的组合（推荐）**：死区输出的是"相机的期望位置"，再对这个期望位置做一次短半衰期（0.04–0.08s）的指数平滑，能消除死区边界处的"顿一下"。

```
desired = cam + deadzonePush(player)
cam = expLerp(cam, desired, 0.06, dt)
```

**失败模式**：
- 死区太大（> 30%）→ 玩家贴着边缘走，看不到前方。
- 死区在斜向移动时用切比雪夫距离 → 对角线死区比正方向大 √2 倍，手感不一致。用独立的 x/y 轴推挤（上面写法）才是正确的。
- 死区中心不跟随相机而跟随玩家 → 相机自己会跑。

**Idle recenter（可选）**：玩家静止 N 秒后把死区缓缓收回到中心，画面会"回到正位"。很舒服，但要确保它不会和瞄准偏移打架。

---

## 级 4 · 逐房间切镜 (Room Snapping)

相机取景框由"当前房间"的矩形决定，跨房间时缓动切过去。

```
room = 包含玩家的房间
if room != currentRoom:
    StartTransition(from: cam, to: clampToRoom(room, player), duration: 0.25s, ease: InOutCubic)
    currentRoom = room
else:
    cam = clampToRoom(room, smoothFollow(player))
```

**关键细节**：
1. 房间**大于**视口时，房间内仍是常规跟随 + 边界夹取。
2. 房间**小于**视口时，相机必须居中到房间中心，否则会露黑边。
3. 切镜期间**必须绕过常规平滑**，否则两个平滑源抢同一个字段，会得到"啪"一下的硬跳。
4. 玩家在门框（两个房间的重叠区）来回走时要有**滞后**：进房用门内侧一点，出房用门外侧一点，否则会疯狂来回切。
5. 切镜用 ease-in-out，不要线性。线性切镜看起来像传送。

**变体**：不切镜而是"边界软约束"——房间边界对相机做弹簧约束（`spring` 而不是 `hard clamp`），跨房间时自然滑过去。适合开放一点的关卡。

---

## 级 5 · 视野前瞻 (Look-Ahead)

把相机目标沿玩家速度方向前移一点，让玩家看到"将要去的地方"。

```
lookAheadTime = 0.2s
maxOffset = viewport * 0.2
raw = player.velocity * lookAheadTime
offset = clampMagnitude(raw, maxOffset)
offset = expLerp(offsetCurrent, offset, lookAheadHalfLife=0.3s, dt)  // 独立、更慢的平滑
camTarget = player + offset
```

**必须做的三件事**：
1. **前置 clamp**。不 clamp 时，一次冲刺会把画面甩到几屏之外。
2. **独立且更慢的平滑**。前瞻和玩家位移用同一个半衰期会让画面随每个方向键抖动。前瞻用 0.25–0.4s。
3. **静止时归零**。玩家停下后前瞻偏置要自回 0，否则画面会一直偏在一侧（可以用 `MoveTowards(offset, 0, recenterRate*dt)`）。

**失败模式**：
- 前瞻按**朝向**而不是速度 → 玩家后退时镜头反向甩。
- 前瞻用 `position` 差分算速度 → 差分噪声被放大。用 `Rigidbody2D.linearVelocity`。
- 前瞻 + 死区同时开且死区很大 → 前瞻被死区吃掉，看起来没效果。

---

## 级 6 · 重点引力 (Point-of-Interest Gravity)

视野内出现高价值对象（宝箱、Boss、掉落、NPC）时，镜头朝它偏移一小段。

```
for poi in POIs:
    d = distance(player, poi)
    if d > radius: continue
    if !inViewport(poi, margin=0.1): continue      // 已在视野内且不靠近边缘就不拉
    w = smoothstep(radius, radius*0.25, d)          // 越近越强
    pull += normalize(poi - player) * min(d * 0.5, maxPull) * w
camTarget = player + pull + (其他模块)
```

**设计原则**：
- **权重永远 < 1，且要衰减到 0。** 引力占满就是死锁到宝箱，玩家会失去控制感。
- **只在对象处于视野边缘时才拉。** 已经在画面中央的对象不需要拉。
- **要有优先级和开关。** 同一时刻只让最强的 1–2 个 POI 生效，否则多个引力叠加会把镜头推到无意义的位置。
- **POI 有生命周期。** 宝箱开完就注销，否则镜头会一直偏。

**失败模式**：
- 半径用世界单位且写死 → 缩放后失效。
- 引力模块自己再平滑一次且半衰期很短 → 和基础平滑形成拍频，画面抖动。
- 敌人也进 POI 列表 → 战斗中镜头乱跑。战斗目标应该走第 8 级（双目标），不是第 6 级。

---

## 级 7 · 瞄准偏移 (Aim Offset)

镜头朝准星 / 右摇杆方向偏移，让玩家看到弹道终点。

```
aimDir = mouseWorld - player            // 或右摇杆
offset = clampMagnitude(aimDir * weight, maxRadius)   // weight 0.4–0.7
offset = expLerp(offsetCurrent, offset, halfLife=0.3s, dt)
```

**关键**：
- **必须要有死区。** 准星离玩家很近时（< 视口 8%），偏移应该是 0，否则轻微手抖会让画面晃。用 `smoothstep(deadzone, deadzone*2, |aimDir|)` 做渐入。
- **不要用 weight = 1.0。** 等于把玩家推到画面边缘，看不到自己。
- **手柄和鼠标要用不同参数。** 手柄输入是连续且有回中的，鼠标是绝对位置且会停在任意处。手柄用 0.5 权重 + 0.25s 平滑；鼠标用 0.6 权重 + 0.3s 平滑 + 更大死区。
- **和前瞻的叠加要限幅。** 一边跑一边瞄时，`前瞻 + 瞄准` 可能超过视口 50%，必须对**合成后**的总偏移再 clamp 一次。

---

## 级 8 · 双目标同框 (Dual-Target Framing)

锁定敌人时，取景框同时覆盖玩家和锁定目标。

```
p = player.position
e = lockTarget.position
w = 0.35                                  // 偏向玩家的权重（玩家永远更靠中心）
mid = lerp(p, e, w)
dist = distance(p, e)

// 需要的半高：能覆盖两点 + padding
neededHalfHeight = dist * 0.5 + padding
targetOrtho = max(baseOrtho, neededHalfHeight / viewportAspectFactor)

// 只有超过阈值才拉远，且要滞后
if targetOrtho > currentOrtho + hysteresis: zoomOut()
if targetOrtho < currentOrtho - hysteresis: zoomIn()

camTarget = mid
camOrtho = expLerp(camOrtho, targetOrtho, 0.25s, dt)
```

**关键**：
- **玩家不能居中。** `w = 0.5` 会让玩家和目标对称，玩家会失去"我在哪"的感知。0.3–0.4 更好。
- **拉远要有上限。** 超过 1.4× 就不该再拉，改成一个"目标在屏幕外"的方向指示箭头。无限拉远会让角色变成蚂蚁。
- **缩放必须滞后（hysteresis）。** 没有滞后时，目标在阈值附近抖动会导致缩放来回抽——这是最恶心的镜头 bug 之一。
- **退出锁定要缓动回来。** 直接 `Snap` 回去会晕。
- **不要和像素完美相机同时用缩放。** 像素风游戏里，缩放会破坏像素网格；改用"平移 + 方向指示"。

---

## 组合矩阵

| 玩法 | 推荐组合 |
|---|---|
| 平台跳跃 / 横版跑酷 | 2 + 5（只加水平前瞻）+ 边界夹取 |
| 俯视角地牢探索 | 3 + 4 + 6 |
| 双摇杆射击 | 3 + 5 + 7 |
| 弹幕躲闪 | 3（小死区）+ 5（强前瞻） |
| Boss 战动作游戏 | 3 + 8 + 边界夹取 |
| 解谜 / 编辑器 | 1 或 4 |
| 类银河恶魔城 | 4 + 5 + 边界夹取（切镜用软约束） |

**不要开超过 3 个偏移模块。** 每多一层就多一个调参维度，而且它们会互相抵消。手感出问题时，先关到只剩第 2 级，确认正常后再逐个打开。
