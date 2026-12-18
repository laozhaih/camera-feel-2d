// PointOfInterest.cs + CameraPointOfInterest.cs — level 6: nudge the camera toward
// high-value objects (chests, pickups, NPCs, points of interest) that are about to
// leave the screen.
//
// Design rules baked in here:
//   * weight is always < 1 and fades to 0 with distance (gravity, not lock-on)
//   * only objects near the viewport EDGE pull; centred ones are already visible
//   * only the strongest 1-2 POIs contribute, so several cannot stack into nonsense
//   * POIs are registered on enable and unregistered on disable — never a leaked list

using System.Collections.Generic;
using UnityEngine;

namespace CameraFeel
{
    /// <summary>Marks a transform as a camera magnet. Add it to chests, NPCs, quest markers.</summary>
    [DisallowMultipleComponent]
    public class PointOfInterest : MonoBehaviour
    {
        [Tooltip("Relative importance. Higher wins when several POIs compete.")]
        [Min(0f)] public float weight = 1f;

        [Tooltip("Multiplier on the shared gravity radius (1 = default).")]
        [Min(0f)] public float radiusScale = 1f;

        [Tooltip("How hard this POI pulls, as a fraction of the camera's max pull.")]
        [Range(0f, 1f)] public float pullScale = 1f;

        [Tooltip("Turn off when the chest is opened / the NPC leaves.")]
        public bool active = true;

        public static readonly List<PointOfInterest> All = new List<PointOfInterest>();

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
        }

        public bool IsUsable => active && isActiveAndEnabled;
    }

    [DisallowMultipleComponent]
    public class CameraPointOfInterest : MonoBehaviour, ICameraModifier
    {
        [Header("Gravity")]
        [Tooltip("Radius as a fraction of HALF the viewport height. 0.35-0.50 typical.")]
        [Range(0f, 1f)] public float radiusFraction = 0.45f;

        [Tooltip("Maximum pull distance, as a fraction of HALF the viewport width.")]
        [Range(0f, 1f)] public float maxPullFraction = 0.18f;

        [Tooltip("Weight of the strongest POI at zero distance. Keep below 1.")]
        [Range(0f, 1f)] public float maxWeight = 0.85f;

        [Tooltip("Its own smoothing. 0.2-0.4s keeps it from fighting the follow smoothing.")]
        [Min(0.001f)] public float halfLife = 0.25f;

        [Header("Screen test")]
        [Tooltip("A POI whose normalised viewport position is inside this box is already visible " +
                 "and does not pull. 0.75 keeps a 12.5% margin from the edge.")]
        [Range(0.5f, 0.99f)] public float visibleBox = 0.75f;

        [Header("Limits")]
        [Tooltip("How many POIs may contribute at once. 1 or 2; more is noise.")]
        [Range(1, 5)] public int maxContributors = 1;

        [Tooltip("Turn the whole module off without removing the component.")]
        public bool enabledModule = true;

        CameraFollow2D _cam;
        Vector2 _pull;
        readonly List<(PointOfInterest poi, float score)> _candidates = new List<(PointOfInterest, float)>();

        public Vector2 CurrentPull => _pull;
        public float CurrentRadius => _cam != null ? _cam.HalfHeight * Mathf.Clamp01(radiusFraction) : 0f;

        void Awake()
        {
            _cam = GetComponent<CameraFollow2D>();
        }

        public void ContributeTarget(CameraFollow2D cam, float dt, ref Vector2 targetPos, ref float targetOrthoSize)
        {
            _cam = cam;
            if (!enabledModule) { _pull = CameraMath.ExpLerp(_pull, Vector2.zero, halfLife, dt); return; }

            Transform player = cam.target;
            if (player == null) return;

            Vector2 playerPos = targetPos; // modifiers earlier in the chain already applied
            float radius = cam.HalfHeight * Mathf.Clamp01(radiusFraction);
            float maxPull = cam.HalfWidth * Mathf.Clamp01(maxPullFraction);

            _candidates.Clear();
            var all = PointOfInterest.All;
            for (int i = 0; i < all.Count; i++)
            {
                var poi = all[i];
                if (poi == null || !poi.IsUsable) continue;

                Vector2 poiPos = poi.transform.position;
                float d = Vector2.Distance(playerPos, poiPos);
                float r = radius * Mathf.Max(0.01f, poi.radiusScale);
                if (d > r) continue;

                if (!IsNearScreenEdge(cam, poiPos)) continue;

                // Closer and heavier => stronger.
                float score = poi.weight * CameraMath.Falloff(d, 0f, r);
                if (score <= 0.0001f) continue;
                _candidates.Add((poi, score));
            }

            Vector2 pull = Vector2.zero;
            if (_candidates.Count > 0)
            {
                _candidates.Sort((a, b) => b.score.CompareTo(a.score));
                int n = Mathf.Min(maxContributors, _candidates.Count);
                for (int i = 0; i < n; i++)
                {
                    var (poi, score) = _candidates[i];
                    Vector2 poiPos = poi.transform.position;
                    Vector2 dir = poiPos - playerPos;
                    float dist = dir.magnitude;
                    if (dist <= 0.0001f) continue;

                    float w = Mathf.Min(score, 1f) * Mathf.Clamp01(maxWeight) * Mathf.Clamp01(poi.pullScale);
                    // never pull more than half the remaining distance, or we overshoot the POI
                    float mag = Mathf.Min(dist * 0.5f, maxPull) * w / Mathf.Max(1, n);
                    pull += dir / dist * mag;
                }
            }

            _pull = CameraMath.ExpLerp(_pull, pull, halfLife, dt);
            targetPos += _pull;
        }

        bool IsNearScreenEdge(CameraFollow2D cam, Vector2 worldPos)
        {
            // Viewport-relative, so it stays correct at any zoom or aspect.
            Vector2 center = cam.PresentPosition;
            float nx = (worldPos.x - center.x) / Mathf.Max(0.0001f, cam.HalfWidth);
            float ny = (worldPos.y - center.y) / Mathf.Max(0.0001f, cam.HalfHeight);
            float b = Mathf.Clamp01(visibleBox);
            return Mathf.Abs(nx) > b || Mathf.Abs(ny) > b;
        }

        public void ResetState()
        {
            _pull = Vector2.zero;
            _candidates.Clear();
        }

        public void ScaleState(float factor)
        {
            _pull *= factor;
        }
    }
}
