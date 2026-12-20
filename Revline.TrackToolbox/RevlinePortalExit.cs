using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Portal Exit")]
    public sealed class RevlinePortalExit : RevlineTrackMarker
    {
        [Tooltip("Make sure this is the same size as the entrance. Karts come out of this exit if the Portal Entrance has the same corresponding number.")]
        [Min(1)]
        public int Index = 1;
    }
}
