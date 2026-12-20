using UnityEngine;

namespace Revline.UnlockedToolbox
{
    [AddComponentMenu("Revline/Unlocks/Music Collectable")]
    public sealed class RevlineMusicCollectable : RevlineUnlockCollectable
    {
        public RevlineMusicTrackId Track = RevlineMusicTrackId.Spectrum;
    }
}
