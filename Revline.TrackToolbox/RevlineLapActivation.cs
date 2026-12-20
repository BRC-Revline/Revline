using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Lap Activation")]
    public sealed class RevlineLapActivation : RevlineTrackMarker
    {
        [Range(1, 9)]
        public int Lap = 1;
        [Tooltip("Add to an object you want to activate (or deactivate) during a specific lap. Affects children.")]
        public GameObject[] Objects;
    }
}
