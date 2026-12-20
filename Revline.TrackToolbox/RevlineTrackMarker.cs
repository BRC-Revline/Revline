using UnityEngine;

namespace Revline.TrackToolbox
{
    public abstract class RevlineTrackMarker : MonoBehaviour
    {
        public static int LoadedCount { get; private set; }

        protected virtual void Awake()
        {
            LoadedCount++;
        }

        protected virtual void OnDestroy()
        {
            LoadedCount--;
        }
    }
}
