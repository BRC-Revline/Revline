using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Item Box")]
    public sealed class RevlineItemBox : RevlineTrackMarker
    {
        [Tooltip("WHATS IN THE BOX?!")]
        public GameObject Box;
        [Tooltip("Particles.")]
        public ParticleSystem BreakParticles;
    }
}
