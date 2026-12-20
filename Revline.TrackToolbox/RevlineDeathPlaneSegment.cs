using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Death Plane Segment")]
    public sealed class RevlineDeathPlaneSegment : RevlineTrackMarker
    {
        [Tooltip("This goes on the same object as a Teleport. Number segments sequentially (1, 2, 3, etc). Death planes in the kart's current segment, the segment before, or the segment right after will affect the kart.")]
        [Min(0)]
        public int Index;
    }
}
