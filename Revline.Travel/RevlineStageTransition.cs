using UnityEngine;

namespace Revline.Travel
{
    [AddComponentMenu("Revline/Travel/Stage Transition")]
    public sealed class RevlineStageTransition : MonoBehaviour
    {
        [Tooltip("The stage this exit leads to.")]
        public RevlineStageId Stage = RevlineStageId.MillenniumSquare;
        [Tooltip("Where the player arrives when coming from that stage, and gets sent back to if they can't leave.")]
        public Transform SpawnPoint;
        [Tooltip("Where to arrive in the destination stage: at its entrance from this stage. None uses its default spawn.")]
        public RevlineStageId ArriveFrom = RevlineStageId.None;

        private void OnDrawGizmosSelected()
        {
            if (SpawnPoint == null)
                return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(SpawnPoint.position, 0.5f);
            Gizmos.DrawLine(SpawnPoint.position, SpawnPoint.position + SpawnPoint.forward * 2f);
        }
    }
}
