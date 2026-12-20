#if PLUGIN
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace Revline.Travel
{
    [HarmonyPatch(typeof(WorldHandler), "GetPlayerSpawnpointFromStageTransition")]
    public static class RevlineStageTransitions
    {
        private static Stage? pendingArrival;

        internal static void Initialize()
        {
            StageManager.OnStagePostInitialization += OnStagePostInitialization;
        }

        public static void Remember(StageTransition transition)
        {
            var marker = transition != null ? transition.GetComponent<RevlineStageTransition>() : null;
            pendingArrival = marker != null && marker.ArriveFrom != RevlineStageId.None ? GetStage(marker.ArriveFrom) : (Stage?)null;
        }

        private static bool Prefix(ref Stage previousStage, ref PlayerSpawner __result)
        {
            if (pendingArrival.HasValue)
            {
                previousStage = pendingArrival.Value;
                pendingArrival = null;
                return true;
            }
            var markers = Object.FindObjectsOfType<RevlineStageTransition>();
            for (var i = 0; i < markers.Length; i++)
            {
                var marker = markers[i];
                if (marker.SpawnPoint == null || GetStage(marker.Stage) != previousStage)
                    continue;
                __result = GetSpawner(marker.SpawnPoint);
                return false;
            }
            return true;
        }

        private static void OnStagePostInitialization()
        {
            pendingArrival = null;
            var markers = Object.FindObjectsOfType<RevlineStageTransition>(true);
            for (var i = 0; i < markers.Length; i++)
            {
                var marker = markers[i];
                if (marker.GetComponent<StageTransition>() != null)
                    continue;
                var teleport = marker.gameObject.AddComponent<Teleport>();
                teleport.teleportTo = marker.SpawnPoint;
                teleport.giveSpeedAtSpawn = false;
                var transition = marker.gameObject.AddComponent<StageTransition>();
                transition.isActive = marker.gameObject.activeSelf;
                transition.sceneToLoad = GetStage(marker.Stage).ToString();
                if (marker.SpawnPoint != null)
                    transition.playerSpawner = GetSpawner(marker.SpawnPoint);
                transition.InitSceneObject();
            }
        }

        [HarmonyPatch(typeof(StageTransition), "PlayerHitTrigger")]
        internal static class ExitPatch
        {
            private static void Prefix(StageTransition __instance)
            {
                Remember(__instance);
            }
        }

        private static PlayerSpawner GetSpawner(Transform spawnPoint)
        {
            var spawner = spawnPoint.GetComponent<PlayerSpawner>();
            if (spawner == null)
                spawner = spawnPoint.gameObject.AddComponent<PlayerSpawner>();
            return spawner;
        }

        private static Stage GetStage(RevlineStageId id)
        {
            switch (id)
            {
                case RevlineStageId.Versum:
                    return Stage.downhill;
                case RevlineStageId.MillenniumSquare:
                    return Stage.square;
                case RevlineStageId.BrinkTerminal:
                    return Stage.tower;
                case RevlineStageId.MillenniumMall:
                    return Stage.Mall;
                case RevlineStageId.PyramidIsland:
                    return Stage.pyramid;
                case RevlineStageId.Mataan:
                    return Stage.osaka;
                default:
                    return Stage.hideout;
            }
        }
    }
}
#endif
