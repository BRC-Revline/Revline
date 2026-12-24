using BombRushMP.Common;
using BombRushMP.Common.Networking;
using BombRushMP.Common.Packets;
using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public enum QuickRaceState
    {
        Idle,
        Searching,
        Joining,
        Queued,
        Preparing,
        Gathering,
        Traveling,
        Launched
    }

    public enum QuickRacePopupMessage
    {
        None,
        Searching,
        WaitingForPlayers,
        Countdown,
        GetReady,
        NoPlayers,
        RaceEnding,
        CustomHostLobby,
        CustomMemberLobby,
        WaitingForArrival,
        HostRestartingRace,
        HostStartingNewRace,
        GridCountdown
    }

    public sealed class CustomRaceLobbyInfo
    {
        public ushort HostId;
        public uint HostToken;
        public int Stage;
        public string TrackName;
        public string HostName;
        public int Count;
    }

    public sealed class CustomRaceMember
    {
        public uint Token;
        public string Name;
    }

    public sealed partial class QuickRaceManager : MonoBehaviour
    {
        public static bool QuickRaceTimeOutTest = false;
        public static bool QuickRaceForceLaunch = false;
        public static bool KeepRacing = true;
        public static bool ContinuousSearch = true;

        private const string PacketGuid = "Revline-QuickRace";
        private const byte PacketVersion = 6;
        private const int StaleTrackCount = 3;
        private const byte PacketQuery = 1;
        private const byte PacketAdvert = 2;
        private const byte PacketJoinRequest = 3;
        private const byte PacketJoinAccept = 4;
        private const byte PacketJoinReject = 5;
        private const byte PacketStatus = 6;
        private const byte PacketAck = 7;
        private const byte PacketLeave = 8;
        private const byte PacketCancel = 9;
        private const byte PacketLaunch = 10;
        private const byte PacketParticipants = 11;
        private const byte PacketReady = 12;
        private const byte PacketTooLate = 13;
        private const byte PacketKick = 14;
        private const byte PacketMerge = 15;
        private const byte PacketNextTrack = 16;
        private const byte PacketEndRace = 17;
        private const byte PacketHostTravel = 18;
        private const byte PacketGridDeadline = 19;
        private const float RestartLeaveDelay = 0.75f;
        private const byte KindQuick = 1;
        private const byte KindCustom = 2;
        public static int QuickRaceRevision;
        private const ClientCustomPacket.SendTargets GlobalTarget = ClientCustomPacket.SendTargets.Global; // private const ClientCustomPacket.SendTargets GlobalTarget = (ClientCustomPacket.SendTargets)3;
        private const float TickInterval = 0.25f;
        private const float SearchDuration = 2f;
        private const float JoinPreferenceDuration = 10f;
        private const float BrowseDuration = 2f;
        private const float JoinResponseTimeout = 4f;
        private const float GatherTimeout = 120f;
        private const float GatherTimeoutTest = 10f;
        private const float GatherTwoPlayerTimeout = 60f;
        private const float GatherFourPlayerTimeout = 45f;
        private const float GatherSixPlayerTimeout = 30f;
        private const float NoPlayersMessageSeconds = 5f;
        private const float MergeQueryInterval = 5f;
        private const int CountdownMinimumPlayers = 2;
        private const float GetReadySeconds = 3f;
        private const float StatusInterval = 10f;
        private const float RemoteTimeout = 35f;
        private const float HostMissingTimeout = 30f;
        private const float MigrateTimeout = 15f;
        private const float MigrateRetryInterval = 1f;
        private const float LoadTimeout = 180f;
        private const float PrepareTimeout = 30f;
        private const float CreateRetryInterval = 5f;
        private const float ArrivalFallbackDelay = 10f;
        private const float ArrivalTimeout = 60f;
        private const float ReadyTimeout = 90f;
        private const int GridCountdownSeconds = 70;
        private const float StartRetryDelay = 15f;
        private const float GridTimeout = 240f;
        private const float FinishReturnDelay = 6f;
        private const float QuickFinishReturnDelay = 15f;
        private const float RaceEndCountdownSeconds = 30f;
        private const float KeepRacingStagger = 2.5f;
        private const float RelaunchDelay = 1f;
        private const float LoneRescueDelay = 30f;
        private const float RelaunchTimeout = 10f;
        private const float PlacementDelay = 0.5f;
        private const float LeaveLobbyWait = 2f;
        private const int MaximumLapCount = 9;
        private const string QuickHostLeftMessage = "The Quick Race host has left.";
        private const string CustomHostLeftMessage = "The Online Race host has left.";
        private const string CustomLobbyClosedMessage = "The Online Race host has closed the lobby.";
        private const string KickedMessage = "You were removed from the Online Race lobby.";
        private const string AloneReturnMessage = "All other players have left the race.";
        private const string MissingTrackMessage = "You have been removed from the race lobby because you are missing the track the host set.";
        private const string MissingTrackJoinMessage = "You do not have the track the host has set for this lobby. You need to download it before you can join.";
        private const string StayLabel = "Stay";
        private const string ReturnLabel = "Return";
        private const string QuickHostLeftPrompt = "The Quick Race host has left. Would you like to stay on this track or return to where you were?";
        private const string QuickAlonePrompt = "All other players have left the Quick Race. Would you like to stay here or return to where you were?";
        private const string CustomHostLeftPrompt = "The Online Race host has left. Would you like to stay on this track or return to where you were?";
        private const string CustomLobbyClosedPrompt = "The Online Race host closed the lobby. Would you like to stay here or return to where you were?";
        private const string KickedPrompt = "You were removed from the Online Race lobby. Would you like to stay on this track or return to where you were?";
        private const string EndedRaceMessage = "You have ended the race.";
        private const string HostEndedRaceMessage = "The host has ended the race.";
        private const string QuickQuitMessage = "You have left the Quick Race.";
        private const string QuickQuitPrompt = "You have left the Quick Race. Would you like to stay on this track, or return to where you were?";
        private const string CustomQuitMessage = "You have left the race.";
        private const string CustomQuitPrompt = "You have left the race. Would you like to stay on this track, or return to where you were?";
        private const string ClosedLobbyEndedRaceMessage = "You've closed the lobby and ended the race.";
        private const string ClosedLobbyEndedRacePrompt = "You've closed the lobby and ended the race. Would you like to stay here, or return to where you were?";
        private const string ClosedLobbyPrompt = "You've closed the race lobby. Would you like to stay on this track, or return to where you were?";
        private const string LeftLobbyPrompt = "You have left the race lobby. Would you like to stay on this track, or return to where you were?";

        private sealed class Participant
        {
            public uint Token;
            public ushort PlayerId;
            public bool Remote;
            public int Slot = -1;
            public bool Ready;
            public float LastSeen;
            public string Name;
            public Guid MissingTrack;
        }

        private sealed class Candidate
        {
            public ushort HostId;
            public int Stage;
            public uint LobbyId;
            public int Count;
            public bool Local;
            public bool Intermission;
        }

        private struct ReturnPoint
        {
            public bool Valid;
            public Stage Stage;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Boost;
        }

        private readonly Dictionary<Guid, int> _stageByGuid = new Dictionary<Guid, int>();
        private readonly Dictionary<int, Guid> _guidByStage = new Dictionary<int, Guid>();
        private readonly List<int> _trackStageList = new List<int>();
        private readonly List<int> _recentStages = new List<int>();
        private readonly List<int> _stageChoices = new List<int>();
        private readonly Dictionary<int, string> _trackNames = new Dictionary<int, string>();
        private readonly List<Candidate> _candidates = new List<Candidate>();
        private readonly List<Participant> _participants = new List<Participant>();
        private readonly List<Participant> _lateJoiners = new List<Participant>();
        private readonly List<CustomRaceLobbyInfo> _browseResults = new List<CustomRaceLobbyInfo>();
        private readonly List<string> _lobbyNames = new List<string>();
        private QuickRaceState _state;
        private Coroutine _tickRoutine;
        private uint _token;
        private float _stateTime;
        private int _candidateIndex;
        private bool _joiningLocal;
        private int _targetStage = int.MinValue;
        private uint _targetLobbyId;
        private ushort _targetHostId;
        private uint _targetHostToken;
        private int _slot;
        private bool _hosting;
        private bool _custom;
        private int _lapCount;
        private bool _itemsEnabled = true;
        private bool _lobbyOpen = true;
        private bool _stayAfterRace;
        private int _stayOverride = -1;
        private bool _quitKeepKart;
        private float _startingAt;
        private bool _hostStarting;
        private bool _hostStartPending;
        private bool _raceCompleted;
        private string _hostName;
        private float _browseUntil;
        private float _arrivedTime = -1f;
        private bool _createRequested;
        private float _createTime;
        private float _gatherStart;
        private float _shortenedDeadline = float.MaxValue;
        private float _noPlayersTime = -1f;
        private float _fullTime = -1f;
        private int _lastTotal;
        private float _nextStatusTime;
        private float _lastStatusTime;
        private ushort _lastLocalId;
        private ushort _lastHostId;
        private float _launchTime;
        private float _gridDeadline;
        private bool _gridCountdownShown;
        private bool _raceArrivalActive;
        private bool _readySent;
        private bool _startRequested;
        private float _startRequestTime;
        private float _finishTime = -1f;
        private bool _returning;
        private uint _ignoredLobbyId;
        private ReturnPoint _returnPoint;
        private ReturnPoint _pendingPlacement;
        private int _playerCount;
        private int _statusSeconds = -1;
        private float _statusSecondsTime;
        private uint _successorToken;
        private uint _formerHostToken;
        private uint _droppedHostToken;
        private uint _droppedToken;
        private bool _missingTrackDropPending;
        private int _preferredStage = int.MinValue;
        private int _nextStage = int.MinValue;
        private bool _nextStageFromHost;
        private float _raceEndAt;
        private float _raceEndNoticeAt;
        private uint _finishedRaceLobbyId;
        private float _nextSearchAt;
        private bool _aloneAfterRace;
        private bool _localQuit;
        private bool _rescueBonusUsed;
        private float _nextMergeQuery;
        private bool _restartAfterReturn;
        private bool _restartInPlace;
        private bool _hostLeftPopupPending;
        private bool _promptOpen;
        private bool _getReadyShowing;
        private bool _hostStartingNewTrack;
        private ReturnPoint _customOrigin;
        private bool _hostTraveling;
        private ushort _hostTravelId;
        private ushort _successorId;
        private float _migrateUntil;
        private float _nextMigrateRetry;
        private int _initializedStage = int.MinValue;

        public static QuickRaceManager Instance { get; private set; }
        public static bool IsWaiting => Instance != null && Instance.PopupMessage != QuickRacePopupMessage.None;
        public static bool IsGetReadyShowing => Instance != null && Instance._state != QuickRaceState.Idle && Instance.PopupMessage == QuickRacePopupMessage.GetReady;
        public static bool IsRaceArrivalActive => Instance != null && Instance._raceArrivalActive;
        public static bool IsWaitingForArrival => Instance != null && Instance._arrivedTime >= 0f && (Instance._state == QuickRaceState.Preparing || Instance._state == QuickRaceState.Traveling);
        public QuickRaceState State => _state;
        public bool IsActive => _state != QuickRaceState.Idle;
        public bool IsShowingPrompt => _promptOpen;
        public bool IsHosting => _hosting;
        public bool IsCustom => _custom;
        public bool IsQuickRaceActive => IsActive && !_custom;
        public bool IsCustomRaceActive => IsActive && _custom;
        public int LapCount => _lapCount;
        public bool ItemsEnabled => _itemsEnabled;
        public bool LobbyOpen => _lobbyOpen;
        public bool StayAfterRace => _stayOverride >= 0 ? _stayOverride == 1 : _stayAfterRace;
        public string HostName => _hosting ? GetLocalName() : (string.IsNullOrEmpty(_hostName) ? "Host" : _hostName);
        public int StatusVersion { get; private set; }
        public int LaunchSequence { get; private set; }
        public int BrowseVersion { get; private set; }
        public bool IsBrowsing => Time.unscaledTime < _browseUntil;
        public IReadOnlyList<CustomRaceLobbyInfo> CustomLobbies => _browseResults;
        public int PlayerCount => _custom && _hosting ? 1 + RemoteCount() : _playerCount;
        public int GetExpectedRacerCount(List<ushort> members)
        {
            var count = 0;
            for (var i = 0; i < _participants.Count; i++)
            {
                var participant = _participants[i];
                if (participant.Slot >= 0 && (!participant.Ready || members.Contains(participant.PlayerId)))
                    count++;
            }
            return count;
        }
        public bool HasTrack => _guidByStage.ContainsKey(_targetStage);
        public int GridForceStartSeconds => _state == QuickRaceState.Launched && Online != null && Online.QuickRaceGridActive ? Mathf.Max(0, Mathf.CeilToInt(_gridDeadline - Time.unscaledTime)) : -1;
        public int RaceEndSeconds => _raceEndAt > 0f ? Mathf.Max(0, Mathf.CeilToInt(_raceEndAt - Time.unscaledTime)) : 0;
        public bool RaceEndAlone => _aloneAfterRace && _state == QuickRaceState.Launched;
        public bool RaceEndKeepRacing => _nextSearchAt > 0f || (_raceEndAt > 0f && _state != QuickRaceState.Launched) || (_state == QuickRaceState.Launched && !_custom && KeepRacing);
        public string NextTrackName => _trackNames.TryGetValue(_preferredStage != int.MinValue && _state != QuickRaceState.Launched ? _preferredStage : _nextStage, out var name) && !string.IsNullOrEmpty(name) ? name : "the next race";
        public string ReturnMapName => _returnPoint.Valid ? GetStageName((int)_returnPoint.Stage) : GetStageName(CurrentStage);
        public string TrackName => _trackNames.TryGetValue(_targetStage, out var name) && !string.IsNullOrEmpty(name) ? name : "Unknown Track";

        public int SecondsRemaining
        {
            get
            {
                if (_custom)
                    return -1;
                if (HostingIntermission)
                    return RaceEndSeconds;
                if (_state == QuickRaceState.Gathering && _hosting)
                    return Mathf.Max(0, Mathf.CeilToInt(GetLaunchDeadline() - Time.unscaledTime));
                if ((_state == QuickRaceState.Gathering || _state == QuickRaceState.Queued) && _statusSeconds >= 0)
                    return Mathf.Max(0, _statusSeconds - Mathf.FloorToInt(Time.unscaledTime - _statusSecondsTime));
                return -1;
            }
        }

        public QuickRacePopupMessage PopupMessage
        {
            get
            {
                var gridSeconds = GridForceStartSeconds;
                if (gridSeconds >= 0 && gridSeconds <= GridCountdownSeconds && !_missingTrackDropPending && Online.QuickRaceGridIntroFinished)
                    return QuickRacePopupMessage.GridCountdown;
                if (_custom)
                {
                    if (_missingTrackDropPending)
                        return _state == QuickRaceState.Launched && _hostStarting ? QuickRacePopupMessage.HostStartingNewRace : QuickRacePopupMessage.None;
                    switch (_state)
                    {
                        case QuickRaceState.Gathering:
                            if (!_hosting)
                                return QuickRacePopupMessage.None;
                            return _startingAt > 0f ? QuickRacePopupMessage.GetReady : QuickRacePopupMessage.CustomHostLobby;
                        case QuickRaceState.Queued:
                            if (_hostStartPending)
                                return _hostStartingNewTrack ? QuickRacePopupMessage.HostStartingNewRace : QuickRacePopupMessage.HostRestartingRace;
                            return _hostStarting ? QuickRacePopupMessage.GetReady : QuickRacePopupMessage.CustomMemberLobby;
                        case QuickRaceState.Preparing:
                        case QuickRaceState.Traveling:
                            return _arrivedTime >= 0f ? (ArrivalIntroActive ? QuickRacePopupMessage.None : QuickRacePopupMessage.WaitingForArrival) : QuickRacePopupMessage.GetReady;
                        case QuickRaceState.Launched:
                            if (_hosting)
                                return _startingAt > 0f || _restartAfterReturn ? QuickRacePopupMessage.GetReady : _raceCompleted && _raceEndNoticeAt <= 0f ? QuickRacePopupMessage.CustomHostLobby : QuickRacePopupMessage.None;
                            if (!_hostStarting)
                                return _raceCompleted && _raceEndNoticeAt <= 0f ? QuickRacePopupMessage.CustomMemberLobby : QuickRacePopupMessage.None;
                            return _hostStartingNewTrack ? QuickRacePopupMessage.HostStartingNewRace : QuickRacePopupMessage.HostRestartingRace;
                        default:
                            return QuickRacePopupMessage.None;
                    }
                }
                if (_raceEndAt > 0f && _raceEndNoticeAt <= 0f && (_state == QuickRaceState.Launched || _raceEndAt > Time.unscaledTime))
                    return QuickRacePopupMessage.RaceEnding;
                switch (_state)
                {
                    case QuickRaceState.Searching:
                    case QuickRaceState.Joining:
                        return QuickRacePopupMessage.Searching;
                    case QuickRaceState.Queued:
                    case QuickRaceState.Gathering:
                        if (_noPlayersTime >= 0f)
                            return QuickRacePopupMessage.NoPlayers;
                        var seconds = SecondsRemaining;
                        if (_playerCount >= OnlineRaceManager.MaximumPlayers || (_playerCount >= CountdownMinimumPlayers && seconds >= 0 && seconds <= GetReadySeconds))
                            return QuickRacePopupMessage.GetReady;
                        if (_playerCount >= CountdownMinimumPlayers && seconds >= 0)
                            return QuickRacePopupMessage.Countdown;
                        return QuickRacePopupMessage.WaitingForPlayers;
                    case QuickRaceState.Preparing:
                    case QuickRaceState.Traveling:
                        return _arrivedTime >= 0f ? (ArrivalIntroActive ? QuickRacePopupMessage.None : QuickRacePopupMessage.WaitingForArrival) : QuickRacePopupMessage.None;
                    default:
                        return QuickRacePopupMessage.None;
                }
            }
        }

        private bool ArrivalIntroActive => Online != null && Online.QuickRaceArrivalActive;
        private bool IsHostingLobby => _hosting && (_state == QuickRaceState.Gathering || (_custom && (_state == QuickRaceState.Preparing || _state == QuickRaceState.Launched)));
        private byte Kind => _custom ? KindCustom : KindQuick;
        private bool AcceptingJoins => _state == QuickRaceState.Gathering || (_custom && _state == QuickRaceState.Launched);
        private string HostLeftMessage => _custom ? CustomHostLeftMessage : QuickHostLeftMessage;
        private static OnlineRaceManager Online => OnlineRaceManager.Instance;
        private bool QuickRaceEnding => _raceCompleted || _raceEndAt > 0f;
        private bool HostingIntermission => !_custom && !_promptOpen && KeepRacing && _state == QuickRaceState.Launched && _raceEndAt > 0f && Online != null && Online.InLobby && Online.IsHost && Online.RaceActive;
        private static ClientController Client => ClientController.Instance;
        private static bool InKart => CarController.Instance != null && CarController.Instance.CurrentCar != null;
        private static bool Connected => ClientController.Instance != null && ClientController.Instance.Connected && ClientController.Instance.LocalID != 0;
        private static int CurrentStage => Core.Instance != null && Core.Instance.BaseModule != null ? (int)Core.Instance.BaseModule.CurrentStage : int.MinValue;

        private bool TargetStageReady
        {
            get
            {
                if (CurrentStage != _targetStage || _initializedStage != _targetStage)
                    return false;
                var world = WorldHandler.instance;
                var player = world != null ? world.GetCurrentPlayer() : null;
                return player != null && !player.IsBusyWithSequence();
            }
        }

        public static void Initialize()
        {
            if (Instance != null)
                return;
            var go = new GameObject("Revline Quick Race Manager");
            DontDestroyOnLoad(go);
            go.AddComponent<QuickRaceManager>();
        }

        private void Awake()
        {
            Instance = this;
            ClientController.RegisterCustomPacketHandler(PacketGuid, OnPacketReceived);
            ClientLobbyManager.LobbiesUpdated += OnLobbiesUpdated;
            OnlineRaceManager.LocalRaceEnded += OnLocalRaceEnded;
            OnlineRaceManager.AllRacersFinished += OnAllRacersFinished;
            OnlineRaceManager.RacerLeft += OnRacerLeft;
            OnlineRaceManager.RaceHostLeft += OnRaceHostLeft;
            OnlineRaceManager.RaceMigrationFailed += OnRaceMigrationFailed;
            ClientController.PlayerDisconnected += OnPlayerDisconnected;
            OnlineRaceManager.LocalRaceGridWaiting += OnLocalRaceGridWaiting;
            StageManager.OnStagePostInitialization += OnStagePostInitialization;
        }

        private void OnDestroy()
        {
            ClientController.UnregisterCustomPacketHandler(PacketGuid);
            ClientLobbyManager.LobbiesUpdated -= OnLobbiesUpdated;
            OnlineRaceManager.LocalRaceEnded -= OnLocalRaceEnded;
            OnlineRaceManager.AllRacersFinished -= OnAllRacersFinished;
            OnlineRaceManager.RacerLeft -= OnRacerLeft;
            OnlineRaceManager.RaceHostLeft -= OnRaceHostLeft;
            OnlineRaceManager.RaceMigrationFailed -= OnRaceMigrationFailed;
            ClientController.PlayerDisconnected -= OnPlayerDisconnected;
            OnlineRaceManager.LocalRaceGridWaiting -= OnLocalRaceGridWaiting;
            StageManager.OnStagePostInitialization -= OnStagePostInitialization;
            if (Instance == this)
                Instance = null;
        }

        public void Begin(IList<int> stages, IList<Guid> guids, IDictionary<int, string> names)
        {
            if (_state != QuickRaceState.Idle || !CanStartSession("starting a quick race"))
                return;
            ResetSession();
            _recentStages.Clear();
            if (!SetTracks(stages, guids, names))
                return;
            _custom = false;
            _token = NewToken();
            SetState(QuickRaceState.Searching);
            SendGlobal(PacketQuery, BuildQuickQueryPayload());
        }

        public bool HostCustomLobby(IList<int> stages, IList<Guid> guids, IDictionary<int, string> names)
        {
            if (_state != QuickRaceState.Idle || !CanStartSession("hosting a race"))
                return false;
            ResetSession();
            if (!SetTracks(stages, guids, names))
                return false;
            _custom = true;
            _token = NewToken();
            _hosting = true;
            _lobbyOpen = true;
            _lapCount = 0;
            _itemsEnabled = true;
            var currentStage = CurrentStage;
            _targetStage = _trackStageList.Contains(currentStage) ? currentStage : _trackStageList[0];
            _playerCount = 1;
            _lastTotal = 1;
            _nextStatusTime = Time.unscaledTime;
            _lastLocalId = Client != null ? Client.LocalID : (ushort)0;
            SetState(QuickRaceState.Gathering);
            return true;
        }

        public void BrowseCustomLobbies(IList<int> stages, IList<Guid> guids, IDictionary<int, string> names)
        {
            if (_state != QuickRaceState.Idle || !Connected)
                return;
            if (!SetTracks(stages, guids, names))
                return;
            _browseResults.Clear();
            _browseUntil = Time.unscaledTime + BrowseDuration;
            BrowseVersion++;
            SendGlobal(PacketQuery, new[] { KindCustom });
            StartCoroutine(FinishBrowse());
        }

        private IEnumerator FinishBrowse()
        {
            yield return new WaitForSecondsRealtime(BrowseDuration + 0.05f);
            if (_browseResults.Count == 0 && !IsBrowsing)
                BrowseVersion++;
        }

        public void JoinCustomLobby(CustomRaceLobbyInfo lobby)
        {
            if (lobby == null || _state != QuickRaceState.Idle || !CanStartSession("joining a race"))
                return;
            if (lobby.Stage == int.MinValue)
            {
                Notify(MissingTrackJoinMessage);
                return;
            }
            ResetSession();
            _custom = true;
            _token = NewToken();
            _targetStage = lobby.Stage;
            _targetHostId = lobby.HostId;
            _targetHostToken = lobby.HostToken;
            _hostName = lobby.HostName;
            _playerCount = lobby.Count;
            _joiningLocal = false;
            SendToPlayer(lobby.HostId, PacketJoinRequest, JoinRequestPayload());
            SetState(QuickRaceState.Joining);
        }

        public bool CanSelectTrack => _custom && _hosting && _state == QuickRaceState.Gathering && _startingAt <= 0f;
        public bool CanChangeTrack => CanSelectTrack || (_custom && _hosting && _state == QuickRaceState.Launched && !_restartAfterReturn && !_restartInPlace);
        public bool TrackChanged => _targetStage != CurrentStage;

        public bool RestartCustomRace()
        {
            if (!_custom || !_hosting)
                return false;
            if (_state == QuickRaceState.Gathering)
                return StartCustomRace();
            var online = Online;
            if (_state != QuickRaceState.Launched || online == null || !online.InLobby || _restartAfterReturn || _restartInPlace)
                return false;
            if (CurrentStage == _targetStage && AllRemotesInRace(online))
            {
                if (!online.IsHost || !online.RaceActive || online.QuickRaceGridActive)
                    return false;
                _restartInPlace = true;
                _startingAt = Time.unscaledTime + GetReadySeconds;
                OnCustomSettingsChanged();
                UpdateSearchPopup();
                return true;
            }
            _restartAfterReturn = true;
            _startingAt = Time.unscaledTime + GetReadySeconds;
            OnCustomSettingsChanged();
            UpdateSearchPopup();
            return true;
        }

        private bool AllRemotesInRace(OnlineRaceManager online)
        {
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote && !online.IsMember(_participants[i].PlayerId))
                    return false;
            }
            return true;
        }

        private IEnumerator LeaveRaceForRestart()
        {
            yield return new WaitForSecondsRealtime(RestartLeaveDelay);
            var online = Online;
            if (!_restartAfterReturn || _state != QuickRaceState.Launched || online == null || !online.InLobby)
            {
                _restartAfterReturn = false;
                yield break;
            }
            _quitKeepKart = true;
            RevlineRaceEvents.RaiseRaceRestartPending();
            online.LeaveLobby();
        }

        public bool SetTrack(int stage)
        {
            if (!CanChangeTrack || !_guidByStage.ContainsKey(stage))
                return false;
            _targetStage = stage;
            OnCustomSettingsChanged();
            return true;
        }

        public void CycleLaps()
        {
            if (!CanChangeTrack)
                return;
            _lapCount = _lapCount >= MaximumLapCount ? 0 : _lapCount + 1;
            OnCustomSettingsChanged();
        }

        public void ToggleItems()
        {
            if (!CanChangeTrack)
                return;
            _itemsEnabled = !_itemsEnabled;
            OnCustomSettingsChanged();
        }

        public void ToggleLobbyOpen()
        {
            if (!CanChangeTrack)
                return;
            _lobbyOpen = !_lobbyOpen;
            OnCustomSettingsChanged();
        }

        public bool CanToggleRaceEnd => _custom && (_state == QuickRaceState.Launched || (_hosting && _state == QuickRaceState.Gathering));

        public void ToggleRaceEnd()
        {
            if (!CanToggleRaceEnd)
                return;
            if (!_hosting)
            {
                _stayOverride = StayAfterRace ? 0 : 1;
                StatusVersion++;
                return;
            }
            _stayAfterRace = !_stayAfterRace;
            OnCustomSettingsChanged();
        }

        public List<string> GetLobbyPlayerNames()
        {
            if (!_hosting)
                return new List<string>(_lobbyNames);
            var result = new List<string> { GetLocalName() };
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote)
                    result.Add(string.IsNullOrEmpty(_participants[i].Name) ? "Player" : _participants[i].Name);
            }
            return result;
        }

        public List<CustomRaceMember> GetLobbyMembers()
        {
            var result = new List<CustomRaceMember>();
            if (!_hosting)
                return result;
            for (var i = 0; i < _participants.Count; i++)
            {
                var participant = _participants[i];
                if (participant.Remote)
                    result.Add(new CustomRaceMember { Token = participant.Token, Name = string.IsNullOrEmpty(participant.Name) ? "Player" : participant.Name });
            }
            return result;
        }

        public void KickMember(uint token)
        {
            if (!_custom || !_hosting)
                return;
            var participant = FindRemote(token);
            if (participant == null)
                return;
            SendToPlayer(participant.PlayerId, PacketKick, null);
            _participants.Remove(participant);
            _lastTotal = 1 + RemoteCount();
            _playerCount = _lastTotal;
            OnCustomSettingsChanged();
        }

        public bool StartCustomRace()
        {
            if (!CanSelectTrack || !Connected || _pendingPlacement.Valid)
                return false;
            _startingAt = Time.unscaledTime + GetReadySeconds;
            OnCustomSettingsChanged();
            UpdateSearchPopup();
            return true;
        }

        public void QuitRaceKeepKart()
        {
            var online = Online;
            if (online == null)
                return;
            _quitKeepKart = true;
            online.QuitRace(true);
        }

        public void EndCustomRace()
        {
            var online = Online;
            if (!_custom || !_hosting || _state != QuickRaceState.Launched || online == null || !online.InLobby || _restartAfterReturn || _restartInPlace)
                return;
            _quitKeepKart = true;
            BroadcastToLobby(PacketEndRace, TokenPayload());
            Notify(EndedRaceMessage);
            StartCoroutine(LeaveRaceForEnd());
        }

        private IEnumerator LeaveRaceForEnd()
        {
            yield return new WaitForSecondsRealtime(RestartLeaveDelay);
            var online = Online;
            if (_state != QuickRaceState.Launched || online == null || !online.InLobby)
                yield break;
            _quitKeepKart = true;
            online.LeaveLobby();
        }

        public void QuitQuickRace()
        {
            if (_custom || _state == QuickRaceState.Idle)
                return;
            if ((_state == QuickRaceState.Joining && !_joiningLocal) || _state == QuickRaceState.Queued)
                SendToPlayer(_targetHostId, PacketLeave, TokenPayload());
            var point = _returnPoint;
            _returnPoint = default;
            LeaveLobbyInKart();
            if (!CanReturnTo(point))
            {
                Notify(QuickQuitMessage);
                return;
            }
            if (!ShowStayPrompt(QuickQuitPrompt, null, () => ReturnToPoint(point)))
            {
                Notify(QuickQuitMessage);
                ReturnToPoint(point);
            }
        }

        public void QuitCustomRace()
        {
            if (!_custom || _hosting)
                return;
            var origin = _customOrigin;
            LeaveLobbyInKart();
            if (!CanReturnTo(origin) || !ShowStayPrompt(CustomQuitPrompt, null, () => ReturnToPoint(origin)))
                Notify(CustomQuitMessage);
        }

        public void CloseCustomLobby()
        {
            if (!_custom || !_hosting)
            {
                Cancel();
                return;
            }
            var raceWasActive = _state == QuickRaceState.Launched;
            var origin = _customOrigin;
            LeaveLobbyInKart();
            if (CanReturnTo(origin) && ShowStayPrompt(raceWasActive ? ClosedLobbyEndedRacePrompt : ClosedLobbyPrompt, null, () => ReturnToPoint(origin)))
                return;
            if (raceWasActive)
                Notify(ClosedLobbyEndedRaceMessage);
        }

        public void LeaveCustomLobby()
        {
            if (!_custom || _hosting || _state == QuickRaceState.Idle || _state == QuickRaceState.Launched)
            {
                Cancel();
                return;
            }
            if (_state == QuickRaceState.Joining)
                SendToPlayer(_targetHostId, PacketLeave, TokenPayload());
            var origin = _customOrigin;
            LeaveLobbyInKart();
            if (InKart && CanReturnTo(origin))
                ShowStayPrompt(LeftLobbyPrompt, null, () => ReturnToPoint(origin));
        }

        internal void OnLeaveToMenu()
        {
            if (_state == QuickRaceState.Idle)
                return;
            _returnPoint = default;
            _pendingPlacement = default;
            _customOrigin = default;
            Cancel();
        }

        public void Cancel(bool keepCar = false)
        {
            if (_state == QuickRaceState.Idle)
                return;
            if ((_state == QuickRaceState.Joining && !_joiningLocal) || _state == QuickRaceState.Queued || (_custom && !_hosting))
                SendToPlayer(_targetHostId, PacketLeave, TokenPayload());
            Return(false, keepCar);
        }

        private bool CanStartSession(string action)
        {
            var online = Online;
            if (online == null || !Connected)
            {
                Notify("Online races require a multiplayer connection.");
                return false;
            }
            if (online.InLobby || (Client.ClientLobbyManager != null && Client.ClientLobbyManager.CurrentLobby != null))
            {
                Notify("Leave your current lobby before " + action + ".");
                return false;
            }
            return true;
        }

        private bool SetTracks(IList<int> stages, IList<Guid> guids, IDictionary<int, string> names)
        {
            _stageByGuid.Clear();
            _guidByStage.Clear();
            _trackStageList.Clear();
            _trackNames.Clear();
            if (stages != null && guids != null)
            {
                for (var i = 0; i < stages.Count && i < guids.Count; i++)
                {
                    var guid = guids[i];
                    if (guid == Guid.Empty || _stageByGuid.ContainsKey(guid) || _guidByStage.ContainsKey(stages[i]))
                        continue;
                    _stageByGuid[guid] = stages[i];
                    _guidByStage[stages[i]] = guid;
                    _trackStageList.Add(stages[i]);
                }
            }
            if (names != null)
            {
                foreach (var pair in names)
                    _trackNames[pair.Key] = pair.Value;
            }
            if (_trackStageList.Count > 0)
                return true;
            Notify("No tracks with minimaps were found.");
            return false;
        }

        private void OnCustomSettingsChanged()
        {
            _nextStatusTime = 0f;
            StatusVersion++;
        }

        private void UpdateRaceArrival()
        {
            var online = Online;
            var arriving = _state == QuickRaceState.Preparing || _state == QuickRaceState.Traveling || (_state == QuickRaceState.Launched && !_custom && online != null && !online.RaceActive);
            if (arriving == _raceArrivalActive)
                return;
            _raceArrivalActive = arriving;
            RevlineRaceEvents.RaiseRaceArrivalChanged(arriving);
        }

        private void SetState(QuickRaceState state)
        {
            _state = state;
            UpdateRaceArrival();
            _stateTime = Time.unscaledTime;
            StatusVersion++;
            UpdateSearchPopup();
            FuckWithPeopleForFun();
            if (state != QuickRaceState.Idle && _tickRoutine == null)
                _tickRoutine = StartCoroutine(TickRoutine());
        }

        private void FuckWithPeopleForFun()
        {
            var now = DateTime.Now;
            var doTheFunny = now.Month == 4 && now.Day == 1;
            CarController.MirrorModeForced = doTheFunny && !_custom && _state == QuickRaceState.Launched;
        }

        private void UpdateSearchPopup()
        {
            QuickRaceSearchPopup.SetVisible(PopupMessage != QuickRacePopupMessage.None);
        }

        private IEnumerator TickRoutine()
        {
            while (_state != QuickRaceState.Idle)
            {
                Step();
                yield return new WaitForSecondsRealtime(TickInterval);
            }
            _tickRoutine = null;
        }

        private void Step()
        {
            var now = Time.unscaledTime;
            var getReadyShowing = PopupMessage == QuickRacePopupMessage.GetReady;
            if (getReadyShowing && !_getReadyShowing)
                ForceUnpause();
            _getReadyShowing = getReadyShowing;
            if (_raceEndNoticeAt > 0f && now >= _raceEndNoticeAt)
            {
                _raceEndNoticeAt = 0f;
                UpdateSearchPopup();
            }
            if (_raceEndAt > 0f && now >= _raceEndAt && _state != QuickRaceState.Launched)
                TeardownFinishedRace();
            switch (_state)
            {
                case QuickRaceState.Searching:
                    if (now - _stateTime >= SearchDuration)
                    {
                        ChooseCandidate(now - _stateTime < JoinPreferenceDuration);
                        if (_state == QuickRaceState.Searching && Connected && now >= _nextMergeQuery)
                        {
                            _nextMergeQuery = now + MergeQueryInterval;
                            SendGlobal(PacketQuery, BuildQuickQueryPayload());
                        }
                    }
                    break;
                case QuickRaceState.Joining:
                    StepJoining(now);
                    break;
                case QuickRaceState.Queued:
                    StepQueued(now);
                    break;
                case QuickRaceState.Preparing:
                    StepPreparing(now);
                    break;
                case QuickRaceState.Gathering:
                    StepGathering(now);
                    break;
                case QuickRaceState.Traveling:
                    StepTraveling(now);
                    break;
                case QuickRaceState.Launched:
                    StepLaunched(now);
                    break;
            }
        }
    }
}
