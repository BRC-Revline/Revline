using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CommonAPI;
using Reptile;
using Revline.Common;
using Revline.Common.WhipRemix;
using Revline.Travel.Patches;
using Revline.UnlockedToolbox;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Revette
{
    public sealed partial class RevetteManager
    {
        private const string VellaIntroSeen = "vella.intro.seen";
        public static Func<TMP_FontAsset> IntroFont;
        private static bool introMusicLingering;
        private RevlineNpc vellaRevette;
        private VellaIntroPlayer vellaIntro;

        private static bool VellaIntroPending => CarController.TestIntroCodeEntered ||
            (!HasFlag(VellaIntroSeen) && !HasFlag(RevetteVellaMet) && !HasFlag(CelineMet) && !HasFlag(CelineSister) && !HasFlag(DjVellaMet));

        private void PrepareVellaIntro()
        {
            if (vellaIntro != null || !PitStopUnlocked || !VellaIntroPending || Utility.GetCurrentStage() != RevlineTaxiPatch.GetPitStopStage())
                return;
            vellaIntro = new GameObject("Revline Vella Intro").AddComponent<VellaIntroPlayer>();
            vellaIntro.Initialize(this);
        }

        private static void ClearVellaGraffiti()
        {
            var worldHandler = WorldHandler.instance;
            if (worldHandler == null || worldHandler.SceneObjectsRegister == null)
                return;
            foreach (var graf in worldHandler.SceneObjectsRegister.grafSpots)
            {
                if (graf == null || !graf.isOpen)
                    continue;
                graf.ResetFirstTime();
                if (graf.topCrew == Crew.PLAYERS)
                    graf.topCrew = Crew.NONE;
                if (graf.bottomCrew == Crew.PLAYERS)
                    graf.bottomCrew = Crew.NONE;
                graf.SetDefaultData();
                graf.SetState(GraffitiState.NONE);
                graf.WriteToData();
            }
            var player = worldHandler.GetCurrentPlayer();
            if (player != null)
            {
                player.rep = 0f;
                player.SetRepLabel(0f);
            }
            var saveManager = Core.Instance != null ? Core.Instance.SaveManager : null;
            if (saveManager != null && saveManager.CurrentSaveSlot != null && saveManager.CurrentSaveSlot.GetCurrentStageProgress() != null)
            {
                saveManager.CurrentSaveSlot.GetCurrentStageProgress().reputation = 0;
                saveManager.CurrentSaveSlot.SetCurrentStageProgress(saveManager.CurrentSaveSlot.CurrentStage);
                saveManager.SaveCurrentSaveSlotImmediate();
            }
            var data = PlayerData.Instance;
            if (data != null && data.SetVellaGraffiti(0, worldHandler.totalREPInCurrentStage))
                data.SaveIfDirty();
        }

        private static void CancelIntroMusic()
        {
            if (!introMusicLingering)
                return;
            introMusicLingering = false;
            RevlineRaceEvents.RaiseCreditsMusicRequested(CreditsMusicRequest.Cancel);
        }

        private void StopVellaIntro()
        {
            if (vellaIntro == null)
                return;
            vellaIntro.Abort();
            vellaIntro = null;
        }

        private RevlineNpc FindActiveNpc(string name)
        {
            foreach (var npc in npcs)
            {
                if (npc != null && npc.gameObject.activeInHierarchy && npc.name == name)
                    return npc;
            }
            return null;
        }

        private GameObject CreateIntroActor(string name, Characters character, int outfit, Transform spot, out CharacterVisual visual)
        {
            visual = null;
            if (character == Characters.NONE || spot == null)
                return null;
            var root = new GameObject(name);
            root.transform.SetPositionAndRotation(spot.position, spot.rotation);
            var anchor = new GameObject("CharacterAnchor").transform;
            anchor.SetParent(root.transform, false);
            Player actor = null;
            try
            {
                actor = WorldHandler.instance.SetupAIPlayerAt(anchor, character, PlayerType.NONE, outfit, MoveStyle.ON_FOOT);
                if (actor != null)
                    RevetteCharacter.WaitForLoad(actor, character);
            }
            catch (Exception exception)
            {
                logger.LogWarning("Vella intro failed to spawn " + character + ": " + exception);
            }
            if (actor == null || actor.characterVisual == null)
            {
                if (actor != null)
                    UnityEngine.Object.Destroy(actor.gameObject);
                UnityEngine.Object.Destroy(root);
                return null;
            }
            visual = actor.characterVisual;
            visual.transform.SetParent(anchor, true);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            RevetteCharacter.KeepLoaded(visual.gameObject, character);
            if (WorldHandler.instance.SceneObjectsRegister != null && WorldHandler.instance.SceneObjectsRegister.players != null)
                WorldHandler.instance.SceneObjectsRegister.players.Remove(actor);
            UnityEngine.Object.Destroy(actor.gameObject);
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            root.AddComponent<RevetteBlink>().Initialize(visual, false);
            return root;
        }

        internal sealed class VellaIntroPlayer : MonoBehaviour
        {
            private enum Phase
            {
                Waiting,
                Cards,
                Shots,
                Walk,
                Rise,
                Skipping,
                Hideout,
                Dialogue
            }

            private sealed class Actor
            {
                public GameObject Root;
                public CharacterVisual Visual;
            }

            private const float WaitTimeout = 20f;
            private const float SkipFade = 0.5f;
            private const float SkipHoldTime = 0.4f;
            private const int SkipButton = 64;
            private const float CardGap = 0.35f;
            private const float CardFade = 0.75f;
            private const float ShotFadeIn = 1.5f;
            private const float WalkDuration = 3f;
            private const float WalkSpeed = 1.5f;
            private const float WalkSpacing = 0.55f;
            private const float WalkOffset = 0.45f;
            private const float RiseDuration = 4f;
            private const float LogoStart = 1f;
            private const float LogoFade = 1f;
            private const float LogoHold = 3f;
            private const float BlackFade = 1f;
            private const float HideoutBlack = 0.5f;
            private const float HideoutFadeIn = 1.5f;
            private const float KartPanDuration = 1.6f;
            private const float DefaultFieldOfView = 60f;
            private const string Speaker = "Revette";
            private const int ShotCount = 3;
            private const float ShotDuration = 7f;
            private const int ShotSamples = 32;
            private static readonly int WalkHash = Animator.StringToHash("walk");
            private static readonly int IdleHash = Animator.StringToHash("idle");

            private const string BundleName = "revline-intro";
            private const string PrefabPath = "assets/revlineintro/revlineintro.prefab";
            private const float DefaultCardHold = 3f;
            private static readonly float[] CardHolds = { 5f + CardFade + 3f, 3f, 3f, 3f };
            private static readonly float[] CardExtraDelays = { 5f };
            private static readonly string[] CardVoices = { null, "rva-controller", "rva-poweredbyacn" };

            private static readonly string[] Lines =
            {
                "Welcome to <color=\"yellow\">Vella City</color>!",
                "It's honestly a miracle this place is still around after everything that's happened.",
                "I dunno how they managed to <color=\"yellow\">pump all the water out</color>...",
                "But it's a pretty sweet place to live if you need spare parts.",
                "Problem is, there's an Oldhead blocking off the <color=\"yellow\">abandoned factory</color>.",
                "If <color=\"yellow\">the DJ</color> was here, he could probably talk him down.",
                "Or maybe my sister has some parts I could use...",
                "Annnyway...",
                "You can borrow this kart while I get mine running again!",
                "I'm pretty sure it still works!"
            };

            private RevetteManager manager;
            private RevlineVellaIntroSequence sequence;
            private Phase phase;
            private float time;
            private float shotClock;
            private int index;
            private bool voicePlayed;
            private Canvas canvas;
            private Image fade;
            private AssetBundle introBundle;
            private GameObject introCards;
            private readonly List<CanvasGroup> cards = new List<CanvasGroup>();
            private readonly List<CanvasGroup> cardExtras = new List<CanvasGroup>();
            private CanvasGroup logo;
            private AudioSource voice;
            private GameObject cameraObject;
            private Camera cameraComponent;
            private readonly List<GameObject> actors = new List<GameObject>();
            private readonly Transform[] shotStarts = new Transform[3];
            private readonly Transform[] shotMids = new Transform[3];
            private readonly Transform[] shotEnds = new Transform[3];
            private readonly float[][] shotDistances = new float[ShotCount][];
            private Actor revetteWalker;
            private Actor playerWalker;
            private Vector3 walkStart;
            private Vector3 walkForward;
            private Vector3 walkRight;
            private RevlineVellaIntro sceneIntro;
            private RevlineNPCSpot revetteSpot;
            private RevlineNpc revette;
            private AnimationClip revetteIdle;
            private Transform revetteHead;
            private DrivableCar kart;
            private bool musicHeld;
            private bool musicPlaying;
            private bool kartPanActive;
            private float kartPanTime;
            private Vector3 panFromPosition;
            private Quaternion panFromRotation;
            private Vector3 panToPosition;
            private Quaternion panToRotation;
            private bool finished;
            private Coroutine startRoutine;
            private float skipHeld;
            private bool volumeLowered;
            private float skipFadeFrom;
            private float skipCardAlpha;
            private CanvasGroup skipCard;
            private float skipLogoAlpha;
            private readonly List<AudioSource> mutedAmbience = new List<AudioSource>();

            internal void Initialize(RevetteManager owner)
            {
                manager = owner;
                CreateCanvas();
                SetFade(1f);
                MuteAmbience();
                musicHeld = true;
                RevlineRaceEvents.RaiseCreditsMusicRequested(CreditsMusicRequest.Hold);
            }

            internal bool HidesRevette => phase >= Phase.Cards && phase < Phase.Hideout;

            internal void Play()
            {
                if (startRoutine == null && sequence == null)
                    startRoutine = StartCoroutine(StartWhenReady());
            }

            private System.Collections.IEnumerator StartWhenReady()
            {
                while (CustomSequenceHandler.instance == null)
                    yield return null;
                startRoutine = null;
                if (finished || phase != Phase.Waiting || sequence != null)
                    yield break;
                if (!HasFlag(VellaIntroSeen))
                    ClearVellaGraffiti();
                var controller = CarController.Instance;
                if (controller != null && controller.CurrentCar != null)
                    controller.ExitCar();
                sequence = new RevlineVellaIntroSequence(this);
                CustomSequenceHandler.instance.StartEnteringSequence(sequence, null, true, true, true, false, true, true, false, false);
            }

            internal void Begin(CustomSequence introSequence)
            {
                try
                {
                    sceneIntro = FindObjectOfType<RevlineVellaIntro>();
                    revetteSpot = manager.GetSpot(RevlineNPCSpotId.Revette);
                    MuteAmbience();
                    CreateCamera();
                    introSequence.SetCamera(cameraObject);
                    ResolveShots();
                    SpawnWalkers();
                    SpawnStandIns();
                    if (manager.vellaRevette != null)
                        manager.vellaRevette.gameObject.SetActive(false);
                    CustomSequenceHandler.instance.disabledExit = true;
                }
                catch (Exception exception)
                {
                    manager.logger.LogError("Vella intro failed to start: " + exception);
                    introSequence.ExitSequence(0f);
                    return;
                }
                phase = Phase.Cards;
                time = 0f;
                index = 0;
                voicePlayed = false;
                if (cards.Count > 0)
                    ShowCard(0);
                else
                    BeginShots();
            }

            internal void End()
            {
                if (finished)
                    return;
                finished = true;
                LowerVolume(false);
                SetFlag(VellaIntroSeen);
                LetMusicFinish();
                RestoreRevette();
                var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
                if (revetteSpot != null && revetteSpot.PlayerSnapPosition != null && player != null)
                    WorldHandler.instance.PlaceCurrentPlayerAt(revetteSpot.PlayerSnapPosition.position, revetteSpot.PlayerSnapPosition.rotation, true);
                var controller = CarController.Instance;
                if (kart != null && controller != null && player != null)
                {
                    if (controller.CurrentCar != null)
                        controller.ExitCar();
                    kart.SetExternalFreeze(false);
                    controller.EnterCar(kart);
                    kart = null;
                }
                Cleanup();
                if (manager.vellaIntro == this)
                    manager.vellaIntro = null;
                RefreshNpcVisibility();
                Destroy(gameObject);
            }

            internal void Abort()
            {
                if (finished)
                    return;
                finished = true;
                LowerVolume(false);
                ReleaseMusic();
                RestoreRevette();
                Cleanup();
                RefreshNpcVisibility();
                Destroy(gameObject);
            }

            private void Cleanup()
            {
                UnmuteAmbience();
                foreach (var actor in actors)
                {
                    if (actor != null)
                        Destroy(actor);
                }
                actors.Clear();
                if (kart != null)
                    Destroy(kart.gameObject);
                kart = null;
                if (cameraObject != null)
                    Destroy(cameraObject);
                cameraObject = null;
                cards.Clear();
                cardExtras.Clear();
                logo = null;
                if (introCards != null)
                    Destroy(introCards);
                introCards = null;
                if (introBundle != null)
                    introBundle.Unload(true);
                introBundle = null;
            }

            private void MuteAmbience()
            {
                var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
                if (audioManager == null)
                    return;
                if (audioManager.ambienceAudioSources != null)
                {
                    foreach (var source in audioManager.ambienceAudioSources)
                        MuteSource(source);
                }
                var ambienceIndex = (int)CarAudioSource.AudioTypes.Ambience;
                var ambienceGroup = audioManager.mixerGroups != null && audioManager.mixerGroups.Length > ambienceIndex ? audioManager.mixerGroups[ambienceIndex] : null;
                if (ambienceGroup == null)
                    return;
                foreach (var source in FindObjectsOfType<AudioSource>())
                {
                    if (source.outputAudioMixerGroup == ambienceGroup)
                        MuteSource(source);
                }
            }

            private void MuteSource(AudioSource source)
            {
                if (source == null || source.mute || mutedAmbience.Contains(source))
                    return;
                source.mute = true;
                mutedAmbience.Add(source);
            }

            private void UnmuteAmbience()
            {
                foreach (var source in mutedAmbience)
                {
                    if (source != null)
                        source.mute = false;
                }
                mutedAmbience.Clear();
            }

            private void LowerVolume(bool lower)
            {
                var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
                if (volumeLowered == lower || audioManager == null)
                    return;
                volumeLowered = lower;
                if (lower)
                    audioManager.StartTemporarilyLowerVolume(Core.Instance);
                else
                    audioManager.StopTemporarilyLowerVolume(Core.Instance);
            }

            private void ReleaseMusic()
            {
                if (!musicHeld && !musicPlaying)
                    return;
                musicHeld = false;
                musicPlaying = false;
                RevlineRaceEvents.RaiseCreditsMusicRequested(CreditsMusicRequest.Cancel);
            }

            private void LetMusicFinish()
            {
                if (!musicHeld && !musicPlaying)
                    return;
                musicHeld = false;
                musicPlaying = false;
                introMusicLingering = true;
                RevlineRaceEvents.RaiseCreditsMusicRequested(CreditsMusicRequest.LetFinish);
            }

            private void StartMusic()
            {
                if (musicPlaying)
                    return;
                musicHeld = false;
                musicPlaying = true;
                RevlineRaceEvents.RaiseCreditsMusicChanged(true);
            }

            private void RestoreRevette()
            {
                if (revette == null)
                    return;
                revette.ResetIdleClip(revetteIdle);
                revette = null;
            }

            private void Update()
            {
                var paused = Core.Instance != null && Core.Instance.IsCorePaused;
                if (canvas != null && canvas.enabled == paused)
                    canvas.enabled = !paused;
                if (paused || finished)
                    return;
                var delta = Time.deltaTime;
                time += delta;
                UpdateSkip(delta);
                switch (phase)
                {
                    case Phase.Waiting:
                        if (sequence == null && time >= WaitTimeout)
                        {
                            if (manager.vellaIntro == this)
                                manager.vellaIntro = null;
                            Abort();
                        }
                        break;
                    case Phase.Cards:
                        UpdateCards();
                        break;
                    case Phase.Shots:
                        shotClock += delta;
                        UpdateShots();
                        break;
                    case Phase.Walk:
                        UpdateWalk(delta);
                        if (time >= WalkDuration)
                            BeginRise();
                        break;
                    case Phase.Rise:
                        UpdateWalk(delta);
                        UpdateRise();
                        break;
                    case Phase.Skipping:
                        var skipped = Mathf.Clamp01(time / SkipFade);
                        SetFade(Mathf.Max(skipFadeFrom, skipped));
                        if (skipCard != null)
                            skipCard.alpha = skipCardAlpha * (1f - skipped);
                        SetLogo(skipLogoAlpha * (1f - skipped));
                        if (time >= SkipFade)
                            BeginHideout();
                        break;
                    case Phase.Hideout:
                        SetFade(1f - Mathf.Clamp01((time - HideoutBlack) / HideoutFadeIn));
                        if (time >= HideoutBlack + HideoutFadeIn)
                            BeginDialogue();
                        break;
                    case Phase.Dialogue:
                        UpdateKartPan(delta);
                        break;
                }
            }

            private void LateUpdate()
            {
                if (finished)
                    return;
                if (revetteWalker != null && playerWalker != null)
                {
                    LookAt(revetteWalker, Head(playerWalker));
                    LookAt(playerWalker, Head(revetteWalker));
                }
                else if (playerWalker != null && revetteHead != null)
                    LookAt(playerWalker, revetteHead);
            }

            private void UpdateSkip(float delta)
            {
                if (phase < Phase.Cards || phase > Phase.Rise)
                    return;
                var gameInput = Core.Instance != null ? Core.Instance.GameInput : null;
                skipHeld = gameInput != null && gameInput.GetButtonHeld(SkipButton, 0) ? skipHeld + delta : 0f;
                if (skipHeld < SkipHoldTime)
                    return;
                skipFadeFrom = fade != null && fade.enabled ? fade.color.a : 0f;
                skipCard = phase == Phase.Cards && index < cards.Count ? cards[index] : null;
                skipCardAlpha = skipCard != null ? skipCard.alpha : 0f;
                skipLogoAlpha = logo != null ? logo.alpha : 0f;
                StartMusic();
                phase = Phase.Skipping;
                time = 0f;
            }

            private void UpdateCards()
            {
                var card = cards[index];
                var length = CardGap + CardFade * 2f + (index < CardHolds.Length ? CardHolds[index] : DefaultCardHold);
                var shown = time - CardGap;
                if (shown >= 0f && !voicePlayed)
                {
                    voicePlayed = true;
                    PlayVoice(index < CardVoices.Length ? CardVoices[index] : null);
                }
                card.alpha = shown < 0f ? 0f : Mathf.Min(Mathf.Clamp01(shown / CardFade), Mathf.Clamp01((length - time) / CardFade));
                var extra = cardExtras[index];
                if (extra != null)
                    extra.alpha = Mathf.Clamp01((shown - CardFade - (index < CardExtraDelays.Length ? CardExtraDelays[index] : 0f)) / CardFade);
                if (time < length)
                    return;
                card.alpha = 0f;
                if (index + 1 < cards.Count)
                {
                    ShowCard(index + 1);
                    return;
                }
                BeginShots();
            }

            private void ShowCard(int cardIndex)
            {
                index = cardIndex;
                time = 0f;
                voicePlayed = false;
                cards[cardIndex].alpha = 0f;
                if (cardExtras[cardIndex] != null)
                    cardExtras[cardIndex].alpha = 0f;
            }

            private void BeginShots()
            {
                StartMusic();
                phase = Phase.Shots;
                time = 0f;
                shotClock = 0f;
                index = NextShot(-1);
                if (index < 0)
                {
                    BeginWalk();
                    SetFade(0f);
                    return;
                }
                UpdateShots();
            }

            private void UpdateShots()
            {
                SetFade(1f - Mathf.Clamp01(shotClock / ShotFadeIn));
                var duration = ShotDuration;
                if (time >= duration)
                {
                    var next = NextShot(index);
                    if (next < 0)
                    {
                        SetFade(0f);
                        BeginWalk();
                        return;
                    }
                    index = next;
                    time -= duration;
                }
                var t = ShotPercent(index, Mathf.Clamp01(time / ShotDuration));
                var start = shotStarts[index];
                var end = shotEnds[index];
                var mid = shotMids[index];
                var from = start.rotation.eulerAngles;
                var to = end.rotation.eulerAngles;
                if (mid != null)
                {
                    var through = mid.rotation.eulerAngles;
                    cameraObject.transform.SetPositionAndRotation(CurvePoint(start.position, mid.position, end.position, t),
                        Quaternion.Euler(CurveAngle(from.x, through.x, to.x, t), CurveAngle(from.y, through.y, to.y, t), CurveAngle(from.z, through.z, to.z, t)));
                    return;
                }
                cameraObject.transform.SetPositionAndRotation(Vector3.Lerp(start.position, end.position, t),
                    Quaternion.Euler(Mathf.LerpAngle(from.x, to.x, t), Mathf.LerpAngle(from.y, to.y, t), Mathf.LerpAngle(from.z, to.z, t)));
            }

            private int NextShot(int after)
            {
                for (var i = after + 1; i < shotStarts.Length; i++)
                {
                    if (shotStarts[i] != null && shotEnds[i] != null)
                        return i;
                }
                return -1;
            }

            private void BeginWalk()
            {
                phase = Phase.Walk;
                time = 0f;
                cameraComponent.fieldOfView = DefaultFieldOfView;
                SetVisible(revetteWalker, true);
                SetVisible(playerWalker, true);
                PlayState(revetteWalker, WalkHash);
                PlayState(playerWalker, WalkHash, WalkOffset);
                UpdateWalk(0f);
            }

            private void UpdateWalk(float delta)
            {
                var step = walkForward * (WalkSpeed * delta);
                if (revetteWalker != null)
                    revetteWalker.Root.transform.position += step;
                if (playerWalker != null)
                    playerWalker.Root.transform.position += step;
                walkStart += step;
                if (phase != Phase.Walk)
                    return;
                var focus = walkStart + Vector3.up * 1.2f;
                var position = walkStart - walkForward * 5f + Vector3.up * 1.9f;
                cameraObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus + walkForward * 4f - position, Vector3.up));
            }

            private void BeginRise()
            {
                phase = Phase.Rise;
                time = 0f;
            }

            private void UpdateRise()
            {
                var rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / RiseDuration));
                var focus = walkStart + walkForward * 4f + Vector3.up * (1.2f + 30f * rise);
                var position = walkStart - walkForward * 5f + Vector3.up * (1.9f + 1.5f * rise);
                cameraObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position, Vector3.up));
                var logoTime = time - LogoStart;
                var logoEnd = LogoFade * 2f + LogoHold;
                var alpha = logoTime < 0f ? 0f : Mathf.Min(Mathf.Clamp01(logoTime / LogoFade), Mathf.Clamp01((logoEnd - logoTime) / LogoFade));
                SetLogo(alpha);
                var blackStart = LogoStart + logoEnd;
                SetFade(Mathf.Clamp01((time - blackStart) / BlackFade));
                if (time >= blackStart + BlackFade)
                    BeginHideout();
            }

            private void BeginHideout()
            {
                SetLogo(0f);
                foreach (var card in cards)
                    card.alpha = 0f;
                SetFade(1f);
                LetMusicFinish();
                phase = Phase.Hideout;
                time = 0f;
                if (revetteWalker != null)
                {
                    actors.Remove(revetteWalker.Root);
                    Destroy(revetteWalker.Root);
                    revetteWalker = null;
                }
                SpawnKart();
                revette = manager.vellaRevette;
                if (revette != null)
                {
                    revette.gameObject.SetActive(true);
                    revetteIdle = revette.IdleClip;
                    revetteHead = revette.Head;
                    RevetteHeadLook.Speaker = revette.gameObject;
                }
                var snap = revetteSpot != null ? revetteSpot.PlayerSnapPosition : null;
                if (snap != null)
                {
                    if (playerWalker != null)
                    {
                        playerWalker.Root.transform.SetPositionAndRotation(snap.position, snap.rotation);
                        SetVisible(playerWalker, true);
                        PlayState(playerWalker, IdleHash);
                    }
                    WorldHandler.instance.PlaceCurrentPlayerAt(snap.position, snap.rotation, true);
                }
                SetShot(revetteSpot);
            }

            private void BeginDialogue()
            {
                phase = Phase.Dialogue;
                SetFade(0f);
                LowerVolume(true);
                var handler = CustomSequenceHandler.instance;
                if (handler != null)
                {
                    handler.disabledExit = false;
                    handler.skipTextActiveState = SequenceHandler.SkipState.NOT_SKIPPABLE;
                }
                var skipText = Core.Instance.UIManager.effects.skipText;
                if (skipText != null)
                    skipText.alpha = 0f;
                CustomDialogue first = null;
                CustomDialogue last = null;
                for (var i = 0; i < Lines.Length; i++)
                {
                    var line = i;
                    var dialogue = new CustomDialogue(Speaker, Lines[i]);
                    dialogue.OnDialogueBegin = () => OnLine(line);
                    if (first == null)
                        first = dialogue;
                    else
                        last.NextDialogue = dialogue;
                    last = dialogue;
                }
                last.EndSequenceOnFinish = true;
                sequence.StartDialogue(first, 0.25f);
            }

            private void OnLine(int line)
            {
                switch (line)
                {
                    case 0:
                        PlayVoice("rva-letsgo");
                        break;
                    case 4:
                        SetShot(manager.GetSpot(RevlineNPCSpotId.Oldhead));
                        break;
                    case 5:
                        SetShot(manager.GetSpot(RevlineNPCSpotId.DJ));
                        break;
                    case 6:
                        SetShot(manager.GetSpot(RevlineNPCSpotId.Celine) ?? manager.GetQuestSpot(1));
                        break;
                    case 7:
                        SetShot(revetteSpot);
                        if (revette != null)
                            manager.PlayStoryIdle(revette, "presentingIdle");
                        break;
                    case 8:
                        PlayVoice("rva-tada");
                        BeginKartPan();
                        break;
                }
            }

            private void BeginKartPan()
            {
                if (kart == null)
                    return;
                panFromPosition = cameraObject.transform.position;
                panFromRotation = cameraObject.transform.rotation;
                var target = kart.transform.position + Vector3.up * 0.55f;
                var away = panFromPosition - target;
                panToPosition = target + away.normalized * Mathf.Max(3f, away.magnitude * 0.65f) + Vector3.up * 0.4f;
                panToRotation = Quaternion.LookRotation(target - panToPosition, Vector3.up);
                kartPanTime = 0f;
                kartPanActive = true;
            }

            private void UpdateKartPan(float delta)
            {
                if (!kartPanActive)
                    return;
                kartPanTime += delta;
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(kartPanTime / KartPanDuration));
                cameraObject.transform.SetPositionAndRotation(Vector3.Lerp(panFromPosition, panToPosition, t), Quaternion.Slerp(panFromRotation, panToRotation, t));
                if (kartPanTime >= KartPanDuration)
                    kartPanActive = false;
            }

            private void SetShot(RevlineNPCSpot spot)
            {
                kartPanActive = false;
                if (spot == null || spot.NPCPosition == null)
                    return;
                var sceneCamera = spot.CutsceneCamera;
                if (sceneCamera != null)
                {
                    cameraObject.transform.SetPositionAndRotation(sceneCamera.position, sceneCamera.rotation);
                    var source = sceneCamera.GetComponent<Camera>();
                    cameraComponent.fieldOfView = source != null ? source.fieldOfView : DefaultFieldOfView;
                    return;
                }
                var npc = spot.NPCPosition;
                var snap = spot.PlayerSnapPosition != null ? spot.PlayerSnapPosition.position : npc.position + npc.rotation * new Vector3(0.35f, 0f, 1.45f);
                var target = (npc.position + snap) * 0.5f + Vector3.up * 1.35f;
                var position = target + npc.forward * 2.25f - npc.right * 1.4f + Vector3.up * 0.45f;
                cameraObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
                cameraComponent.fieldOfView = DefaultFieldOfView;
            }

            private void ResolveShots()
            {
                foreach (var candidate in FindObjectsOfType<Transform>())
                {
                    var name = candidate.name;
                    if (TryGetShotIndex(name, "VELLAINTROSTART", out var start))
                        shotStarts[start] = candidate;
                    else if (TryGetShotIndex(name, "VELLAINTROMID", out var mid))
                        shotMids[mid] = candidate;
                    else if (TryGetShotIndex(name, "VELLAINTROEND", out var end))
                        shotEnds[end] = candidate;
                }
                for (var i = 0; i < ShotCount; i++)
                    MeasureShot(i);
            }

            private void MeasureShot(int shot)
            {
                if (shotStarts[shot] == null || shotEnds[shot] == null)
                    return;
                var distances = shotDistances[shot] ?? (shotDistances[shot] = new float[ShotSamples + 1]);
                var previous = ShotPoint(shot, 0f);
                for (var i = 1; i <= ShotSamples; i++)
                {
                    var point = ShotPoint(shot, (float)i / ShotSamples);
                    distances[i] = distances[i - 1] + Vector3.Distance(previous, point);
                    previous = point;
                }
            }

            private Vector3 ShotPoint(int shot, float t)
            {
                var start = shotStarts[shot].position;
                var end = shotEnds[shot].position;
                return shotMids[shot] != null ? CurvePoint(start, shotMids[shot].position, end, t) : Vector3.Lerp(start, end, t);
            }

            private float ShotPercent(int shot, float progress)
            {
                var distances = shotDistances[shot];
                var target = progress * distances[ShotSamples];
                var i = 1;
                while (i < ShotSamples && distances[i] < target)
                    i++;
                var span = distances[i] - distances[i - 1];
                return (i - 1 + (span > 0f ? Mathf.Clamp01((target - distances[i - 1]) / span) : 0f)) / ShotSamples;
            }

            private static bool TryGetShotIndex(string name, string prefix, out int shot)
            {
                shot = -1;
                if (name.Length != prefix.Length + 1 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return false;
                shot = name[prefix.Length] - '1';
                return shot >= 0 && shot < ShotCount;
            }

            private void SpawnWalkers()
            {
                var start = sceneIntro != null ? sceneIntro.WalkStart : null;
                if (start == null && WorldHandler.instance != null && WorldHandler.instance.stageEntrySpawner != null)
                    start = WorldHandler.instance.stageEntrySpawner.transform;
                if (start == null)
                    return;
                walkStart = start.position;
                walkForward = Vector3.ProjectOnPlane(start.forward, Vector3.up).normalized;
                if (walkForward.sqrMagnitude < 0.0001f)
                    walkForward = Vector3.forward;
                walkRight = Vector3.Cross(Vector3.up, walkForward);
                var rotation = Quaternion.LookRotation(walkForward, Vector3.up);
                var anchor = new GameObject("Vella Intro Walk Spot").transform;
                anchor.SetPositionAndRotation(walkStart - walkRight * WalkSpacing, rotation);
                revetteWalker = SpawnActor("Revette Intro Walker", RevetteCharacter.Get(), 0, anchor);
                SetVisible(revetteWalker, false);
                var player = WorldHandler.instance.GetCurrentPlayer();
                if (player != null)
                {
                    anchor.position = walkStart + walkRight * WalkSpacing;
                    playerWalker = SpawnActor("Player Intro Walker", player.character, GetOutfit(player.character), anchor);
                    SetVisible(playerWalker, false);
                }
                Destroy(anchor.gameObject);
            }

            private void SpawnStandIns()
            {
                if (manager.FindActiveNpc("Oldhead NPC") == null)
                    SpawnActor("Oldhead Intro Stand-In", RevetteCharacter.GetOldhead(), 0, Npc(manager.GetSpot(RevlineNPCSpotId.Oldhead)));
                if (manager.FindActiveNpc("DJ Cyber NPC") == null)
                    SpawnActor("DJ Intro Stand-In", Characters.dj, 0, Npc(manager.GetSpot(RevlineNPCSpotId.DJ)));
                if (manager.FindActiveNpc("Celine NPC") == null)
                    SpawnActor("Celine Intro Stand-In", RevetteCharacter.GetCeline(), 0, Npc(manager.GetSpot(RevlineNPCSpotId.Celine) ?? manager.GetQuestSpot(1)));
            }

            private static Transform Npc(RevlineNPCSpot spot) => spot != null ? spot.NPCPosition : null;

            private Actor SpawnActor(string name, Characters character, int outfit, Transform spot)
            {
                var root = manager.CreateIntroActor(name, character, outfit, spot, out var visual);
                if (root == null)
                    return null;
                actors.Add(root);
                return new Actor { Root = root, Visual = visual };
            }

            private static int GetOutfit(Characters character)
            {
                var saveManager = Core.Instance != null ? Core.Instance.SaveManager : null;
                var slot = saveManager != null ? saveManager.CurrentSaveSlot : null;
                var progress = slot != null ? slot.GetCharacterProgress(character) : null;
                return progress != null ? progress.outfit : 0;
            }

            private void SpawnKart()
            {
                var spot = sceneIntro != null && sceneIntro.KartSnapPosition != null ? sceneIntro.KartSnapPosition : GetRevetteKartSnap(manager.GetSpot(RevlineNPCSpotId.Revette));
                var entry = CarDatabase.PreferredRevKartEntry ?? CarDatabase.CanonicalRevKartEntry;
                if (entry == null)
                    return;
                CarController.Config?.RefreshFavoriteColor();
                var carObject = RevlineCarFactory.Instantiate(entry);
                if (carObject == null)
                    return;
                if (spot != null)
                    carObject.transform.SetPositionAndRotation(spot.position, spot.rotation);
                else
                    carObject.transform.SetPositionAndRotation(DefaultRevetteKartSnapPosition, DefaultRevetteKartSnapRotation);
                kart = carObject.GetComponent<DrivableCar>();
                if (kart == null)
                {
                    Destroy(carObject);
                    return;
                }
                kart.Initialize();
                var recolorable = kart.GetComponent<RecolorableCar>();
                if (recolorable != null)
                    recolorable.ApplySavedRecolor();
                kart.SetExternalFreeze(true);
            }

            private static void SetVisible(Actor actor, bool visible)
            {
                if (actor != null && actor.Root != null)
                    actor.Root.SetActive(visible);
            }

            private static void PlayState(Actor actor, int state, float offset = 0f)
            {
                var animator = actor != null && actor.Visual != null ? actor.Visual.anim : null;
                if (animator != null && animator.HasState(0, state))
                    animator.Play(state, 0, offset);
            }

            private static Transform Head(Actor actor) => actor != null && actor.Visual != null ? actor.Visual.head : null;

            private static void LookAt(Actor actor, Transform target)
            {
                var head = Head(actor);
                if (head == null || target == null)
                    return;
                var body = actor.Root.transform;
                var toTarget = target.position - head.position;
                var flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
                if (flat.sqrMagnitude < 0.0001f)
                    return;
                var yaw = Mathf.Clamp(Vector3.SignedAngle(body.forward, flat, Vector3.up), -65f, 65f);
                var pitch = Mathf.Clamp(Mathf.Atan2(toTarget.y, flat.magnitude) * Mathf.Rad2Deg, -35f, 35f);
                head.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, body.right) * head.rotation;
            }

            private static Vector3 CurvePoint(Vector3 start, Vector3 mid, Vector3 end, float t)
            {
                var control = mid * 2f - (start + end) * 0.5f;
                return Vector3.Lerp(Vector3.Lerp(start, control, t), Vector3.Lerp(control, end, t), t);
            }

            private static float CurveAngle(float start, float mid, float end, float t)
            {
                var control = mid + Mathf.DeltaAngle(start + Mathf.DeltaAngle(start, end) * 0.5f, mid);
                return Mathf.LerpAngle(Mathf.LerpAngle(start, control, t), Mathf.LerpAngle(control, end, t), t);
            }

            private void CreateCamera()
            {
                cameraObject = new GameObject("Vella Intro Camera");
                cameraObject.SetActive(false);
                cameraComponent = cameraObject.AddComponent<Camera>();
                cameraComponent.fieldOfView = DefaultFieldOfView;
                cameraObject.AddComponent<AudioListener>();
                cameraObject.AddComponent<CameraRegisterer>();
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;
                voice.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            }

            private void PlayVoice(string clipName)
            {
                var clip = clipName != null ? RevlineSfx.Get(clipName) : null;
                if (clip != null && voice != null)
                    voice.PlayOneShot(clip, 1.75f);
            }

            private void CreateCanvas()
            {
                var canvasObject = new GameObject("Vella Intro Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasObject.transform.SetParent(transform, false);
                canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 100;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                fade = CreateImage("Fade", canvasObject.transform);
                Stretch(fade.rectTransform);
                fade.color = Color.black;
                LoadIntroCards(canvasObject.transform);
                fade.transform.SetAsFirstSibling();
            }

            private void LoadIntroCards(Transform parent)
            {
                var path = ResolveBundlePath();
                if (path == null)
                {
                    Debug.LogWarning("[Revline] Vella intro bundle '" + BundleName + "' was not found in assets/gfx.");
                    return;
                }
                introBundle = AssetBundle.LoadFromFile(path);
                var prefab = introBundle != null ? introBundle.LoadAsset<GameObject>(PrefabPath) : null;
                if (prefab == null)
                {
                    Debug.LogWarning("[Revline] Vella intro prefab '" + PrefabPath + "' could not be loaded from " + path + ".");
                    return;
                }
                introCards = Instantiate(prefab, parent, false);
                var font = IntroFont?.Invoke();
                foreach (var text in introCards.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (font != null)
                        text.font = font;
                    text.ForceMeshUpdate(true, true);
                }
                var root = introCards.transform;
                for (var i = 0; i < root.childCount; i++)
                {
                    var child = root.GetChild(i);
                    if (child.name == "Logo")
                        logo = HiddenGroup(child);
                    else if (child.name.StartsWith("Card", StringComparison.Ordinal))
                    {
                        cards.Add(HiddenGroup(child));
                        var extra = child.Find("Extra");
                        cardExtras.Add(extra != null ? HiddenGroup(extra) : null);
                    }
                }
            }

            private static CanvasGroup HiddenGroup(Transform target)
            {
                var group = target.GetComponent<CanvasGroup>();
                if (group == null)
                    group = target.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
                target.gameObject.SetActive(true);
                return group;
            }

            private void SetLogo(float alpha)
            {
                if (logo != null)
                    logo.alpha = alpha;
            }

            private static Image CreateImage(string name, Transform parent)
            {
                var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
                image.transform.SetParent(parent, false);
                image.raycastTarget = false;
                return image;
            }

            private static void Stretch(RectTransform rect)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }

            private void SetFade(float alpha)
            {
                if (fade == null)
                    return;
                fade.color = new Color(0f, 0f, 0f, alpha);
                fade.enabled = alpha > 0f;
            }

            private static string ResolveBundlePath()
            {
                var directories = new[]
                {
                    Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty, "assets", "gfx"),
                    Path.Combine(BepInEx.Paths.PluginPath ?? string.Empty, "assets", "gfx")
                };
                foreach (var directory in directories)
                {
                    var path = Path.Combine(directory, BundleName);
                    if (File.Exists(path))
                        return path;
                    if (File.Exists(path + ".bundle"))
                        return path + ".bundle";
                }
                return null;
            }

            private void OnDestroy()
            {
                if (!finished)
                {
                    finished = true;
                    LowerVolume(false);
                    ReleaseMusic();
                    Cleanup();
                }
            }
        }
    }

    internal sealed class RevlineVellaIntroSequence : CustomSequence
    {
        private readonly RevetteManager.VellaIntroPlayer intro;

        internal RevlineVellaIntroSequence(RevetteManager.VellaIntroPlayer introPlayer)
        {
            intro = introPlayer;
        }

        public override void Play()
        {
            base.Play();
            intro.Begin(this);
        }

        public override void Stop()
        {
            base.Stop();
            intro.End();
        }
    }
}
