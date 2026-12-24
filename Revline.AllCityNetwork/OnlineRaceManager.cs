using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed class OnlineRaceLobbyInfo
    {
        public uint LobbyId;
        public ushort HostId;
        public int MemberCount;
        public string DisplayName;
        public bool QuickRace;
    }

    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        private const int  LobbyMagic = 0x314C5652;
        private const byte LobbyVersion = 1;
        private const byte PacketVersion = 4;
        private const byte PacketStartRace = 1;
        private const byte PacketCloseLobby = 2;
        private const byte PacketRaceProgress = 3;
        private const byte PacketClockProbe = 4;
        private const byte PacketClockReply = 5;
        private const byte PacketItemActivation = 6;
        private const byte PacketOilSpillConsumed = 7;
        private const byte PacketProximityMineConsumed = 8;
        private const byte PacketItemBoxBroken = 9;
        private const byte PacketHazardStackRemoved = 10;
        private const byte PacketBoomBoxAttach = 11;
        private const byte PacketBoomBoxDetach = 12;
        private const byte PacketFinishPlacement = 13;
        private const byte PacketIntroSkipped = 14;
        private const byte PacketAccelerateRaceStart = 15;
        private const byte PacketSpecialItemCooldown = 16;
        private const byte PacketHostMigrate = 17;
        private const byte PacketMigrateLobby = 18;
        private const byte PacketItemTargets = 19;
        private const byte PacketActivationGroup = 20;
        private const byte PacketMissileTarget = 21;
        private const float ProgressBroadcastInterval = 0.2f;
        public const float  RacePositionChangeDelay = 0.12f;
        private const float FinishPlacementTimeout = 3f;
        private const float FinishPlacementResendInterval = 1f;
        private const float RaceCountdownSyncLeadSeconds = 3f;
        private const float SoloRaceCountdownSyncLeadSeconds = 0.5f;
        private const int ClockSyncProbeCount = 5;
        private const float ClockSyncProbeInterval = 0.04f;
        private const float ClockSyncTimeoutSeconds = 1.25f;
        private const float MigrationTimeoutSeconds = 8f;
        private const float DepartureCheckGraceSeconds = 8f;
        private const float QuickRaceIntroSkipSeconds = 1.5f;
        private const float DiscardCreatedLobbySeconds = 10f;
        private const float ConnectionLostWindowSeconds = 3f;
        private const string ConnectionLostMessage = "You lost connection to the race.";
        private const string PacketGuid = "Revline-OnlineRace";
        public const int MaximumPlayers = 8;
        public static bool ShowTrackIntro = true;
        public static Func<float> TrackIntroLeadSeconds;
        public static Func<float> FinishAnnouncementSeconds;
        public static Func<float> CenterMessageOffset;
        public static Func<TMPro.TMP_FontAsset> RankFont;
        public static Func<bool> ValidateRaceTrack;
        private static System.Reflection.MethodInfo _chatHideMessagesMethod; // Hide chat workaround on race start

        private sealed class RaceProgressState
        {
            public int CompletedLaps;
            public int CheckpointIndex;
            public float SegmentProgress;
            public bool Finished;
            public float FinishTime;
            public float RaceTime;
            public int FinishPlace;
            public float ContinuousProgress;
            public bool HasProgressSample;
            public float ReceivedAt;
            public bool Departed;
            public int DepartOrder;
        }

        private sealed class ClockSyncState
        {
            public double BestOffsetSeconds;
            public double BestRoundTripSeconds = double.MaxValue;
            public int Samples;
        }

        // Lobby state
        private readonly List<OnlineRaceLobbyInfo> _lobbies = new List<OnlineRaceLobbyInfo>();

        // Race state
        private readonly Dictionary<ushort, RaceProgressState> _raceProgress = new Dictionary<ushort, RaceProgressState>();
        private readonly Dictionary<ushort, int> _gridOrder = new Dictionary<ushort, int>();
        private readonly List<ushort> _raceRoster = new List<ushort>();
        private readonly List<ushort> _racePositionOrder = new List<ushort>();
        private int _racePositionOrderFrame = -1;
        private int _departCount;
        private readonly Dictionary<ushort, string> _raceDisplayNamesRich = new Dictionary<ushort, string>();
        private float _nextProgressBroadcastTime;
        private int _currentRacePosition;
        private bool _hostCreatePending;
        private float _discardCreatedLobbyUntil;
        private bool _suppressExitHandling;
        private bool _raceActive;
        private bool _raceProgressActive;
        private bool _raceStartSyncPending;
        private int _clockSyncSession;

        // Start synchronization
        private readonly Dictionary<ushort, ClockSyncState> _clockSyncStates = new Dictionary<ushort, ClockSyncState>();
        private Coroutine _scheduledRaceStart;
        private DrivableCar _localRaceCar;
        private double _scheduledCountdownStartMonotonic;
        private readonly HashSet<ushort> _raceIntroSkippedPlayers = new HashSet<ushort>();
        private readonly Dictionary<ushort, float> _finishPlacementQueued = new Dictionary<ushort, float>();
        private readonly List<ushort> _itemTargets = new List<ushort>();
        private Coroutine _finishPlacementRoutine;
        private float _nextFinishPlacementResend;
        private bool _raceStartAccelerated;
        private bool _lobbyOpen = true;

        // Native lobby UI cache
        private LobbyUI _cachedLobbyUi;
        private Canvas _cachedLobbyCanvas;
        private CanvasGroup _cachedLobbyCanvasGroup;
        private GameObject _cachedLobbySettings;
        private GameObject _cachedGameplayUi;
        private Component _cachedLobbyName;
        private System.Reflection.PropertyInfo _cachedLobbyNameTextProperty;
        private bool _originalLobbySettingsActive;
        private bool _originalGameplayUiActive;
        private string _originalLobbyName;
        private bool _originalLobbyCanvasEnabled;
        private float _originalLobbyCanvasAlpha;
        private bool _originalLobbyCanvasInteractable;
        private bool _originalLobbyCanvasBlocksRaycasts;
        private bool _hideNativeLobbyUi = true;
        private bool _wasInRevlineLobby;
        private ushort _lastRevlineLobbyHostId;
        private bool _localLeavePending;
        private int _lapCountOverride;
        private bool _itemsEnabled = true;
        private readonly HashSet<ushort> _otherRaceMembers = new HashSet<ushort>();
        private readonly HashSet<ushort> _otherRaceMembersScratch = new HashSet<ushort>();

        private readonly Dictionary<ushort, string> _raceMembersSeen = new Dictionary<ushort, string>();
        private readonly List<ushort> _departedScratch = new List<ushort>();
        private bool _quickRaceLobby;
        private uint _quickRaceToken;
        private bool _wasQuickRaceLobby;
        private bool _customRaceLobby;
        private float _lastClockProbeTime = -100f;
        private bool _wasCustomRaceLobby;
        private uint _lastRevlineLobbyId;
        private DrivableCar _quickRaceGridCar;
        private double _quickRaceGridIntroEnd;
        private DrivableCar _arrivalCar;
        private double _arrivalIntroEnd;
        private bool _allRacersFinished;
        private bool _migrationPending;
        private ushort _migrationNewHostId;
        private ushort _migrationPreviousHostId;
        private uint _lastQuickRaceToken;
        private readonly List<ushort> _migrationCandidates = new List<ushort>();
        private Coroutine _migrationCoroutine;
        private float _departureCheckBlockedUntil;
        private float _lobbyLostAt = -100f;

        public static OnlineRaceManager Instance { get; private set; }

        // Race and item events
        public static event Action<DrivableCar, double> LocalRaceGridWaiting;
        public static event Action<DrivableCar, double> LocalRaceGridReady;
        public static event Action<DrivableCar, double> LocalRaceGridStartAdjusted;
        public static event Action LocalRaceEnded;
        public static event Action<string, int> PlayerFinishedRace;
        public static event Action<int> LocalPlayerFinishPlacementFinalized;
        public static event Action SpecialItemCooldownReset;
        public static event Action<ushort, byte, uint, NetworkItemPlacement> PlayerItemActivated;
        public static event Action<ushort, uint> OilSpillConsumed;
        public static event Action<ushort, uint> ProximityMineConsumed;
        public static event Action<ushort, uint, ushort> MissileTargetLocked;
        public static event Action<byte, ushort, uint> HazardStackRemoved;
        public static event Action<ushort, ushort, uint, ushort> BoomBoxAttached;
        public static event Action<ushort, ushort, uint, Vector3> BoomBoxDetached;
        public static event Action<ushort, Vector3> ItemBoxBroken;
        public static event Action<int, int> ActivationGroupChanged;
        public static event Action<ushort> RacerLeft;
        public static event Action AllRacersFinished;
        public static event Action<ushort> RaceHostLeft;
        public static event Action RaceMigrationFailed;
        public static event Action<ushort, byte, List<ushort>> ItemTargetsResolved;
        public IReadOnlyList<OnlineRaceLobbyInfo> Lobbies => _lobbies;
        public bool InLobby => CurrentNativeLobby != null && IsRevlineLobby(CurrentNativeLobby);
        public bool InAnyLobby => CurrentNativeLobby != null;
        public bool LeavingLobby => _localLeavePending && !_migrationPending;
        public bool IsHost => InLobby && CurrentNativeLobby.LobbyState.HostId == LocalPlayerId;
        public bool RaceActive => _raceActive;
        public bool RaceStarted => _raceActive && _raceProgressActive;
        public bool IsLobbyOpen => InLobby && (IsHost ? _lobbyOpen : GetRevlineLobbyOpen(CurrentNativeLobby));
        public bool HideNativeLobbyUi => _hideNativeLobbyUi;
        public int LapCountOverride => _lapCountOverride;
        public bool IsQuickRace => InLobby && (IsHost ? _quickRaceLobby : IsQuickRaceLobby(CurrentNativeLobby));
        public bool IsCustomRace => InLobby && (IsHost ? _quickRaceLobby && _customRaceLobby : IsCustomRaceLobby(CurrentNativeLobby));
        public bool AllRacersDone => _allRacersFinished;

        public bool HalfRacersFinished
        {
            get
            {
                if (!_raceActive || !_raceProgressActive || _raceRoster.Count == 0)
                    return false;
                var racers = 0;
                var finished = 0;
                for (var i = 0; i < _raceRoster.Count; i++)
                {
                    if (_raceProgress.TryGetValue(_raceRoster[i], out var state))
                    {
                        if (state.Departed && !state.Finished)
                            continue;
                        if (state.Finished || state.FinishPlace > 0)
                            finished++;
                    }
                    racers++;
                }
                return finished > 0 && finished * 2 >= racers;
            }
        }
        public bool LeavingLocally { get; private set; }
        public uint CurrentQuickRaceToken => InLobby ? GetQuickRaceToken(CurrentNativeLobby) : 0u;
        public bool RaceRestartIncoming => !IsHost && Time.unscaledTime - _lastClockProbeTime < ClockSyncTimeoutSeconds + 2f;
        public ushort HostId => InLobby ? CurrentNativeLobby.LobbyState.HostId : (ushort)0;
        public uint CurrentLobbyId => InLobby ? CurrentNativeLobby.LobbyState.Id : 0u;
        public bool RaceStartPending => _raceStartSyncPending;
        public bool QuickRaceGridActive => _raceActive && _quickRaceGridCar != null;
        public bool QuickRaceArrivalActive => _arrivalCar != null;
        public bool QuickRaceGridIntroFinished => QuickRaceGridActive && GetMonotonicSeconds() >= _quickRaceGridIntroEnd;
        public int MemberCount => InLobby && CurrentNativeLobby.LobbyState.Players != null ? CurrentNativeLobby.LobbyState.Players.Count : 0;
        public int RacerCount => _raceActive ? _raceRoster.Count : 0;
        public int CurrentRacePosition
        {
            get
            {
                if (!_raceActive)
                    return 0;
                if (_raceProgress.TryGetValue(LocalPlayerId, out var localState) && localState.FinishPlace > 0)
                    return localState.FinishPlace;
                if (_raceProgressActive && _currentRacePosition > 0)
                    return _currentRacePosition;
                var index = _raceRoster.IndexOf(LocalPlayerId);
                if (index >= 0)
                    return index + 1;
                var quickRace = QuickRaceManager.Instance;
                return QuickRaceGridActive && quickRace != null ? quickRace.GetGridPosition(LocalPlayerId) : 0;
            }
        }

        public int GetRacePosition(ushort playerId)
        {
            return ComputeRacePosition(playerId);
        }
        public ushort LocalPlayerId => ClientController.Instance != null ? ClientController.Instance.LocalID : (ushort)0;

        public string GetRaceDisplayNameRich(ushort playerId)
        {
            return _raceDisplayNamesRich.TryGetValue(playerId, out var displayName) ? displayName : null;
        }

        private ClientLobbyManager NativeLobbyManager => ClientController.Instance != null ? ClientController.Instance.ClientLobbyManager : null;
        private Lobby CurrentNativeLobby => NativeLobbyManager != null ? NativeLobbyManager.CurrentLobby : null;

        public static void Initialize()
        {
            StageManager.OnStageInitialized += OnStageInitialized;
        }

        private static void OnStageInitialized()
        {
            if (Instance != null)
                Destroy(Instance.gameObject);
            var go = new GameObject("Revline Online Race Manager");
            go.AddComponent<OnlineRaceManager>();
        }

        public void ToggleNativeLobbyUi()
        {
            _hideNativeLobbyUi = !_hideNativeLobbyUi;
            if (InLobby)
                ApplyLobbyUi();
        }

        private void Awake()
        {
            Instance = this;
            ClientController.RegisterCustomPacketHandler(PacketGuid, OnPacketReceived);
            ClientLobbyManager.LobbiesUpdated += OnLobbiesUpdated;
            ClientLobbyManager.LobbyChanged += OnLobbyChanged;
            ClientController.ServerDisconnect += OnServerDisconnected;
            CarController.OnPlayerExitingCar += OnPlayerExitingCar;
            CarController.OnPlayerSwappedCar += OnPlayerSwappedCar;
            RefreshLobbies();
            var current = CurrentNativeLobby;
            _wasInRevlineLobby = current != null && IsRevlineLobby(current);
            _lastRevlineLobbyHostId = _wasInRevlineLobby && current.LobbyState != null ? current.LobbyState.HostId : (ushort)0;
            _lastRevlineLobbyId = _wasInRevlineLobby && current.LobbyState != null ? current.LobbyState.Id : 0u;
            _wasQuickRaceLobby = _wasInRevlineLobby && IsQuickRaceLobby(current);
            _wasCustomRaceLobby = _wasInRevlineLobby && IsCustomRaceLobby(current);
        }

        private void OnDestroy()
        {
            RestoreLobbyUi();
            ClientController.UnregisterCustomPacketHandler(PacketGuid);
            ClientLobbyManager.LobbiesUpdated -= OnLobbiesUpdated;
            ClientLobbyManager.LobbyChanged -= OnLobbyChanged;
            ClientController.ServerDisconnect -= OnServerDisconnected;
            CarController.OnPlayerExitingCar -= OnPlayerExitingCar;
            CarController.OnPlayerSwappedCar -= OnPlayerSwappedCar;
            if (Instance == this)
                Instance = null;
        }

        private void LateUpdate()
        {
            if (InLobby)
                ApplyLobbyUi();
            else
                RestoreLobbyUi();
            if (_raceActive && Time.unscaledTime >= _nextFinishPlacementResend && IsHost)
            {
                _nextFinishPlacementResend = Time.unscaledTime + FinishPlacementResendInterval;
                BroadcastFinishPlacements();
            }
            if (_raceActive && _raceProgressActive && !IsHost)
                TryFinalizeLocalFinishPlacement();
        }
    }
}
