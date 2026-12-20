using UnityEngine;

namespace Revline.UnlockedToolbox
{
    [AddComponentMenu("Revline/Unlocks/Vella Intro")]
    public sealed class RevlineVellaIntro : MonoBehaviour
    {
        [Tooltip("Where Revette and the player walk from.")]
        public Transform WalkStart;
        [Tooltip("Where the kart spawns.")]
        public Transform KartSnapPosition;
    }
}
