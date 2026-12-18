// CameraDualTarget.cs — level 8: keep the player AND a lock-on target in frame.
//
// The two things that make or break this:
//   * the player must NOT be centred — bias the midpoint so the player stays readable
//   * zoom changes need hysteresis, or the target oscillating near the threshold makes
//     the camera pump in and out every few frames (the worst camera bug there is)

using UnityEngine;

namespace CameraFeel
{
    [DisallowMultipleComponent]
    public class CameraDualTarget : MonoBehaviour, ICameraModifier
    {
        [Header("Lock")]
        [Tooltip("The enemy / boss / objective that must also be visible.")]
        public Transform lockTarget;

        [Tooltip("Leave off to disable framing without clearing the target.")]
        public bool isLocked = false;

        [Header("Composition")]
        [Tooltip("0.5 = true midpoint (player loses its anchor). 0.3-0.4 keeps the player readable.")]
        [Range(0.1f, 0.6f)] public float playerBias = 0.35f;

        [Header("Zoom")]
        [Tooltip("Screen margin around the two subjects, as a fraction of the required half-height.")]
        [Range(0f, 0.6f)] public float paddingFraction = 0.15f;

        [Tooltip("Hard cap on zoom-out relative to the base ortho size. Beyond this, use an off-screen arrow instead.")]
        [Min(1f)] public float maxZoomOut = 1.4f;

        [Tooltip("Zoom hysteresis. 0.08 means the target must move 8%% past the threshold to start a zoom change.")]
        [Range(0f, 0.5f)] public float zoomHysteresis = 0.08f;

        [Header("Timing")]
        [Tooltip("How fast the framing fades in/out when locking and unlocking.")]
        [Min(0.001f)] public float engageHalfLife = 0.20f;

        [Tooltip("How long the camera takes to reach the requested zoom. Slower than panning on purpose.")]
        [Min(0.001f)] public float zoomHalfLife = 0.35f;

        CameraFollow2D _cam;
        float _blend;              // 0..1 engage blend
        float _committedOrtho;     // hysteresis state
        bool _hasCommitted;

        public float EngageBlend => _blend;

        void Awake()
        {
            _cam = GetComponent<CameraFollow2D>();
        }

        public void SetLockTarget(Transform t, bool lockOn = true)
        {
            lockTarget = t;
            isLocked = lockOn && t != null;
        }

        public void ClearLock()
        {
            isLocked = false;
            lockTarget = null;
        }

        public void ContributeTarget(CameraFollow2D cam, float dt, ref Vector2 targetPos, ref float targetOrthoSize)
        {
            _cam = cam;

            bool wantEngage = isLocked && lockTarget != null && lockTarget.gameObject.activeInHierarchy;
            _blend = CameraMath.ExpLerp(_blend, wantEngage ? 1f : 0f, engageHalfLife, dt);

            if (_blend < 0.001f) { _hasCommitted = false; return; }
            if (cam.target == null) return;

            Vector2 playerPos = cam.target.position;
            Vector2 enemyPos = lockTarget.position;

            // Bias the midpoint toward the player.
            Vector2 mid = Vector2.LerpUnclamped(playerPos, enemyPos, Mathf.Clamp(playerBias, 0f, 0.9f));
            targetPos = Vector2.LerpUnclamped(targetPos, mid, _blend);

            // Required half-height to fit both subjects.
            float aspect = cam.UnityCamera != null ? Mathf.Max(0.0001f, cam.UnityCamera.aspect) : 16f / 9f;
            float dx = Mathf.Abs(enemyPos.x - playerPos.x);
            float dy = Mathf.Abs(enemyPos.y - playerPos.y);

            // Vertical fit is the binding constraint when |dy| dominates; horizontal when |dx| does.
            float needed = Mathf.Max(dy * 0.5f, (dx * 0.5f) / aspect);
            needed *= 1f + Mathf.Clamp01(paddingFraction);
            needed = Mathf.Max(needed, cam.baseOrthoSize);
            needed = Mathf.Min(needed, cam.baseOrthoSize * Mathf.Max(1f, maxZoomOut));

            // Hysteresis: only retarget the zoom when we clearly exceed the current commitment.
            if (!_hasCommitted) { _committedOrtho = needed; _hasCommitted = true; }
            else
            {
                float hyst = Mathf.Clamp01(zoomHysteresis);
                if (needed > _committedOrtho * (1f + hyst) || needed < _committedOrtho * (1f - hyst))
                    _committedOrtho = needed;
            }

            float blended = Mathf.LerpUnclamped(cam.baseOrthoSize, _committedOrtho, _blend);
            targetOrthoSize = Mathf.Max(targetOrthoSize, blended);
        }

        public void ResetState()
        {
            _blend = 0f;
            _hasCommitted = false;
            _committedOrtho = 0f;
        }

        public void ScaleState(float factor)
        {
            if (_hasCommitted) _committedOrtho *= factor;
        }
    }
}
