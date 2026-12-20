using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Activation Trigger")]
    public sealed class RevlineActivationTrigger : RevlineTrackMarker
    {
        [Range(1, 9)]
        public int Group = 1;
        [Tooltip("Set this to a different group. Entering this trigger activates all objects in this group and disables all objects in the other group.")]
        [Range(0, 9)]
        public int ExclusiveWithGroup;
        [Tooltip("Once hit, the group stays activated. Used when nothing else is checked.")]
        public bool FireOnce = true;
        [Tooltip("The group is only activated while a kart is inside the trigger.")]
        public bool FireOnlyWhilePressed;
        [Tooltip("Seconds after activating before the trigger can fire again, even if the kart is still inside. Leave 0 to never reset.")]
        [Min(0f)]
        public float ResetAfter;
    }
}
