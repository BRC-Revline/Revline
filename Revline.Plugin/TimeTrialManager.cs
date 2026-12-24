using Revline.Common;
using Revline.AllCityNetwork;
using Revline.Common.WhipRemix;
using Revline.Plugin.Ghost;
using Revline.CPURacer;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private const int DefaultTotalLaps = 3;
        private const int MinimumTotalLaps = 2;
        private const int MaximumTotalLaps = 9;
        private const float RacePositionPulseDuration = 0.18f;
        internal const float RacePositionChangeDelay = OnlineRaceManager.RacePositionChangeDelay;
        private const bool DebugUIPlacement = false;
        private const float CountdownDuration = 3f;
        private const float RevStageOneTarget = 0.46f;
        private const float RevStageTwoTarget = 0.7f;
        private const float RevStageThreeTarget = 1f;
        private const float RevBoostThreshold = 0.34f;
        private const float RevFillStepMinimum = 0.47f;
        private const float RevFillStepMaximum = 6.4f;
        private const float RevDecayStepMinimum = 0.47f;
        private const float RevDecayStepMaximum = 1.83f;
        private const float RevLockedDecayStepMaximum = 5.49f;
        private const float RevReleaseCooldownDuration = 0.256f;
        private const float RevEmptyCooldownDuration = 0.192f;
        private const float RevOverTimeLimit = 0.192f;
        private const float RevProgressIdleTimeout = 0.192f;
        private const float GoDisplayDuration = 0.75f;
        private const float CountdownPopDuration = 0.14f;
        private const float CountdownBaseScale = 2f;
        private const float CountdownPopScale = 2.28f;
        private const float GoBaseScale = 4f;
        private const float GoPopScale = 4.48f;
        private const float CountdownOutlineScale = 1.7f;
        private const float GoOutlineScale = 2.55f;
        private const float GoShadowScale = 1.7f;
        private const string RacePositionSuffixMaterialName = "RevlineRacePositionSuffix";
        private const string LapLabelMaterialName = "RevlineLapLabel";
        private const string LapValuePrefix = "<size=63%><material=\"" + LapLabelMaterialName + "\"><cspace=3>Lap</cspace><space=0.08em>:</material></size><space=0.46em>";
        private static readonly string[] RacePositionTexts = CreateRacePositionTexts("st", "nd", "rd", "th", "th", "th", "th", "th");
        private const float MaximumTime = 599.59f;
        private const bool ReplayModeGhost = false;
        private const float LapBannerSlideDuration = 0.32f;
        private const float LapBannerHoldDuration = 0.5f;
        private const float RaceFinishBannerHoldDuration = 2f;
        private const float GhostBlockedMessageY = -40f;
        private const float RaceFinishMessageY = -24f;
        private const float CenterMessageStep = 40f;
        private const float LapBannerTargetOffset = 22f;
        private const float LapBannerStartOffset = 1120f;
        private const float LapDifferenceTargetScale = 1f;
        private const float LapDifferenceStartScale = 0.18f;
        private const float LapDifferenceBannerYOffset = -66f;
        private const float WrongWayRegressionDistance = 30f;
        private const float WrongWayForwardReleaseDistance = 0.25f;
        private const float WrongWayProgressEpsilon = 0.00015f;
        private const float WrongWayMaximumFrameDistance = 20f;
        private const float WrongWayFlashPeriod = 0.5f;
        private const float WrongWayFlashVisibleDuration = 0.3f;
        private const float WrongWaySfxDelay = 0.5f;
        private const float WrongWayFacingReleaseDot = 0.35f;
        private const float RaceSplineRouteSwitchPenaltySquared = 0.25f;
        private const float RaceSplineRouteSwitchDelay = 0.4f;
        private const float RaceSplineRouteReleaseDistanceSquared = 225f;
        private const float RaceSplineProgressContinuityLimit = 0.08f;
        private static TimeTrialManager _instance;

        // Race State
        private readonly List<float> _lapTimes = new List<float>();
        private readonly List<Collider> _checkpointColliders = new List<Collider>();
        private struct RaceBannerItem
        {
            public string Message;
            public int Place;
            public bool PlainWhite;
            public bool LightningHitEveryone;
        }

        private readonly List<RaceSplineRoute> _raceSplineRoutes = new List<RaceSplineRoute>();
        private readonly List<float> _ghostCumulativeLapSplits = new List<float>();
        private DrivableCar _car;
        private float _countdownTimer;
        private int _countdownStartStage;
        private float _goTimer;
        private float _raceTimer;
        private float _lapStartTime;
        private float _startCharge;
        private int _currentCheckpoint;
        private int _checkpointCount;
        private int _completedLaps;
        private bool _onlineRaceCheckpointValidationFailed;
        private int _totalLaps = DefaultTotalLaps;
        private bool _active;
        private bool _counting;
        private bool _raceStarted;
        private bool _overRevved;
        private bool _revInputHeld;
        private bool _revInputHeldPrevious;
        private bool _revLockedOut;
        private bool _revPedalHeldLockout;
        private bool _revDecayLockout;
        private bool _revChargeActive;
        private bool _revReleasedAboveAccel;
        private int _revStage;
        private float _revTarget;
        private float _revOverTimer;
        private float _revReleaseCooldown;
        private float _revEmptyCooldown;
        private float _revProgressIdleTimer;
        private bool _finished;

        // Race UI
        private Canvas _timeTrialCanvas;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _timerText;
        private TextMeshProUGUI _lapLabelText;
        private TextMeshProUGUI _lapValueText;
        private readonly TextMeshProUGUI[] _splitLabelTexts = new TextMeshProUGUI[MaximumTotalLaps];
        private readonly TextMeshProUGUI[] _splitTimeTexts = new TextMeshProUGUI[MaximumTotalLaps];
        private TextMeshProUGUI _centerText;
        private TextMeshProUGUI _lapBannerLeftText;
        private TextMeshProUGUI _lapBannerRightText;
        private Coroutine _lapBannerCoroutine;
        private bool _quickRetryQueued;
        private static TMP_FontAsset _plasticFont;
        private static bool _plasticFontLoadAttempted;

        // Race SFX
        private AudioSource _timeTrialSfxSource;
        private AudioSource _lapVoiceSfxSource;
        private int _lastCountdownNumber;
        private float _countdownPopTimer;
        private bool _finishSfxPlayed;
        private bool _rvaExtendedCountdown;

        // Ghost
        private readonly RevlineGhostRecorder _ghostRecorder = new RevlineGhostRecorder();
        private readonly List<RevlineGhostPlayer> _ghostPlayers = new List<RevlineGhostPlayer>();
        private readonly List<RevlineGhost> _selectedGhosts = new List<RevlineGhost>();
        private readonly List<MinimapMarkerInfo> _ghostMinimapMarkers = new List<MinimapMarkerInfo>();
        private bool _ghostSaveBlocked;
        private bool _personalBestAtStartValid;
        private float _personalBestTimeAtStart;
        private TextMeshProUGUI _ghostBlockedText;
        private TextMeshProUGUI _lapDifferenceText;
        private TextMeshProUGUI _racePositionText;
        private int _racePositionDisplayed = -1;
        private int _racePositionPending = -1;
        private float _racePositionPulseTimer;
        private float _racePositionChangeDelayTimer;
        private int _debugUiPlacementValue = 1;
        private TextMeshProUGUI _wrongWayText;
        private TextMeshProUGUI _raceFinishText;
        private Coroutine _raceFinishCoroutine;
        private int _lastCompletedUploads;
        private int _lastFailedUploads;
        private float _raceFinishBannerStartTime;
        private readonly Queue<RaceBannerItem> _raceFinishQueue = new Queue<RaceBannerItem>();
        private bool _lapDifferencePending;

        // Online race
        private bool _onlineRaceStartSequence;
        private bool _onlineRaceSessionActive;
        private bool _onlineRaceWaiting;
        private bool _onlineRaceCompletionAnnounced;
        private bool _onlineRaceNewPersonalBest;
        private double _onlineRaceRaceStartMonotonic;
        private float _onlineRaceWaitingAnimTimer;
        private int _onlineRaceWaitingAnimStep;
        private int _raceTrackSceneSignature = int.MinValue;
        private static int _spawnPointSceneSignature = int.MinValue;
        private static Transform _spawnPoint;
        private static int _lapCountSceneSignature = int.MinValue;
        private static int _lapCount;
        private static int _hazardSceneSignature = int.MinValue;
        private static readonly List<Transform> _hazardTriggers = new List<Transform>();
        private static readonly List<BreakableObject> _glassPanes = new List<BreakableObject>();
        private bool _raceTrackValid;

        // Wrong way
        private bool _wrongWayActive;
        private float _wrongWayFlashTimer;
        private float _wrongWayPreviousProgress = -1f;
        private float _wrongWayContinuousDistance;
        private float _wrongWayFurthestDistance;
        private float _wrongWayLowestDistance;
        private float _wrongWayForwardRecoveryDistance;
        private float _wrongWaySfxEndTime;
        private bool _wrongWaySfxPending;

        // Race spline
        private float _raceSplineLapLengthMeters;
        private Vector3 _currentRaceSplineTangent;
        private bool _hasAuthoredRaceSpline;
        private int _currentRaceSplineRouteIndex = -1;
        private int _raceSplineCandidateRouteIndex = -1;
        private float _raceSplineCandidateSince;
        private float _raceSplineLastProgress = -1f;
        private bool _raceSplineAirborne;
        private bool _deathPlanePlacementResetPending;
        private bool _deathPlaneRespawnObserved;

        // Manager
        public static void Initialize()
        {
            if (_instance != null)
                return;
            var gameObject = new GameObject("Revline Time Trial");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<TimeTrialManager>();
        }

        private void Start()
        {
            StartCoroutine(PrewarmRaceUi());
        }

        private System.Collections.IEnumerator PrewarmRaceUi()
        {
            yield return null;
            yield return null;
            GetPlasticFont();
            GetPlasticAlp50Font();
            yield return null;
            CreateTimeTrialUi();
            if (_timeTrialCanvas != null)
                _timeTrialCanvas.gameObject.SetActive(false);
            yield return null;
            PrewarmPlasticGlyphs();
        }

        private void PrewarmPlasticGlyphs()
        {
            var text = _centerText;
            if (text == null)
                return;
            var previous = text.text;
            text.text = "0123456789:./+-ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz! ";
            text.ForceMeshUpdate(true, true);
            text.text = previous;
            text.ForceMeshUpdate(true, true);
        }

        public static void StartTimeTrial()
        {
            if (_instance == null)
                Initialize();
            _instance.StartOnSelectedTrack();
        }

        public static bool IsTimeTrialSessionActive => _instance != null && _instance._active && !_instance._onlineRaceSessionActive;
        public static bool IsRaceArrivalPending => _instance != null && _instance._travelBeginPending;

        public static void RestartTimeTrial()
        {
            if (_instance == null)
            {
                StartTimeTrial();
                return;
            }
            _instance.RestartLocalTimeTrial();
        }

        public static void QuitTimeTrial()
        {
            if (!IsTimeTrialSessionActive)
                return;
            var car = _instance._car;
            _instance.QuitLocalTimeTrial(false);
            if (car != null)
            {
                car.SetTimeTrialRevState(0f, false);
                car.SetCurrentRaceSplinePoint(string.Empty);
                car.TimeTrialControlLocked = false;
                car.TimeTrialRevInputEnabled = true;
            }
            _instance.PromptReturnFromTravel();
        }

        public static bool IsRaceStartInputBlocked => _instance != null && ((_instance._active && (_instance._onlineRaceWaiting || _instance._countdownTimer > 0f)) || _instance._travelBeginPending);

        public static void StartOnlineRaceCountdown(DrivableCar car)
        {
            if (_instance == null)
                Initialize();
            _instance.BeginOnlineRaceCountdown(car, GetMonotonicSeconds());
        }

        public static void EndOnlineRace()
        {
            if (_instance != null)
                _instance.EndOnlineRaceSession();
        }

        private void Awake()
        {
            DrivableCar.OnDamageAnimationStarted += OnDamageAnimationStarted;
            DrivableCar.OnDeathPlaneTriggered += OnDeathPlaneTriggered;
            DrivableCar.SuppressDeathRespawnAnimation = ShouldSuppressDeathRespawn;
            DrivableCar.HandleStageTransition = HandleStageTransition;
            Core.OnCoreUpdatePaused += OnCorePaused;
            StageManager.OnStagePostInitialization += OnStagePostInitialization;
            OnlineRaceManager.LocalRaceGridWaiting += BeginOnlineRaceWaiting;
            CarController.OnPlayerSwappedCar += OnPlayerSwappedCar;
            OnlineRaceManager.LocalRaceGridReady += BeginOnlineRaceCountdown;
            OnlineRaceManager.LocalRaceGridStartAdjusted += AdjustOnlineRaceGridStart;
            OnlineRaceManager.LocalRaceEnded += EndOnlineRaceSession;
            OnlineRaceManager.PlayerFinishedRace += OnPlayerFinishedRace;
            OnlineRaceManager.LocalPlayerFinishPlacementFinalized += OnLocalPlayerFinishPlacementFinalized;
            OnlineRaceManager.ActivationGroupChanged += OnActivationGroupChanged;
            NetworkController.LocalItemHitPlayer += OnLocalItemHitPlayer;
            NetworkController.LocalItemHitByPlayer += OnLocalItemHitByPlayer;
            RevlineRaceEvents.MusicTrackAnnounced += OnMusicTrackAnnounced;
            CarController.GetGhostMinimapMarkers = CollectGhostMinimapMarkers;
            CpuRacerManager.RacePathProvider = GetCpuRacePath;
            CarController.IsRaceFinished = IsLocalRaceFinished;
            DrivableCar.SoloRaceActive = IsSoloRaceActive;
            OnlineRaceManager.TrackIntroLeadSeconds = GetRaceIntroLeadSeconds;
            OnlineRaceManager.FinishAnnouncementSeconds = GetFinishAnnouncementSeconds;
            OnlineRaceManager.CenterMessageOffset = GetCenterMessageOffset;
            OnlineRaceManager.RankFont = GetPlasticFont;
            OnlineRaceManager.ValidateRaceTrack = ValidateOnlineRaceTrack;
        }

        private void OnDestroy()
        {
            MinimapController.SetRaceSuppressed(false);
            CarController.TimeTrialActive = false;
            DrivableCar.OnDamageAnimationStarted -= OnDamageAnimationStarted;
            DrivableCar.OnDeathPlaneTriggered -= OnDeathPlaneTriggered;
            if (DrivableCar.SuppressDeathRespawnAnimation == (Func<DrivableCar, bool>)ShouldSuppressDeathRespawn)
                DrivableCar.SuppressDeathRespawnAnimation = null;
            if (DrivableCar.HandleStageTransition == (Func<DrivableCar, StageTransition, bool>)HandleStageTransition)
                DrivableCar.HandleStageTransition = null;
            Core.OnCoreUpdatePaused -= OnCorePaused;
            StageManager.OnStagePostInitialization -= OnStagePostInitialization;
            OnlineRaceManager.LocalRaceGridWaiting -= BeginOnlineRaceWaiting;
            CarController.OnPlayerSwappedCar -= OnPlayerSwappedCar;
            OnlineRaceManager.LocalRaceGridReady -= BeginOnlineRaceCountdown;
            OnlineRaceManager.LocalRaceGridStartAdjusted -= AdjustOnlineRaceGridStart;
            OnlineRaceManager.LocalRaceEnded -= EndOnlineRaceSession;
            OnlineRaceManager.PlayerFinishedRace -= OnPlayerFinishedRace;
            OnlineRaceManager.LocalPlayerFinishPlacementFinalized -= OnLocalPlayerFinishPlacementFinalized;
            OnlineRaceManager.ActivationGroupChanged -= OnActivationGroupChanged;
            NetworkController.LocalItemHitPlayer -= OnLocalItemHitPlayer;
            NetworkController.LocalItemHitByPlayer -= OnLocalItemHitByPlayer;
            RevlineRaceEvents.MusicTrackAnnounced -= OnMusicTrackAnnounced;
            if (CarController.GetGhostMinimapMarkers == (Func<List<MinimapMarkerInfo>>)CollectGhostMinimapMarkers)
                CarController.GetGhostMinimapMarkers = null;
            if (CpuRacerManager.RacePathProvider == (Func<List<Vector3>>)GetCpuRacePath)
                CpuRacerManager.RacePathProvider = null;
            if (CarController.IsRaceFinished == (Func<bool>)IsLocalRaceFinished)
                CarController.IsRaceFinished = null;
            if (DrivableCar.SoloRaceActive == (Func<bool>)IsSoloRaceActive)
                DrivableCar.SoloRaceActive = null;
            if (OnlineRaceManager.TrackIntroLeadSeconds == (Func<float>)GetRaceIntroLeadSeconds)
                OnlineRaceManager.TrackIntroLeadSeconds = null;
            if (OnlineRaceManager.FinishAnnouncementSeconds == (Func<float>)GetFinishAnnouncementSeconds)
                OnlineRaceManager.FinishAnnouncementSeconds = null;
            if (OnlineRaceManager.CenterMessageOffset == (Func<float>)GetCenterMessageOffset)
                OnlineRaceManager.CenterMessageOffset = null;
            if (OnlineRaceManager.ValidateRaceTrack == (Func<bool>)ValidateOnlineRaceTrack)
                OnlineRaceManager.ValidateRaceTrack = null;
            StopRaceIntro();
            _ghostRecorder.Cancel();
            EndGhostPlayers();
        }

        private static bool IsSoloRaceActive()
        {
            return RevlineRaceAPI.IsOnlineRace && RevlineRaceAPI.PlayerCount == 1;
        }

        private bool IsLocalRaceFinished()
        {
            return _active && _finished;
        }

        private List<MinimapMarkerInfo> CollectGhostMinimapMarkers()
        {
            _ghostMinimapMarkers.Clear();
            for (var i = 0; i < _ghostPlayers.Count; i++)
            {
                var ghostPlayer = _ghostPlayers[i];
                var position = ghostPlayer.GhostWorldPosition;
                if (!position.HasValue)
                    continue;
                _ghostMinimapMarkers.Add(new MinimapMarkerInfo
                {
                    PlayerID = 0,
                    WorldPosition = position.Value,
                    Color = ghostPlayer.GhostColor,
                    Character = ghostPlayer.GhostCharacter,
                    Position = 0
                });
            }
            return _ghostMinimapMarkers;
        }

        private void EndGhostPlayers()
        {
            for (var i = 0; i < _ghostPlayers.Count; i++)
                _ghostPlayers[i].End();
        }

        private bool ShouldSuppressDeathRespawn(DrivableCar car)
        {
            return _quickRetryQueued && car == _car;
        }

        private void OnCorePaused()
        {
            BlockGhostSave();
        }

        private void OnDamageAnimationStarted(DrivableCar car, byte damageState, float spinDirection)
        {
            BlockGhostSave(car);
            QueueQuickRetry(car);
            if (car != null && car == _car && _onlineRaceSessionActive)
                RevlineChallenges.RecordRaceDamage();
        }

        private void OnDeathPlaneTriggered(DrivableCar car)
        {
            if (car != null && CarController.Instance != null && CarController.Instance.CurrentCar == car)
                // PlayRvaSfx("rva-offcourse"); // This is annoying
                BlockGhostSave(car);
            QueueQuickRetry(car);
            if (car == null || car != _car)
                return;
            _currentRaceSplineRouteIndex = -1;
            if (_onlineRaceSessionActive)
            {
                RevlineChallenges.RecordRaceDamage();
                _deathPlanePlacementResetPending = true;
                _deathPlaneRespawnObserved = false;
            }
        }

        private void BlockGhostSave(DrivableCar car)
        {
            if (car == null || car != _car)
                return;
            BlockGhostSave();
        }

        private void BlockGhostSave()
        {
            if (!_active || _finished || _ghostSaveBlocked)
                return;
            _ghostSaveBlocked = true;
        }

        private void QueueQuickRetry(DrivableCar car)
        {
            if (!Plugin.TimeTrialQuickRetry || !_active || _finished || _quickRetryQueued || car == null || car != _car || _onlineRaceSessionActive)
                return;
            StartCoroutine(QuickRetryRoutine());
        }

        // Time trial reset/retry
        private void ResetTimeTrial()
        {
            if (_active)
            {
                _active = false;
                _counting = false;
                _ghostRecorder.Cancel();
                EndGhostPlayers();
                RestoreActivationDefaults();
                RevlineRaceEvents.RaiseRaceEnded();
                if (_timeTrialCanvas != null)
                    _timeTrialCanvas.gameObject.SetActive(false);
            }
            Begin(true);
        }

        private void RestartLocalTimeTrial()
        {
            if (_onlineRaceSessionActive)
                return;
            ResetTimeTrial();
        }

        private void QuitLocalTimeTrial(bool exitCar = true)
        {
            if (!_active || _onlineRaceSessionActive)
                return;
            _active = false;
            _counting = false;
            MinimapController.SetRaceSuppressed(false);
            CarController.TimeTrialActive = false;
            _ghostRecorder.Cancel();
            EndGhostPlayers();
            RestoreActivationDefaults();
            RevlineRaceEvents.RaiseSessionExited();
            RevlineRaceEvents.RaiseRaceEnded();
            if (_timeTrialCanvas != null)
                _timeTrialCanvas.gameObject.SetActive(false);
            var controller = CarController.Instance;
            if (exitCar && controller != null && controller.CurrentCar == _car)
                controller.ExitCar();
            _car = null;
        }

        private System.Collections.IEnumerator QuickRetryRoutine()
        {
            _quickRetryQueued = true;
            yield return null;
            ResetTimeTrial();
            _quickRetryQueued = false;
        }

        private void Begin(bool reuseCurrentCar = false)
        {
            CarController.TimeTrialActive = false;
            var controller = CarController.Instance;
            if (controller == null || CarDatabase.CarByInternalName == null)
            {
                Core.Instance.UIManager.ShowNotification("Missing assets!!");
                return;
            }

            var currentCar = controller.CurrentCar;
            if (currentCar != null)
                CarDatabase.RememberSelectedKart(currentCar);
            var entry = CarDatabase.GetLastSelectedKartOrPreferred();
            if (entry == null)
            {
                Core.Instance.UIManager.ShowNotification("RevKart was not found!!");
                return;
            }

            RegisterCheckpoints();
            if (_checkpointCount < 2)
            {
                EnterFreeRoam("This map does not support Time Trials.");
                return;
            }
            if (!MinimapHud.HasMinimap((int)Core.Instance.BaseModule.CurrentStage))
            {
                EnterFreeRoam("The Time Trial cannot start because this track is missing a minimap.");
                return;
            }

            var spawn = FindPlayerSpawnPoint();
            var position = spawn != null ? spawn.position : WorldHandler.instance.GetCurrentPlayer().transform.position;
            var rotation = spawn != null ? spawn.rotation : WorldHandler.instance.GetCurrentPlayer().transform.rotation;

            var previousCar = controller.CurrentCar;
            if (reuseCurrentCar && previousCar != null && previousCar.Driving)
            {
                _car = previousCar;
                _car.PrepareForRaceRestart();
            }
            else
            {
                if (previousCar != null)
                {
                    controller.ExitCar();
                    Destroy(previousCar.gameObject);
                }

                CarController.Config.RefreshFavoriteColor();
                var carObject = RevlineCarFactory.Instantiate(entry);
                carObject.transform.SetPositionAndRotation(position, rotation);
                _car = carObject.GetComponent<DrivableCar>();
                if (_car == null)
                {
                    Destroy(carObject);
                    Core.Instance.UIManager.ShowNotification("RevKart could not be initialized.");
                    return;
                }

                _car.Initialize();
                var recolorable = _car.GetComponent<RecolorableCar>();
                if (recolorable != null)
                    recolorable.ApplySavedRecolor();
                controller.EnterCar(_car);
            }
            RespawnDJMaskEffect.CancelForRaceStart(_car);
            _car.PlaceOnGroundAt(position, rotation);
            _car.SetCurrentRaceSplinePoint(string.Empty);
            _car.TimeTrialControlLocked = true;
            _car.TimeTrialRevInputEnabled = true;

            RegisterRaceSpline();
            _totalLaps = ResolveTotalLapCount();
            ResetWrongWayState();

            RegisterActivationObjects();
            _lapTimes.Clear();
            _countdownTimer = CountdownDuration;
            _countdownStartStage = 2;
            _goTimer = 0f;
            _raceTimer = 0f;
            _lapStartTime = 0f;
            _startCharge = 0f;
            _currentCheckpoint = 0;
            _completedLaps = 0;
            _overRevved = false;
            _revInputHeld = false;
            _revInputHeldPrevious = false;
            _revLockedOut = false;
            _revPedalHeldLockout = false;
            _revDecayLockout = false;
            _revChargeActive = false;
            _revReleasedAboveAccel = false;
            _revStage = 0;
            _revTarget = GetRevStageTarget(_revStage);
            _revOverTimer = 0f;
            _revReleaseCooldown = 0f;
            _revEmptyCooldown = 0f;
            _revProgressIdleTimer = 0f;
            _finished = false;
            _counting = false;
            _raceStarted = false;
            _lastCountdownNumber = 0;
            _finishSfxPlayed = false;
            _rvaExtendedCountdown = UnityEngine.Random.value < 0.5f;
            _quickRetryQueued = false;
            _ghostSaveBlocked = false;
            _lapDifferencePending = false;
            _ghostCumulativeLapSplits.Clear();
            _onlineRaceSessionActive = false;
            _onlineRaceStartSequence = false;
            _onlineRaceWaiting = false;
            _onlineRaceRaceStartMonotonic = 0d;
            _onlineRaceCheckpointValidationFailed = false;
            var stage = Core.Instance.BaseModule.CurrentStage;
            var personalBestAtStart = RevlineGhostManager.GetLocalPersonalBest(stage).Ghost;
            _personalBestAtStartValid = personalBestAtStart != null;
            _personalBestTimeAtStart = _personalBestAtStartValid ? personalBestAtStart.FinishTime : 0f;
            RevlineGhostManager.GetSelectedGhosts(stage, _selectedGhosts);
            PrepareGhostLapSplits(_selectedGhosts.Count > 0 ? _selectedGhosts[0] : null);
            // Debug.Log($"[Revline] Time Trial ghost selection: {_selectedGhosts.Count} ghost(s)");
            EndGhostPlayers();
            for (var i = 0; i < _selectedGhosts.Count; i++)
            {
                if (i >= _ghostPlayers.Count)
                    _ghostPlayers.Add(new RevlineGhostPlayer());
                _ghostPlayers[i].Begin(_selectedGhosts[i], CountdownDuration);
            }
            _selectedGhosts.Clear();
            _ghostRecorder.Begin(_car, stage);
            CreateTimeTrialSfxSource();
            PlayerData.Instance?.RecordTimeTrial();
            RevetteMessages.RecordRace();
            ResetMapHazards();
            Revline.TrackToolbox.RevlineItemTarget.FireAll();
            SetLapActivationState(1);
            CreateTimeTrialUi();
            SetTextVisible(_ghostBlockedText, false);
            SetTextVisible(_lapDifferenceText, false);
            _timeTrialCanvas.gameObject.SetActive(true);
            MinimapController.SetRaceSuppressed(true);
            _active = true;
            CarController.TimeTrialActive = true;
            UpdateTimeTrialUi();
        }

        private void FixedUpdate()
        {
            if (!_active || Core.Instance == null || Core.Instance.IsCorePaused)
                return;
            if (_onlineRaceStartSequence || _countdownStartStage > 0)
                return;
            _ghostRecorder.Tick();
            if (!_onlineRaceSessionActive)
            {
                for (var i = 0; i < _ghostPlayers.Count; i++)
                {
                    var ghostPlayer = _ghostPlayers[i];
                    if (_raceStarted)
                        ghostPlayer.Tick();
                    else if (ghostPlayer.HasSynchronizedCountdown)
                        ghostPlayer.TickCountdown();
                }
            }
        }

        private void Update()
        {
            var completedUploads = RevlineGhostOnline.CompletedUploads;
            if (completedUploads != _lastCompletedUploads)
            {
                _lastCompletedUploads = completedUploads;
                if (_active && !_onlineRaceSessionActive)
                    QueueGhostUploadedNotification("Your ghost has been uploaded!");
            }
            var failedUploads = RevlineGhostOnline.FailedUploads;
            if (failedUploads != _lastFailedUploads)
            {
                _lastFailedUploads = failedUploads;
                if (_active && !_onlineRaceSessionActive)
                    QueueGhostUploadedNotification("Ghost failed to upload!");
            }
            if (!_active)
                return;
            if (_car == null || CarController.Instance == null || CarController.Instance.CurrentCar != _car)
            {
                if (_onlineRaceSessionActive)
                {
                    EndOnlineRaceSession();
                    return;
                }
                _active = false;
                _counting = false;
                MinimapController.SetRaceSuppressed(false);
                CarController.TimeTrialActive = false;
                _ghostRecorder.Cancel();
                EndGhostPlayers();
                RestoreActivationDefaults();
                RevlineRaceEvents.RaiseRaceEnded();
                if (_timeTrialCanvas != null)
                    _timeTrialCanvas.gameObject.SetActive(false);
                return;
            }
            UpdateActivationTriggers();
            var shouldDisplay = ShouldDisplayTimeTrialUi();
            var showRaceUi = shouldDisplay && !_raceIntroCameraActive && !CarSpeedometerHud.DebugHudToggleHidden;
            if (_timeTrialCanvas != null && _timeTrialCanvas.gameObject.activeSelf != showRaceUi)
                _timeTrialCanvas.gameObject.SetActive(showRaceUi);
            if (_counting && _onlineRaceSessionActive && _onlineRaceRaceStartMonotonic > 0d)
                _raceTimer = Mathf.Max(0f, (float)(GetMonotonicSeconds() - _onlineRaceRaceStartMonotonic));
            if (_counting && _onlineRaceSessionActive)
                RevlineChallenges.UpdateRace(_car.UltraSacredFireActive, _completedLaps == 0);
            if (!shouldDisplay)
                return;

            if (DebugUIPlacement && Input.GetKeyDown(KeyCode.Alpha6))
            {
                _debugUiPlacementValue++;
                if (_debugUiPlacementValue > 8)
                    _debugUiPlacementValue = 1;
                TriggerRacePositionDebugPulse(_debugUiPlacementValue);
            }

            if (!_onlineRaceSessionActive)
                UpdateTimeTrialRaceSplinePoint();

            if (_onlineRaceWaiting)
            {
                UpdateOnlineRaceWaitingAnimation();
                UpdateRaceIntro();
                UpdateOnlineRaceStartUi();
                return;
            }

            if (_countdownStartStage > 0)
            {
                if (_countdownStartStage == 2)
                    RevlineRaceEvents.RaiseCountdownStarted();
                else
                    PlayCountdownNumber(3);
                _countdownStartStage--;
                UpdateTimeTrialUi();
                return;
            }

            if (_countdownTimer > 0f)
            {
                UpdateStartCharge(Time.deltaTime);
                _countdownTimer = _onlineRaceSessionActive ? GetOnlineRaceCountdownRemaining() : Mathf.Max(0f, _countdownTimer - Time.deltaTime);
                if (_countdownTimer <= 0f)
                {
                    StartRace();
                }
                else
                {
                    PlayCountdownNumber(Mathf.CeilToInt(_countdownTimer));
                }
                if (_onlineRaceStartSequence)
                    UpdateOnlineRaceStartUi();
                else
                    UpdateTimeTrialUi();
                return;
            }

            if (_goTimer > 0f)
                _goTimer = Mathf.Max(0f, _goTimer - Time.deltaTime);
            if (_counting)
            {
                if (!_onlineRaceSessionActive)
                    _raceTimer += Time.deltaTime;
                if (_raceTimer >= MaximumTime)
                    BlockGhostSave();
            }
            if (_onlineRaceSessionActive)
                UpdateOnlineRaceProgress();
            UpdateTimeTrialUi();
        }

        private void UpdateOnlineRaceProgress()
        {
            var manager = OnlineRaceManager.Instance;
            if (!_onlineRaceSessionActive || manager == null || !manager.RaceActive || _car == null || _checkpointCount <= 0)
                return;

            if (_deathPlanePlacementResetPending)
            {
                if (_car.Respawning)
                {
                    _deathPlaneRespawnObserved = true;
                    return;
                }
                if (!_deathPlaneRespawnObserved)
                    return;
                _currentRaceSplineRouteIndex = -1;
            }

            var trackProgress = GetRaceSplineProgress(_car.transform.position, out var splinePointName);
            _car.SetCurrentRaceSplinePoint(splinePointName);
            UpdateWrongWayState(trackProgress);
            if (trackProgress < 0f)
            {
                trackProgress = 0f;
                if (_currentCheckpoint >= 0 && _currentCheckpoint < _checkpointColliders.Count)
                {
                    var nextCheckpoint = (_currentCheckpoint + 1) % _checkpointCount;
                    if (nextCheckpoint >= 0 && nextCheckpoint < _checkpointColliders.Count)
                    {
                        var from = _checkpointColliders[_currentCheckpoint].bounds.center;
                        var to = _checkpointColliders[nextCheckpoint].bounds.center;
                        var segment = to - from;
                        var lengthSquared = segment.sqrMagnitude;
                        if (lengthSquared > 0.0001f)
                            trackProgress = (_currentCheckpoint + Mathf.Clamp01(Vector3.Dot(_car.transform.position - from, segment) / lengthSquared)) / _checkpointCount;
                    }
                }
            }

            manager.UpdateLocalRaceProgress(_completedLaps, _currentCheckpoint, trackProgress, _finished, _raceTimer);
            if (_deathPlanePlacementResetPending)
            {
                _deathPlanePlacementResetPending = false;
                _deathPlaneRespawnObserved = false;
            }
        }
    }

}
