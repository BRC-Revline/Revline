using UnityEngine;

namespace Revline.UnlockedToolbox
{
    public abstract class RevlineUnlockCollectable : MonoBehaviour
    {
        public Transform Visual;
        public bool KartOnly = true;
        public float PickupRadius = 2f;
        public float SpinSpeed = 90f;
        public float BobHeight = 0.15f;
        public float BobSpeed = 2f;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, PickupRadius);
        }
		
    }
}
