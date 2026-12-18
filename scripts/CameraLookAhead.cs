// CameraLookAhead.cs — level 5: shift the target along the player's velocity so the
// camera shows where the player is GOING, not where they are.
//
// Three things that make or break this module:
//   1. Clamp the raw offset BEFORE smoothing (a dash would otherwise whip the view away).
//   2. Smooth it with its own, SLOWER half-life (0.25-0.4s), never the follow half-life.
//   3. Let it return to zero when the player stops, or the view stays stuck off-centre.

using UnityEngine;

namespace CameraFeel
{
    [DisallowMultipleComponent]
    public class CameraLookAhead : MonoBehaviour, ICameraModifier
    {
        [Header("Source")]
        [Tooltip("Leave empty to use CameraFollow2D.target. A Rigidbody2D on it gives clean velocity.")]
        public Transform source;
        public Rigidbody2D sourceBody;

        [Header("Tuning")]
        [Tooltip("Seconds of travel to look ahead by. 0.12-0.30 typical.")]
        [Min(0f)] public float lookAheadTime = 0.20f;

        [Tooltip("Cap on the lead distance, as a fraction of HALF the viewport width.")]
        [Range(0f, 1f)] public float maxOffsetFraction = 0.20f;

        [Tooltip("Its own smoothing. Must be slower than the camera follow half-life.")]
        [Min(0.001f)] public float halfLife = 0.30f;

        [Tooltip("Horizontal games often want Y locked to zero — vertical bounce is distracting.")]
        public bool horizontalOnly = false;

        [Tooltip("Overall strength. 0 disables the module without removing it.")]
        [Range(0f, 1f)] public float weight = 1f;

        [Tooltip("Extra pull toward the direction of travel at high speed (0 = pure linear).")]
        [Range(0f, 1f)] public float speedCurve = 0f;

        CameraFollow2D _cam;
        Vector2 _offset;
        Vector2 _lastPos;
        bool _hasLast;

        public Vector2 CurrentOffset => _offset;

        void Awake()
        {
            _cam = GetComponent<CameraFollow2D>();
        }

        public void ContributeTarget(CameraFollow2D cam, float dt, ref Vector2 targetPos, ref float targetOrthoSize)
        {
            _cam = cam;
            Transform src = source != null ? source : cam.target;
            if (src == null) return;

            Vector2 velocity = sourceBody != null
                ? CameraMath.Velocity(sourceBody)
                : EstimateVelocity(src.position, dt);
            if (sourceBody == null) _lastPos = src.position;

            Vector2 raw = velocity * lookAheadTime;
            if (horizontalOnly) raw.y = 0f;

            if (speedCurve > 0f)
            {
                // Push the lead further at high speed without changing the low-speed feel.
                raw *= 1f + speedCurve * Mathf.Clamp01(velocity.magnitude / (Mathf.Abs(lookAheadTime) + 1f));
            }

            float maxOffset = cam.HalfWidth * Mathf.Clamp01(maxOffsetFraction);
            raw = CameraMath.ClampMagnitude(raw, maxOffset * Mathf.Max(0.0001f, weight));

            _offset = CameraMath.ExpLerp(_offset, raw, halfLife, dt);
            targetPos += _offset;
        }

        Vector2 EstimateVelocity(Vector3 pos, float dt)
        {
            if (!_hasLast || dt <= 0f) { _hasLast = true; _lastPos = pos; return Vector2.zero; }
            _hasLast = true;
            return ((Vector2)pos - _lastPos) / dt;
        }

        public void ResetState()
        {
            _offset = Vector2.zero;
            _hasLast = false;
        }

        public void ScaleState(float factor)
        {
            _offset *= factor;
        }
    }
}
