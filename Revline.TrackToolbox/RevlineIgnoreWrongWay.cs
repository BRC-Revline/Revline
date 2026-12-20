using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Ignore Wrong Way")]
    public sealed class RevlineIgnoreWrongWay : RevlineTrackMarker
    {
        // Trigger region that prevents the Wrong Way! from appearing. You shouldn't need to use this unless you have a shortcut in your track that doublebacks on itself
    }
}
