// CameraMath.cs — 2D camera feel: engine-agnostic smoothing / dead zone / spring math.
// Namespace: CameraFeel. No dependencies beyond UnityEngine + UnityEngine maths.
// All smoothing helpers are FRAME-RATE INDEPENDENT.

using UnityEngine;

namespace CameraFeel
{
    /// <summary>How the camera converges on its target.</summary>
    public enum SmoothingMode
    {
        /// <summary>Level 1. Hard lock: camera center == target. Zero latency, no stability.</summary>
        Lock = 0,

        /// <summary>Level 2. Exponential smoothing. The default for most 2D games.</summary>
        Exponential = 1,

        /// <summary>Level 3. Dead zone, then a short exponential smoothing to soften edges.</summary>
        DeadZone = 2,

        /// <summary>Level 2 variant. Critically damped spring; use when you need a maxSpeed clamp.</summary>
        SmoothDamp = 3,
    }

    public static class CameraMath
    {
        // ---------------------------------------------------------------- smoothing

        /// <summary>
        /// Frame-rate-independent blend factor for a given half-life.
        /// <para>alpha = 1 - 2^(-dt/halfLife)</para>
        /// A half-life of 0.1s means "cover half the remaining distance every 0.1s".
        /// halfLife &lt;= 0 returns 1 (instant snap).
        /// </summary>
        public static float Alpha(float halfLife, float dt)
        {
            if (halfLife <= 0f) return 1f;
            if (dt <= 0f) return 0f;
            return 1f - Mathf.Pow(2f, -dt / halfLife);
        }

        /// <summary>Exponential smoothing, frame-rate independent. Never overshoots.</summary>
        public static float ExpLerp(float current, float target, float halfLife, float dt)
        {
            float a = Alpha(halfLife, dt);
            return current + (target - current) * a;
        }

        /// <summary>Exponential smoothing, frame-rate independent, per-axis.</summary>
        public static Vector2 ExpLerp(Vector2 current, Vector2 target, float halfLife, float dt)
        {
            float a = Alpha(halfLife, dt);
            return current + (target - current) * a;
        }

        /// <summary>
        /// Frame-rate-independent critical-damped spring step (semi-implicit Euler).
        /// <paramref name="period"/> is the approximate natural period in seconds
        /// (smaller = stiffer). <paramref name="damping"/> = 1 is critically damped (no overshoot);
        /// values below 1 overshoot, above 1 are sluggish.
        /// </summary>
        public static void SpringStep(ref Vector2 pos, ref Vector2 vel, Vector2 target,
                                      float period, float damping, float dt)
        {
            if (period <= 0.0001f || dt <= 0f) { pos = target; vel = Vector2.zero; return; }

            float omega = 2f * Mathf.PI / period;
            float zeta = Mathf.Max(0.01f, damping);

            Vector2 delta = pos - target;
            Vector2 accel = -omega * omega * delta - 2f * zeta * omega * vel;
            vel += accel * dt;
            pos += vel * dt;
        }

        /// <summary>
        /// Unity's Mathf.SmoothDamp for Vector2, reimplemented here so the whole module
        /// has one dependency. <paramref name="smoothTime"/> is roughly 2.5x the equivalent
        /// half-life; do not mix the two parameter scales.
        /// </summary>
        public static Vector2 SmoothDamp(Vector2 current, Vector2 target, ref Vector2 velocity,
                                         float smoothTime, float maxSpeed, float dt)
        {
            smoothTime = Mathf.Max(0.0001f, smoothTime);
            float omega = 2f / smoothTime;
            float x = omega * dt;
            float exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);

            Vector2 change = current - target;
            float maxChange = maxSpeed * smoothTime;
            if (!float.IsInfinity(maxSpeed) && maxChange > 0f)
                change = ClampMagnitude(change, maxChange);

            Vector2 originalTarget = target;
            target = current - change;

            Vector2 temp = (velocity + omega * change) * dt;
            velocity = (velocity - omega * temp) * exp;
            Vector2 result = target + (change + temp) * exp;

            // Prevent overshoot past the original target.
            if (Vector2.Dot(originalTarget - current, result - originalTarget) > 0f)
            {
                result = originalTarget;
                velocity = (result - originalTarget) / dt;
            }
            return result;
        }

        // ---------------------------------------------------------------- dead zone

        /// <summary>
        /// Level 3 dead zone. Returns how far the camera must move so the target sits
        /// exactly on the dead-zone boundary. Inside the zone the result is zero (no motion).
        /// <para>Separate axis push: diagonals behave exactly like the edges, unlike a
        /// Chebyshev-distance test which makes diagonals sqrt(2) harder to push.</para>
        /// </summary>
        public static Vector2 DeadZonePush(Vector2 target, Vector2 cameraCenter, Vector2 halfSize)
        {
            Vector2 delta = target - cameraCenter;
            return new Vector2(
                PushAxis(delta.x, halfSize.x),
                PushAxis(delta.y, halfSize.y));
        }

        /// <summary>Per-axis dead zone push: 0 inside the zone, overflow outside it.</summary>
        public static float PushAxis(float delta, float halfSize)
        {
            if (halfSize <= 0f) return delta;
            if (delta > halfSize) return delta - halfSize;
            if (delta < -halfSize) return delta + halfSize;
            return 0f;
        }

        /// <summary>
        /// Optional "recenter" variant: instead of stopping at the boundary, the camera
        /// eases toward the target at a reduced rate while still inside the zone.
        /// Very gentle values (0.05-0.15) turn a dead zone into a soft one.
        /// </summary>
        public static Vector2 SoftDeadZonePull(Vector2 target, Vector2 cameraCenter,
                                               Vector2 halfSize, float softness)
        {
            Vector2 delta = target - cameraCenter;
            return new Vector2(
                Mathf.Sign(delta.x) * Mathf.Max(0f, Mathf.Abs(delta.x) - halfSize.x) * softness +
                delta.x * softness * 0.25f,
                Mathf.Sign(delta.y) * Mathf.Max(0f, Mathf.Abs(delta.y) - halfSize.y) * softness +
                delta.y * softness * 0.25f);
        }

        // ---------------------------------------------------------------- bounds

        /// <summary>
        /// Clamps a camera center so the view rectangle stays inside <paramref name="area"/>.
        /// When the area is smaller than the view, the axis is centered instead of clamped
        /// (forgetting this branch is the classic "camera jammed into the room corner" bug).
        /// </summary>
        public static Vector2 ClampToRect(Vector2 center, Rect area, float halfWidth, float halfHeight)
        {
            float minX = area.xMin + halfWidth;
            float maxX = area.xMax - halfWidth;
            float minY = area.yMin + halfHeight;
            float maxY = area.yMax - halfHeight;

            float x = minX > maxX ? area.center.x : Mathf.Clamp(center.x, minX, maxX);
            float y = minY > maxY ? area.center.y : Mathf.Clamp(center.y, minY, maxY);
            return new Vector2(x, y);
        }

        // ---------------------------------------------------------------- easing

        public static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
        }

        public static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - Mathf.Pow(1f - t, 3f);
        }

        public static float EaseInCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t;
        }

        public static float EaseInOutSine(float t)
        {
            t = Mathf.Clamp01(t);
            return -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f;
        }

        // ---------------------------------------------------------------- utility

        public static Vector2 ClampMagnitude(Vector2 v, float max)
        {
            if (max <= 0f) return Vector2.zero;
            float sq = v.sqrMagnitude;
            if (sq <= max * max) return v;
            return v * (max / Mathf.Sqrt(sq));
        }

        /// <summary>Remaps x from [a,b] to [0,1], clamped. Works when a &gt; b too.</summary>
        public static float InverseLerpClamped(float a, float b, float x)
        {
            if (Mathf.Approximately(a, b)) return 0f;
            return Mathf.Clamp01((x - a) / (b - a));
        }

        /// <summary>Smoothstep between edge0 and edge1, clamped to [0,1].</summary>
        public static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = InverseLerpClamped(edge0, edge1, x);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Fades a weight to 0 inside <paramref name="inner"/> and to 1 at <paramref name="outer"/>.</summary>
        public static float Falloff(float distance, float inner, float outer)
        {
            return SmoothStep01(outer, inner, distance);
        }

        public static Vector2 SnapToPixel(Vector2 p, float pixelsPerUnit)
        {
            if (pixelsPerUnit <= 0f) return p;
            return new Vector2(
                Mathf.Round(p.x * pixelsPerUnit) / pixelsPerUnit,
                Mathf.Round(p.y * pixelsPerUnit) / pixelsPerUnit);
        }

        /// <summary>Reads the true physics velocity across Unity 6's rename.</summary>
        public static Vector2 Velocity(Rigidbody2D body)
        {
            if (body == null) return Vector2.zero;
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        /// <summary>Converts Unity's world <see cref="Bounds"/> to a Rect on the XY plane.</summary>
        public static Rect ToRect(Bounds b)
        {
            return new Rect(b.min.x, b.min.y, b.size.x, b.size.y);
        }
    }
}
