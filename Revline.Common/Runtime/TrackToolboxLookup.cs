using Revline.TrackToolbox;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Revline.Common
{
    public sealed class TrackToolboxMarkers
    {
        public RevlineCheckpoint Checkpoint;
        public string CheckpointName;
        public bool IgnoreWrongWay;
        public RevlineHazard Hazard;
        public RevlineBoostPad BoostPad;
        public RevlineItemBox ItemBox;
        public RevlineDeathPlane DeathPlane;
        public RevlineDeathPlaneSegment Segment;
        public string SegmentName;
        public bool SegmentTrigger;
        public RevlinePortalEntrance PortalEntrance;
        public RevlinePortalExit PortalExit;
        public bool IceRoad;
        public bool Offroad;
        public bool ForcedBonkWall;
    }

    public static class TrackToolboxLookup
    {
        public static readonly TrackToolboxMarkers None = new TrackToolboxMarkers();
        private static readonly Dictionary<int, TrackToolboxMarkers> Cache = new Dictionary<int, TrackToolboxMarkers>();
        private static readonly Dictionary<int, Transform> PortalExits = new Dictionary<int, Transform>();
        private static int _cachedLoadedCount;
        private static int _portalExitsLoadedCount = -1;
        private static readonly Dictionary<int, string> Names = new Dictionary<int, string>();

        static TrackToolboxLookup()
        {
            SceneManager.sceneUnloaded += scene => Names.Clear();
        }

        public static string NameOf(Transform transform)
        {
            var id = transform.GetInstanceID();
            string name;
            if (!Names.TryGetValue(id, out name))
            {
                name = transform.name;
                Names.Add(id, name);
            }
            return name;
        }

        public static bool HasMarkers => RevlineTrackMarker.LoadedCount > 0;

        public static TrackToolboxMarkers Get(Transform transform)
        {
            var loadedCount = RevlineTrackMarker.LoadedCount;
            if (loadedCount <= 0 || transform == null)
                return None;
            if (_cachedLoadedCount != loadedCount)
            {
                Cache.Clear();
                _cachedLoadedCount = loadedCount;
            }
            var id = transform.GetInstanceID();
            TrackToolboxMarkers markers;
            if (Cache.TryGetValue(id, out markers))
                return markers;
            markers = Resolve(transform);
            Cache.Add(id, markers);
            return markers;
        }

        private static TrackToolboxMarkers Resolve(Transform transform)
        {
            var checkpoint = transform.GetComponentInParent<RevlineCheckpoint>();
            var ignoreWrongWay = transform.GetComponentInParent<RevlineIgnoreWrongWay>() != null;
            var hazard = transform.GetComponentInParent<RevlineHazard>();
            var boostPad = transform.GetComponentInParent<RevlineBoostPad>();
            var itemBox = transform.GetComponentInParent<RevlineItemBox>();
            var deathPlane = transform.GetComponentInParent<RevlineDeathPlane>();
            var segment = transform.GetComponentInParent<RevlineDeathPlaneSegment>();
            var segmentTrigger = transform.GetComponentInParent<RevlineDeathPlaneSegmentTrigger>() != null;
            var portalEntrance = transform.GetComponentInParent<RevlinePortalEntrance>();
            var portalExit = transform.GetComponentInParent<RevlinePortalExit>();
            var surface = transform.GetComponentInParent<RevlineSurface>();
            var forcedBonkWall = transform.GetComponentInParent<RevlineForcedBonkWall>() != null;
            if (checkpoint == null && !ignoreWrongWay && hazard == null && boostPad == null && itemBox == null && deathPlane == null && segment == null && !segmentTrigger && portalEntrance == null && portalExit == null && surface == null && !forcedBonkWall)
                return None;
            return new TrackToolboxMarkers
            {
                Checkpoint = checkpoint,
                CheckpointName = checkpoint != null ? "CP" + checkpoint.Index : null,
                IgnoreWrongWay = ignoreWrongWay,
                Hazard = hazard,
                BoostPad = boostPad,
                ItemBox = itemBox,
                DeathPlane = deathPlane,
                Segment = segment,
                SegmentName = segment != null ? "S" + segment.Index : null,
                SegmentTrigger = segmentTrigger,
                PortalEntrance = portalEntrance,
                PortalExit = portalExit,
                IceRoad = surface != null && surface.Type == RevlineSurfaceType.IceRoad,
                Offroad = surface != null && surface.Type == RevlineSurfaceType.Offroad,
                ForcedBonkWall = forcedBonkWall
            };
        }

        public static Transform FindPortalExit(int index)
        {
            var loadedCount = RevlineTrackMarker.LoadedCount;
            if (loadedCount <= 0)
                return null;
            Transform exit;
            if (_portalExitsLoadedCount != loadedCount || (PortalExits.TryGetValue(index, out exit) && exit == null))
            {
                PortalExits.Clear();
                var exits = Object.FindObjectsOfType<RevlinePortalExit>();
                for (var i = 0; i < exits.Length; i++)
                {
                    if (exits[i] != null && !PortalExits.ContainsKey(exits[i].Index))
                        PortalExits.Add(exits[i].Index, exits[i].transform);
                }
                _portalExitsLoadedCount = loadedCount;
            }
            return PortalExits.TryGetValue(index, out exit) && exit != null ? exit : null;
        }

        public static Transform FindGridSpot(int position)
        {
            var spots = Object.FindObjectsOfType<RevlineGridSpot>();
            for (var i = 0; i < spots.Length; i++)
            {
                if (spots[i] != null && spots[i].Position == position)
                    return spots[i].transform;
            }
            return null;
        }

        public static bool TryGetTotalLaps(out int totalLaps)
        {
            var settings = Object.FindObjectOfType<RevlineTrackSettings>();
            totalLaps = settings != null ? settings.TotalLaps : 0;
            return settings != null;
        }

        public static RevlineDeathPlane FindDeathPlane(Transform teleport)
        {
            if (teleport == null)
                return null;
            var deathPlane = Get(teleport).DeathPlane;
            if (deathPlane == null && HasMarkers)
                deathPlane = teleport.GetComponentInChildren<RevlineDeathPlane>(true);
            return deathPlane;
        }

        public static void GetItemBoxParts(RevlineItemBox itemBox, Transform root, out Transform box, out Transform breakParticles)
        {
            var matches = itemBox != null && itemBox.transform == root;
            box = matches && itemBox.Box != null ? itemBox.Box.transform : null;
            breakParticles = matches && itemBox.BreakParticles != null ? itemBox.BreakParticles.transform : null;
        }
    }
}
