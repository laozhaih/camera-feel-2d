# 进阶：视口、缩放、重定位与过场

## 1. 用"视口比例"而不是世界单位

所有与画面有关的距离（死区、前瞻上限、引力半径、瞄准半径、边界 margin）都应该按**当前视口**换算，否则：

- 相机缩放后全部失效
- 16:9 和 4:3 下的手感不同
- 窗口拉伸后失效

```csharp
float HalfHeight => cam.orthographicSize;
float HalfWidth  => HalfHeight * cam.aspect;

Vector2 DeadZoneHalfSize => new(HalfWidth  * deadZoneFraction.x,
                                HalfHeight * deadZoneFraction.y);
```

**注意改变缩放时同步更新**：已经平滑过的偏移量不会自动缩小。缩放变化时要按比例缩放所有内部偏移状态，否则拉远镜头后前瞻仍然按旧尺度偏置。

```csharp
void OnOrthoSizeChanged(float oldSize, float newSize) {
    float k = newSize / oldSize;
    lookAheadOffset *= k;
    aimOffset      *= k;
    poiPull        *= k;
}
```

---

## 2. 边界夹取的正确实现

相机是**矩形**，边界也是矩形。要保证相机矩形的四条边不越界：

```csharp
float halfH = cam.orthographicSize;
float halfW = halfH * cam.aspect;

float minX = bounds.min.x + halfW, maxX = bounds.max.x - halfW;
float minY = bounds.min.y + halfH, maxY = bounds.max.y - halfH;

// 关键：房间比视口还小时，min > max，必须中心对齐
pos.x = minX > maxX ? (bounds.min.x + bounds.max.x) * 0.5f : Mathf.Clamp(pos.x, minX, maxX);
pos.y = minY > maxY ? (bounds.min.y + bounds.max.y) * 0.5f : Mathf.Clamp(pos.y, minY, maxY);
```

`min > max` 那一行是整个函数最容易被忘掉的部分。少了它，小房间会把相机夹到房间左上角，画面露出一半黑边。

**夹取要在平滑之后**：

```
target → smooth → clamp → present
```

反过来（先 clamp target 再 smooth）会得到：玩家贴墙时相机被"吸住"，离开时又"弹出去"。

---

## 3. 重定位 / 传送

玩家传送时调 `expLerp` 会让镜头横穿整个地图。三种处理：

| 做法 | 何时用 |
|---|---|
| `SnapTo(target)` 瞬移 | 换场景、章节、黑屏转场中 |
| 淡出→瞬移→淡入 | 同一场景内的远距离传送 |
| 保留平滑但临时提高 `maxSpeed` | 传送距离短（< 2 屏），希望观众看到移动 |

```csharp
public void SnapTo(Vector2 p) {
    smoothed = p;
    transform.position = ApplyPresent(p);
    // 内部偏移状态也要重置，否则前瞻/瞄准偏置会残留
    foreach (var m in modifiers) m.ResetState();
}
```

**别忘了重置模块状态**。只重置 `smoothed` 而让前瞻偏移保留，会让镜头在传送后立刻偏出去。

---

## 4. 缩放（Zoom）

相机缩放是**最容易引发晕动症**的变量。规则：

1. **缩放必须比平移慢。** 平移半衰期 0.1s 时，缩放用 0.25–0.4s。
2. **缩放范围要 clamp。** `[minOrtho, maxOrtho]`，且要有 hysteresis（见 01-levels 第 8 级）。
3. **不要给缩放加正弦呼吸。** 除非是水下/失重这种玩法信号。
4. **像素风不要缩放。** 改用平移；非要缩放就用整数倍（1x/2x）。

```csharp
// 缩放与平移的状态必须独立
ortho = Mathf.Lerp(ortho, targetOrtho, CameraMath.Alpha(zoomHalfLife, dt));
```

**缩放时机**：先算缩放，再用**新的**视口做死区/夹取换算。否则拉远的那一帧里死区还是旧尺寸，会有一次跳变。

---

## 5. 长宽比适配

- **4:3 vs 16:9**：固定垂直视野（`orthographicSize` 固定）时，宽屏会多看到水平内容。这通常是好的（切掉的是上下，不是左右）。
- **超宽屏 / 双屏**：固定 `orthographicSize` 会让角色显得很小。考虑让相机在超宽比下略微增大 `orthographicSize`。
- **黑边（letterbox）**：过场用。用第二个相机渲染到 RenderTexture 再绘制到 UI，或直接用 `Camera.rect` 压扁。

```csharp
// 保证至少在某种比例下可见的最小宽度
float minHalfWidth = 8f;
float orthoForAspect = minHalfWidth / cam.aspect;
cam.orthographicSize = Mathf.Max(baseOrtho, orthoForAspect);
```

---

## 6. 过场镜（Cinematic）

过场不要复用游戏相机的平滑逻辑。做一个独立的 `CameraRig`：

- 关键帧列表（位置、缩放、时长、缓动）
- 每段独立插值，段间可 `Snap`
- 过场结束时把 `smoothed` 置为入场位置再交给游戏相机，避免"啪"

**镜头劫持（camera hijack）契约**：任何临时接管相机的系统（必杀技特写、处决、对话特写）必须：

1. 记录当前 `smoothed` 状态
2. 完全停用游戏相机组件（`enabled = false`），而不是"覆盖 transform"
3. 结束时恢复状态并 `Snap`

只覆盖 `transform.position` 而组件仍在跑，它的 `LateUpdate` 会下一帧把镜头拽回去，产生一格一格的打架。

---

## 7. 死亡 / 复活 / 检查点

- 死亡时**不要**让相机跟着尸体下落——保留在死亡位置或缓慢推近。
- 复活/读档：`SnapTo(player)`，不要平滑过去。
- 检查点的镜头可以用 `EaseOutCubic` 从玩家推到检查点再回来，作为"存档成功"的反馈。

---

## 8. 分屏与多人

单相机无法同时满足两个距离很远的玩家时：

| 方案 | 说明 |
|---|---|
| 动态拉远（见第 8 级） | 两个玩家共用一个相机，拉远有上限；超过就冻结缩放并给方向提示 |
| 分屏 | 两台相机 + `Camera.rect` 各占一半；注意每台相机自己的死区要重新按新视口比例算 |
| 主从 | 以主机玩家为准，副玩家出画时给方向箭头 |

**分屏的常见 bug**：`Camera.rect` 改变后 `cam.aspect` 不立刻更新，同一帧里算死区会用旧比例。用 `rect.width / rect.height * (screenH/screenW)` 或等一帧再算（或在 `OnPreCull` 里算）。

---

## 9. 相机层与渲染顺序

- 用**一台**相机做游戏视野，UI 用 Screen Space - Overlay 或独立相机。
- 需要后处理/像素完美时，注意 `Camera` 的 `targetTexture` 会改变 `aspect` 的来源。
- 抖动/像素吸附必须在**最终写 transform 之前**完成，不要在下游再改。

---

## 10. 性能

相机本身很便宜，贵的是它带出来的东西：

- 视差背景每帧跟着相机 `transform.position` 更新，注意不要在 `Update` 和 `LateUpdate` 里各写一次。
- 大世界用 `CinemachineConfiner2D` 的烘焙版本，别每帧做多边形包含测试。
- 引力模块每帧遍历所有 POI 是 O(n)；用空间哈希或只维护"当前屏幕附近的 POI 列表"。
- Gizmo 绘制在 `OnDrawGizmosSelected` 里，别放 `OnDrawGizmos`（编辑器里会一直画）。
