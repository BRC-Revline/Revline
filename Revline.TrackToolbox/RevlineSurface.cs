using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Surface")]
    public sealed class RevlineSurface : RevlineTrackMarker
    {
        [Tooltip("Use offroad to slow karts when off the main track and iceroad if you want to make a surface slippery.")]
        public RevlineSurfaceType Type = RevlineSurfaceType.Offroad;
    }
}
