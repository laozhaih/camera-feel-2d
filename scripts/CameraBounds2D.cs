// CameraBounds2D.cs — rectangular play-area for the camera.
// Level 4's "hard" half: keeps the view inside the map. Pair with CameraRooms for per-room cuts.

using UnityEngine;

namespace CameraFeel
{
    /// <summary>
    /// Supplies a world-space rectangle the camera must stay inside.
    /// The view is centered (not clamped) on any axis shorter than the viewport.
    /// </summary>
    [DisallowMultipleComponent]
    public class CameraBounds2D : MonoBehaviour
    {
        public enum Source
        {
            /// <summary>Use the bounds of <see cref="areaCollider"/> (BoxCollider2D recommended).</summary>
            Collider = 0,
            /// <summary>Use <see cref="manualRect"/> verbatim.</summary>
            Manual = 1,
        }

        public Source source = Source.Manual;

        [Tooltip("A BoxCollider2D (or any Collider2D) defining the playable area. IsTrigger is fine.")]
        public Collider2D areaCollider;

        [Tooltip("World-space rectangle: X/Y = bottom-left corner, W/H = size.")]
        public Rect manualRect = new Rect(-20f, -12f, 40f, 24f);

        [Tooltip("Optional padding pulled inward from the bounds. Negative values expand it.")]
        public float inset = 0f;

        void OnDrawGizmosSelected()
        {
            Rect r = GetRect();
            Gizmos.color = new Color(0.2f, 0.9f, 0.5f, 0.9f);
            Gizmos.DrawWireCube(new Vector3(r.center.x, r.center.y, 0f), new Vector3(r.width, r.height, 0f));
        }

        /// <summary>Current play-area rect in world space.</summary>
        public Rect GetRect()
        {
            Rect r;
            if (source == Source.Collider && areaCollider != null)
                r = CameraMath.ToRect(areaCollider.bounds);
            else
                r = manualRect;

            if (!Mathf.Approximately(inset, 0f))
            {
                r.xMin += inset;
                r.yMin += inset;
                r.width = Mathf.Max(0.01f, r.width - inset * 2f);
                r.height = Mathf.Max(0.01f, r.height - inset * 2f);
            }
            return r;
        }
    }
}
