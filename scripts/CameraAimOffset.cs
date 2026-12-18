// CameraAimOffset.cs — level 7: bias the view toward the crosshair / right stick so the
// player can see where their shots are going.
//
// Two details that separate a good aim offset from a nauseating one:
//   * a dead zone around the player (a resting crosshair must not move the camera)
//   * weight well below 1 (at 1.0 the player is pushed to the screen edge)

using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CameraFeel
{
    [DisallowMultipleComponent]
    public class CameraAimOffset : MonoBehaviour, ICameraModifier
    {
        public enum InputSource
        {
            /// <summary>An explicit world-space transform (a crosshair object, an aim target).</summary>
            Transform = 0,
            /// <summary>The mouse cursor, projected into the XY plane.</summary>
            Mouse = 1,
            /// <summary>A stick direction fed via <see cref="SetStickInput"/>.</summary>
            Stick = 2,
        }

        [Header("Input")]
        public InputSource inputSource = InputSource.Transform;
        [Tooltip("Required when inputSource == Transform.")]
        public Transform aimTransform;
        [Tooltip("Required when inputSource == Stick. Normalised-ish direction from the right stick.")]
        public Vector2 stickInput;
        [Tooltip("Radius of the stick in world units when inputSource == Stick.")]
        public float stickWorldRadius = 6f;

        [Header("Tuning")]
        [Tooltip("Maximum aim displacement, as a fraction of HALF the viewport width.")]
        [Range(0f, 1f)] public float maxRadiusFraction = 0.25f;

        [Tooltip("How much of the aim vector is applied. 0.4-0.7; never 1.0.")]
        [Range(0f, 1f)] public float weight = 0.55f;

        [Tooltip("Its own, slower smoothing. 0.25-0.40s.")]
        [Min(0.001f)] public float halfLife = 0.30f;

        [Tooltip("Dead zone as a fraction of the max radius: below this the camera does not move at all.")]
        [Range(0f, 0.9f)] public float deadZoneFraction = 0.18f;

        [Tooltip("Fraction of the max radius at which the offset reaches full weight.")]
        [Range(0.1f, 1f)] public float fullWeightFraction = 0.45f;

        [Tooltip("Turn the module off without removing the component.")]
        public bool enabledModule = true;

        Camera _cam;
        CameraFollow2D _follow;
        Vector2 _offset;

        public Vector2 CurrentOffset => _offset;

        void Awake()
        {
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = Camera.main;
            _follow = GetComponent<CameraFollow2D>();
        }

        public void SetStickInput(Vector2 dir) => stickInput = dir;

        public void ContributeTarget(CameraFollow2D cam, float dt, ref Vector2 targetPos, ref float targetOrthoSize)
        {
            _follow = cam;
            if (!enabledModule) { _offset = CameraMath.ExpLerp(_offset, Vector2.zero, halfLife, dt); return; }
            if (cam.target == null) return;

            Vector2 playerPos = cam.target.position;
            Vector2 aimWorld = ResolveAimWorld(playerPos, cam);
            Vector2 raw = aimWorld - playerPos;

            float maxRadius = cam.HalfWidth * Mathf.Clamp01(maxRadiusFraction);
            if (maxRadius <= 0.0001f) return;

            float dist = raw.magnitude;
            float deadR = maxRadius * Mathf.Clamp01(deadZoneFraction);
            if (dist <= deadR) { raw = Vector2.zero; }
            else
            {
                // Fade in from the dead-zone edge instead of jumping to full strength.
                float fullR = maxRadius * Mathf.Max(deadZoneFraction + 0.01f, fullWeightFraction);
                float ramp = CameraMath.InverseLerpClamped(deadR, fullR, dist);
                raw = CameraMath.ClampMagnitude(raw * weight, maxRadius) * ramp;
            }

            _offset = CameraMath.ExpLerp(_offset, raw, halfLife, dt);
            targetPos += _offset;
        }

        Vector2 ResolveAimWorld(Vector2 playerPos, CameraFollow2D cam)
        {
            switch (inputSource)
            {
                case InputSource.Transform:
                    return aimTransform != null ? (Vector2)aimTransform.position : playerPos;

                case InputSource.Stick:
                {
                    Vector2 d = Vector2.ClampMagnitude(stickInput, 1f);
                    return playerPos + d * stickWorldRadius;
                }

                case InputSource.Mouse:
                default:
                {
#if ENABLE_INPUT_SYSTEM
                    if (Mouse.current != null && _cam != null)
                    {
                        Vector2 screen = Mouse.current.position.ReadValue();
                        Vector3 w = _cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_cam.transform.position.z));
                        return new Vector2(w.x, w.y);
                    }
#else
                    if (_cam != null)
                    {
                        Vector3 w = _cam.ScreenToWorldPoint(Input.mousePosition);
                        return new Vector2(w.x, w.y);
                    }
#endif
                    return playerPos;
                }
            }
        }

        public void ResetState()
        {
            _offset = Vector2.zero;
            _follow = null;
        }

        public void ScaleState(float factor)
        {
            _offset *= factor;
        }
    }
}
