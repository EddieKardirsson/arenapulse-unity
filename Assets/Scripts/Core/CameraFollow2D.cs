using UnityEngine;

namespace ArenaPulse.Core
{
    /// <summary>
    /// Smoothly follows a target on an orthographic 2D camera and keeps the view inside the arena bounds,
    /// so the empty void outside the perimeter walls is never visible.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float smoothTime = 0.08f;
        [SerializeField] private Vector2 arenaMinBounds = new Vector2(-22f, -22f);
        [SerializeField] private Vector2 arenaMaxBounds = new Vector2(22f, 22f);

        private Camera cachedCamera;
        private Vector3 velocity;

        private void Awake()
        {
            cachedCamera = GetComponent<Camera>();
        }

        /// <summary>Binds the camera to a new target, for example the player spawned at runtime.</summary>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            // Read every frame so the clamp adapts to any viewport aspect ratio or resize.
            float halfHeight = cachedCamera.orthographicSize;
            float halfWidth = halfHeight * cachedCamera.aspect;

            Vector3 current = transform.position;
            Vector3 targetPosition = target.position;

            // Clamp the destination first, then smooth toward it, so the camera eases into the
            // edges and can never overshoot into the void.
            float desiredX = ClampAxis(targetPosition.x, arenaMinBounds.x + halfWidth, arenaMaxBounds.x - halfWidth);
            float desiredY = ClampAxis(targetPosition.y, arenaMinBounds.y + halfHeight, arenaMaxBounds.y - halfHeight);
            Vector3 desired = new Vector3(desiredX, desiredY, current.z);

            transform.position = Vector3.SmoothDamp(current, desired, ref velocity, smoothTime);
        }

        // If the viewport is larger than the arena on this axis, center on it instead.
        private static float ClampAxis(float value, float min, float max)
        {
            if (min > max)
            {
                return (min + max) * 0.5f;
            }

            return Mathf.Clamp(value, min, max);
        }
    }
}
