using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Hazard")]
    public sealed class RevlineHazard : RevlineTrackMarker
    {
        [Tooltip("Grass grows, birds fly, sun shines, and brother, these hurt people.")]
        public RevlineHazardType Type = RevlineHazardType.Spinout;
        [Tooltip("When a race starts, puts this hazard and everything under its parent back where they started and restarts their animations, so every racer sees it in the same place.")]
        public bool SyncHazard = true;

        private Transform[] _syncTransforms;
        private Vector3[] _syncPositions;
        private Quaternion[] _syncRotations;
        private Vector3[] _syncScales;

        internal Transform SyncRoot => transform.parent != null ? transform.parent : transform;

        protected override void Awake()
        {
            base.Awake();
            _syncTransforms = SyncRoot.GetComponentsInChildren<Transform>(true);
            _syncPositions = new Vector3[_syncTransforms.Length];
            _syncRotations = new Quaternion[_syncTransforms.Length];
            _syncScales = new Vector3[_syncTransforms.Length];
            for (var i = 0; i < _syncTransforms.Length; i++)
            {
                _syncPositions[i] = _syncTransforms[i].localPosition;
                _syncRotations[i] = _syncTransforms[i].localRotation;
                _syncScales[i] = _syncTransforms[i].localScale;
            }
        }

        internal void RestartForRace()
        {
            if (!SyncHazard || _syncTransforms == null)
                return;
            var root = SyncRoot.gameObject;
            var wasActive = root.activeSelf;
            if (wasActive)
                root.SetActive(false);
            for (var i = 0; i < _syncTransforms.Length; i++)
            {
                var target = _syncTransforms[i];
                if (target == null)
                    continue;
                target.localPosition = _syncPositions[i];
                target.localRotation = _syncRotations[i];
                target.localScale = _syncScales[i];
            }
            if (wasActive)
                root.SetActive(true);
        }
    }
}
