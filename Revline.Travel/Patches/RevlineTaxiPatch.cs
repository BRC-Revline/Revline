#if PLUGIN
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Reptile;
using Revline.Common;
using UnityEngine;

namespace Revline.Travel.Patches
{
    public static class RevlineTaxiPatch
    {
        private const string PitStopMapName = "revline.vellacity";
        private const int ArrivalDialogue = 3;
        private const string TaxiSignName = "TaxiSign";
        private static Stage? pitStopStage;
        private static bool pendingArrival;
        private static bool arrivalQueued;
        private static Stage pendingStage;
        private static Harmony hijackHarmony;
        private static GameObject taxiTemplate;
        private static GameObject carriedTaxi;
        private static NPC carriedNPC;
        private static Stage carriedStage;
        private static NPC standNpc;

        public static void QueueArrival(Stage stage)
        {
            pendingArrival = true;
            pendingStage = stage;
        }

        private static void CaptureTaxi()
        {
            ClearCarriedTaxi();
            try
            {
                var taxi = FindHideoutTaxi();
                if (taxi == null)
                {
                    DevLog(LogType.Warning, "Revline Pit Stop taxi arrival skipped, no taxi found in Hideout.");
                    return;
                }
                var container = new GameObject("Revline Pit Stop Taxi Arrival");
                container.SetActive(false);
                Object.DontDestroyOnLoad(container);
                var clone = Object.Instantiate(taxi.gameObject, container.transform);
                carriedTaxi = container;
                carriedNPC = clone.GetComponent<NPC>();
                HideTaxiSign(clone.transform); // hide 2nd taxi sign
                DevLog(LogType.Log, "Revline Pit Stop taxi arrival copied the Hideout taxi.");
            }
            catch (System.Exception exception)
            {
                DevLog(LogType.Error, "Revline Pit Stop taxi copy failed: " + exception);
                ClearCarriedTaxi();
            }
        }

        internal static void Initialize()
        {
            PatchHijack();
            StageManager.OnStageInitialized += PlaceTaxiStands;
        }

        private static Taxi FindHideoutTaxi()
        {
            var templateRoot = taxiTemplate != null ? taxiTemplate.transform.root.gameObject : null;
            foreach (var taxi in Object.FindObjectsOfType<Taxi>(true))
            {
                var root = taxi.transform.root.gameObject;
                if (root != carriedTaxi && root != templateRoot && taxi.GetComponent<NPC>() != null)
                    return taxi;
            }
            return null;
        }

        private static void CaptureTemplate()
        {
            var taxi = FindHideoutTaxi();
            if (taxiTemplate != null)
                Object.Destroy(taxiTemplate.transform.root.gameObject);
            taxiTemplate = null;
            if (taxi == null)
                return;
            var container = new GameObject("Revline Taxi Stand Template");
            container.SetActive(false);
            Object.DontDestroyOnLoad(container);
            taxiTemplate = Object.Instantiate(taxi.gameObject, container.transform);
            taxiTemplate.name = taxi.gameObject.name;
            taxiTemplate.SetActive(false);
            HideTaxiSign(taxiTemplate.transform);
        }

        private static void PlaceTaxiStands()
        {
            PatchHijack();
            standNpc = null;
            var stands = Object.FindObjectsOfType<RevlineTaxiStand>();
            if (stands.Length == 0)
                return;
            if (taxiTemplate == null)
            {
                DevLog(LogType.Warning, "Revline taxi stand skipped, no taxi was copied from Hideout.");
                return;
            }
            foreach (var stand in stands)
            {
                if (taxiTemplate == null)
                {
                    DevLog(LogType.Warning, "Revline taxi stand skipped, only one taxi stand per map is supported.");
                    break;
                }
                try
                {
                    PlaceTaxiStand(stand);
                }
                catch (System.Exception exception)
                {
                    DevLog(LogType.Error, "Revline taxi stand failed: " + exception);
                }
            }
        }

        private static void PlaceTaxiStand(RevlineTaxiStand stand)
        {
            var taxi = taxiTemplate;
            taxiTemplate = null;
            var container = taxi.transform.parent.gameObject;
            taxi.transform.SetParent(null);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(taxi, stand.gameObject.scene);
            Object.Destroy(container);
            var npc = taxi.GetComponent<NPC>();
            var anchor = taxi.transform.Find("playerSnapPosition");
            if (anchor == null)
                anchor = taxi.transform;
            var target = stand.PlayerSnapPosition != null ? stand.PlayerSnapPosition : stand.transform;
            var root = taxi.transform;
            root.rotation = Quaternion.Euler(0f, target.eulerAngles.y - anchor.eulerAngles.y, 0f) * root.rotation;
            root.position += target.position - anchor.position;
            taxi.SetActive(true);
            if (npc == null)
            {
                DevLog(LogType.Warning, "Revline taxi stand copy has no NPC.");
                Object.Destroy(taxi);
                return;
            }
            npc.InitSceneObject();
            npc.SetAvailable(true);
            if (standNpc == null)
                standNpc = npc;
        }

        private static void HideTaxiSign(Transform root)
        {
            var sign = root.Find(TaxiSignName);
            if (sign == null)
            {
                DevLog(LogType.Warning, "Revline Pit Stop taxi arrival couldn't find " + TaxiSignName + " to hide.");
                return;
            }
            foreach (var renderer in sign.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
        }

        private static void OnArrival()
        {
            StageManager.OnStageInitialized -= OnArrival;
            arrivalQueued = false;
            if (Core.Instance == null)
            {
                ClearCarriedTaxi();
                return;
            }
            Core.Instance.StartCoroutine(PlayArrival());
        }

        private static IEnumerator PlayArrival()
        {
            yield return null;
            if (Core.Instance == null || Core.Instance.BaseModule == null || Core.Instance.BaseModule.CurrentStage != carriedStage)
            {
                DevLog(LogType.Warning, "Revline Pit Stop taxi arrival skipped, arrived somewhere other than the Pit Stop.");
                ClearCarriedTaxi();
                yield break;
            }
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (!StartArrival(player))
            {
                ClearCarriedTaxi();
                yield break;
            }
            var frames = 0;
            while (player != null && !player.IsBusyWithSequence() && frames++ < 30)
                yield return null;
            while (player != null && player.IsBusyWithSequence())
                yield return null;
            ClearCarriedTaxi();
        }

        private static bool StartArrival(Player player)
        {
            var root = carriedTaxi;
            var npc = standNpc != null ? standNpc : carriedNPC;
            if (npc == null)
            {
                DevLog(LogType.Warning, "Revline Pit Stop taxi arrival skipped, no taxi was copied.");
                return false;
            }
            if (player == null || SequenceHandler.instance == null || (npc != standNpc && root == null))
            {
                DevLog(LogType.Warning, "Revline Pit Stop taxi arrival skipped, stage wasn't ready.");
                return false;
            }
            try
            {
                var director = npc.dialogues != null && npc.dialogues.Length > ArrivalDialogue ? npc.GetDialogueByNumber(ArrivalDialogue)?.sequence : null;
                if (director == null || director.playableAsset == null)
                {
                    DevLog(LogType.Warning, "Revline Pit Stop taxi arrival skipped, the arrival cutscene isn't loaded.");
                    return false;
                }
                if (npc == standNpc)
                {
                    var snap = npc.transform.Find("playerSnapPosition");
                    if (snap == null)
                        snap = npc.transform;
                    WorldHandler.instance.PlacePlayerAt(player, snap.position, snap.rotation, true);
                    npc.StartDialogueByNumber(ArrivalDialogue);
                    DevLog(LogType.Log, "Revline Pit Stop taxi arrival started at the taxi stand.");
                    return true;
                }
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                var anchor = npc.transform.Find("playerSnapPosition");
                if (anchor == null)
                    anchor = npc.transform;
                var spawnPosition = player.transform.position;
                var spawnRotation = player.transform.rotation;
                var rootTransform = root.transform;
                rootTransform.rotation = Quaternion.Euler(0f, spawnRotation.eulerAngles.y - anchor.eulerAngles.y, 0f) * rootTransform.rotation;
                rootTransform.position += spawnPosition - anchor.position;
                root.SetActive(true);
                npc.gameObject.SetActive(true);
                npc.InitSceneObject();
                npc.StartDialogueByNumber(ArrivalDialogue);
                DevLog(LogType.Log, "Revline Pit Stop taxi arrival started.");
                return true;
            }
            catch (System.Exception exception)
            {
                DevLog(LogType.Error, "Revline Pit Stop taxi arrival failed: " + exception);
                return false;
            }
        }

        private static void ClearCarriedTaxi()
        {
            if (carriedTaxi != null)
                Object.Destroy(carriedTaxi);
            carriedTaxi = null;
            carriedNPC = null;
        }

        [HarmonyPatch(typeof(TaxiUI), "TeleportToStage")]
        internal static class ArrivalPatch
        {
            private static void Postfix(TaxiUI __instance)
            {
                if (!pendingArrival)
                {
                    StageManager.OnStageInitialized -= TaxiUI.StageManager_OnStageInitialized;
                    StageManager.OnStageInitialized += OnVanillaArrival;
                    return;
                }
                pendingArrival = false;
                if (__instance.stageToLoad != pendingStage)
                    return;
                ClearCarriedTaxi();
                if (!PatchHijack())
                    return;
                carriedStage = pendingStage;
                arrivalQueued = true;
                StageManager.OnStageInitialized -= TaxiUI.StageManager_OnStageInitialized;
                StageManager.OnStageInitialized += OnArrival;
            }
        }

        private static void OnVanillaArrival()
        {
            StageManager.OnStageInitialized -= OnVanillaArrival;
            if (Core.Instance != null)
                Core.Instance.StartCoroutine(PlayVanillaArrival());
        }

        private static IEnumerator PlayVanillaArrival()
        {
            yield return null;
            var taxis = Object.FindObjectsOfType<Taxi>();
            if (taxis.Length == 0)
                yield break;
            var npc = taxis[0].GetComponent<NPC>();
            if (npc != null)
                npc.StartDialogueByNumber(ArrivalDialogue);
        }

        private static bool PatchHijack()
        {
            if (hijackHarmony != null)
                return true;
            var hijack = AccessTools.Method("MapStation.Common.StagePrefabHijacker:RunOnHijackStage");
            if (hijack == null)
            {
                DevLog(LogType.Warning, "Revline Pit Stop taxi arrival skipped, MapStation's Hideout loader wasn't found.");
                return false;
            }
            hijackHarmony = new Harmony("transrights.revline.travel.taxi");
            hijackHarmony.Patch(hijack, postfix: new HarmonyMethod(typeof(RevlineTaxiPatch), nameof(OnHijackStage)));
            return true;
        }

        private static void OnHijackStage()
        {
            if (arrivalQueued && carriedTaxi == null)
                CaptureTaxi();
            CaptureTemplate();
        }

        private static void DevLog(LogType type, string message)
        {
            if (CarController.Config != null && CarController.Config.DeveloperMode)
                Debug.unityLogger.Log(type, message);
        }

        public static Stage GetPitStopStage()
        {
            if (pitStopStage.HasValue)
                return pitStopStage.Value;
            try
            {
                var apiManagerType = FindType("MapStation.API.APIManager");
                var apiType = FindType("MapStation.API.IMapStationAPI");
                var stageType = FindType("MapStation.API.ICustomStage");
                if (apiManagerType == null || apiType == null || stageType == null)
                    return Stage.hideout;
                var api = apiManagerType.GetField("API", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                var customStages = api == null ? null : apiType.GetProperty("CustomStages", BindingFlags.Instance | BindingFlags.Public)?.GetValue(api) as IEnumerable;
                if (customStages == null)
                    return Stage.hideout;
                var stageIdProperty = stageType.GetProperty("StageID");
                var displayNameProperty = stageType.GetProperty("DisplayName");
                var internalNameProperty = stageType.GetProperty("InternalName");
                if (stageIdProperty == null)
                    return Stage.hideout;
                foreach (var customStage in customStages)
                {
                    if (customStage == null)
                        continue;
                    if (!string.Equals(internalNameProperty?.GetValue(customStage) as string, PitStopMapName, System.StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(displayNameProperty?.GetValue(customStage) as string, PitStopMapName, System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    pitStopStage = (Stage)System.Convert.ToInt32(stageIdProperty.GetValue(customStage));
                    return pitStopStage.Value;
                }
            }
            catch
            {
            }
            return Stage.hideout;
        }

        private static System.Type FindType(string fullName)
        {
            foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if (type != null)
                    return type;
            }
            return null;
        }
    }
}
#endif
