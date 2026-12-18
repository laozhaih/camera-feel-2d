// CameraFollow2DDebug.cs — visualise the camera's internals in the Scene view.
//
// Select the camera and everything the camera is thinking becomes visible:
//   yellow  dead zone
//   cyan    look-ahead offset (from player to virtual target)
//   magenta POI gravity radius + current pull
//   green   aim offset radius
//   white   the presented camera position, red the raw smoothing state
//           (the gap between them is bounds clamping + transition + pixel snap)
//
// Costs nothing at runtime: all drawing happens in OnDrawGizmosSelected.

using UnityEngine;

namespace CameraFeel
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CameraFollow2D))]
    public class CameraFollow2DDebug : MonoBehaviour
    {
        [Header("What to draw")]
        public bool showDeadZone = true;
        public bool showLookAhead = true;
        public bool showPointsOfInterest = true;
        public bool showAimRadius = true;
        public bool showBounds = true;
        public bool showStatePoints = true;

        [Header("Optional references (auto-discovered when empty)")]
        public CameraLookAhead lookAhead;
        public CameraPointOfInterest poi;
        public CameraAimOffset aim;
        public CameraRooms rooms;

        CameraFollow2D _cam;

        void Awake()
        {
            _cam = GetComponent<CameraFollow2D>();
            if (lookAhead == null) lookAhead = GetComponent<CameraLookAhead>();
            if (poi == null) poi = GetComponent<CameraPointOfInterest>();
            if (aim == null) aim = GetComponent<CameraAimOffset>();
            if (rooms == null) rooms = GetComponent<CameraRooms>();
        }

        void OnDrawGizmosSelected()
        {
            if (_cam == null) _cam = GetComponent<CameraFollow2D>();
            if (_cam == null) return;

            Vector3 center = _cam.PresentPosition;
            float hw = _cam.HalfWidth;
            float hh = _cam.HalfHeight;

            if (showBounds)
            {
                Rect? r = _cam.GetActiveBoundsRect();
                if (r.HasValue)
                {
                    Gizmos.color = new Color(0.2f, 0.9f, 0.5f, 0.9f);
                    Gizmos.DrawWireCube(new Vector3(r.Value.center.x, r.Value.center.y, 0f),
                                        new Vector3(r.Value.width, r.Value.height, 0f));
                }
                // The view rectangle.
                Gizmos.color = new Color(1f, 1f, 1f, 0.25f);
                Gizmos.DrawWireCube(center, new Vector3(hw * 2f, hh * 2f, 0f));
            }

            if (showDeadZone)
            {
                Vector2 dz = _cam.DeadZoneHalfSize;
                Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.95f);
                Gizmos.DrawWireCube(center, new Vector3(dz.x * 2f, dz.y * 2f, 0f));
            }

            if (showLookAhead && lookAhead != null && _cam.target != null)
            {
                Vector3 from = _cam.target.position;
                Vector3 to = from + (Vector3)lookAhead.CurrentOffset;
                Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.95f);
                Gizmos.DrawLine(from, to);
                Gizmos.DrawWireSphere(to, 0.15f);
            }

            if (showPointsOfInterest && poi != null)
            {
                Gizmos.color = new Color(1f, 0.3f, 0.9f, 0.5f);
                Gizmos.DrawWireSphere(center, poi.CurrentRadius);

                Vector3 from = _cam.target != null ? _cam.target.position : center;
                Gizmos.color = new Color(1f, 0.3f, 0.9f, 1f);
                Gizmos.DrawLine(from, from + (Vector3)poi.CurrentPull);
            }

            if (showAimRadius && aim != null)
            {
                Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.55f);
                Vector3 from = _cam.target != null ? _cam.target.position : center;
                Gizmos.DrawLine(from, from + (Vector3)aim.CurrentOffset);
            }

            if (showStatePoints)
            {
                // White: what the camera renders. Red: the raw smoothing state.
                // A visible gap means clamping / transition / pixel snap is at work.
                Gizmos.color = Color.white;
                Gizmos.DrawWireSphere(center, 0.12f);
                Gizmos.color = new Color(1f, 0.25f, 0.25f, 0.9f);
                Vector3 st = _cam.FollowPosition;
                Gizmos.DrawLine(center, st);
                Gizmos.DrawWireSphere(st, 0.08f);
            }
        }
    }
}
