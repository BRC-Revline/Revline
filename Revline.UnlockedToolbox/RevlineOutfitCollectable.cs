using UnityEngine;

namespace Revline.UnlockedToolbox
{
    [AddComponentMenu("Revline/Unlocks/Outfit Collectable")]
    public sealed class RevlineOutfitCollectable : RevlineUnlockCollectable
    {
        public RevlineOutfitId Outfit = RevlineOutfitId.RevetteSummer;
    }
}
