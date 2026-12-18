# scripts/

Drop the whole folder into `Assets/` (or any subfolder). No packages, no external
dependencies, no Editor-only code — these compile in a plain 2D project.

| File | Attach to | Adds |
|---|---|---|
| `CameraMath.cs` | — (static helper) | Frame-rate-independent lerp, springs, dead zone push, rect clamping, easing, pixel snapping |
| `CameraFollow2D.cs` | the Camera | The rig: follow, dead zone, zoom, bounds, transitions, pixel snap, modifier interface |
| `CameraBounds2D.cs` | the Camera | A `Collider2D` or a manual `Rect` as the camera limits |
| `CameraRooms.cs` | the Camera | Room-by-room framing with hard cuts and soft transitions |
| `CameraLookAhead.cs` | the Camera | Velocity look-ahead (level 5) |
| `CameraPointOfInterest.cs` | the Camera | Gravity toward score pickups / markers (level 6) |
| `CameraAimOffset.cs` | the Camera | Bias toward the crosshair / right stick (level 7) |
| `CameraDualTarget.cs` | the Camera | Keep player + lock target in frame (level 8) |
| `CameraFollow2DDebug.cs` | the Camera | Scene-view gizmos for dead zone, look-ahead, POI, bounds |

`CameraFollow2D` **must** exist on the camera. Everything except `CameraMath` and
`CameraBounds2D` is optional; each one quietly does nothing until configured.

---

## Component order on the camera

The modules are order-independent — `CameraFollow2D` discovers them and calls them in a
fixed order regardless of where they sit in the Inspector:

```
CameraLookAhead  →  CameraAimOffset  →  CameraPointOfInterest  →  CameraDualTarget
```

`CameraRooms` runs earlier (`[DefaultExecutionOrder(900)]`) so the room's bounds and
transition are in place before the frame is computed; `CameraFollow2D` runs at 1000.

---

## CameraFollow2D — the rig

```csharp
using CameraFeel;

[SerializeField] CameraFollow2D rig;
[SerializeField] Transform player;

void Start()
{
    rig.target = player;
    rig.SnapToTarget();          // no opening pan on spawn
}

// Teleport a portal/checkpoint: cut, don't smear.
public void OnRespawn(Vector2 point)
{
    player.position = point;
    rig.SnapTo(point);
    rig.BeginTransition(0.35f);  // optional: a short fade-in from the cut
}
```

| Member | Purpose |
|---|---|
| `target` | What to follow. Assign once. |
| `SmoothingMode` | `Lock` / `Exponential` / `DeadZone` / `SmoothDamp` — use `DeadZone` for action games |
| `halfLife` | 0.08–0.12 action, 0.2–0.3 cinematic, 0.05 platformer |
| `deadZoneFraction` | 0.10–0.20 of the half-viewport. `0` is level 2. |
| `FollowPosition` | The smoothing state (see it in red in the Scene view) |
| `PresentPosition` | What is actually rendered (white in the Scene view) |
| `HalfWidth` / `HalfHeight` | Current view half-extents — use these for your own framing |
| `SnapTo(Vector2)` | Hard cut. Also resets every module. |
| `SnapToTarget()` | Cut to wherever the target is right now |
| `BeginTransition(float)` | Blend from the current position into normal following over N seconds |
| `SetBoundsOverride(Rect?)` | Temporary limits (boss arena, cutscene stage). `null` restores. |
| `SetBaseOrthoSize(float)` | Change the neutral zoom (entering a cave, a boss fight) |

---

## CameraBounds2D

Attach it to the camera (or anywhere) and point it at either a `Collider2D` that
traces the playable area, or a manual `Rect` (`source = Manual`).

```csharp
using CameraFeel;
public class LevelBounds : MonoBehaviour
{
    [SerializeField] CameraFollow2D rig;

    // Boss arena: temporary limits without touching the level's collider.
    public void EnterArena(Rect arena) => rig.SetBoundsOverride(arena);

    // Back to the level bounds (whatever CameraBounds2D says).
    public void ExitArena() => rig.SetBoundsOverride(null);
}
```

`SetBoundsOverride` beats `CameraBounds2D` while it is set; `null` restores it. Note
that `CameraRooms`, if present, writes an override every frame — so do not hand-manage
overrides in a level that also uses rooms.

The camera centre can never leave `rect` inset by the view half-extents — and if a
room is *smaller* than the view, the camera centres on it instead of clamping, so you
never see past the walls.

---

## CameraRooms

Add one entry to the `rooms` list per room. The camera uses the room's `rect` as
bounds **and** the room's transition settings when the player crosses a boundary.

| Field | Meaning |
|---|---|
| `enterInset` | How far the player must be inside before the room claims the camera |
| `leaveMargin` | Extra distance outside before it lets go (prevents flicker in a doorway) |
| `hardCut` | Instant cut — correct for Metroidvania-style dollhouse rooms |
| `transitionDuration` | Smooth pan — correct for an outdoor zone |

Distance hysteresis is on the boundary distance, not on which room "contains" the
player, so two rooms sharing a doorway cannot fight over the camera.

---

## CameraLookAhead

No wiring needed: by default it reads `CameraFollow2D.target`. Assign `source` to look
ahead along a different transform, or assign `sourceBody` to a `Rigidbody2D` for a
clean velocity (recommended — position differencing jitters on physics frames).

```csharp
[SerializeField] CameraLookAhead lookAhead;

void Start()
{
    lookAhead.source = player;
    lookAhead.sourceBody = player.GetComponent<Rigidbody2D>();
}
```

`lookAheadTime` is 0.12–0.30 s of travel; `maxOffsetFraction` caps the lead as a
**fraction of the half-viewport** (0.12–0.25), not in world units, so it keeps working
when the window aspect ratio changes. `halfLife` should be *slower* than the follow's
(0.25–0.40 s) — look-ahead is a guess about the future and should not twitch. On
horizontal-only games set `horizontalOnly` so vertical jumps do not push the view.

---

## CameraPointOfInterest

```csharp
using CameraFeel;

public class Coin : MonoBehaviour { }
```

Add `PointOfInterest` to any marker that should pull the camera:

```csharp
using CameraFeel;
public class Coin : MonoBehaviour
{
    PointOfInterest poi;
    void Awake()
    {
        poi = gameObject.AddComponent<PointOfInterest>();
        poi.radius = 4f;
        poi.weight = 1f;
    }
    void OnDestroy() { if (poi) PointOfInterest.All.Remove(poi); }
}
```

`CameraPointOfInterest` aggregates every registered marker's pull, weights it by
distance, and caps the sum at `maxFraction` (0.15–0.30) of the half-viewport. Markers
are side-effect free: being looked at does not collect them.

---

## CameraAimOffset

```csharp
[SerializeField] CameraAimOffset aim;
[SerializeField] Transform crosshair;

// Level 7: follow the reticle with the mouse.
void Update()
{
    aim.aimTransform = crosshair;
    aim.inputSource = CameraAimOffset.InputSource.Mouse;   // or Transform / Stick
    aim.SetStickInput(rightStick);
}
```

`deadZoneFraction` is the point of the whole module: a crosshair sitting at rest two
pixels from the player must not move the camera. `weight` stays at 0.4–0.7 — at `1.0`
the player is pushed to the edge of the screen and the game becomes unreadable.

---

## CameraDualTarget

```csharp
[SerializeField] CameraDualTarget dual;

public void OnLock(Transform enemy)
{
    dual.SetLockTarget(enemy, true);
}

public void OnUnlock() => dual.ClearLock();
```

Lock-on framing is *needed* as soon as your game has a lock-on. Zoom-out is capped by
`maxZoomOut` (≈1.4×) on purpose: past that the player becomes a speck, and the correct
answer is an off-screen indicator, not a wider camera.

---

## CameraFollow2DDebug

Attach and select the camera. Nothing renders at runtime; everything is
`OnDrawGizmosSelected`. A visible gap between the white dot (rendered) and the red dot
(smoothing state) is the bounds clamp, a transition, or pixel snapping doing its job —
not a bug.

---

## Building your own modifier

The rig is open by design. Anything that can express itself as "move the target a bit,
or zoom a bit" is fifteen lines:

```csharp
using UnityEngine;

namespace CameraFeel
{
    public class CameraShakeHint : MonoBehaviour, ICameraModifier
    {
        public float halfLife = 0.1f;
        Vector2 _offset;

        public void ContributeTarget(CameraFollow2D cam, float dt,
                                     ref Vector2 targetPos, ref float targetOrthoSize)
        {
            _offset = CameraMath.ExpLerp(_offset, Vector2.zero, halfLife, dt);
            targetPos += _offset;
        }

        public void ResetState() { _offset = Vector2.zero; }
        public void ScaleState(float factor) { _offset *= factor; }
    }
}
```

`CameraFollow2D` clamps the *combined* offset of all modifiers to
`maxCombinedOffsetFraction` (default 0.50 of the half-viewport) so stacking modules can
never fling the player off-screen. If you need more than that, you have a composition
problem, not a parameter problem.
