using UnityEngine;

namespace Revline.UnlockedToolbox
{
    [AddComponentMenu("Revline/Unlocks/Challenge Trigger")]
    public sealed class RevlineChallengeTrigger : MonoBehaviour
    {
        [Tooltip("The challenge awarded when the player's kart falls into the death plane on this object or one of its children, e.g. smoke_stack_stumble.")]
        public string ChallengeId;
    }
}
