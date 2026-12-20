using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Portal Entrance")]
    public sealed class RevlinePortalEntrance : RevlineTrackMarker
    {
        [Tooltip("Place onto a trigger collider that is the EXACT same size as the exit. Karts that drive through will come out of the Portal Exit with the corresponding number.")]
        [Min(1)]
        public int Index = 1;
    }
}
