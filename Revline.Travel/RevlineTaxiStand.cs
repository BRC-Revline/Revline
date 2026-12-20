using UnityEngine;

namespace Revline.Travel
{
    [AddComponentMenu("Revline/Travel/Taxi Stand")]
    public sealed class RevlineTaxiStand : MonoBehaviour
    {
        [Tooltip("Where the player stands when the taxi arrives.")]
        public Transform PlayerSnapPosition;

        private void OnDrawGizmosSelected()
        {
            var snap = PlayerSnapPosition != null ? PlayerSnapPosition : transform;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(snap.position, 0.5f);
            Gizmos.DrawLine(snap.position, snap.position + snap.forward * 2f);
        }
    }
}
