using System;
using System.Collections;
using CommonAPI;
using HarmonyLib;
using Reptile;
using Revline.Common;
using Revline.Travel.Patches;
using Revline.UnlockedToolbox;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Revline.Revette
{
    public sealed partial class RevetteManager
    {
        private const int FactoryRep = 300;
        private const string RevetteCouchMet = "revette.couch.met";
        private const string RevetteVellaMet = "revette.vella.met";
        private const string RevetteBrain = "revette.brain";
        private const string CelineMet = "celine.met";
        private const string CelineQuestDone = "celine.quest.done";
        private const string CelineSister = "celine.sister";
        private const string DjVellaMet = "dj.vella.met";
        private const string DjHideoutMet = "dj.hideout.met";
        private const string FactoryOpen = "oldhead.factory.open";
        private const string RevettePartsSeen = "revette.parts.seen";
        private const string CelineAloneSeen = "celine.alone.seen";
        private const string CelineDjSeen = "celine.dj.seen";
        private const string DjDefaultSeen = "dj.default.seen";
        private const string RevetteTimeTrialsText = "revette.timetrials.text";
        private const string CelineTimeTrialsText = "celine.timetrials.text";

        private static readonly Vector3 CrashSitePosition = new Vector3(-5.5315f, 16.2456f, 63.60f);
        private static readonly Quaternion CrashSiteRotation = Quaternion.Euler(0f, 221.7736f, 0f);
        // private static readonly Vector3 CouchPosition = new Vector3(-45.5435f, 2.0159f, -4.1688f);
        // private static readonly Quaternion CouchRotation = Quaternion.Euler(0f, 91.1829f, 0f);
        // private static readonly Vector3 CouchSnapPosition = new Vector3(-44.3811f, 1.5617f, -3.0744f);
        // private static readonly Quaternion CouchSnapRotation = Quaternion.Euler(0f, 223.8004f, 0f);
        private static readonly Vector3 RevetteChillinInHideoutPosition = new Vector3(-11.7605f, 11.0615f, 0.5387f);
        private static readonly Quaternion RevetteChillinInHideoutRotation = Quaternion.Euler(0f, 48.5343f, 0f);

        private static readonly string[][] CelineQuest =
        {
            new[] { "...Can you not take a hint?", "Leave me alone, okay?" },
            new[] { "Don't you have somewhere else to be?", "Go race with <color=\"yellow\">Revette</color> or something.", "What do you want from me...?" },
            new[] { "Did I say something wrong earlier?", "No...?", "Then what do you want from me?" },
            new[] { "Hey...?", "You uh... just want to talk, huh?", "...I didn't think anyone would bother.", "I'm gonna head to my place.", "You can stop by, I guess." }
        };

        private static readonly string[][] DjCelineQuest =
        {
            new[] { "You know, making up stuff like that isn't funny.", "You've got a weird sense of humor, DJ.", "...It's not a joke?", "What do you mean?", "Stop lying!" },
            new[] { "...Maybe I've got one too and I don't know it yet.", "We're still twins, right?", "...Huh?", "DJ!?", "STOP STALKING ME!" },
            new[] { "GO AWAY, LIAR!!" },
            new[] { "Why are you following me!?", "Just leave me alone!", "...", "I don't... I don't understand.", "Why wouldn't she tell me...", "I just want to go home..." }
        };

        private static readonly string[][] RevetteCelineQuest =
        {
            new[] { "Oh... Hey, Revs.", "Sorry, I'm kinda busy right now.", "Maybe we can hang out later, okay?" },
            new[] { "...Would she even tell me if I asked?", "Maybe she doesn't even know...", "...Huh?", "Revs!?", "How long have you been standing there!?" },
            new[] { "Revs, please...", "I just need some time to myself, okay?", "Please just leave me alone..." },
            new[] { "Ack! Are you following me?!", "I just wanna be alone, okay?", "Please don't follow me home." }
        };

        private static readonly string[] CelineQuestVoices = { "cva-damaged", "cva-annoyeddude", "cva-hurt", "cva-dialog1" };
        private static readonly string[][] DjCelineQuestVoices =
        {
            new[] { "cva-damaged" },
            new[] { null, null, "cva-boop" },
            new[] { "cva-annoyeddude" },
            new[] { "cva-hurt" }
        };
        private static readonly string[][] RevetteCelineQuestVoices =
        {
            new[] { "cva-dialog1" },
            new[] { null, null, "cva-boop" },
            new[] { "cva-sadboop" },
            new[] { "cva-damaged" }
        };

        private RevlineNpc celineNpc;
        private RevlineNPCSpot celineSpot;
        private static readonly System.Collections.Generic.List<MinimapNpcMarkerInfo> NpcMinimapMarkers = new System.Collections.Generic.List<MinimapNpcMarkerInfo>();
        private GameObject celineHintShot;
        private int revetteHugCount;
        private const string HugPose = "FauxLadderLookProppelerIdle";
        private const string RepeatHugPose = "SolaceBetweenBuildingsIdle";
        private static readonly Vector3 HugOffset = new Vector3(0.0670f, 0f, 0.3958f);
        private static readonly Vector3 HugRotation = new Vector3(0f, 184.4954f, 0f);

        internal static RevlineHugPose BeginHug(Player player, bool repeatHug)
        {
            if (instance == null || player == null || !PlayingAsRevette || instance.celineNpc == null)
                return null;
            var clip = FindIdleClip(HugPose);
            if (clip == null)
            {
                instance.logger.LogWarning("Revline hug: " + HugPose + " clip is not loaded.");
                return null;
            }
            var car = InKart ? CarController.Instance.CurrentCar : null;
            var visual = car != null && car.DriverSeat != null ? car.DriverSeat.SeatVisual : player.characterVisual;
            if (visual == null || !visual.gameObject.activeInHierarchy)
                return null;
            var npcClip = repeatHug ? FindIdleClip(RepeatHugPose) : clip;
            if (npcClip == null)
            {
                instance.logger.LogWarning("Revline hug: " + RepeatHugPose + " clip is not loaded.");
                npcClip = clip;
            }
            var hug = RevlineHugPose.Create(instance.celineNpc, visual, clip, npcClip, !repeatHug, HugOffset, HugRotation);
            if (hug != null && instance.revetteHugCount < 3)
                instance.revetteHugCount++;
            if (hug != null)
                RevlineChallenges.Complete(RevlineChallenges.SisterlyLove);
            return hug;
        }
        private RevlineNpc vellaDj;
        private readonly System.Collections.Generic.Dictionary<RevlineNPCSpotId, RevlineNPCSpot> spots = new System.Collections.Generic.Dictionary<RevlineNPCSpotId, RevlineNPCSpot>();

        private const string CelineAsPlayerEarly = "celine.player.early";
        private const string CelineAsPlayerLate = "celine.player.late";
        private const string RevetteAsPlayerEarly = "revette.player.early";
        private const string RevetteAsPlayerLate = "revette.player.late";
        private const string DjRevetteIntro = "dj.revette.intro";
        private const string DjRevetteConcern = "dj.revette.concern";
        private const string DjCelineFinal = "dj.celine.final";
        private const string DjCelineTold = "dj.celine.told";

        private static bool PlayingAs(Characters character)
        {
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            return character != Characters.NONE && player != null && player.character == character;
        }

        private static bool PlayingAsCeline => PlayingAs(RevetteCharacter.GetCeline());
        private static bool PlayingAsRevette => RevetteCharacter.Get() != Characters.dj && PlayingAs(RevetteCharacter.Get());
        private static bool SistersMadeUp => HasFlag(CelineSister) && (HasFlag(CelineAsPlayerLate) || HasFlag(RevetteAsPlayerLate));

        private static bool DjAvailable => HasFlag(CelineQuestDone) || HasFlag(CelineSister) || HasFlag(DjVellaMet) || (PlayingAsCeline && (HasFlag(RevetteVellaMet) || HasFlag(CelineMet)));

        private static bool HasFlag(string id) => PlayerData.Instance != null && PlayerData.Instance.HasStoryFlag(id);

        private static void SetFlag(string id)
        {
            var data = PlayerData.Instance;
            if (data == null)
                return;
            data.SetStoryFlag(id);
            data.SaveIfDirty();
        }

        private static void QueueStoryText(string id)
        {
            SetFlag(id);
            queueStoryMessage?.Invoke();
        }

        private void Spawn()
        {
            var stage = Utility.GetCurrentStage();
            if (stage == Stage.hideout)
                SpawnHideout();
            else if (stage == RevlineTaxiPatch.GetPitStopStage())
                SpawnVellaCity();
        }

        private void SpawnHideout()
        {
            if (!PitStopUnlocked)
            {
                SpawnCrashSite();
                return;
            }
            // var couchCamera = new GameObject("Revette Couch Camera Pose").transform;
            // couchCamera.SetPositionAndRotation(CouchCameraPosition(), CouchCameraRotation());
            // var revette = CreateNpc("Revette NPC", RevetteCharacter.Get(), CouchPosition, CouchRotation, null, couchCamera, true,
            //     (camera, voice, currentPlayer) => CreateCouchConversation(camera));
            // UnityEngine.Object.Destroy(couchCamera.gameObject);
            var revetteChillinInHideoutCamera = new GameObject("Revette Chillin In Hideout Camera Pose").transform;
            revetteChillinInHideoutCamera.SetPositionAndRotation(RevetteChillinInHideoutCameraPosition(), RevetteChillinInHideoutCameraRotation());
            var revette = CreateNpc("Revette NPC", RevetteCharacter.Get(), RevetteChillinInHideoutPosition, RevetteChillinInHideoutRotation, null, revetteChillinInHideoutCamera, true,
                (camera, voice, currentPlayer) => CreateCouchConversation(camera, voice));
            UnityEngine.Object.Destroy(revetteChillinInHideoutCamera.gameObject);
            GameObject revetteShot = null;
            if (revette != null)
            {
                // PlayStoryIdle(revette, "onCouchIdle");
                PlayStoryIdle(revette, "sitSadFloor");
                var headLook = revette.GetComponent<RevetteHeadLook>();
                if (headLook != null)
                    headLook.HeightOffset = 0.25f;
                // revette.transform.Find("PlayerSnapPosition").SetPositionAndRotation(CouchSnapPosition, CouchSnapRotation);
            }
            if (HasFlag(DjHideoutMet) && HasFlag(CelineQuestDone))
                return;
            var dj = CreateNpc("DJ Cyber NPC", Characters.dj, CrashSitePosition, CrashSiteRotation, null, null, false,
                (camera, voice, currentPlayer) => new RevlineNpcConversation(camera, "DJ Cyber", PlayingAsRevette ? new[]
                {
                    "Quite a mess you've made down here.",
                    "There's something I've been meaning to talk to you about, though.",
                    "...",
                    "Not interested?",
                    "Shame."
                } : PlayingAsCeline ? new[]
                {
                    "Your sister knows how to make an entrance.",
                    "She reminds me of someone I used to know.",
                    "Been meaning to rack her brain about it.",
                    "You know how she is, though.",
                    "Always looking forward and never looking back."
                } : new[]
                {
                    "That girl sure knows how to leave a mess behind.",
                    "She reminds me of a girl I used to know.",
                    "Back when boost packs just started production.",
                    "There's something I've been meaning to talk to her about.",
                    "But she's got her mind on other things these days."
                }, () => SetFlag(DjHideoutMet), lineCamera: revette != null && revette.gameObject.activeSelf ? revetteShot : null, lineCameraIndex: 1,
                voiceSource: voice, lineVoices: new[] { "dj-hm" }));
            if (dj != null)
            {
                dj.transform.Find("CharacterAnchor").localRotation = Quaternion.Euler(0f, 180f, 0f);
                if (revette != null)
                    revetteShot = CreateShotCamera(dj.transform);
            }
            SpawnCrashedKart();
        }

        // private static Vector3 CouchCameraTarget() => (CouchPosition + CouchSnapPosition) * 0.5f + Vector3.up * 1f;
        //
        // private static Vector3 CouchCameraPosition()
        // {
        //     var offset = CouchRotation * Vector3.forward * 2.25f + CouchRotation * Vector3.right * 1.4f;
        //     var axis = Vector3.ProjectOnPlane(CouchSnapPosition - CouchPosition, Vector3.up).normalized;
        //     return CouchCameraTarget() + 2f * Vector3.Dot(offset, axis) * axis - offset + Vector3.up * 0.1f;
        // }
        //
        // private static Quaternion CouchCameraRotation() => Quaternion.LookRotation(CouchCameraTarget() - CouchCameraPosition(), Vector3.up);

        private static Vector3 RevetteChillinInHideoutSnapPosition() => RevetteChillinInHideoutPosition + RevetteChillinInHideoutRotation * new Vector3(0.35f, 0f, 1.45f);

        private static Vector3 RevetteChillinInHideoutCameraTarget() => (RevetteChillinInHideoutPosition + RevetteChillinInHideoutSnapPosition()) * 0.5f + Vector3.up * 1.35f;

        private static Vector3 RevetteChillinInHideoutCameraPosition() => RevetteChillinInHideoutCameraTarget() + RevetteChillinInHideoutRotation * Vector3.forward * 2.25f + RevetteChillinInHideoutRotation * Vector3.right * -1.4f + Vector3.up * 0.45f;

        private static Quaternion RevetteChillinInHideoutCameraRotation() => Quaternion.LookRotation(RevetteChillinInHideoutCameraTarget() - RevetteChillinInHideoutCameraPosition(), Vector3.up);

        private static GameObject CreateShotCamera(Transform parent)
        {
            var shot = new GameObject("Revette Shot Camera");
            shot.SetActive(false);
            shot.transform.SetParent(parent, false);
            shot.AddComponent<Camera>();
            shot.AddComponent<AudioListener>();
            shot.AddComponent<CameraRegisterer>();
            shot.transform.SetPositionAndRotation(RevetteChillinInHideoutCameraPosition(), RevetteChillinInHideoutCameraRotation() * Quaternion.Euler(8f, 0f, 0f));
            return shot;
        }

        private static CustomSequence CreateCouchConversation(GameObject camera, AudioSource voice)
        {
            var first = !HasFlag(RevetteCouchMet) && !HasFlag(RevetteVellaMet) && !HasFlag(CelineMet) && !HasFlag(CelineSister);
            var lines = first
                ? new[] { "Hey hey!", "<color=\"yellow\">Tryce</color> let me crash here for a bit.", "He's gonna help me fix up my kart later." }
                : new[] { "Oh hey! How're the races going?" };
            if (first && PlayingAs(Characters.dj))
                lines[0] = "Whatcha been up to DJ? Did you not get my calls?";
            if (first && PlayingAsCeline)
                lines = new[]
                {
                    "Cici!!",
                    "Tryce said I could crash here for a bit!",
                    "He's gonna help me fix up my kart later.",
                    "Tryce also loaned me some parts!",
                    "I saved a fresh set of brake pads for ya!"
                };
            return new RevlineNpcConversation(camera, "Revette", lines, () => SetFlag(RevetteCouchMet),
                first && PlayingAsCeline ? "Wanna head back to <color=\"yellow\">Vella</color>, together?" : "Wanna head back to <color=\"yellow\">Vella City</color>?", "Sweet, let's go!", "Aww c'mon...", TravelToPitStop,
                voiceSource: voice, voiceClip: first ? "rva-supdude" : "rva-dialog2");
        }

        private static readonly System.Collections.Generic.Dictionary<string, AnimationClip> idleClips = new System.Collections.Generic.Dictionary<string, AnimationClip>();

        private static AnimationClip FindIdleClip(string state)
        {
            if (idleClips.TryGetValue(state, out var cached) && cached != null)
                return cached;
            foreach (var clip in Resources.FindObjectsOfTypeAll<AnimationClip>())
            {
                if (string.Equals(clip.name, state, StringComparison.OrdinalIgnoreCase))
                {
                    idleClips[state] = clip;
                    return clip;
                }
            }
            return null;
        }

        private void PlayStoryIdle(RevlineNpc npc, string state)
        {
            var idleClip = FindIdleClip(state);
            if (idleClip != null)
            {
                npc.AddIdleClip(idleClip);
                return;
            }

            logger.LogWarning("Revline NPC: " + state + " clip is not loaded, trying animator state.");
            var animator = npc.GetComponentInChildren<Animator>(true);
            var hash = Animator.StringToHash(state);
            var controller = state == "oldheadCIdle"
                ? GetOldheadAnimatorController(animator)
                : GetStoryAnimatorController();
            if (animator == null || controller == null)
            {
                logger.LogWarning("Revline NPC: no crew NPC animator found for " + state + ".");
                return;
            }
            animator.runtimeAnimatorController = controller;
            if (animator.HasState(0, hash))
            {
                npc.IdleState = hash;
                animator.Play(hash, 0, 0f);
            }
            else
                logger.LogWarning("Revline NPC: " + state + " animation not found.");
        }

        private static RuntimeAnimatorController storyController;
        private static RuntimeAnimatorController oldheadController;
        private static readonly int OldheadIdleHash = Animator.StringToHash("oldheadCIdle");

        private static RuntimeAnimatorController GetOldheadAnimatorController(Animator animator)
        {
            if (animator != null && animator.HasState(0, OldheadIdleHash))
                return animator.runtimeAnimatorController;
            if (oldheadController != null)
                return oldheadController;
            foreach (var sceneNpc in UnityEngine.Object.FindObjectsOfType<NPC>())
            {
                CacheOldheadController(sceneNpc);
                if (oldheadController != null)
                    break;
            }
            return oldheadController;
        }

        private static void CacheOldheadController(NPC sceneNpc)
        {
            if (oldheadController != null || sceneNpc == null)
                return;
            foreach (var animator in sceneNpc.GetComponentsInChildren<Animator>(true))
            {
                if (animator.runtimeAnimatorController != null && animator.HasState(0, OldheadIdleHash))
                {
                    oldheadController = animator.runtimeAnimatorController;
                    return;
                }
            }
        }

        [HarmonyPatch(typeof(CharacterVisual), "GetCharacterBounceAnim")]
        private static class OldheadBouncePatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Characters c, ref int __result)
            {
                if (c == Characters.NONE || c != RevetteCharacter.GetOldhead())
                    return;
                var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
                var animator = player != null && player.characterVisual != null
                    ? player.characterVisual.GetComponentInChildren<Animator>(true) : null;
                if (animator != null && animator.HasState(0, OldheadIdleHash))
                    __result = OldheadIdleHash;
            }
        }

        private static RuntimeAnimatorController GetStoryAnimatorController()
        {
            if (storyController != null)
                return storyController;
            foreach (var sceneNpc in UnityEngine.Object.FindObjectsOfType<NPC>())
            {
                CacheStoryController(sceneNpc);
                if (storyController != null)
                    break;
            }
            return storyController;
        }

        private static void CacheStoryController(NPC sceneNpc)
        {
            if (storyController != null || sceneNpc == null || sceneNpc.crew == Crew.NONE || sceneNpc.character == Characters.boarder || sceneNpc.animators == null)
                return;
            var root = sceneNpc.transform.childCount > 0 ? sceneNpc.transform.GetChild(0) : null;
            var animator = root != null && root.childCount > 1 ? root.GetChild(1).GetComponent<Animator>() : null;
            if (animator != null && animator.runtimeAnimatorController != null)
                storyController = animator.runtimeAnimatorController;
        }

        [HarmonyPatch(typeof(NPC), "InitSceneObject")]
        private static class StoryControllerPatch
        {
            private static void Postfix(NPC __instance)
            {
                CacheStoryController(__instance);
                CacheOldheadController(__instance);
            }
        }

        private void SpawnVellaCity()
        {
            if (!PitStopUnlocked)
                Core.Instance?.UIManager?.ShowNotification("You're not supposed to be here yet. Go talk to <color=\"yellow\">Revette</color> in <color=\"yellow\">Hideout</color>.");
            CarController.GetNpcMinimapMarkers = CollectNpcMinimapMarkers;
            spots.Clear();
            foreach (var spot in UnityEngine.Object.FindObjectsOfType<RevlineNPCSpot>())
            {
                spots[spot.Spot] = spot;
                if (spot.CutsceneCamera != null)
                    spot.CutsceneCamera.gameObject.SetActive(false);
            }
            vellaRevette = CreateSceneNpc("Revette NPC", RevetteCharacter.Get(), GetSpot(RevlineNPCSpotId.Revette), true, (camera, voice, currentPlayer) => CreateVellaRevetteConversation(camera, voice));
            SpawnCeline();
            SpawnVellaDj();
            SpawnOldHead();
            PrepareVellaIntro();
            if (vellaIntro != null)
                vellaIntro.Play();
        }

        private RevlineNPCSpot GetSpot(RevlineNPCSpotId id)
        {
            return spots.TryGetValue(id, out var spot) && spot != null ? spot : null;
        }

        private RevlineNpc CreateSceneNpc(string name, Characters character, RevlineNPCSpot spot, bool canLookDown, Func<GameObject, AudioSource, Player, CustomSequence> createConversation)
        {
            if (spot == null || spot.NPCPosition == null)
                return null;
            var region = spot.TriggerRegion;
            if (region != null && !region.gameObject.activeInHierarchy)
                region = null;
            return CreateNpc(name, character, spot.NPCPosition.position, spot.NPCPosition.rotation, spot.PlayerSnapPosition, spot.CutsceneCamera, canLookDown, createConversation, triggerRegion: region);
        }

        private static readonly Vector3 DefaultRevetteKartSnapPosition = new Vector3(-74.34549f, -0.0000114f, 33.07181f);
        private static readonly Quaternion DefaultRevetteKartSnapRotation = new Quaternion(0f, -0.8780118f, 0f, 0.4786392f);

        private static Transform GetRevetteKartSnap(RevlineNPCSpot spot)
        {
            if (spot == null)
                return null;
            var kartSnap = spot.transform.Find("kartSnapPosition");
            if (kartSnap == null)
            {
                kartSnap = new GameObject("kartSnapPosition").transform;
                kartSnap.SetParent(spot.transform, false);
                kartSnap.SetPositionAndRotation(DefaultRevetteKartSnapPosition, DefaultRevetteKartSnapRotation);
            }
            return kartSnap;
        }

        private static CustomSequence CreateVellaRevetteConversation(GameObject camera, AudioSource voice)
        {
            var ending = HasFlag(CelineSister) || (PlayingAsCeline && HasFlag(CelineAsPlayerLate));
            var introduction = PlayingAsCeline
                ? !HasFlag(CelineAsPlayerEarly) && !HasFlag(DjVellaMet) && !HasFlag(RevetteBrain)
                : !HasFlag(RevetteVellaMet) && !HasFlag(CelineMet);
            if (!InKart && !ending && !introduction)
                return new RevlineNpcConversation(camera, "Revette", new[] { "What happened to your kart?<br>Did you drive it into the canal?" }, voiceSource: voice, voiceClip: "rva-dialog2");
            if (!PlayingAsCeline && !PlayingAs(Characters.dj) && HasFlag(CelineMet) && !HasFlag(CelineQuestDone) && !HasFlag(CelineSister))
            {
                var hint = instance != null ? instance.CreateCelineHintConversation(camera, voice) : null;
                if (hint != null)
                    return hint;
            }
            if (PlayingAsCeline)
            {
                if (HasFlag(CelineSister) || HasFlag(CelineAsPlayerLate))
                    return new RevlineNpcConversation(camera, "Revette", new[]
                    {
                        "Hey Celine!",
                        "I found another way in <color=\"yellow\">the factory</color>!",
                        "Wanna go get some parts and install some upgrades?",
                        "We could make something super crazy ridiculous this time!",
                        "You in?!"
                    }, voiceSource: voice, voiceClip: "rva-supdude");
                if (HasFlag(DjVellaMet) || HasFlag(RevetteBrain))
                    return new RevlineNpcConversation(camera, "Revette", new[]
                    {
                        "Hey, Celine?",
                        "<color=\"yellow\">The DJ</color> told me something kinda weird about my head.",
                        "Apparently there's a <color=\"yellow\">real brain</color> in here!",
                        "Dunno whose it was, though.",
                        "...",
                        "Huh? You already knew?",
                        "Is that why you've been acting so weird around me?",
                        "I'm <color=\"yellow\">still your sister</color>, y'know!",
                        "That hasn't changed!",
                        "It never will, dummy!"
                    }, () =>
                    {
                        SetFlag(CelineAsPlayerLate);
                        SetFlag(RevetteBrain);
                        SetFlag(CelineSister);
                    }, voiceSource: voice, lineVoices: new[] { "rva-dialog2", null, null, null, null, "rva-huh", null, "rva-laugh" });
                return new RevlineNpcConversation(camera, "Revette", new[]
                {
                    "There you are, Cici!",
                    "Do you wanna play some Foosball or sneak in the factory?",
                    "Huh? What's with the face?",
                    "...",
                    "Did I do something wrong?",
                    "Well... lemme know if you need anything, okay?"
                }, () =>
                {
                    if (!HasFlag(CelineAsPlayerEarly))
                    {
                        SetFlag(CelineAsPlayerEarly);
                        SetFlag(RevetteVellaMet);
                        instance.MoveCeline();
                    }
                }, voiceSource: voice, lineVoices: new[] { "rva-supdude", null, "rva-huh" });
            }
            if (PlayingAs(Characters.dj))
            {
                if (SistersMadeUp)
                    return new RevlineNpcConversation(camera, "Revette", new[]
                    {
                        "Heyo, DJ!",
                        "I'm still thinking about what you said about the brain stuff.",
                        "I guess it wouldn't hurt to know.",
                        "It's not like it's gonna change anything.",
                        "I'll talk to ya about it later, I gonna finish up the kart upgrades with my sister!"
                    }, voiceSource: voice, voiceClip: "rva-supdude");
                if (!HasFlag(DjRevetteIntro) && !HasFlag(RevetteVellaMet) && !HasFlag(CelineMet) && !HasFlag(RevetteBrain) && !HasFlag(CelineSister))
                    return new RevlineNpcConversation(camera, "Revette", new[]
                    {
                        "So whatcha doing in Vella City again?",
                        "Huh? Something important?",
                        "...",
                        "...Huh. I guess I'm more like that Cyberhead you were telling me about than I thought.",
                        "I don't feel different, though.",
                        "I'm still me!",
                        "Anyway, anyway, you know my sister Cici, right?",
                        "She was looking for some spare parts for her kart.",
                        "Could you talk to the Oldhead over by <color=\"yellow\">the factory</color> and tell them to let me in?"
                    }, () =>
                    {
                        SetFlag(DjRevetteIntro);
                        SetFlag(RevetteVellaMet);
                        instance.MoveCeline();
                    }, voiceSource: voice, lineVoices: new[] { "rva-supdude", "rva-huh" });
                if (HasFlag(CelineQuestDone) && !HasFlag(CelineSister))
                    return new RevlineNpcConversation(camera, "Revette", new[]
                    {
                        "Hey, you went to see Cici, right?",
                        "I haven't heard from her in awhile.",
                        "She's not answering my calls either.",
                        "I'm starting to get kinda worried.",
                        "Do you know if she's okay?"
                    }, () =>
                    {
                        SetFlag(DjRevetteConcern);
                        SetFlag(RevetteBrain);
                    }, voiceSource: voice, voiceClip: "rva-dialog2");
            }
            if (!HasFlag(RevetteVellaMet) && !HasFlag(CelineMet) && !HasFlag(CelineSister))
            {
                var intro = new[]
                {
                    "Yo yo yiggity yo!",
                    "Whatcha think of my new digs?",
                    "Vella's got all the stuff you could ever need!",
                    "Ever since they started draining this place I've been finding all sorts of stuff.",
                    "Some of it even works!",
                    "By the way, by the way!"
                };
                var lines = new string[intro.Length + CiciLines.Length];
                intro.CopyTo(lines, 0);
                CiciLines.CopyTo(lines, intro.Length);
                return new RevlineNpcConversation(camera, "Revette", lines, () =>
                {
                    SetFlag(RevetteVellaMet);
                    instance.MoveCeline();
                }, voiceSource: voice, voiceClip: "rva-supdude");
            }
            if (!HasFlag(CelineMet) && !HasFlag(CelineSister))
                return new RevlineNpcConversation(camera, "Revette", PlayingAs(Characters.dj) ? new[] { "Cici was looking for some spare parts for her kart.", "Could you talk to the Oldhead over by <color=\"yellow\">the factory</color> and tell them to let me in?" } : CiciLines, voiceSource: voice, voiceClip: "rva-dialog2");
            var lineParts = new System.Collections.Generic.List<string[]>();
            Action finished = null;
            var brain = HasFlag(CelineQuestDone) && (HasFlag(DjVellaMet) || HasFlag(RevetteBrain) || HasFlag(CelineSister));
            var parts = brain
                ? !HasFlag(RevetteBrain) && !HasFlag(RevettePartsSeen)
                : !HasFlag(CelineSister);
            if (parts && !SistersMadeUp)
            {
                lineParts.Add(RevettePartsLines);
                finished += () => SetFlag(RevettePartsSeen);
            }
            if (SistersMadeUp)
            {
                var name = GetCleanedPlayerName();
                lineParts.Add(new[]
                {
                    string.IsNullOrWhiteSpace(name) ? "Hey!" : "Hey " + name + "!",
                    "I've been making some more adjustments to my kart.",
                    "Every time I fix something, I find something else I wanna upgrade.",
                    "Dunno how many of the original parts are even left at this point.",
                    "It's still my kart, though!"
                });
            }
            else if (brain && !HasFlag(RevetteBrain))
            {
                lineParts.Add(RevetteBrainLines);
                lineParts.Add(RevetteBrainBridgeLines);
                finished += () => SetFlag(RevetteBrain);
            }
            if (lineParts.Count == 0)
                lineParts.Add(HasFlag(RevetteBrain) ? RevetteBrainRepeatLines : new[] { "Do you know if she's okay?" });
            if (lineParts.Contains(RevetteBrainBridgeLines) || lineParts.Contains(RevetteBrainRepeatLines))
                finished += () => QueueStoryText(RevetteTimeTrialsText);
            var voices = new string[CountLines(lineParts)];
            var voiceOffset = 0;
            foreach (var part in lineParts)
            {
                voices[voiceOffset] = SistersMadeUp ? "rva-supdude" : "rva-dialog2";
                if (part == RevetteBrainLines && voiceOffset > 0)
                    voices[voiceOffset] = "rva-huh";
                voiceOffset += part.Length;
            }
            return new RevlineNpcConversation(camera, "Revette", JoinLines(lineParts), finished, voiceSource: voice, lineVoices: voices);
        }

        private static System.Collections.Generic.List<MinimapNpcMarkerInfo> CollectNpcMinimapMarkers()
        {
            NpcMinimapMarkers.Clear();
            if (instance == null)
                return NpcMinimapMarkers;
            AddNpcMinimapMarker(instance.vellaRevette, RevetteCharacter.Get(), false);
            AddNpcMinimapMarker(instance.vellaDj, Characters.dj, !HasFlag(DjVellaMet));
            AddNpcMinimapMarker(instance.celineNpc, RevetteCharacter.GetCeline(), !HasFlag(CelineQuestDone));
            return NpcMinimapMarkers;
        }

        private static void AddNpcMinimapMarker(RevlineNpc npc, Characters character, bool silhouette)
        {
            if (npc == null || !npc.gameObject.activeInHierarchy)
                return;
            NpcMinimapMarkers.Add(new MinimapNpcMarkerInfo { WorldPosition = npc.transform.position, Character = character, Silhouette = silhouette });
        }

        private CustomSequence CreateCelineHintConversation(GameObject camera, AudioSource voice)
        {
            var spot = celineNpc != null ? celineSpot : null;
            var location = spot != null ? GetCelineHintLocation(spot.Spot) : null;
            if (location == null)
                return null;
            return new RevlineNpcConversation(camera, "Revette", new[]
            {
                "Oh, you're looking for <color=\"yellow\">my sister</color>?",
                "Last I saw her, she was " + location + "...",
                "I dunno if she wants to talk to anyone, though."
            }, lineCamera: GetCelineHintShot(spot), lineCameraIndex: 1, voiceSource: voice, voiceClip: "rva-dialog2");
        }

        private static string GetCelineHintLocation(RevlineNPCSpotId spot)
        {
            switch (spot)
            {
                case RevlineNPCSpotId.CelineQuest1:
                    return "over by some blockades in the underpass";
                case RevlineNPCSpotId.CelineQuest2:
                    return "climbing onto the shipping containers near the factory";
                case RevlineNPCSpotId.CelineQuest3:
                    return "by where the water flows out into the ocean from the canals";
                case RevlineNPCSpotId.CelineQuest4:
                    return "perched on top of an awning";
                case RevlineNPCSpotId.CelineQuest5:
                    return "sitting over by the dumpsters next to the apartments";
                default:
                    return null;
            }
        }

        private GameObject GetCelineHintShot(RevlineNPCSpot spot)
        {
            var sceneCamera = spot.CutsceneCamera;
            if (sceneCamera == null || vellaRevette == null)
                return null;
            if (celineHintShot == null)
            {
                celineHintShot = new GameObject("Celine Hint Shot Camera");
                celineHintShot.SetActive(false);
                celineHintShot.transform.SetParent(vellaRevette.transform, false);
                celineHintShot.AddComponent<Camera>();
                celineHintShot.AddComponent<AudioListener>();
                celineHintShot.AddComponent<CameraRegisterer>();
            }
            celineHintShot.transform.SetPositionAndRotation(sceneCamera.position, sceneCamera.rotation);
            var source = sceneCamera.GetComponent<Camera>();
            if (source != null)
                celineHintShot.GetComponent<Camera>().fieldOfView = source.fieldOfView;
            return celineHintShot;
        }

        private static readonly string[] RevettePartsLines =
        {
            "I've been saving some parts for <color=\"yellow\">Cici</color>.",
            "Found 'em before those <color=\"yellow\">oldheads</color> blocked off the <color=\"yellow\">old factory</color>.",
            "I still need to talk to the DJ about that.",
            "He always says I have a one-track mind.",
            "That's not true though, I've got LOTS of tracks on my mind!"
        };

        private static readonly string[] RevetteBrainLines =
        {
            "Wanna race? Huh?",
            "Oh, you talked to the DJ about that?",
            "Yeah, apparently there's <color=\"yellow\">a brain</color> in here!",
            "A real one, too.",
            "Couldn't tell you whose it was.",
            "It's mine now, though!"
        };

        private static readonly string[] RevetteBrainRepeatLines =
        {
            "Hey, have you seen <color=\"yellow\">Cici</color> lately?",
            "I'm getting kinda worried about her.",
            "I hope she's doing okay.",
            "I need to go talk to her, I think.",
            "I dunno if she wants any company, though."
        };

        private static readonly string[] RevetteBrainBridgeLines = CreateRevetteBrainBridgeLines();

        private static string[] CreateRevetteBrainBridgeLines()
        {
            var lines = (string[])RevetteBrainRepeatLines.Clone();
            lines[0] = "Oh hey, have you seen <color=\"yellow\">Cici</color> lately?";
            return lines;
        }

        private static readonly string[] CiciLines =
        {
            "Have you met my sister <color=\"yellow\">Cici</color> yet?",
            "Er... <color=\"yellow\">Celine</color>, she hates it when I call her that.",
            "She's got her own hideout down in the sewers.",
            "She's a real mean racer when she wants to be.",
            "To be honest, she's real mean in general. I dunno what's up with her lately. I haven't seen her in awhile.",
            "We used to build all sorts of crazy stuff together!",
            "Dunno what she's been working on lately, though."
        };

        private void SpawnCeline()
        {
            if (PlayingAsCeline || (!HasFlag(RevetteVellaMet) && !HasFlag(CelineMet) && !HasFlag(CelineSister) && !PlayingAsRevette))
                return;
            var character = RevetteCharacter.GetCeline();
            if (character == Characters.NONE)
                return;
            RevlineNPCSpot spot;
            if (!HasFlag(CelineMet) && !HasFlag(CelineQuestDone) && !HasFlag(CelineSister))
                spot = GetQuestSpot(1);
            else if (!HasFlag(CelineQuestDone))
                spot = GetQuestSpot(PickQuestSpot());
            else
                spot = GetSpot(RevlineNPCSpotId.Celine);
            var quest = !HasFlag(CelineQuestDone);
            celineSpot = spot;
            celineNpc = CreateSceneNpc("Celine NPC", character, spot, !quest, (camera, voice, currentPlayer) => CreateCelineConversation(camera, voice));
            if (celineNpc != null && quest)
            {
                PlayStoryIdle(celineNpc, GetCelineQuestIdle(spot.Spot));
                var headLook = celineNpc.GetComponent<RevetteHeadLook>();
                if (headLook != null)
                    headLook.WaitForNotice = true;
            }
            else if (celineNpc != null && !HasFlag(CelineAloneSeen) && !HasFlag(CelineSister))
                PlayStoryIdle(celineNpc, "redsitGroundIdle");
        }

        private static string GetCelineQuestIdle(RevlineNPCSpotId spot)
        {
            if (spot == RevlineNPCSpotId.CelineQuest2 || spot == RevlineNPCSpotId.CelineQuest3 || spot == RevlineNPCSpotId.CelineQuest4)
                return "crouchingIdle";
            if (spot == RevlineNPCSpotId.CelineQuest1 || spot == RevlineNPCSpotId.CelineQuest5)
                return "onCouchIdle";
            return UnityEngine.Random.Range(0, 2) == 0 ? "crouchingIdle" : "onCouchIdle";
        }

        private RevlineNPCSpot GetQuestSpot(int number)
        {
            if (number < 1 || number > RevlineNPCSpotId.CelineQuest5 - RevlineNPCSpotId.CelineQuest1 + 1)
                return null;
            return GetSpot(RevlineNPCSpotId.CelineQuest1 + number - 1);
        }

        private static string CelineSpotFlag(int step, int spot) => "celine.quest" + step + ".spot" + spot;

        private int PickQuestSpot()
        {
            var count = 0;
            while (GetQuestSpot(count + 1) != null)
                count++;
            if (count == 0)
                return 0;
            var data = PlayerData.Instance;
            var step = data != null ? Mathf.Clamp(data.CelineQuestStep, 0, CelineQuest.Length - 1) : 0;
            for (var spot = 1; spot <= count; spot++)
            {
                if (HasFlag(CelineSpotFlag(step, spot)))
                    return spot;
            }
            var free = new System.Collections.Generic.List<int>();
            for (var spot = 2; spot <= count; spot++)
            {
                var visited = false;
                for (var earlier = 0; earlier < step && !visited; earlier++)
                    visited = HasFlag(CelineSpotFlag(earlier, spot));
                if (!visited)
                    free.Add(spot);
            }
            var pick = free.Count > 0 ? free[UnityEngine.Random.Range(0, free.Count)] : UnityEngine.Random.Range(1, count + 1);
            SetFlag(CelineSpotFlag(step, pick));
            return pick;
        }

        private CustomSequence CreateCelineConversation(GameObject camera, AudioSource voice)
        {
            if (HasFlag(CelineSister) && !HasFlag(CelineQuestDone))
            {
                var data = PlayerData.Instance;
                var step = data != null ? Mathf.Clamp(data.CelineQuestStep, 0, CelineQuest.Length - 1) : 0;
                var lines = new[]
                {
                    "Oh, hey.",
                    "Sorry for running around.",
                    "I just have a lot on my mind right now.",
                    "I'm gonna head home."
                };
                return new RevlineNpcConversation(camera, "Celine", new[] { lines[step] }, () => AdvanceCelineQuest(step), voiceSource: voice, voiceClip: CelineQuestVoices[step], noticeLine: 0);
            }
            if (PlayingAsRevette)
            {
                if (HasFlag(CelineSister) || HasFlag(RevetteAsPlayerLate))
                {
                    if (revetteHugCount >= 3)
                        return new RevlineNpcConversation(camera, "Celine", new[] { "Eh...?", "...", "That's enough, Revs...", "I love you, too." }, voiceSource: voice, hugLine: 1, repeatHug: true, lineVoices: new[] { "cva-hum", null, null, null });
                    return new RevlineNpcConversation(camera, "Celine", new[] { "Oh, hey.", "Huh?", "...", "I, uh... I love you too, Revs." }, () => SetFlag(RevetteAsPlayerLate), voiceSource: voice, hugLine: 2, lineVoices: new[] { "cva-boop-alt", null, null, "cva-cry" });
                }
                if (HasFlag(CelineQuestDone) && (HasFlag(DjVellaMet) || HasFlag(RevetteBrain)))
                    return new RevlineNpcConversation(camera, "Celine", new[]
                    {
                        "Hey, Revs...",
                        "Can I ask you something?",
                        "Did you always know?",
                        "...About your head.",
                        "...",
                        "Oh.",
                        "All this time I thought you were keeping something from me.",
                        "I thought we were the same, y'know?",
                        "I guess I was scared that we weren't anymore.",
                        "...",
                        "Remember when you found me in that <color=\"yellow\">old factory</color>?",
                        "Of all the stuff you could've salvaged, you picked me.",
                        "I've never really thanked you for that, have I?",
                        "...",
                        "Sorry I've been avoiding you."
                    }, () =>
                    {
                        SetFlag(RevetteAsPlayerLate);
                        SetFlag(RevetteBrain);
                        SetFlag(CelineSister);
                    }, voiceSource: voice, voiceClip: "cva-dialog1", lineVoices: new[] { null, null, null, null, null, "cva-hum", null, null, null, null, null, null, null, null, "cva-boop" });
                if (!HasFlag(CelineQuestDone) && HasFlag(CelineMet))
                {
                    var data = PlayerData.Instance;
                    var step = data != null ? Mathf.Clamp(data.CelineQuestStep, 0, CelineQuest.Length - 1) : 0;
                    return new RevlineNpcConversation(camera, "Celine", RevetteCelineQuest[step], () => AdvanceCelineQuest(step), voiceSource: voice, lineVoices: RevetteCelineQuestVoices[step], noticeLine: step == 1 ? 2 : 0);
                }
                if (HasFlag(CelineQuestDone))
                    return new RevlineNpcConversation(camera, "Celine", new[] { "Look, I really don't wanna talk right now, okay?" }, voiceSource: voice, voiceClip: "cva-sadboop");
                return new RevlineNpcConversation(camera, "Celine", new[]
                {
                    "Oh.",
                    "Did you need something?",
                    "...",
                    "Have you talked to <color=\"yellow\">the DJ</color> lately?",
                    "...Never mind.",
                    "Forget I said anything.",
                    "Look, I'm kinda busy right now.",
                    "I'll see you around, okay?"
                }, () =>
                {
                    if (!HasFlag(RevetteAsPlayerEarly))
                    {
                        SetFlag(RevetteAsPlayerEarly);
                        SetFlag(RevetteVellaMet);
                        SetFlag(CelineMet);
                        MoveCeline();
                        ShowCelineRanPopup();
                    }
                }, voiceSource: voice, noticeLine: 0, voiceClip: "cva-boop", lineVoices: new[] { null, null, null, null, null, null, null, "cva-okay" });
            }
            if (PlayingAs(Characters.dj) && HasFlag(CelineQuestDone))
            {
                if (HasFlag(CelineSister))
                    return new RevlineNpcConversation(camera, "Celine", new[]
                    {
                        "Oh, hey, DJ.",
                        "Sorry again about earlier.",
                        "Thanks for snapping me out of that."
                    }, voiceSource: voice, voiceClip: "cva-boop-alt");
                if (!HasFlag(DjRevetteConcern))
                    return new RevlineNpcConversation(camera, "Celine", new[]
                    {
                        "Oh. It's you.",
                        "Look, I really don't want to talk right now, okay?",
                        "Please just leave me alone."
                    }, voiceSource: voice, voiceClip: "cva-sadboop");
                var lines = new System.Collections.Generic.List<string>
                {
                    "Please leave me alone...",
                    "Huh?",
                    "...She's worried about me?",
                    "...",
                    "Of course she is.",
                    "I just... wish she told me.",
                    "She was the whole reason I got into this mess.",
                    "She found me in that <color=\"yellow\">old factory</color> years ago when she was looking around for spare parts.",
                    "Of all the stuff she could've salvaged out of that dump, she dragged me out of there.",
                    "Then it was just me and her, making the most of what we had.",
                    "I guess she's always had a little more than me all along."
                };
                if (HasFlag(DjCelineTold))
                {
                    lines.Add("...");
                    lines.Add("Sorry I called you a liar, DJ.");
                    lines.Add("I guess I just really wanted you to be wrong.");
                }
                return new RevlineNpcConversation(camera, "Celine", lines.ToArray(), () =>
                {
                    SetFlag(DjCelineFinal);
                    SetFlag(CelineSister);
                }, voiceSource: voice, voiceClip: "cva-sadboop", lineVoices: new[] { null, null, null, null, "cva-hum", null, null, null, null, null, "cva-sadboop" });
            }
            if (!HasFlag(CelineMet))
                return new RevlineNpcConversation(camera, "Celine", PlayingAs(Characters.dj) ? new[]
                {
                    "Oh. Hey DJ.",
                    "Been awhile.",
                    "Huh? You think Revette is...?",
                    "That's... that's not possible...",
                    "Because that would mean...",
                    "...Don't lie to me.",
                    "...You're lying!",
                    "I don't believe you!"
                } : new[]
                {
                    "Eh?",
                    "Let me guess... <color=\"yellow\">She</color> sent you.",
                    "Look, I'm fine, okay?",
                    "It's just that all this time I thought we were the same.",
                    "All these years, and she never thought it was worth mentioning.",
                    "My mistake, I guess.",
                    "...Why am I even telling you this?",
                    "It's not like you'd even understand.",
                }, () =>
                {
                    if (PlayingAs(Characters.dj))
                        SetFlag(DjCelineTold);
                    SetFlag(CelineMet);
                    MoveCeline();
                    ShowCelineRanPopup();
                }, voiceSource: voice, voiceClip: "cva-boop", noticeLine: 0, lineVoices: PlayingAs(Characters.dj) ? new[] { null, null, "cva-hurt", null, null, null, null, "cva-damaged" } : null);
            if (!HasFlag(CelineQuestDone))
            {
                var data = PlayerData.Instance;
                var step = data != null ? Mathf.Clamp(data.CelineQuestStep, 0, CelineQuest.Length - 1) : 0;
                var dj = PlayingAs(Characters.dj) && HasFlag(DjCelineTold);
                return new RevlineNpcConversation(camera, "Celine", dj ? DjCelineQuest[step] : CelineQuest[step], () => AdvanceCelineQuest(step), voiceSource: voice, voiceClip: dj ? null : CelineQuestVoices[step], lineVoices: dj ? DjCelineQuestVoices[step] : null, noticeLine: dj && step == 1 ? 2 : 0);
            }
            if (!InKart && HasFlag(CelineSister))
                return new RevlineNpcConversation(camera, "Celine", new[] { "Eh? Did you lose your kart racing for pinks?" }, voiceSource: voice, voiceClip: "cva-hehe");
            if (SistersMadeUp)
                return new RevlineNpcConversation(camera, "Celine", new[]
                {
                    "Oh, hey.",
                    "I'm feeling better, I think.",
                    "Still got some stuff to think through, but I appreciate you snapping me out of that funk I was in.",
                    "I'm gonna help Revs with some kart upgrades.",
                    "Hit me up if you wanna do some races later."
                }, voiceSource: voice, voiceClip: "cva-boop-alt");
            if (HasFlag(CelineSister))
                return new RevlineNpcConversation(camera, "Celine", new[]
                {
                    "Oh, hey.",
                    "I've been thinking about talking with my sister again.",
                    "I just need to think of what to say, I guess.",
                    "I wish I was better at this sort of thing."
                }, voiceSource: voice, voiceClip: "cva-dialog1");

            // skip alone lines for final
            var alone = !HasFlag(CelineSister) && !HasFlag(RevetteBrain) && (!HasFlag(DjVellaMet) || !HasFlag(CelineAloneSeen));
            var final = !alone && (HasFlag(CelineSister) || HasFlag(RevetteBrain));
            var lineParts = new System.Collections.Generic.List<string[]>();
            var voiceParts = new System.Collections.Generic.List<string[]>();
            Action finished = null;
            if (alone)
            {
                lineParts.Add(CelineAloneLines);
                voiceParts.Add(CelineAloneVoices);
                finished += () =>
                {
                    SetFlag(CelineAloneSeen);
                    if (celineNpc != null)
                        celineNpc.ResetIdleClip(null);
                };
                finished += () => Core.Instance?.UIManager?.ShowNotification("Celine is bothered by something. Go talk to <color=\"yellow\">Revette</color> and <color=\"yellow\">the DJ</color> to see what's up.");
            }
            var djLines = !HasFlag(CelineSister) && HasFlag(DjVellaMet) && (!final || !HasFlag(CelineDjSeen));
            if (djLines)
            {
                lineParts.Add(CelineDjLines);
                voiceParts.Add(CelineDjVoices);
                finished += () => SetFlag(CelineDjSeen);
            }
            var headDownLine = -1;
            if (final)
            {
                var finalLines = djLines ? CelineFinalAfterDjLines : CelineFinalLines;
                headDownLine = CountLines(lineParts) + System.Array.IndexOf(finalLines, "Sigh...");
                lineParts.Add(finalLines);
                voiceParts.Add(djLines ? CelineFinalAfterDjVoices : CelineFinalVoices);
                finished += () =>
                {
                    SetFlag(CelineSister);
                    if (celineNpc != null)
                        celineNpc.ResetIdleClip(null);
                    QueueStoryText(CelineTimeTrialsText);
                };
            }
            return new RevlineNpcConversation(camera, "Celine", JoinLines(lineParts), finished, voiceSource: voice, headDownLine: headDownLine, lineVoices: JoinVoices(lineParts, voiceParts));
        }

        private static void ShowCelineRanPopup()
        {
            Core.Instance?.UIManager?.ShowNotification("<color=\"yellow\">Celine</color> ran away. Look for her around <color=\"yellow\">Vella City</color>.");
        }

        private static readonly string[] CelineAloneLines =
        {
            "You think you know somebody.",
            "Then they turn out to be something you never thought they were.",
            "And somehow it seems like I'm the only one bothered with it.",
            "I really thought <color=\"yellow\">we were the same</color>.",
            "I don't understand how she can just brush it all off.",
            "Whatever."
        };

        private static readonly string[] CelineAloneVoices = { "cva-sadboop" };

        private static readonly string[] CelineDjLines =
        {
            "Huh? <color=\"yellow\">The DJ</color> is still here?",
            "I figured he would've given up by now.",
            "...Figures."
        };

        private static readonly string[] CelineDjVoices = { "cva-dialog1" };

        private static readonly string[] CelineFinalLines =
        {
            "Oh, you again?",
            "Sorry about earlier. I've been feeling off since <color=\"yellow\">the DJ</color> came here.",
            "Something about him knowing her before I did.",
            "Now it feels like every time I go to talk to her, he's there.",
            "...",
            "I miss racing with her.",
            "She was the whole reason I got into racing in the first place.",
            "She found me in that <color=\"yellow\">old factory</color> years ago when she was looking around for spare parts.",
            "Of all the stuff she could've salvaged out of that dump, she dragged me out of there.",
            "Then it was just me and her, making the most of what we had.",
            "I guess she's always had a little more than me.",
            "Sigh...",
            "I don't want anything between us to change.",
            "...But I don't know if I'm ready to talk to her about it yet.",
            "Please keep an eye on her for me."
        };

        private static readonly string[] CelineFinalVoices = { "cva-boop-alt", null, null, null, null, "cva-sadboop" };

        private static readonly string[] CelineFinalAfterDjLines = SkipFirst(CelineFinalLines);

        private static readonly string[] CelineFinalAfterDjVoices = SkipFirst(CelineFinalVoices);

        private static string[] SkipFirst(string[] source)
        {
            var lines = new string[source.Length - 1];
            System.Array.Copy(source, 1, lines, 0, lines.Length);
            return lines;
        }

        private static int CountLines(System.Collections.Generic.List<string[]> lineParts)
        {
            var count = 0;
            foreach (var part in lineParts)
                count += part.Length;
            return count;
        }

        private static string[] JoinLines(System.Collections.Generic.List<string[]> lineParts)
        {
            var lines = new string[CountLines(lineParts)];
            var offset = 0;
            foreach (var part in lineParts)
            {
                part.CopyTo(lines, offset);
                offset += part.Length;
            }
            return lines;
        }

        private static string[] JoinVoices(System.Collections.Generic.List<string[]> lineParts, System.Collections.Generic.List<string[]> voiceParts)
        {
            var voices = new string[CountLines(lineParts)];
            var offset = 0;
            for (var i = 0; i < lineParts.Count; i++)
            {
                var part = voiceParts[i];
                if (part != null)
                    System.Array.Copy(part, 0, voices, offset, Mathf.Min(part.Length, lineParts[i].Length));
                offset += lineParts[i].Length;
            }
            return voices;
        }

        private void AdvanceCelineQuest(int step)
        {
            var data = PlayerData.Instance;
            if (data == null)
                return;
            data.SetStoryFlag(CelineMet);
            data.CelineQuestStep = step + 1;
            if (step + 1 >= CelineQuest.Length)
                data.SetStoryFlag(CelineQuestDone);
            data.SaveIfDirty();
            if (step + 1 >= CelineQuest.Length)
                RevlineChallenges.Complete(RevlineChallenges.OhItsHer);
            MoveCeline();
        }

        private Coroutine moveCelineRoutine;

        private void MoveCeline()
        {
            if (moveCelineRoutine != null)
                host.StopCoroutine(moveCelineRoutine);
            moveCelineRoutine = host.StartCoroutine(MoveCelineRoutine(generation));
        }

        private IEnumerator MoveCelineRoutine(int version)
        {
            yield return null;
            while (CustomSequenceHandler.instance != null && CustomSequenceHandler.instance.isBusy)
            {
                if (generation != version)
                    yield break;
                yield return null;
            }
            if (generation != version)
                yield break;
            if (celineNpc != null)
            {
                npcs.Remove(celineNpc);
                UnityEngine.Object.Destroy(celineNpc.gameObject);
                celineNpc = null;
            }
            SpawnCeline();
            SpawnVellaDj();
            moveCelineRoutine = null;
        }

        private void SpawnVellaDj()
        {
            if (!DjAvailable)
            {
                if (vellaDj != null)
                {
                    npcs.Remove(vellaDj);
                    UnityEngine.Object.Destroy(vellaDj.gameObject);
                    vellaDj = null;
                }
                return;
            }
            if (vellaDj != null)
                return;
            vellaDj = CreateSceneNpc("DJ Cyber NPC", Characters.dj, GetSpot(RevlineNPCSpotId.DJ), false,
                (camera, voice, currentPlayer) => CreateVellaDjConversation(camera, voice));
        }

        private static CustomSequence CreateVellaDjConversation(GameObject camera, AudioSource voice)
        {
            var postGame = SistersMadeUp;
            if (postGame && (PlayingAsRevette || PlayingAsCeline))
                return new RevlineNpcConversation(camera, "DJ Cyber", PlayingAsRevette ? new[]
                {
                    "Hey, Revette.",
                    "I think I owe you an apology.",
                    "Got so caught up looking for answers that I never stopped to ask if you wanted them.",
                    "Hm?",
                    "Changing your mind?",
                    "Well, you know where to find me.",
                    "...",
                    "It's good to see you again."
                } : new[]
                {
                    "Hey, Celine.",
                    "Sorry for stirring things up between you two.",
                    "...",
                    "You've got a good sister, Celine.",
                    "Never seen her talk about anyone the way she talks about you.",
                    "Don't think there's anything you could do that'd change that."
                }, () =>
                {
                    SetFlag(DjVellaMet);
                    RevlineChallenges.Complete(RevlineChallenges.RockThatShit);
                }, voiceSource: voice, lineVoices: PlayingAsRevette ? new[] { "dj-hm", null, null, "dj-hu", null, null, null, "dj-mmh" } : new[] { "dj-hm", null, null, "dj-mmh" });
            var lineParts = new System.Collections.Generic.List<string[]>();
            var voiceParts = new System.Collections.Generic.List<string[]>();
            Action finished = () => RevlineChallenges.Complete(RevlineChallenges.RockThatShit);
            if (!HasFlag(DjVellaMet))
            {
                lineParts.Add(PlayingAsRevette ? DjFirstRevetteLines : PlayingAsCeline ? DjFirstCelineLines : DjFirstLines);
                voiceParts.Add(PlayingAsRevette ? DjFirstRevetteVoices : PlayingAsCeline ? DjFirstCelineVoices : DjFirstVoices);
                finished += () => SetFlag(DjVellaMet);
                if (!postGame && !PlayingAsRevette && !PlayingAsCeline)
                {
                    lineParts.Add(new[] { "Hm..." });
                    voiceParts.Add(new[] { "dj-hm" });
                }
            }
            if (!postGame)
            {
                lineParts.Add(PlayingAsRevette ? DjDefaultRevetteLines : PlayingAsCeline ? DjDefaultCelineLines : DjDefaultLines);
                voiceParts.Add(PlayingAsCeline ? DjDefaultCelineVoices : DjDefaultVoices);
                finished += () => SetFlag(DjDefaultSeen);
            }
            if (postGame)
            {
                lineParts.Add(DjPostGameLines);
                voiceParts.Add(DjPostGameVoices);
            }
            return new RevlineNpcConversation(camera, "DJ Cyber", JoinLines(lineParts), finished, voiceSource: voice, lineVoices: JoinVoices(lineParts, voiceParts));
        }

        private static readonly string[] DjFirstLines =
        {
            "Revette's been trying to get ahold of me again, huh?",
            "Funny, I've offered to help her before.",
            "Seems that girl is interested in just about everything except her own past.",
            "Can't say I understand it."
        };

        private static readonly string[] DjFirstVoices = { "dj-hm", null, "dj-hoh2", "dj-hu" };

        private static readonly string[] DjFirstRevetteLines =
        {
            "Hey, Revette.",
            "The offer is still on the table if you're interested.",
            "If you ever change your mind, come find me."
        };

        private static readonly string[] DjFirstRevetteVoices = { "dj-hm" };

        private static readonly string[] DjFirstCelineLines =
        {
            "Hey, Celine.",
            "I've been meaning to talk to your sister again.",
            "About what we discussed earlier.",
            "...Hm?",
            "You haven't asked her yet?",
            "Can't say I blame you."
        };

        private static readonly string[] DjFirstCelineVoices = { "dj-hm", null, null, "dj-hu" };

        private static readonly string[] DjDefaultLines =
        {
            "You get a good view of the streets from this spot.",
            "Used to watch those two cyberbodies race around down there.",
            "Haven't seen the purple-haired one around much lately, though.",
            "I spoke to her awhile ago. Thought she might be able to talk some sense into her sister.",
            "Might've made things worse between those two.",
            "Wasn't my business to bring it up, I suppose."
        };

        private static readonly string[] DjDefaultVoices = { "dj-hoh", null, null, null, "dj-mmh" };

        private static readonly string[] DjDefaultRevetteLines =
        {
            "You get a good view of the streets from this spot.",
            "Used to watch you and your sister race around down there.",
            "Haven't seen her around much lately, though.",
            "...",
            "I might've said something to her I shouldn't have."
        };

        private static readonly string[] DjDefaultCelineLines =
        {
            "...",
            "Look, Celine.",
            "I didn't mean to come between you and your sister.",
            "I just thought you deserved to know.",
            "It wasn't my piece to share."
        };

        private static readonly string[] DjDefaultCelineVoices = { null, null, null, null, "dj-mmh" };

        private static readonly string[] DjPostGameLines =
        {
            "That garage hasn't gone quiet all day.",
            "She's really made a life for herself out here, huh?",
            "Guess some things can change.",
            "...As long as she's happy."
        };

        private static readonly string[] DjPostGameVoices = { "dj-shortLaugh", null, null, "dj-mmh" };

        private void SpawnOldHead()
        {
            var spot = GetSpot(RevlineNPCSpotId.Oldhead);
            if (spot == null || spot.NPCPosition == null)
                return;
            var wall = UnityEngine.Object.FindObjectOfType<RevlineOldheadWall>();
            var barrier = wall != null ? wall.gameObject : null;
            if (barrier != null && HasFlag(FactoryOpen))
                barrier.SetActive(false);
            var character = RevetteCharacter.GetOldhead();
            if (character == Characters.NONE)
            {
                logger.LogWarning("Oldhead: oldheadC CrewBoom character not found.");
                character = Characters.oldheadPlayer;
            }
            var oldhead = CreateSceneNpc("Oldhead NPC", character, spot, false,
                (camera, voice, currentPlayer) => CreateOldHeadConversation(camera, barrier, voice));
            if (oldhead != null)
                PlayStoryIdle(oldhead, "oldheadCIdle");
        }

        private static int TotalRep()
        {
            var data = PlayerData.Instance;
            var saveManager = Core.Instance != null ? Core.Instance.SaveManager : null;
            var progress = saveManager != null && saveManager.CurrentSaveSlot != null ? saveManager.CurrentSaveSlot.GetCurrentStageProgress() : null;
            return (data != null ? data.Rep : 0) + (progress != null ? progress.reputation : 0);
        }

        private static CustomSequence CreateOldHeadConversation(GameObject camera, GameObject barrier, AudioSource voice)
        {
            var voiceClip = UnityEngine.Random.Range(0, 2) == 0 ? "roboOldhead1" : "roboOldhead2";
            if (HasFlag(FactoryOpen) || TotalRep() >= FactoryRep)
                return new RevlineNpcConversation(camera, "Oldhead", new[]
                {
                    "Ehh? You rascals got more than <color=\"yellow\">" + FactoryRep + " REP</color>!?",
                    "Not bad. You BRC youngins have put your name on the map...",
                    "Just be careful in there, alright?<br>This old city ain't what it used to be.",
                    "Folks before you did enough of that chasing their big ideas.",
                    "Everyone wanted a piece of the future.",
                    "Nobody thought to ask what it'd cost to keep it running."
                }, () =>
                {
                    SetFlag(FactoryOpen);
                    RevlineChallenges.Complete(RevlineChallenges.WhereItStarted);
                    if (barrier != null)
                        barrier.SetActive(false);
                }, voiceSource: voice, voiceClip: voiceClip);
            return new RevlineNpcConversation(camera, "Oldhead", new[]
            {
                "Hey rookie!",
                "I can't let you in the factory without <color=\"yellow\">" + FactoryRep + " REP</color>.",
                "We've kept this place closed off in case those cyberbodies come looking for spare parts and get production going again.",
                "Ah... the old days...",
                "They were practically paying you to get augmentations before the water came.",
                "If it weren't for that brain tumor of mine, I would've passed, you know.",
                "Nowadays, the prices are through the roof!"
            }, voiceSource: voice, voiceClip: voiceClip);
        }
    }

    public sealed class RevlineNpc : MonoBehaviour
    {
        public Characters Character;
        public int IdleState;
        internal Transform Head;
        private Animator animator;
        private bool hugActive;
        private Player talkingPlayer;
        private Func<Vector3> lookPosition;
        internal AnimationClip IdleClip { get; private set; }
        private PlayableGraph idleGraph;
        private AnimationClipPlayable idlePlayable;
        private AnimatorControllerPlayable reactionPlayable;
        private AnimatorOverrideController reactionController;
        private static readonly int HeadDownHash = Animator.StringToHash("HeadDown");

        internal void AddIdleClip(AnimationClip clip)
        {
            IdleClip = clip;
            IdleState = 0;
            StartIdleClip();
        }

        internal void ResetIdleClip(AnimationClip clip)
        {
            if (clip != null)
            {
                AddIdleClip(clip);
                return;
            }
            StopIdleClip();
            IdleClip = null;
        }

        internal void SetHeadDown(bool headDown)
        {
            if (reactionPlayable.IsValid())
                reactionPlayable.SetBool(HeadDownHash, headDown);
        }

        private void StopIdleClip()
        {
            if (idleGraph.IsValid())
                idleGraph.Destroy();
            idlePlayable = default;
            reactionPlayable = default;
            if (reactionController != null)
                Destroy(reactionController);
            reactionController = null;
        }

        private void StartIdleClip()
        {
            StopIdleClip();
            if (!isActiveAndEnabled || IdleClip == null)
                return;
            animator = GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                Debug.LogWarning("[Revline] NPC idle: animator not found.");
                return;
            }
            animator.enabled = true;
            idleGraph = PlayableGraph.Create("RevlineNpcIdle");
            idleGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(idleGraph, "RevlineNpcIdle", animator);
            var headLook = GetComponent<RevetteHeadLook>();
            if (headLook != null && headLook.ReactionController != null)
            {
                reactionController = new AnimatorOverrideController(headLook.ReactionController);
                reactionController[RevetteHeadAnimation.IdleClipName] = IdleClip;
                reactionPlayable = AnimatorControllerPlayable.Create(idleGraph, reactionController);
                reactionPlayable.SetBool(HeadDownHash, RevetteHeadLook.IsLookingDown(gameObject));
                output.SetSourcePlayable(reactionPlayable);
            }
            else
            {
                idlePlayable = AnimationClipPlayable.Create(idleGraph, IdleClip);
                output.SetSourcePlayable(idlePlayable);
            }
            idleGraph.Play();
            idleGraph.Evaluate(0f);
        }

        private void OnDisable()
        {
            StopIdleClip();
        }

        internal void SetHugActive(bool active)
        {
            hugActive = active;
            if (active)
                StopIdleClip();
            else if (IdleClip != null)
                StartIdleClip();
        }

        private void CaptureIdleClip()
        {
            if (IdleClip != null)
                return;
            if (animator == null)
                animator = GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null || animator.IsInTransition(0))
                return;
            if (IdleState != 0 && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != IdleState)
                return;
            AnimationClip clip = null;
            var best = 0f;
            foreach (var info in animator.GetCurrentAnimatorClipInfo(0))
            {
                if (info.clip != null && info.weight > best)
                {
                    clip = info.clip;
                    best = info.weight;
                }
            }
            if (clip != null)
                AddIdleClip(clip);
        }

        internal void BeginTalk(Player player, Func<Vector3> look)
        {
            talkingPlayer = player;
            lookPosition = look;
        }

        private void Update()
        {
            if (hugActive)
                return;
            CaptureIdleClip();
            if (idlePlayable.IsValid() && IdleClip.length > 0f && idlePlayable.GetTime() >= IdleClip.length)
                idlePlayable.SetTime(idlePlayable.GetTime() % IdleClip.length);
            if (talkingPlayer == null)
                return;
            if (CustomSequenceHandler.instance == null || !CustomSequenceHandler.instance.isBusy || talkingPlayer.characterVisual == null)
            {
                talkingPlayer = null;
                return;
            }
            talkingPlayer.characterVisual.LookAtSubject(gameObject, lookPosition());
        }

        private void OnEnable()
        {
            if (IdleClip != null)
            {
                StartIdleClip();
                return;
            }
            if (IdleState == 0)
                return;
            if (animator == null)
                animator = GetComponentInChildren<Animator>(true);
            if (animator != null && animator.HasState(0, IdleState))
                animator.Play(IdleState, 0, 0f);
        }
    }

    [DefaultExecutionOrder(1000)]
    public sealed class RevlineHugPose : MonoBehaviour
    {
        private sealed class Pose
        {
            private readonly CharacterVisual visual;
            private readonly Animator animator;
            private readonly bool rootMotion;
            private readonly bool animatorEnabled;
            private readonly bool canBlink;
            private readonly SkinnedMeshRenderer renderer;
            private readonly float eyeWeight;
            private readonly bool eyesClosed;
            private PlayableGraph graph;
            private AnimationClipPlayable playable;
            private readonly bool holdFinalPose;
            private readonly float length;
            private readonly double endTime;
            private double elapsed;

            internal Pose(CharacterVisual visual, AnimationClip clip, bool eyesClosed, bool holdFinalPose)
            {
                this.visual = visual;
                this.eyesClosed = eyesClosed;
                animator = visual.GetComponentInChildren<Animator>(true);
                rootMotion = animator.applyRootMotion;
                animatorEnabled = animator.enabled;
                canBlink = visual.canBlink;
                renderer = visual.mainRenderer;
                if (renderer != null && renderer.sharedMesh != null && renderer.sharedMesh.blendShapeCount > 0 && canBlink)
                    eyeWeight = renderer.GetBlendShapeWeight(0);
                this.holdFinalPose = holdFinalPose;
                length = clip.length;
                endTime = Math.Max(0.0, clip.length - 0.001);
                try
                {
                    visual.canBlink = false;
                    animator.enabled = true;
                    animator.applyRootMotion = false;
                    graph = PlayableGraph.Create("RevlineHugPose");
                    graph.SetTimeUpdateMode(holdFinalPose ? DirectorUpdateMode.Manual : DirectorUpdateMode.GameTime);
                    playable = AnimationClipPlayable.Create(graph, clip);
                    var output = AnimationPlayableOutput.Create(graph, "RevlineHugPose", animator);
                    output.SetSourcePlayable(playable);
                    graph.Play();
                    graph.Evaluate(0f);
                    UpdateEyes();
                }
                catch
                {
                    Release();
                    throw;
                }
            }

            internal void Update()
            {
                if (playable.IsValid())
                {
                    if (holdFinalPose)
                    {
                        elapsed = Math.Min(endTime, elapsed + Time.deltaTime);
                        playable.SetTime(elapsed);
                        graph.Evaluate(0f);
                    }
                    else if (length > 0f && playable.GetTime() >= length)
                        playable.SetTime(playable.GetTime() % length);
                }
                UpdateEyes();
            }

            private void UpdateEyes()
            {
                if (canBlink && renderer != null && renderer.sharedMesh != null && renderer.sharedMesh.blendShapeCount > 0)
                    renderer.SetBlendShapeWeight(0, eyesClosed ? 100f : 0f);
            }

            internal void Release()
            {
                if (graph.IsValid())
                    graph.Destroy();
                if (animator != null)
                {
                    animator.applyRootMotion = rootMotion;
                    animator.enabled = animatorEnabled;
                }
                if (visual != null)
                    visual.canBlink = canBlink;
                if (canBlink && renderer != null && renderer.sharedMesh != null && renderer.sharedMesh.blendShapeCount > 0)
                    renderer.SetBlendShapeWeight(0, eyeWeight);
            }
        }

        internal static bool PlayerHugActive { get; private set; }
        private RevlineNpc npc;
        private RevetteHeadLook headLook;
        private RevetteBlink blink;
        private bool headLookEnabled;
        private bool blinkEnabled;
        private Pose npcPose;
        private Pose playerPose;
        private Transform playerVisual;
        private Vector3 oldPosition;
        private Quaternion oldRotation;
        private Vector3 offset;
        private Vector3 rotation;
        private bool released;
        private Camera hugCamera;
        private Vector3 originalCameraPosition;
        private Quaternion originalCameraRotation;

        internal void AdjustCamera(GameObject camera)
        {
            if (released || camera == null || hugCamera != null)
                return;
            hugCamera = camera.GetComponent<Camera>();
            if (hugCamera == null)
                return;
            originalCameraPosition = hugCamera.transform.localPosition;
            originalCameraRotation = hugCamera.transform.localRotation;
            var target = (npc.transform.position + npc.transform.TransformPoint(offset)) * 0.5f + Vector3.up * 1.1f;
            hugCamera.transform.position = Vector3.Lerp(hugCamera.transform.position, target, 0.25f) + hugCamera.transform.right * 0.18f;
            hugCamera.transform.rotation = Quaternion.LookRotation(target - hugCamera.transform.position, Vector3.up);
        }

        internal static RevlineHugPose Create(RevlineNpc npc, CharacterVisual playerVisual, AnimationClip clip, AnimationClip npcClip, bool npcEyesClosed, Vector3 offset, Vector3 rotation)
        {
            var npcVisual = npc.GetComponentInChildren<CharacterVisual>(true);
            if (npcVisual == null || npcVisual.GetComponentInChildren<Animator>(true) == null ||
                (playerVisual != null && playerVisual.GetComponentInChildren<Animator>(true) == null))
                return null;
            var hug = npc.gameObject.AddComponent<RevlineHugPose>();
            hug.npc = npc;
            hug.offset = offset;
            hug.rotation = rotation;
            try
            {
                npc.SetHugActive(true);
                hug.headLook = npc.GetComponent<RevetteHeadLook>();
                hug.blink = npc.GetComponent<RevetteBlink>();
                if (hug.headLook != null)
                {
                    hug.headLookEnabled = hug.headLook.enabled;
                    hug.headLook.enabled = false;
                }
                if (hug.blink != null)
                {
                    hug.blinkEnabled = hug.blink.enabled;
                    hug.blink.enabled = false;
                }
                hug.npcPose = new Pose(npcVisual, npcClip, npcEyesClosed, npcClip == clip);
                if (playerVisual != null)
                {
                    hug.playerVisual = playerVisual.transform;
                    hug.oldPosition = hug.playerVisual.localPosition;
                    hug.oldRotation = hug.playerVisual.localRotation;
                    hug.playerPose = new Pose(playerVisual, clip, true, true);
                    PlayerHugActive = true;
                    hug.PositionPlayer();
                }
                return hug;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Revline] Hug pose failed: " + exception);
                hug.Release();
                Destroy(hug);
                return null;
            }
        }

        private void PositionPlayer()
        {
            if (playerVisual != null && npc != null)
                playerVisual.SetPositionAndRotation(npc.transform.TransformPoint(offset), npc.transform.rotation * Quaternion.Euler(rotation));
        }

        private void LateUpdate()
        {
            if (released)
                return;
            npcPose?.Update();
            playerPose?.Update();
            PositionPlayer();
        }

        internal void Release()
        {
            if (released)
                return;
            released = true;
            if (hugCamera != null)
            {
                hugCamera.transform.localPosition = originalCameraPosition;
                hugCamera.transform.localRotation = originalCameraRotation;
                hugCamera = null;
            }
            if (playerPose != null)
                PlayerHugActive = false;
            playerPose?.Release();
            npcPose?.Release();
            if (playerVisual != null)
            {
                playerVisual.localPosition = oldPosition;
                playerVisual.localRotation = oldRotation;
            }
            if (headLook != null)
                headLook.enabled = headLookEnabled;
            if (blink != null)
                blink.enabled = blinkEnabled;
            if (npc != null)
                npc.SetHugActive(false);
        }

        private void OnDisable() => Release();
    }

    public sealed class RevlineNpcConversation : CustomSequence
    {
        private readonly GameObject camera;
        private readonly string speaker;
        private readonly string[] lines;
        private readonly Action onFinished;
        private readonly string question;
        private readonly string yesLine;
        private readonly string noLine;
        private readonly Action onYes;
        private readonly GameObject lineCamera;
        private readonly int lineCameraIndex;
        private bool finished;
        private TextMeshProMenuButton relabeledButton;
        private string originalNoText;
        private readonly AudioSource voice;
        private readonly string voiceClip;
        private readonly int headDownLine;
        private readonly string[] lineVoices;
        private readonly int noticeLine;
        private readonly int hugLine;
        private readonly bool repeatHug;
        private RevlineHugPose hug;

        public RevlineNpcConversation(GameObject dialogueCamera, string speakerName, string[] dialogueLines, Action finishedAction = null, string questionLine = null, string yesReply = null, string noReply = null, Action yesAction = null, GameObject lineCamera = null, int lineCameraIndex = 0, AudioSource voiceSource = null, string voiceClip = null, int headDownLine = -1, string[] lineVoices = null, int noticeLine = -1, int hugLine = -1, bool repeatHug = false)
        {
            this.hugLine = hugLine;
            this.repeatHug = repeatHug;
            this.headDownLine = headDownLine;
            this.noticeLine = noticeLine;
            this.lineVoices = lineVoices;
            voice = voiceSource;
            this.voiceClip = voiceClip;
            this.lineCamera = lineCamera;
            this.lineCameraIndex = lineCameraIndex;
            camera = dialogueCamera;
            speaker = speakerName;
            lines = dialogueLines;
            onFinished = finishedAction;
            question = questionLine;
            yesLine = yesReply;
            noLine = noReply;
            onYes = yesAction;
        }

        public override void Play()
        {
            base.Play();
            SetCamera(camera);
            CustomDialogue first = null;
            CustomDialogue last = null;
            for (var i = 0; i < lines.Length; i++)
            {
                var dialogue = new CustomDialogue(speaker, lines[i]);
                if (i == hugLine)
                    dialogue.OnDialogueBegin += () =>
                    {
                        hug = RevetteManager.BeginHug(player, repeatHug);
                        hug?.AdjustCamera(camera);
                    };
                if (i == noticeLine)
                    dialogue.OnDialogueBegin += () =>
                    {
                        var look = RevetteHeadLook.Speaker != null ? RevetteHeadLook.Speaker.GetComponent<RevetteHeadLook>() : null;
                        if (look != null)
                            look.NoticedPlayer = true;
                    };
                if (lineCamera != null && i == lineCameraIndex)
                    dialogue.OnDialogueBegin += () => SetCamera(lineCamera);
                else if (lineCamera != null && i == lineCameraIndex + 1)
                    dialogue.OnDialogueBegin += () => SetCamera(camera);
                if (headDownLine >= 0 && i == headDownLine)
                    dialogue.OnDialogueBegin += () => RevetteHeadLook.LookDown = true;
                else if (headDownLine >= 0 && i == headDownLine + 1)
                    dialogue.OnDialogueBegin += () => RevetteHeadLook.LookDown = false;
                if (lineVoices != null && i < lineVoices.Length && lineVoices[i] != null)
                {
                    var lineVoice = lineVoices[i];
                    dialogue.OnDialogueBegin += () => PlayVoice(lineVoice);
                }
                if (first == null)
                    first = dialogue;
                else
                    last.NextDialogue = dialogue;
                last = dialogue;
            }
            if (question != null)
            {
                var ask = new CustomDialogue(speaker, question);
                ask.OnDialogueBegin = () =>
                {
                    RequestYesNoPrompt();
                    RelabelNoButton();
                };
                ask.OnDialogueEnd = () =>
                {
                    RestoreNoButton();
                    var reply = new CustomDialogue(speaker, ask.AnsweredYes ? yesLine : noLine);
                    reply.EndSequenceOnFinish = true;
                    if (!ask.AnsweredYes)
                        RevetteHeadLook.LookDown = true;
                    StartDialogue(reply);
                    if (ask.AnsweredYes)
                        onYes?.Invoke();
                };
                if (first == null)
                    first = ask;
                else
                    last.NextDialogue = ask;
            }
            else if (last != null)
                last.EndSequenceOnFinish = true;
            if (first == null)
            {
                ExitSequence();
                return;
            }
            if (voiceClip != null)
            {
                var begin = first.OnDialogueBegin;
                first.OnDialogueBegin = () =>
                {
                    begin?.Invoke();
                    PlayVoice(voiceClip);
                };
            }
            StartDialogue(first);
        }

        private void PlayVoice(string clipName)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip != null && voice != null)
                voice.PlayOneShot(clip, 1.75f);
        }

        private void RelabelNoButton()
        {
            var button = dialogueUI != null && dialogueUI.yesNoScreen != null ? dialogueUI.yesNoScreen.noButton : null;
            if (button == null || button.textMeshProButton == null)
                return;
            originalNoText = string.IsNullOrEmpty(button.originalButtonText) ? button.textMeshProButton.text : button.originalButtonText;
            relabeledButton = button;
            button.SetText("Nah");
        }

        private void RestoreNoButton()
        {
            if (relabeledButton == null)
                return;
            relabeledButton.SetText(originalNoText);
            relabeledButton = null;
        }

        public override void Stop()
        {
            if (hug != null)
            {
                hug.Release();
                UnityEngine.Object.Destroy(hug);
                hug = null;
            }
            RestoreNoButton();
            base.Stop();
            RevetteManager.ReleaseKart();
            if (player != null && player.cam != null)
                player.cam.ResetCameraPositionRotation();
            RevetteHeadLook.LookDown = false;
            var look = RevetteHeadLook.Speaker != null ? RevetteHeadLook.Speaker.GetComponent<RevetteHeadLook>() : null;
            if (look != null)
                look.NoticedPlayer = false;
            if (finished)
                return;
            finished = true;
            onFinished?.Invoke();
        }
    }
}
