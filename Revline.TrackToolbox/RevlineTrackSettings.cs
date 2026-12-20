using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Track Settings")]
    public sealed class RevlineTrackSettings : RevlineTrackMarker
    {
        [Range(2, 9)]
        public int TotalLaps = 3;
    }
}
