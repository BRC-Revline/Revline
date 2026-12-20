using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Grid Spot")]
    public sealed class RevlineGridSpot : RevlineTrackMarker
    {
        [Tooltip("Each position (1 thru 8) must be set for the starting grid. These are used for spawnning players in Time Trials and Online Races.")]
        [Range(1, 8)]
        public int Position = 1;
    }
}
