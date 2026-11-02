using UnityEngine;

namespace Minigame.HunterAssassin
{
    public class HunterCameraFollow : MonoBehaviour
    {
        [Header("Seguimiento Suave")]
        [SerializeField] private Transform target;
        [SerializeField] private float smoothSpeed = 8.0f;
        [SerializeField] private Vector2 minBounds = new Vector2(-10f, -5f);
        [SerializeField] private Vector2 maxBounds = new Vector2(10f, 5f);
        [SerializeField] private Vector3 offset = new Vector3(0f, 0f, -10f);

        public void SetTarget(Transform newTarget, Vector2 minB, Vector2 maxB)
        {
            target = newTarget;
            minBounds = minB;
            maxBounds = maxB;
        }

        private void LateUpdate()
        {
            if (target == null) return;

            Vector3 desiredPos = target.position + offset;
            desiredPos.x = Mathf.Clamp(desiredPos.x, minBounds.x, maxBounds.x);
            desiredPos.y = Mathf.Clamp(desiredPos.y, minBounds.y, maxBounds.y);
            desiredPos.z = offset.z;

            transform.position = Vector3.Lerp(transform.position, desiredPos, Time.deltaTime * smoothSpeed);
        }
    }
}
