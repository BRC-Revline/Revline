using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Checkpoint")]
    public sealed class RevlineCheckpoint : RevlineTrackMarker
    {
        [Tooltip("Checkpoints are for race progress and must be hit by every racer to complete a lap. Checkpoint 0 is the start/finish line. Number the rest sequentially (1, 2, 3, etc). You can have multiple of the same checkpoint number for split paths. You probably won't need a lot of these.")]
        [Min(0)]
        public int Index;
    }
}
