// CameraFollow2D.cs — the orchestrator for the 8-level 2D camera feel ladder.
//
// Pipeline (this order is not optional):
//   player position
//     -> + visual offsets  (look-ahead / POI gravity / aim offset / dual-target midpoint)
//     -> smoothing         (Lock | Exponential | DeadZone | SmoothDamp)
//     -> bounds clamp      (room bounds or map bounds)
//     -> transition blend  (level 4 room cuts)
//     -> pixel snap        (pixel-art only)
//     -> write transform   (shake would be added here, as a pure presentation offset)

using System.Collections.Generic;
using UnityEngine;

namespace CameraFeel
{
    /// <summary>
    /// A module that nudges the camera target before smoothing.
    /// Implement on a component next to <see cref="CameraFollow2D"/>; it is discovered automatically.
    /// </summary>
    public interface ICameraModifier
    {
        /// <summary>Add to <paramref name="targetPos"/> and optionally request a zoom.</summary>
        void ContributeTarget(CameraFollow2D cam, float dt, ref Vector2 targetPos, ref float targetOrthoSize);

        /// <summary>Drop all internal smoothing state (teleport, scene change, cutscene handover).</summary>
        void ResetState();

        /// <summary>Scale internal offsets when the camera zoom changes, so offsets keep their screen size.</summary>
        void ScaleState(float factor);
    }

    [DefaultExecutionOrder(1000)]
    [RequireComponent(typeof(Camera))]
    public class CameraFollow2D : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("Usually the player. Its RENDER position is read (interpolated transform), not the physics position.")]
        public Transform target;

        [Tooltip("Optional. Used for true velocity in look-ahead; avoids position-difference noise.")]
        public Rigidbody2D targetBody;

        [Header("Smoothing (levels 1-3)")]
        public SmoothingMode mode = SmoothingMode.Exponential;

        [Tooltip("Seconds to cover half the remaining distance. 0.06-0.15 is the sweet spot; >0.25 starts to feel nauseating.")]
        [Min(0.001f)] public float halfLife = 0.10f;

        [Tooltip("SmoothDamp only: roughly 2.5x the equivalent half-life.")]
        [Min(0.001f)] public float smoothTime = 0.15f;

        [Tooltip("SmoothDamp only: hard cap on catch-up speed. Prevents extreme whip on teleports.")]
        public float maxSpeed = Mathf.Infinity;

        [Header("Dead zone (level 3) — fractions of the viewport")]
        [Tooltip("Half-size of the dead zone as a fraction of half the viewport. 0.16 x 0.12 is a good start.")]
        public Vector2 deadZoneFraction = new Vector2(0.16f, 0.12f);

        [Tooltip("Short smoothing applied after the dead-zone push, to soften the zone boundary kink.")]
        [Min(0.001f)] public float deadZoneSmoothing = 0.05f;

        [Header("Zoom")]
        [Tooltip("Zoom is deliberately slower than panning.")]
        [Min(0.001f)] public float zoomHalfLife = 0.30f;
        public float baseOrthoSize = 5f;
        public float minOrthoSize = 3f;
        public float maxOrthoSize = 12f;

        [Header("Offset composition")]
        [Tooltip("Hard cap on the SUM of all modifier offsets, as a fraction of half the viewport. " +
                 "Without it, look-ahead + aim can push the player off screen.")]
        [Range(0f, 1f)] public float maxCombinedOffsetFraction = 0.5f;

        [Header("Bounds")]
        public CameraBounds2D bounds;

        [Header("Pixel art")]
        public bool pixelSnap = false;
        public float pixelsPerUnit = 16f;

        [Header("Debug")]
        public bool drawDebugGizmos = false;

        // ---------------------------------------------------------------- runtime

        Camera _cam;
        ICameraModifier[] _modifiers;
        Vector2 _followPos;          // smoothing state; bounds-clamped, never polluted by transitions
        Vector2 _velocity;           // SmoothDamp velocity
        float _ortho;
        bool _initialized;

        Rect? _boundsOverride;       // set by CameraRooms each frame
        float _transitionRemaining;
        float _transitionDuration;
        Vector2 _transitionFrom;

        public Camera UnityCamera => _cam;
        public Vector2 FollowPosition => _followPos;
        public Vector2 PresentPosition => transform.position;
        public float OrthoSize => _ortho;
        public float HalfHeight => _cam.orthographicSize;
        public float HalfWidth => _cam.orthographicSize * _cam.aspect;
        public bool IsTransitioning => _transitionRemaining > 0f;
        public float TransitionProgress =>
            _transitionDuration <= 0f ? 1f : 1f - Mathf.Clamp01(_transitionRemaining / _transitionDuration);

        /// <summary>Half-size of the dead zone in world units, derived from the live viewport.</summary>
        public Vector2 DeadZoneHalfSize => new Vector2(
            HalfWidth * Mathf.Clamp01(deadZoneFraction.x),
            HalfHeight * Mathf.Clamp01(deadZoneFraction.y));

        void Awake()
        {
            _cam = GetComponent<Camera>();
            if (baseOrthoSize <= 0f) baseOrthoSize = _cam.orthographicSize;
            _ortho = baseOrthoSize;
            CacheModifiers();
        }

        void OnEnable()
        {
            _initialized = false;
        }

        void CacheModifiers()
        {
            var all = GetComponents<MonoBehaviour>();
            var list = new List<ICameraModifier>(all.Length);
            foreach (var mb in all)
                if (mb is ICameraModifier m && !ReferenceEquals(mb, this))
                    list.Add(m);
            _modifiers = list.ToArray();
        }

        void Init()
        {
            _followPos = target != null ? (Vector2)target.position : (Vector2)transform.position;
            _velocity = Vector2.zero;
            _ortho = baseOrthoSize;
            _cam.orthographicSize = _ortho;
            _followPos = ClampToActiveBounds(_followPos);
            _initialized = true;
        }

        // ---------------------------------------------------------------- main loop

        void LateUpdate()
        {
            if (target == null) return;
            if (!_initialized) Init();
            if (_modifiers == null || _modifiers.Length == 0) CacheModifiers();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // paused: do not move, do not accumulate

            // 1) base target + per-frame modifiers
            Vector2 playerPos = target.position;
            Vector2 desired = playerPos;
            float desiredOrtho = baseOrthoSize;

            for (int i = 0; i < _modifiers.Length; i++)
                _modifiers[i].ContributeTarget(this, dt, ref desired, ref desiredOrtho);

            // 2) clamp the SUM of offsets, not each one (they can add up)
            Vector2 totalOffset = desired - playerPos;
            float maxOffset = HalfWidth * Mathf.Clamp01(maxCombinedOffsetFraction);
            desired = playerPos + CameraMath.ClampMagnitude(totalOffset, maxOffset);

            // 3) zoom first, so the dead zone / bounds below use the NEW viewport
            float prevOrtho = _ortho;
            _ortho = Mathf.Clamp(
                CameraMath.ExpLerp(_ortho, desiredOrtho, zoomHalfLife, dt),
                minOrthoSize, maxOrthoSize);
            _cam.orthographicSize = _ortho;

            if (!Mathf.Approximately(prevOrtho, _ortho))
            {
                float k = _ortho / Mathf.Max(0.0001f, prevOrtho);
                for (int i = 0; i < _modifiers.Length; i++) _modifiers[i].ScaleState(k);
            }

            // 4) smoothing
            switch (mode)
            {
                case SmoothingMode.Lock:
                    _followPos = desired;
                    break;

                case SmoothingMode.SmoothDamp:
                    _followPos = CameraMath.SmoothDamp(_followPos, desired, ref _velocity,
                                                       smoothTime, maxSpeed, dt);
                    break;

                case SmoothingMode.DeadZone:
                    {
                        Vector2 pushed = _followPos + CameraMath.DeadZonePush(desired, _followPos, DeadZoneHalfSize);
                        // A short smoothing removes the velocity discontinuity at the zone boundary.
                        _followPos = CameraMath.ExpLerp(_followPos, pushed, deadZoneSmoothing, dt);
                        break;
                    }

                default:
                    _followPos = CameraMath.ExpLerp(_followPos, desired, halfLife, dt);
                    break;
            }

            // 5) bounds clamp AFTER smoothing, written back so the state stays inside
            _followPos = ClampToActiveBounds(_followPos);

            // 6) room transition blend (level 4) — blends the presented position only
            Vector2 present = _followPos;
            if (_transitionRemaining > 0f)
            {
                _transitionRemaining -= dt;
                float t = _transitionDuration <= 0f ? 1f
                        : 1f - Mathf.Clamp01(_transitionRemaining / _transitionDuration);
                present = Vector2.LerpUnclamped(_transitionFrom, _followPos, CameraMath.EaseInOutCubic(t));
            }

            // 7) pixel snap
            if (pixelSnap) present = CameraMath.SnapToPixel(present, pixelsPerUnit);

            // 8) write
            transform.position = new Vector3(present.x, present.y, transform.position.z);
        }

        // ---------------------------------------------------------------- public API

        /// <summary>Angle-independent instantaneous reposition. Use for teleports, scene loads, respawns.</summary>
        public void SnapTo(Vector2 worldPos)
        {
            _followPos = ClampToActiveBounds(worldPos);
            _velocity = Vector2.zero;
            _transitionRemaining = 0f;
            if (_modifiers != null)
                for (int i = 0; i < _modifiers.Length; i++) _modifiers[i].ResetState();
            transform.position = new Vector3(_followPos.x, _followPos.y, transform.position.z);
        }

        public void SnapToTarget()
        {
            if (target != null) SnapTo(target.position);
        }

        /// <summary>
        /// Level 4 room cut: eases from wherever the camera is now to whatever the normal
        /// follow logic says, over <paramref name="duration"/> seconds.
        /// The smoothing state keeps running underneath, so the camera lands exactly right.
        /// </summary>
        public void BeginTransition(float duration = 0.28f)
        {
            _transitionFrom = transform.position;
            _transitionDuration = Mathf.Max(0.001f, duration);
            _transitionRemaining = _transitionDuration;
        }

        /// <summary>CameraRooms calls this every frame to constrain the view to the active room.</summary>
        public void SetBoundsOverride(Rect? rect)
        {
            _boundsOverride = rect;
        }

        public Rect? GetActiveBoundsRect()
        {
            if (_boundsOverride.HasValue) return _boundsOverride;
            if (bounds != null) return bounds.GetRect();
            return null;
        }

        Vector2 ClampToActiveBounds(Vector2 p)
        {
            Rect? r = GetActiveBoundsRect();
            if (!r.HasValue) return p;
            return CameraMath.ClampToRect(p, r.Value, HalfWidth, HalfHeight);
        }

        /// <summary>Applies a zoom request that is not driven by a modifier (e.g. a cutscene).</summary>
        public void SetBaseOrthoSize(float size, bool snap = false)
        {
            baseOrthoSize = Mathf.Clamp(size, minOrthoSize, maxOrthoSize);
            if (snap)
            {
                _ortho = baseOrthoSize;
                _cam.orthographicSize = _ortho;
            }
        }
    }
}
