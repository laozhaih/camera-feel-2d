# Unity 落地：装配步骤、Cinemachine 对照与已知的坑

## 1. 五分钟装配

1. 把 `scripts/` 下全部 `.cs` 放进 `Assets/Scripts/Camera/`（自定义命名空间 `CameraFeel`）。
2. 选中 `Main Camera`，加 `CameraFollow2D`。
3. `Target` 拖玩家 Transform。
4. 如果玩家有 `Rigidbody2D`：设 `Interpolation = Interpolate`，并把 Rigidbody 拖到 `Target Body`（用于取真实速度）。
5. 加 `CameraBounds2D`，`Bounds` 用场景里的矩形（可挂一个空物体 + `RectBounds` 手填，或用房间系统）。
6. 按需加模块：`CameraLookAhead` / `CameraPointOfInterest` / `CameraAimOffset` / `CameraDualTarget`。它们会被 `CameraFollow2D` 自动发现（`GetComponents<ICameraModifier>()`），不需要手动连线。
7. 想要级 4：加 `CameraRooms`，把房间矩形填进去。
8. 想要可视化：加 `CameraFollow2DDebug`，选中相机就能在 Scene 视图看到死区/前瞻/引力范围。

**执行顺序**：`CameraFollow2D` 已标注 `[DefaultExecutionOrder(1000)]`，保证在玩家脚本之后运行。如果你的玩家移动脚本也设了很大的 order，请确保相机更大。

---

## 2. 与 Cinemachine 的对照

| 本 skill | Cinemachine 2D | 说明 |
|---|---|---|
| 级 2 指数平滑 | `CinemachineFramingTransposer` 的 X/Y Damping | Cinemachine 的 Damping 是"到达时间"而非半衰期，标定不同 |
| 级 3 死区 | `Dead Zone Width/Height` | 一致；Cinemachine 的死区也是分离轴 |
| 级 4 房间切镜 | `CinemachineConfiner2D` + 多台 vcam + `CinemachineBrain` blend | Confiner2D 负责夹取，切镜靠 vcam 切换 |
| 级 5 前瞻 | `Lookahead Time` / `Lookahead Smoothing` | 同类 |
| 级 6 引力 | `CinemachineTargetGroup`（权重） | Group 是加权平均，不是"边缘才拉" |
| 级 7 瞄准 | 手动改 `Follow offset` | 无内建 |
| 级 8 双目标 | `CinemachineTargetGroup` + `Group Framing` | 会拉远，但需要自己加 hysteresis |

**什么时候用 Cinemachine**：需要多机位、Timeline 过场、blend 曲线、状态驱动切换。
**什么时候用本 skill**：需要精确手感控制、像素完美、或者不想引入依赖。两者可以共存——用 `CameraFollow2D` 做主相机，过场时临时 `CinemachineBrain` 接管（记得遵守"镜头劫持契约"）。

---

## 3. 物理与插值（最常见的抖动来源）

Unity 2D 里玩家位置有三个"版本"：

| 来源 | 何时更新 | 能不能给相机用 |
|---|---|---|
| `FixedUpdate` 里的 `rb.position` | 固定步长（50Hz） | ✗ 相机会一格一格 |
| `transform.position`（开了 Interpolation） | 每帧，插值到渲染位置 | ✓ **推荐** |
| 自己缓存的 `lastPos` 差分速度 | 每帧 | ✓ 但只用于速度 |

所以：

```csharp
// LateUpdate
Vector2 p = target.position;           // 已是插值后的渲染位置
Vector2 v = targetBody ? targetBody.linearVelocity : Vector2.zero;  // 真实物理速度
```

**注意 Unity 6**：`Rigidbody2D.velocity` 已改名为 `linearVelocity`（旧名仍可用但会警告）。代码里做了条件编译。

---

## 4. 像素完美相机

用 `com.unity.2d.pixel-perfect` 的 `PixelPerfectCamera`：

- 它会**自己**写 `camera.transform.position` 的吸附。如果你同时开了 `CameraFollow2D.pixelSnap`，两者会打架 → **二选一**。
- `PixelPerfectCamera` 的 `Crop Frame` 选项会改变有效视口，此时 `cam.aspect` 不是真实可视比例。用 `PixelPerfectCamera.orthographicSize` 反推真实半高。
- URP 下开 `Upscale Render Texture` 时，抖动和吸附都在低分辨率空间生效，效果更"像素"。

---

## 5. 常见报错与坑

| 现象 | 原因 | 修法 |
|---|---|---|
| 相机在编辑器里乱跑 | `LateUpdate` 里读了未初始化的 `target` | `OnEnable` 里 `smoothed = target ? target.position : transform.position` |
| 暂停游戏镜头还在动 | 用了 `Time.unscaledDeltaTime` | 相机应该用 `Time.deltaTime` |
| 慢动作时镜头像在水里 | 同上，或 `timeScale` 影响了两处 | 统一用 `Time.deltaTime` |
| 切场景后相机跑到原点 | 新场景的相机没有重新初始化 `smoothed` | `OnEnable` 里 `SnapTo` |
| 相机跟错目标 | 多个 `CameraFollow2D` 挂在不同物体上，或场景里有第二个相机 | 检查 `Camera.main` 唯一性 |
| 抖动看起来是"半个像素" | 相机 z 不为整数 / 正交尺寸非整数倍 | 固定 `z = -10`，正交尺寸用整数像素 |
| 双目标拉远后边缘露黑 | 拉远后没重新夹取边界 | 拉远后立刻跑一次 `ClampToBounds` |

---

## 6. 从其他引擎移植

本 skill 的数学部分与引擎无关，只有调用方式不同：

| 概念 | Unity | Godot 4 | 纯 JS |
|---|---|---|---|
| 指数平滑 | `1 - Mathf.Pow(2, -dt/h)` | `1 - exp(-ln2*dt/h)` | 同 |
| 正交半高 | `cam.orthographicSize` | `camera.size * 0.5` | `h/2` |
| 视口半宽 | `orthoSize * cam.aspect` | `size * 0.5 * aspect` | `w/2` |
| 物理速度 | `rb.linearVelocity` | `velocity` | 自己维护 |
| 帧末回调 | `LateUpdate` | `_Process` | `requestAnimationFrame` |
| 场景边界 | `Bounds` | `Rect2` | `{x,y,w,h}` |

`scripts/README.md` 里有一份最小可移植的纯数学部分（只依赖 `Vector2`，换成任何向量类型都能用）。
