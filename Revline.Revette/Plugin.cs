using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using CommonAPI;
using Revline.Common;
using Revline.Travel.Patches;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace Revline.Revette
{
    public sealed partial class RevetteManager
    {
        public const bool ForceFirstEncounter = false;
        private static int sessionRevetteState;
        private static bool sessionPitStopUnlocked;

        internal static int CurrentRevetteState => ForceFirstEncounter ? sessionRevetteState : (PlayerData.Instance != null ? PlayerData.Instance.RevetteState : 0);
        public static bool PitStopUnlocked
        {
            get
            {
                if (ForceFirstEncounter)
                    return sessionPitStopUnlocked;
                try
                {
                    return ReadPitStopUnlocked();
                }
                catch (Exception exception)
                {
                    instance?.logger?.LogError("Failed to read the Revline Pit Stop unlock: " + exception);
                    return false;
                }
            }
        }

        private static bool ReadPitStopUnlocked() => PlayerData.Instance != null && PlayerData.Instance.RevettePitStopUnlocked;

        internal static void UnlockPitStop()
        {
            if (ForceFirstEncounter)
            {
                sessionPitStopUnlocked = true;
                return;
            }
            try
            {
                SavePitStopUnlocked();
            }
            catch (Exception exception)
            {
                instance?.logger?.LogError("Failed to unlock the Revline Pit Stop: " + exception);
            }
        }

        public static Stage PitStopStage => RevlineTaxiPatch.GetPitStopStage();

        internal static void TravelToPitStop()
        {
            if (instance == null || instance.host == null)
                return;
            instance.host.StartCoroutine(instance.TravelToPitStopRoutine(instance.generation));
        }

        private IEnumerator TravelToPitStopRoutine(int startGeneration)
        {
            yield return null;
            while (CustomSequenceHandler.instance != null && CustomSequenceHandler.instance.isBusy)
            {
                if (generation != startGeneration)
                    yield break;
                yield return null;
            }
            if (generation != startGeneration || Core.Instance == null || Core.Instance.BaseModule == null)
                yield break;
            if (travelInKart != null && !VellaIntroPending)
                travelInKart(RevlineTaxiPatch.GetPitStopStage());
            else
                Core.Instance.BaseModule.StageManager.ExitCurrentStage(RevlineTaxiPatch.GetPitStopStage());
        }

        private static void SavePitStopUnlocked()
        {
            var data = PlayerData.Instance;
            if (data == null || data.RevettePitStopUnlocked)
                return;
            data.RevettePitStopUnlocked = true;
            data.SaveIfDirty();
        }

        internal static void AdvanceFirstEncounter()
        {
            if (ForceFirstEncounter)
            {
                if (sessionRevetteState == 0)
                    sessionRevetteState = 1;
                return;
            }
            var data = PlayerData.Instance;
            if (data == null || data.RevetteState != 0)
                return;
            data.RevetteTutorialComplete = true;
            data.RevetteState = 1;
            data.SaveIfDirty();
        }
        private static RevetteManager instance;
        private static Action sendIntroduction;
        private static Action queueStoryMessage;
        private static Action<Stage> travelInKart;

        internal static void RefreshNpcVisibility()
        {
            if (instance == null)
                return;
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            var hideCeline = !InKart && !HasFlag(CelineQuestDone);
            var celine = hideCeline ? RevetteCharacter.GetCeline() : Characters.NONE;
            foreach (var npc in instance.npcs)
            {
                if (npc != null)
                    npc.gameObject.SetActive((player == null || player.character != npc.Character) && !(hideCeline && npc.Character == celine) &&
                        !(npc == instance.vellaRevette && instance.vellaIntro != null && instance.vellaIntro.HidesRevette));
            }
        }

        private static bool lastInKart;

        internal static void CheckKart()
        {
            var inKart = InKart;
            if (inKart == lastInKart)
                return;
            lastInKart = inKart;
            RefreshNpcVisibility();
        }

        private static bool NpcInScene(Characters character)
        {
            if (instance == null)
                return false;
            foreach (var npc in instance.npcs)
            {
                if (npc != null && npc.Character == character && npc.gameObject.activeSelf)
                    return true;
            }
            return false;
        }

        internal static Transform NearestNpcHead(Vector3 position, Vector3 forward, float range)
        {
            if (instance == null)
                return null;
            Transform nearest = null;
            var best = range * range;
            foreach (var npc in instance.npcs)
            {
                if (npc == null || npc.Head == null || !npc.gameObject.activeInHierarchy)
                    continue;
                var offset = npc.Head.position - position;
                var distance = offset.sqrMagnitude;
                if (distance < best && Vector3.Dot(forward, offset) > 0f)
                {
                    best = distance;
                    nearest = npc.Head;
                }
            }
            return nearest;
        }
        private MonoBehaviour host;
        private ManualLogSource logger;
        private Harmony harmony;
        private Coroutine spawnRoutine;
        private readonly List<RevlineNpc> npcs = new List<RevlineNpc>();
        private GameObject crashedKart;
        private GameObject detachedWheel;
        private int generation;

        public static void Initialize(MonoBehaviour owner, ConfigFile config, ManualLogSource log, Action sendIntroductionMessage, Action queueStoryMessageAction, Action<Stage> travelInKartAction)
        {
            if (instance != null)
                return;
            sessionRevetteState = 0;
            sessionPitStopUnlocked = false;
            var manager = new RevetteManager();
            manager.host = owner;
            sendIntroduction = sendIntroductionMessage;
            queueStoryMessage = queueStoryMessageAction;
            travelInKart = travelInKartAction;
            manager.logger = log;
            instance = manager;
            manager.Start();
        }

        private void Start()
        {
            harmony = new Harmony("transrights.revline.revette");
            harmony.CreateClassProcessor(typeof(ScenePatch)).Patch();
            harmony.CreateClassProcessor(typeof(PlayerCharacterPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CypherNpcPatch)).Patch();
            harmony.CreateClassProcessor(typeof(RevetteTaxiButton)).Patch();
            harmony.CreateClassProcessor(typeof(StoryControllerPatch)).Patch();
            harmony.CreateClassProcessor(typeof(OldheadBouncePatch)).Patch();
            host.gameObject.AddComponent<KartDriverHeadLook>();
            StageManager.OnStageInitialized += OnStageInitialized;
        }

        private void OnStageInitialized()
        {
            if (spawnRoutine == null || npcs.Count > 0)
                return;
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player == null || (player.phoneLocked && Utility.GetCurrentStage() != RevlineTaxiPatch.GetPitStopStage()))
                return;
            host.StopCoroutine(spawnRoutine);
            spawnRoutine = null;
            Spawn();
        }

        private void DestroyNpcs()
        {
            foreach (var npc in npcs)
            {
                if (npc != null)
                    UnityEngine.Object.Destroy(npc.gameObject);
            }
            npcs.Clear();
            celineNpc = null;
            vellaDj = null;
            spots.Clear();
            if (moveCelineRoutine != null)
            {
                host.StopCoroutine(moveCelineRoutine);
                moveCelineRoutine = null;
            }
        }

        private void BeginStage()
        {
            revetteHugCount = 0;
            generation++;
            StopVellaIntro();
            CancelIntroMusic();
            ReleaseKart();
            if (spawnRoutine != null)
            {
                host.StopCoroutine(spawnRoutine);
                spawnRoutine = null;
            }
            DestroyNpcs();
            if (detachedWheel != null)
            {
                UnityEngine.Object.Destroy(detachedWheel);
                detachedWheel = null;
            }
            if (crashedKart != null)
            {
                UnityEngine.Object.Destroy(crashedKart);
                crashedKart = null;
            }
            spawnRoutine = host.StartCoroutine(SpawnWhenReady(generation));
            PrepareVellaIntro();
        }

        private IEnumerator SpawnWhenReady(int version)
        {
            Player player = null;
            for (int i = 0; i < 600 && generation == version; i++)
            {
                if (WorldHandler.instance != null)
                    player = WorldHandler.instance.GetCurrentPlayer();
                if (player != null && CustomSequenceHandler.instance != null)
                    break;
                yield return null;
            }
            if (generation != version || player == null || CustomSequenceHandler.instance == null)
            {
                spawnRoutine = null;
                yield break;
            }
            yield return null;
            var phoneCheckDelay = new WaitForSeconds(0.5f);
            while (generation == version)
            {
                if (WorldHandler.instance == null)
                    break;
                player = WorldHandler.instance.GetCurrentPlayer();
                if (player == null)
                    break;
                if (!player.phoneLocked || Utility.GetCurrentStage() == RevlineTaxiPatch.GetPitStopStage())
                {
                    Spawn();
                    break;
                }
                yield return phoneCheckDelay;
            }
            spawnRoutine = null;
        }

        private void SpawnCrashSite()
        {
            var revette = CreateNpc("Revette NPC", RevetteCharacter.Get(), CrashSitePosition, CrashSiteRotation, null, null, true,
                (camera, voice, currentPlayer) => new RevetteConversation(camera, voice, currentPlayer.character, GetCleanedPlayerName(), sendIntroduction), crashSiteCamera: true);
            // using idle to keep transition between animations smooth
            // use on other NPC characters that swap animations, otherwise unnecessary
            if (revette != null)
            {
                PlayStoryIdle(revette, "onCouchIdle");
                var headLook = revette.GetComponent<RevetteHeadLook>();
                if (headLook != null)
                    headLook.HeightOffset = 0.25f;
            }
            SpawnCrashedKart();
        }

        private RevlineNpc CreateNpc(string name, Characters character, Vector3 position, Quaternion rotation, Transform sceneSnap, Transform sceneCamera, bool canLookDown, Func<GameObject, AudioSource, Player, CustomSequence> createConversation, bool crashSiteCamera = false, Transform triggerRegion = null)
        {
            var npc = new GameObject(name);
            npc.layer = 19;
            npc.transform.SetPositionAndRotation(position, rotation);
            var visualAnchor = new GameObject("CharacterAnchor").transform;
            visualAnchor.SetParent(npc.transform, false);
            var actor = SetupNpcActor(visualAnchor, character);
            if ((actor == null || actor.characterVisual == null) && character != Characters.dj)
            {
                if (actor != null)
                    UnityEngine.Object.Destroy(actor.gameObject);
                character = Characters.dj;
                actor = SetupNpcActor(visualAnchor, character);
            }
            if (actor == null || actor.characterVisual == null)
            {
                if (actor != null)
                    UnityEngine.Object.Destroy(actor.gameObject);
                logger.LogWarning("Revline NPC failed to create visual!!");
                UnityEngine.Object.Destroy(npc);
                return null;
            }
            var visual = actor.characterVisual.transform;
            visual.SetParent(visualAnchor, true);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            RevetteCharacter.KeepLoaded(visual.gameObject, character);
            if (WorldHandler.instance.SceneObjectsRegister != null && WorldHandler.instance.SceneObjectsRegister.players != null)
                WorldHandler.instance.SceneObjectsRegister.players.Remove(actor);
            UnityEngine.Object.Destroy(actor.gameObject);
            var head = actor.characterVisual.head;
            if (head != null && name != "Oldhead NPC")
                npc.AddComponent<RevetteHeadLook>().Initialize(head, visualAnchor, canLookDown);
            npc.AddComponent<RevetteBlink>().Initialize(actor.characterVisual, canLookDown);
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            if (triggerRegion != null)
            {
                var region = new GameObject("TriggerRegion");
                region.transform.SetPositionAndRotation(triggerRegion.position, triggerRegion.rotation);
                region.transform.SetParent(npc.transform, true);
                var source = triggerRegion.GetComponent<BoxCollider>();
                var box = region.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = Vector3.Scale(source != null ? source.center : Vector3.zero, triggerRegion.lossyScale);
                box.size = Vector3.Scale(source != null ? source.size : Vector3.one, triggerRegion.lossyScale);
                foreach (var collider in triggerRegion.GetComponents<Collider>())
                    collider.enabled = false;
                var renderer = triggerRegion.GetComponent<Renderer>();
                if (renderer != null)
                    renderer.enabled = false;
            }
            else
            {
                var trigger = npc.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                trigger.radius = 2.5f;
                trigger.center = Vector3.up;
            }
            var body = npc.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var look = new GameObject("LookTarget");
            look.transform.SetParent(npc.transform, false);
            look.transform.localPosition = Vector3.up * 1.6f;
            if (head != null)
                look.transform.position = head.position;
            var snapPosition = new GameObject("PlayerSnapPosition").transform;
            snapPosition.SetParent(npc.transform, false);
            if (sceneSnap != null)
                snapPosition.SetPositionAndRotation(sceneSnap.position, sceneSnap.rotation);
            else
            {
                snapPosition.localPosition = new Vector3(0.35f, 0f, 1.45f);
                snapPosition.rotation = Quaternion.LookRotation(npc.transform.position - snapPosition.position, Vector3.up);
            }
            var dialogueCamera = new GameObject(name + " Dialogue Camera");
            dialogueCamera.SetActive(false);
            dialogueCamera.transform.SetParent(npc.transform, false);
            var cameraComponent = dialogueCamera.AddComponent<Camera>();
            dialogueCamera.AddComponent<AudioListener>();
            dialogueCamera.AddComponent<CameraRegisterer>();
            var fixedCamera = sceneCamera != null;
            if (fixedCamera)
            {
                dialogueCamera.transform.SetPositionAndRotation(sceneCamera.position, sceneCamera.rotation);
                var sceneCameraComponent = sceneCamera.GetComponent<Camera>();
                if (sceneCameraComponent != null)
                    cameraComponent.fieldOfView = sceneCameraComponent.fieldOfView;
            }
            var dialogueVoice = npc.AddComponent<AudioSource>();
            dialogueVoice.playOnAwake = false;
            dialogueVoice.spatialBlend = 0f;
            dialogueVoice.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            var interactable = npc.AddComponent<EventDrivenInteractable>();
            interactable.Icon = InteractableIcon.Talk;
            interactable.LookAt = true;
            interactable.OnGetLookAtPos = () => head != null ? head.position : look.transform.position;
            interactable.PlacePlayerAtSnapPosition = true;
            interactable.OnTest = currentPlayer => triggerRegion != null || Vector3.Dot(npc.transform.forward, GetTalkPosition(currentPlayer) - npc.transform.position) > 0f; // don't let the player talk to the NPC's ass
            interactable.OnInteract = currentPlayer =>
            {
                interactable.PlacePlayerAtSnapPosition = !InKart;
                if (ForceKartSnapPosition && InKart)
                {
                    var car = CarController.Instance.CurrentCar;
                    car.transform.SetPositionAndRotation(snapPosition.position, snapPosition.rotation);
                    if (car.Rigidbody != null)
                    {
                        car.Rigidbody.position = snapPosition.position;
                        car.Rigidbody.rotation = snapPosition.rotation;
                    }
                }
                if (!fixedCamera)
                {
                    var target = crashSiteCamera
                        ? Vector3.Lerp(npc.transform.position, snapPosition.position, 0.3f) + Vector3.up * 1.05f
                        : (npc.transform.position + snapPosition.position) * 0.5f + Vector3.up * 1.35f;
                    dialogueCamera.transform.position = crashSiteCamera
                        ? target + npc.transform.forward * 1.95f - npc.transform.right * 1.35f + Vector3.up * 0.2f
                        : target + npc.transform.forward * 2.25f + npc.transform.right * -1.4f + Vector3.up * 0.45f;
                    dialogueCamera.transform.rotation = Quaternion.LookRotation(target - dialogueCamera.transform.position, Vector3.up);
                }
                RevetteHeadLook.Speaker = npc;
                interactable.StartEnteringSequence(createConversation(dialogueCamera, dialogueVoice, currentPlayer));
                npc.GetComponent<RevlineNpc>().BeginTalk(currentPlayer, interactable.GetLookAtPos);
            };
            npc.AddComponent<RevetteKartTalk>().Initialize(interactable);
            var revlineNpc = npc.AddComponent<RevlineNpc>();
            revlineNpc.Character = character;
            revlineNpc.Head = head != null ? head : look.transform;
            npcs.Add(revlineNpc);
            RefreshNpcVisibility();
            return revlineNpc;
        }

        private Player SetupNpcActor(Transform anchor, Characters character)
        {
            try
            {
                var actor = WorldHandler.instance.SetupAIPlayerAt(anchor, character, PlayerType.NONE, 0, MoveStyle.ON_FOOT);
                if (actor != null)
                    RevetteCharacter.WaitForLoad(actor, character);
                return actor;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Revline NPC failed to spawn " + character + ": " + exception);
                return null;
            }
        }

        internal static bool InKart => CarController.Instance != null && CarController.Instance.CurrentCar != null;

        private static Vector3 GetTalkPosition(Player player)
        {
            return InKart ? CarController.Instance.CurrentCar.transform.position : player.transform.position;
        }

        private static DrivableCar heldKart;
        internal static bool ForceKartSnapPosition = true;

        internal static void HoldKart(DrivableCar car)
        {
            ReleaseKart();
            heldKart = car;
            heldKart.SetExternalFreeze(true);
        }

        internal static void ReleaseKart()
        {
            if (heldKart != null)
            {
                heldKart.ClearReservesAndStop();
                heldKart.SetExternalFreeze(false);
            }
            heldKart = null;
        }

        private static string GetCleanedPlayerName()
        {
            return Revline.AllCityNetwork.Utility.GetLocalPlayerDisplayName();
        }

        private void SpawnCrashedKart()
        {
            var entry = CarDatabase.PreferredRevKartEntry;
            if (entry == null || entry.Prefab == null || entry.Bundle == null ||
                !string.Equals(Path.GetFileName(entry.Bundle.Path), "revline.revbundle", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("Revette crashed kart: no prefab found in revline.revbundle.");
                return;
            }
            crashedKart = UnityEngine.Object.Instantiate(entry.Prefab);
            crashedKart.SetActive(false);
            crashedKart.name = "Revette Crashed Kart";
            SpawnDetachedRearLeftWheel();
            foreach (var recolorableCar in crashedKart.GetComponentsInChildren<Revline.Common.WhipRemix.RecolorableCar>(true))
                UnityEngine.Object.DestroyImmediate(recolorableCar);
            foreach (var behaviour in crashedKart.GetComponentsInChildren<MonoBehaviour>(true))
                UnityEngine.Object.Destroy(behaviour);
            foreach (var collider in crashedKart.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.Destroy(collider);
            foreach (var body in crashedKart.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.Destroy(body);
            foreach (var audio in crashedKart.GetComponentsInChildren<AudioSource>(true))
                UnityEngine.Object.Destroy(audio);
            foreach (var animator in crashedKart.GetComponentsInChildren<Animator>(true))
                UnityEngine.Object.Destroy(animator);
            foreach (var transform in crashedKart.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(transform.gameObject.name, "Revline BRC Boost Flame", StringComparison.OrdinalIgnoreCase))
                    transform.gameObject.SetActive(false);
            }
            foreach (var renderer in crashedKart.GetComponentsInChildren<Renderer>(true))
            {
                if (string.Equals(renderer.gameObject.name, "boostMesh", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(renderer.gameObject.name, "sparkMesh", StringComparison.OrdinalIgnoreCase))
                    renderer.enabled = false;
            }
            crashedKart.transform.SetPositionAndRotation(
                new Vector3(-3.8148f, 16.8737f, 64.4382f),
                Quaternion.Euler(13.4658f, 49.1874f, 336.4994f));
            crashedKart.SetActive(true);
            SpawnCrashSmoke();
        }

        private void SpawnDetachedRearLeftWheel()
        {
            var wheels = crashedKart.GetComponentsInChildren<CarWheel>(true);
            CarWheel rearLeft = null;
            var lowestZ = float.PositiveInfinity;
            foreach (var wheel in wheels)
            {
                if (wheel == null)
                    continue;
                var local = crashedKart.transform.InverseTransformPoint(wheel.transform.position);
                if (local.x >= 0f || local.z >= lowestZ)
                    continue;
                rearLeft = wheel;
                lowestZ = local.z;
            }
            if (rearLeft == null)
            {
                logger.LogWarning("Revette crashed kart: rear-left wheel not found.");
                return;
            }
            var wheelVisual = rearLeft.SkidVisual != null ? rearLeft.SkidVisual.gameObject : rearLeft.Mesh;
            if (wheelVisual == null)
            {
                logger.LogWarning("Revette crashed kart: rear-left wheel visual not found.");
                return;
            }
            var detached = UnityEngine.Object.Instantiate(wheelVisual);
            detached.name = "Revette Detached Rear Left Wheel";
            detachedWheel = detached;
            detached.transform.position = new Vector3(-4.4755f, 16.2953f, 64.6271f);
            detached.transform.rotation = Quaternion.Euler(0f, 270f, 90f);
            foreach (var behaviour in detached.GetComponentsInChildren<MonoBehaviour>(true))
                UnityEngine.Object.Destroy(behaviour);
            foreach (var collider in detached.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.Destroy(collider);
            foreach (var body in detached.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.Destroy(body);
            wheelVisual.SetActive(false);
            foreach (var wheel in wheels)
            {
                if (wheel == null || wheel == rearLeft)
                    continue;
                var visual = wheel.SkidVisual != null ? wheel.SkidVisual : wheel.Mesh != null ? wheel.Mesh.transform : null;
                if (visual == null)
                    continue;
                var local = crashedKart.transform.InverseTransformPoint(wheel.transform.position);
                var offset = local.z < 0f
                    ? new Vector3(11f, -9f, 15f)
                    : local.x < 0f
                        ? new Vector3(-7f, 12f, -9f)
                        : new Vector3(9f, -14f, 8f);
                visual.localRotation *= Quaternion.Euler(offset);
            }
        }

        private void SpawnCrashSmoke()
        {
            var field = typeof(CarExhaustEffects).GetField("_dustCloudsTemplate", BindingFlags.Static | BindingFlags.NonPublic);
            var template = field != null ? field.GetValue(null) as GameObject : null;
            if (template == null)
            {
                var load = typeof(CarExhaustEffects).GetMethod("LoadBrcExhaustTemplates", BindingFlags.Static | BindingFlags.NonPublic);
                if (load != null)
                    load.Invoke(null, null);
                template = field != null ? field.GetValue(null) as GameObject : null;
            }
            if (template == null)
            {
                var bundleField = typeof(CarExhaustEffects).GetField("_mainBundle", BindingFlags.Static | BindingFlags.NonPublic);
                var bundle = bundleField != null ? bundleField.GetValue(null) as AssetBundle : null;
                if (bundle != null)
                    template = bundle.LoadAsset<GameObject>("assets/revlinemain/exhausteffects/dustclouds.prefab");
            }
            if (template == null)
            {
                logger.LogWarning("Revette crash smoke: Revline smoke prefab isn't loaded.");
                return;
            }
            var smoke = UnityEngine.Object.Instantiate(template, crashedKart.transform);
            smoke.name = "Revette Crash Smoke";
            smoke.transform.localPosition = new Vector3(0.1498f, 0.1643f, 0.6639f);
            smoke.transform.position = new Vector3(-3.1775f, 16.8876f, 64.7205f);
            smoke.transform.rotation = Quaternion.Euler(296.894f, 239.0159f, 248.9833f);
            smoke.transform.localScale = Vector3.one * 1.5f;
            var particles = smoke.GetComponent<ParticleSystem>();
            if (particles == null)
            {
                UnityEngine.Object.Destroy(smoke);
                return;
            }
            var main = particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 6f);
            main.startSizeMultiplier *= 1.5f;
            main.maxParticles = 160;
            var darkSmoke = new Color(0.05f, 0.05f, 0.055f, 1f);
            main.startColor = darkSmoke;
            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && renderer.sharedMaterial != null)
            {
                var material = new Material(renderer.sharedMaterial);
                if (material.HasProperty("_Color"))
                    material.SetColor("_Color", darkSmoke);
                renderer.sharedMaterial = material;
            }
            var shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 3f;
            shape.radius = 0.04f;
            shape.rotation = (Quaternion.Inverse(smoke.transform.rotation) * Quaternion.LookRotation(Vector3.up, Vector3.forward)).eulerAngles;
            var velocity = particles.velocityOverLifetime;
            velocity.enabled = false;
            var inheritVelocity = particles.inheritVelocity;
            inheritVelocity.enabled = false;
            var limitVelocity = particles.limitVelocityOverLifetime;
            limitVelocity.enabled = false;
            var force = particles.forceOverLifetime;
            force.enabled = false;
            var emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = 32f;
            particles.Play(true);
        }

        public static void Shutdown()
        {
            if (instance == null)
                return;
            instance.Stop();
            instance = null;
        }

        private void Stop()
        {
            StageManager.OnStageInitialized -= OnStageInitialized;
            generation++;
            StopVellaIntro();
            ReleaseKart();
            if (spawnRoutine != null)
            {
                host.StopCoroutine(spawnRoutine);
                spawnRoutine = null;
            }
            DestroyNpcs();
            if (crashedKart != null)
                UnityEngine.Object.Destroy(crashedKart);
            if (detachedWheel != null)
                UnityEngine.Object.Destroy(detachedWheel);
            harmony?.UnpatchSelf();
        }

        [HarmonyPatch(typeof(Player), "SetCharacter")]
        private static class PlayerCharacterPatch
        {
            private static void Postfix(Player __instance)
            {
                if (!__instance.isAI)
                {
                    RefreshNpcVisibility();
                    if (instance != null && instance.spots.Count > 0 && WorldHandler.instance != null && __instance == WorldHandler.instance.GetCurrentPlayer())
                        instance.MoveCeline();
                }
            }
        }

        [HarmonyPatch(typeof(WorldHandler), "CharacterIsAlreadyNPCInScene")]
        private static class CypherNpcPatch
        {
            private static void Postfix(Characters c, ref bool __result)
            {
                if (!__result && NpcInScene(c))
                    __result = true;
            }
        }

        [HarmonyPatch(typeof(ASceneSetupInstruction), "SetSceneActive")]
        private static class ScenePatch
        {
            private static void Postfix()
            {
                instance?.BeginStage();
            }
        }
    }

    public sealed class RevetteConversation : CustomSequence
    {
        private readonly GameObject camera;
        private readonly AudioSource dialogueVoice;
        private readonly Characters character;
        private readonly string playerName;
        private readonly Action sendIntroduction;
        private bool finalLineStarted;
        private bool introductionCompleted;

        public RevetteConversation(GameObject dialogueCamera, AudioSource voiceSource, Characters playerCharacter, string cleanedPlayerName, Action sendIntroductionMessage)
        {
            camera = dialogueCamera;
            dialogueVoice = voiceSource;
            character = playerCharacter;
            playerName = cleanedPlayerName;
            sendIntroduction = sendIntroductionMessage;
        }

        public override void Play()
        {
            base.Play();
            SetCamera(camera);
            var state = RevetteManager.CurrentRevetteState;
            if (state != 0 && RevetteManager.InKart)
            {
                var kart = new CustomDialogue("Revette", "Whoa!! You got up here in your kart?!");
                kart.NextDialogue = new CustomDialogue("Revette", "That's so cool!");
                kart.NextDialogue.EndSequenceOnFinish = true;
                StartDialogue(kart);
                return;
            }
            if (state != 0)
            {
                var repeat = new CustomDialogue("Revette", state == 3 ? "Wanna switch?" : "Wanna go to <color=\"yellow\">Vella City</color>?");
                repeat.OnDialogueBegin = RequestYesNoPrompt;
                repeat.OnDialogueEnd = () =>
                {
                    if (state == 1 && repeat.AnsweredYes)
                    {
                        var accepted = new CustomDialogue("Revette", "Funktasmical!");
                        accepted.EndSequenceOnFinish = true;
                        StartDialogue(accepted);
                        RevetteManager.UnlockPitStop();
                        RevetteManager.TravelToPitStop();
                    }
                    else if (state == 1 && !repeat.AnsweredYes)
                    {
                            RevetteHeadLook.LookDown = true;
                            var accepted = new CustomDialogue("Revette", "Aww...");
                            accepted.EndSequenceOnFinish = true;
                            StartDialogue(accepted);
                    }
                    else
                    ExitSequence();
                };
                StartDialogue(repeat);
                return;
            }
            if (character != Characters.NONE && character == RevetteCharacter.GetCeline())
            {
                var lines = new[]
                {
                    "Oh!! Cici!",
                    "You wouldn't BELIEVE what just happened!",
                    "I was gonna win that race before some jerk hit me with a missile!",
                    "And now my kart's all busted...",
                    "Hey, do you still have that spare <color=\"yellow\">bernoulli converginator</color>?",
                    "I think that could get this thing running again!",
                    "Huh? You got a new phone?",
                    "Gimmie gimmie, I'll getcha set up again!"
                };
                CustomDialogue first = null;
                CustomDialogue last = null;
                foreach (var line in lines)
                {
                    var next = new CustomDialogue("Revette", line);
                    if (line == "Huh? You got a new phone?")
                        next.OnDialogueBegin = () => PlayRevetteVoice("rva-huh");
                    if (first == null)
                        first = next;
                    else
                        last.NextDialogue = next;
                    last = next;
                }
                first.OnDialogueBegin = () => PlayRevetteVoice("rva-supdude");
                last.EndSequenceOnFinish = true;
                last.OnDialogueBegin = () => finalLineStarted = true;
                last.OnDialogueEnd = CompleteIntroduction;
                StartDialogue(first);
                return;
            }
            var dialogue = new CustomDialogue("Revette", "Dude, the wall came out of nowhere, I swear!");
            dialogue.OnDialogueBegin = () => PlayRevetteVoice("rva-damagedude");
            var characterName = character.ToString();
            if (string.Equals(characterName, "dummy", StringComparison.OrdinalIgnoreCase) || string.Equals(characterName, "solace", StringComparison.OrdinalIgnoreCase))
            {
                dialogue.NextDialogue = new CustomDialogue("Revette", "Don't talk to me, weirdo.");
                dialogue.NextDialogue.EndSequenceOnFinish = true;
            }
            else
            {
                var repairs = new CustomDialogue("Revette", "My kart is freaking busted...");
                dialogue.NextDialogue = repairs;

                CustomDialogue response = null;
                CustomDialogue responseEnd = null;
                Action<string> addLine = line =>
                {
                    var next = new CustomDialogue("Revette", line);
                    if (response == null)
                        response = next;
                    else
                        responseEnd.NextDialogue = next;
                    responseEnd = next;
                };
                switch (characterName)
                {
                    case "metalHead":
                    case "red":
                        addLine("Oh hey! You're the cyberhead that the DJ told me about!");
                        break;
                    case "dj":
                        addLine("There you are! Why didn't you answer my calls!");
                        break;
                    case "blockGuy":
                        addLine("Oh, hey Tryce. I kinda messed up big time.");
                        addLine("Could I crash here for a bit and do some repairs?");
                        addLine("Not like crash literally - I mean...");
                        addLine("...I guess I do mean literally.");
                        break;
                    case "spaceGirl":
                        addLine("Sorry to crash into your space...");
                        break;
                    case "girl1":
                        addLine("Did you help that cyberhead guy get his memories back?");
                        addLine("How'd that go?");
                        break;
                    case "legend":
                        addLine("Whoa, you're that famous Felix guy!");
                        addLine("Congrats on getting your fleshy human body back!");
                        break;
                    case "angle":
                        addLine("Sup sister! How'd the races go in Versum Hill?");
                        break;
                    case "wideKid":
                        addLine("Did you get your skateboard back out of the water?");
                        break;
                    case "ringDude":
                        addLine("Oh hey Coil! How's Mataan?");
                        addLine("Find any new spots?");
                        break;
                    case "pufferGirl":
                        addLine("Holy fricks, aren't you Rise?");
                        addLine("I follow you on Reptigram!");
                        break;
                    case "bunGirl":
                        addLine("I don't have time to dance with you right now, sorry.");
                        addLine("Oh wait!");
                        break;
                    case "frank":
                        addLine("What are you looking at?");
                        addLine("Don't you have some basketball to play somewhere?");
                        // addLine("Annnnyyyywaaayyyy...");
                        break;
                    case "medusa":
                        addLine("You know, you could've told me this was going to happen if you knew...");
                        // addLine("Annnnyyyywaaayyyy...");
                        break;
                    case "eightball":
                        addLine("Oh hey, another cyberbody!");
                        break;
                    case "boarder":
                        addLine("Dude, your mask is cringe. And you're a traitor.");
                        break;
                    case "futureGirl":
                        addLine("Do you know where the DJ is?");
                        addLine("He's not answering any of my calls.");
                        break;
                    case "prince":
                        addLine("Find any new body parts, fleshie?");
                        break;
                    case "jetpackBossPlayer":
                        addLine("Please don't arrest me!!");
                        addLine("Please-please-please-please-please-please-please!!");
                        addLine("Oh? You won't?");
                        break;
                    case "oldHeadPlayer":
                        addLine("Don't tell me I can't park here, old man! I already know!");
                        break;
                    case "skate":
                        addLine("Hey, can you step back a little? You're kinda in my personal bubble.");
                        break;
                    case "robot":
                        addLine("Oh! It's you Base! H-H-Hii....!");
                        addLine("I uh... Erm...");
                        addLine("(Revette pull yourself together, eek!)");
                        break;
                    default:
                        var modelName = GetCrewBoomCharacterName(character);
                        if (!string.IsNullOrWhiteSpace(modelName) && !string.IsNullOrWhiteSpace(playerName))
                        {
                            if (string.Equals(playerName, "Big Slopper", StringComparison.Ordinal))
                                addLine("Big Slopper? Haven't heard that name in a looooong time.");
                            else
                            {
                                var halfwayName = modelName.Substring(0, Math.Max(1, (modelName.Length + 1) / 2));
                                addLine("Hey, aren't you " + halfwayName + "-er... " + playerName + "?");
                            }
                        }
                        break;
                }
                // var recognized = new CustomDialogue("Revette", "You're the one the DJ told me to call!");
                var closing = new CustomDialogue("Revette", "Anyway, I'm glad you're here, I could use some help.");
                var race = new CustomDialogue("Revette", "I was gonna win that <color=\"yellow\">Revline race</color> before I got hit by a missile and flew off the track.");
                var huh = new CustomDialogue("Revette", "Huh?");
                huh.OnDialogueBegin = () => PlayRevetteVoice("rva-huh");
                var question = new CustomDialogue("Revette", "You don't know what <color=\"yellow\">Revline</color> is?");
                var league = new CustomDialogue("Revette", "It's only the SICKEST underground racing league, ever!");
                var phone = new CustomDialogue("Revette", "Gimmie your phone, I'll connect you.");
                closing.NextDialogue = race;
                race.NextDialogue = huh;
                huh.NextDialogue = question;
                question.NextDialogue = league;
                league.NextDialogue = phone;
                phone.EndSequenceOnFinish = true;
                phone.OnDialogueBegin = () => finalLineStarted = true;
                phone.OnDialogueEnd = CompleteIntroduction;
                if (response != null)
                {
                    repairs.NextDialogue = response;
                    responseEnd.NextDialogue = closing;
                }
                else
                    repairs.NextDialogue = closing;
            }
            StartDialogue(dialogue);
        }

        private void PlayRevetteVoice(string clipName)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip != null && dialogueVoice != null)
                dialogueVoice.PlayOneShot(clip, 1.75f);
        }

        private void CompleteIntroduction()
        {
            if (introductionCompleted)
                return;
            if (!RevetteManager.ForceFirstEncounter && PlayerData.Instance == null)
                return;
            introductionCompleted = true;
            RevetteManager.AdvanceFirstEncounter();
        }

        public override void Stop()
        {
            base.Stop();
            RevetteManager.ReleaseKart();
            if (player != null && player.cam != null)
                player.cam.ResetCameraPositionRotation();
            RevetteHeadLook.LookDown = false;
            if (!finalLineStarted)
                return;
            CompleteIntroduction();
            if (introductionCompleted)
                sendIntroduction?.Invoke();
        }

        private static string GetCrewBoomCharacterName(Characters character)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var database = assembly.GetType("CrewBoomAPI.CrewBoomAPIDatabase", false);
                if (database == null)
                    continue;
                var guidsField = database.GetField("_userCharacters", BindingFlags.Static | BindingFlags.NonPublic);
                var characters = guidsField?.GetValue(null) as System.Collections.IDictionary;
                if (characters == null || !characters.Contains((int)character))
                    return null;
                var info = database.GetProperty("PlayerCharacterInfo", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                var name = info?.GetType().GetField("Name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(info) as string;
                return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            }
            return null;
        }
    }

}

namespace Revline.Revette
{
    public sealed class RevetteHeadLook : MonoBehaviour
    {
        private Transform head;
        private Transform npc;
        private Player player;
        private float blend;
        private RevlineNpc idleNpc;
        private bool canLookDown;

        internal float HeightOffset;
        internal bool WaitForNotice;
        internal bool NoticedPlayer;
        internal RuntimeAnimatorController ReactionController { get; private set; }

        public static bool LookDown;
        internal static GameObject Speaker;

        internal static bool IsLookingDown(GameObject npc) => LookDown && Speaker == npc;

        public void Initialize(Transform headTransform, Transform npcTransform, bool allowLookDown)
        {
            head = headTransform;
            npc = npcTransform;
            canLookDown = allowLookDown;
            ReactionController = allowLookDown ? RevetteHeadAnimation.Get() : null;
        }

        private void LateUpdate()
        {
            // this is a stupid way of doing this
            if (head == null || npc == null)
                return;
            if (player == null && WorldHandler.instance != null)
                player = WorldHandler.instance.GetCurrentPlayer();
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var seatVisual = car != null && car.DriverSeat != null ? car.DriverSeat.SeatVisual : null;
            var target = seatVisual != null && seatVisual.head != null ? seatVisual.head : player != null && player.characterVisual != null ? player.characterVisual.head : null;
            var close = (!WaitForNotice || NoticedPlayer) && target != null && (target.position - npc.position).sqrMagnitude < 16f &&
                Vector3.Dot(npc.forward, target.position - npc.position) > 0f;
            blend = Mathf.MoveTowards(blend, close ? 1f : 0f, Time.deltaTime * 4f);
            UpdateAnimator();
            if (blend <= 0f || target == null)
                return;
            var toTarget = target.position + Vector3.up * HeightOffset - head.position;
            var flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f)
                return;
            var yaw = Mathf.Clamp(Vector3.SignedAngle(npc.forward, flat, Vector3.up), -65f, 65f);
            var pitch = Mathf.Clamp(Mathf.Atan2(toTarget.y, flat.magnitude) * Mathf.Rad2Deg, -35f, 35f);
            var offset = Quaternion.AngleAxis(yaw * blend, Vector3.up) *
                Quaternion.AngleAxis(-pitch * blend, npc.right);
            head.rotation = offset * head.rotation;
        }

        private void UpdateAnimator()
        {
            if (ReactionController == null)
                return;
            if (idleNpc == null)
                idleNpc = GetComponent<RevlineNpc>();
            if (idleNpc != null)
                idleNpc.SetHeadDown(IsLookingDown(gameObject) && canLookDown);
        }
    }

    public sealed class KartDriverHeadLook : MonoBehaviour
    {
        private const float MaxSpeed = 2f;
        private const float Range = 6f;
        private Transform target;
        private float blend;

        private void LateUpdate()
        {
            RevetteManager.CheckKart();
            if (RevlineHugPose.PlayerHugActive)
                return;
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var visual = car != null && car.DriverSeat != null ? car.DriverSeat.SeatVisual : null;
            var head = visual != null ? visual.head : null;
            if (head == null)
            {
                target = null;
                blend = 0f;
                return;
            }
            var body = car.transform;
            var slow = car.Rigidbody == null || car.Rigidbody.velocity.sqrMagnitude < MaxSpeed * MaxSpeed;
            var nearest = slow ? RevetteManager.NearestNpcHead(head.position, body.forward, Range) : null;
            if (nearest != null)
                target = nearest;
            blend = Mathf.MoveTowards(blend, nearest != null ? 1f : 0f, Time.deltaTime * 4f);
            if (blend <= 0f || target == null)
                return;
            var toTarget = target.position - head.position;
            var flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f)
                return;
            var yaw = Mathf.Clamp(Vector3.SignedAngle(Vector3.ProjectOnPlane(body.forward, Vector3.up), flat, Vector3.up), -65f, 65f);
            var pitch = Mathf.Clamp(Mathf.Atan2(toTarget.y, flat.magnitude) * Mathf.Rad2Deg, -35f, 35f);
            var offset = Quaternion.AngleAxis(yaw * blend, Vector3.up) *
                Quaternion.AngleAxis(-pitch * blend, body.right);
            head.rotation = offset * head.rotation;
        }
    }

    internal static class RevetteHeadAnimation
    {
        internal const string IdleClipName = "RevetteIdle";
        private const string BundleName = "revetteanim";
        private static RuntimeAnimatorController controller;
        private static bool loaded;

        internal static RuntimeAnimatorController Get()
        {
            if (loaded)
                return controller;
            loaded = true;
            var path = ResolvePath();
            if (path == null)
            {
                Debug.LogWarning("[Revline] Revette head animation bundle '" + BundleName + "' was not found in assets/anim.");
                return null;
            }
            try
            {
                var bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null)
                {
                    Debug.LogWarning("[Revline] Revette head animation bundle could not be loaded: " + path);
                    return null;
                }
                var controllers = bundle.LoadAllAssets<RuntimeAnimatorController>();
                if (controllers.Length == 0)
                    Debug.LogWarning("[Revline] Revette head animation bundle has no animator controller.");
                else
                    controller = controllers[0];
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Revline] Revette head animation failed to load: " + exception.Message);
                controller = null;
            }
            return controller;
        }

        private static string ResolvePath()
        {
            var directories = new[]
            {
                Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty, "assets", "anim"),
                Path.Combine(BepInEx.Paths.PluginPath ?? string.Empty, "assets", "anim")
            };
            foreach (var directory in directories)
            {
                if (!Directory.Exists(directory))
                    continue;
                var matches = Directory.GetFiles(directory, BundleName, SearchOption.AllDirectories);
                if (matches.Length > 0)
                    return matches[0];
            }
            return null;
        }
    }

    public sealed class RevetteBlink : MonoBehaviour
    {
        private const float BlinkDuration = 0.1f;
        private CharacterVisual visual;
        private float timer;
        private bool closed;
        private bool canLookDown;

        public void Initialize(CharacterVisual characterVisual, bool allowLookDown)
        {
            visual = characterVisual;
            canLookDown = allowLookDown;
            timer = UnityEngine.Random.Range(2f, 4f);
        }

        private void Update()
        {
            if (visual == null || !visual.canBlink || visual.mainRenderer == null || visual.mainRenderer.sharedMesh == null || visual.mainRenderer.sharedMesh.blendShapeCount <= 0)
                return;
            if (Core.Instance != null && Core.Instance.IsCorePaused)
                return;
            if (RevetteHeadLook.IsLookingDown(gameObject) && canLookDown)
            {
                if (!closed)
                {
                    closed = true;
                    visual.mainRenderer.SetBlendShapeWeight(0, 100f);
                }
                timer = BlinkDuration;
                return;
            }
            timer -= Time.deltaTime;
            if (timer > 0f)
                return;
            closed = !closed;
            visual.mainRenderer.SetBlendShapeWeight(0, closed ? 100f : 0f);
            timer = closed ? BlinkDuration : UnityEngine.Random.Range(2f, 4f);
        }
    }
}
