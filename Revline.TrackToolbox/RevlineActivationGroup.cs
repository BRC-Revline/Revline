using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Activation Group")]
    public sealed class RevlineActivationGroup : RevlineTrackMarker
    {
        [Range(1, 9)]
        public int Group = 1;
        [Tooltip("Objects to toggle on or off based on the activation trigger.")]
        public GameObject[] Objects;
    }
}
