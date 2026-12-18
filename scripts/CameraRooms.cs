// CameraRooms.cs — level 4: per-room framing with an eased cut on room change.
//
// Behaviour:
//   * While the player stays inside one room, the camera follows normally and is
//     clamped to that room's rect (CameraFollow2D does the clamping).
//   * When the player's room changes, the camera eases from where it is to the
//     normal follow position over `transitionDuration`. The smoothing state keeps
//     running underneath, so there is never a second competing smoother.
//   * A room smaller than the viewport is centered instead of clamped.

using System.Collections.Generic;
using UnityEngine;

namespace CameraFeel
{
    [DefaultExecutionOrder(900)] // before CameraFollow2D (1000)
    [RequireComponent(typeof(CameraFollow2D))]
    public class CameraRooms : MonoBehaviour
    {
        [System.Serializable]
        public class Room
        {
            public string name = "Room";
            [Tooltip("World-space rectangle: X/Y = bottom-left, W/H = size.")]
            public Rect rect = new Rect(0f, 0f, 20f, 12f);
            [Tooltip("Cross-room ease duration. 0.18-0.35s; below 0.15s reads as a teleport.")]
            public float transitionDuration = 0.28f;
            [Tooltip("Snap instantly instead of easing. Use for very large rooms or debug.")]
            public bool hardCut = false;
        }

        public List<Room> rooms = new List<Room>();

        [Header("Hysteresis")]
        [Tooltip("The player must be this far (world units) inside the NEW room before switching. " +
                 "Prevents flicker when standing in a doorway.")]
        public float enterInset = 0.25f;

        [Tooltip("The player may be this far OUTSIDE the current room before it stops counting as current.")]
        public float leaveMargin = 0.25f;

        CameraFollow2D _cam;
        Room _current;
        bool _hasCurrent;

        void Awake()
        {
            _cam = GetComponent<CameraFollow2D>();
        }

        void LateUpdate()
        {
            if (_cam == null || _cam.target == null) return;

            Vector2 p = _cam.target.position;

            // Stay in the current room until the player clearly leaves it.
            if (_hasCurrent && _current != null &&
                Inflate(_current.rect, leaveMargin).Contains(p))
            {
                _cam.SetBoundsOverride(_current.rect);
                return;
            }

            Room found = FindRoom(p);
            if (found == null)
            {
                // Outside every room: keep the last one (or let CameraFollow2D fall back to its bounds).
                _cam.SetBoundsOverride(_hasCurrent && _current != null ? _current.rect : (Rect?)null);
                return;
            }

            if (_hasCurrent && found == _current)
            {
                _cam.SetBoundsOverride(found.rect);
                return;
            }

            // Room change.
            _current = found;
            _hasCurrent = true;
            _cam.SetBoundsOverride(found.rect);

            if (found.hardCut || !_cam.gameObject.activeInHierarchy)
                _cam.SnapToTarget();
            else
                _cam.BeginTransition(found.transitionDuration);
        }

        /// <summary>
        /// Picks the room whose shrunk rect contains the point; if several overlap,
        /// the smallest wins (more specific room). Falls back to the largest overlapping
        /// rect when the point sits in a doorway gap.
        /// </summary>
        Room FindRoom(Vector2 p)
        {
            Room best = null;
            float bestArea = float.MaxValue;

            // Pass 1: point well inside a room.
            foreach (var r in rooms)
            {
                if (r == null) continue;
                Rect shrunk = Inflate(r.rect, -enterInset);
                if (shrunk.width <= 0f || shrunk.height <= 0f) continue;
                if (!shrunk.Contains(p)) continue;
                float area = r.rect.width * r.rect.height;
                if (area < bestArea) { bestArea = area; best = r; }
            }
            if (best != null) return best;

            // Pass 2: point inside a room but within the inset band.
            bestArea = float.MaxValue;
            foreach (var r in rooms)
            {
                if (r == null) continue;
                if (!r.rect.Contains(p)) continue;
                float area = r.rect.width * r.rect.height;
                if (area < bestArea) { bestArea = area; best = r; }
            }
            return best;
        }

        static Rect Inflate(Rect r, float d)
        {
            return new Rect(r.xMin - d, r.yMin - d, r.width + d * 2f, r.height + d * 2f);
        }

        void OnDrawGizmosSelected()
        {
            if (rooms == null) return;
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                if (r == null) continue;
                bool active = _hasCurrent && _current == r;
                Gizmos.color = active ? new Color(1f, 0.75f, 0.2f, 0.95f) : new Color(0.4f, 0.6f, 1f, 0.55f);
                Gizmos.DrawWireCube(new Vector3(r.rect.center.x, r.rect.center.y, 0f),
                                    new Vector3(r.rect.width, r.rect.height, 0f));
            }
        }
    }
}
