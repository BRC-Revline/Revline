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
    public sealed partial class QuickRaceManager : MonoBehaviour
    {
        private void OnLobbiesUpdated()
        {
            if (_state == QuickRaceState.Idle)
            {
                TryAdopt();
                return;
            }
            if (!_returning && IsInOtherLobby())
            {
                LeaveForOtherLobby();
                return;
            }
            if (_state == QuickRaceState.Queued && Connected && Client.LocalID != _lastLocalId)
            {
                _lastLocalId = Client.LocalID;
                SendToPlayer(_targetHostId, PacketJoinRequest, JoinRequestPayload());
            }
            else if (_hosting && (_state == QuickRaceState.Gathering || _state == QuickRaceState.Launched) && Connected && Client.LocalID != _lastLocalId)
            {
                _lastLocalId = Client.LocalID;
                _nextStatusTime = 0f;
                var now = Time.unscaledTime;
                for (var i = 0; i < _participants.Count; i++)
                {
                    if (_participants[i].Remote)
                        _participants[i].LastSeen = now;
                }
            }
        }

        private bool IsInOtherLobby()
        {
            var native = Client != null ? Client.ClientLobbyManager : null;
            var current = native != null ? native.CurrentLobby : null;
            if (current == null || current.LobbyState == null)
                return false;
            var online = Online;
            if (online != null && online.InLobby && online.IsQuickRace)
                return false;
            if (_state == QuickRaceState.Launched && online != null && (online.RaceActive || online.RaceStartPending))
                return false;
            if (_state == QuickRaceState.Traveling && current.LobbyState.Id == _targetLobbyId)
                return false;
            if (_state == QuickRaceState.Preparing && current.LobbyState.HostId == Client.LocalID && current.LobbyState.Gamemode == GamemodeIDs.ProSkaterScoreBattle)
                return false;
            return true;
        }

        private void LeaveForOtherLobby()
        {
            if ((_state == QuickRaceState.Joining && !_joiningLocal) || _state == QuickRaceState.Queued || (_custom && !_hosting))
                SendToPlayer(_targetHostId, PacketLeave, TokenPayload());
            if (_returnPoint.Valid && CurrentStage != (int)_returnPoint.Stage)
                _returnPoint = default;
            Notify(_custom ? "Left the race lobby." : "Left the quick race.");
            Return();
        }

        internal void OnLocalStageExit()
        {
            if (!_custom || !_hosting || (_state != QuickRaceState.Gathering && _state != QuickRaceState.Launched))
                return;
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote)
                    SendToPlayer(_participants[i].PlayerId, PacketHostTravel, TokenPayload());
            }
        }

        private void OnApplicationQuit()
        {
            if (_custom && _hosting && IsActive)
                SendCancelToRemotes();
        }

        private void SendLeaveToRaceHost()
        {
            var online = Online;
            var hostId = online != null && online.InLobby ? online.HostId : _targetHostId;
            if (hostId != 0 && Client != null && hostId != Client.LocalID)
                SendToPlayer(hostId, PacketLeave, TokenPayload());
        }

        private void RemoveRemoteParticipant(Participant participant)
        {
            var online = Online;
            _participants.Remove(participant);
            StatusVersion++;
            if (_state == QuickRaceState.Launched && online != null && online.IsHost && online.InLobby)
                BroadcastParticipants();
        }

        private void DropDisconnectedPlayer(ushort playerId)
        {
            for (var i = _lateJoiners.Count - 1; i >= 0; i--)
            {
                if (_lateJoiners[i].PlayerId == playerId)
                {
                    _lateJoiners.RemoveAt(i);
                    StatusVersion++;
                }
            }
            var online = Online;
            var hostingRace = (_hosting && _state == QuickRaceState.Preparing) || (_state == QuickRaceState.Launched && online != null && online.IsHost);
            if (!IsHostingLobby && !hostingRace)
                return;
            var participant = hostingRace ? FindRaceParticipant(0, playerId) : FindRemoteByPlayer(playerId);
            if (participant != null)
                RemoveRemoteParticipant(participant);
        }

        private void OnPlayerDisconnected(ushort playerId)
        {
            if (playerId != 0)
                DropDisconnectedPlayer(playerId);
            if (!_custom || _hosting || playerId == 0 || playerId != _targetHostId || _hostTraveling)
                return;
            if (_state == QuickRaceState.Queued || _state == QuickRaceState.Launched)
                CloseByHost(CustomHostLeftMessage, CustomHostLeftPrompt);
        }

        private void OnHostLeft()
        {
            if (_missingTrackDropPending)
                return;
            if (_custom && !_hosting)
                CloseByHost(CustomHostLeftMessage, CustomHostLeftPrompt);
            else if (_custom)
            {
                ClosePhone();
                Fail(HostLeftMessage);
            }
            else
                FailHostLeft();
        }

        private void FailHostLeft()
        {
            var point = _returnPoint;
            if (!point.Valid)
            {
                ClosePhone();
                Fail(QuickHostLeftMessage);
                return;
            }
            _returnPoint = default;
            LeaveLobbyInKart();
            if (!CanReturnTo(point))
            {
                NotifyClosed(QuickHostLeftMessage);
                return;
            }
            if (!ShowStayPrompt(QuickHostLeftPrompt, null, () => ReturnToPoint(point)))
            {
                NotifyClosed(QuickHostLeftMessage);
                ReturnToPoint(point);
            }
        }

        private void CloseByHost()
        {
            CloseByHost(CustomLobbyClosedMessage, CustomLobbyClosedPrompt);
        }

        private void CloseByHost(string message, string prompt)
        {
            if (_missingTrackDropPending)
                return;
            var origin = _customOrigin;
            LeaveLobbyInKart();
            if (!CanReturnTo(origin) || !ShowStayPrompt(prompt, null, () => ReturnToPoint(origin)))
                NotifyClosed(message);
        }

        private void KickedFromLobby()
        {
            var origin = _customOrigin;
            LeaveLobbyInKart();
            if (!CanReturnTo(origin))
            {
                NotifyClosed(KickedMessage);
                return;
            }
            if (ShowStayPrompt(KickedPrompt, null, () => ReturnToPoint(origin)))
                return;
            NotifyClosed(KickedMessage);
            ReturnToPoint(origin);
        }

        private static bool CanReturnTo(ReturnPoint point)
        {
            return point.Valid && (int)point.Stage != CurrentStage;
        }

        private bool ShowStayPrompt(string message, Action onStay, Action onReturn)
        {
            _promptOpen = true;
            if (RevlineYesNoNotification.Show(message, StayLabel, ReturnLabel, () => { _promptOpen = false; onStay?.Invoke(); }, () => { _promptOpen = false; onReturn(); }))
                return true;
            _promptOpen = false;
            return false;
        }

        private void BeginMissingTrackDrop(ushort hostId, uint hostToken)
        {
            if (_missingTrackDropPending)
                return;
            _missingTrackDropPending = true;
            var origin = _custom ? _customOrigin : _returnPoint;
            var token = _token;
            SendToPlayer(hostId, PacketLeave, TokenPayload());
            _returnPoint = default;
            LeaveLobbyOnFoot();
            _droppedHostToken = hostToken;
            _droppedToken = token;
            StartCoroutine(FinishMissingTrackDrop(origin));
        }

        private IEnumerator FinishMissingTrackDrop(ReturnPoint origin)
        {
            yield return null;
            NotifyClosed(MissingTrackMessage);
            yield return null;
            while (Core.Instance != null && Core.Instance.UIManager != null && Core.Instance.UIManager.IsShowingNotification)
                yield return null;
            _missingTrackDropPending = false;
            ReturnToPoint(origin);
        }

        private void LeaveLobbyOnFoot()
        {
            LeaveLobbySession(false);
        }

        private void LeaveLobbyInKart()
        {
            LeaveLobbySession(true);
        }

        private void LeaveLobbySession(bool keepCar)
        {
            var online = Online;
            online?.CancelHostMigration();
            Return(false, keepCar);
            var controller = CarController.Instance;
            if (!keepCar && controller != null && controller.CurrentCar != null)
                controller.ExitCar();
            online?.EndOrphanedRace();
            if (keepCar && controller != null && controller.CurrentCar != null)
                ReleaseKeptCar(controller.CurrentCar);
        }

        private static void ReleaseKeptCar(DrivableCar car)
        {
            car.SetTimeTrialRevState(0f, false);
            car.SetCurrentRaceSplinePoint(string.Empty);
            car.TimeTrialControlLocked = false;
            car.TimeTrialRevInputEnabled = true;
        }

        private void ReturnToPoint(ReturnPoint point)
        {
            if (!point.Valid || _state != QuickRaceState.Idle)
                return;
            _pendingPlacement = point;
            if (CurrentStage == (int)point.Stage)
            {
                StartCoroutine(PlaceAfterDelay());
                return;
            }
            StartCoroutine(TravelBack(point.Stage));
        }

        private void Fail(string message)
        {
            Notify(message);
            Return();
        }

        private void Return(bool keepLobby = false, bool keepCar = false)
        {
            if (_state == QuickRaceState.Idle || _returning)
                return;
            _returning = true;
            var keep = keepLobby && _custom && (_hosting || _targetHostToken != 0);
            var stay = keep && ((StayAfterRace && _raceCompleted) || _quitKeepKart);
            if (_custom && !_hosting && !keep && _state != QuickRaceState.Joining)
                SendToPlayer(_targetHostId, PacketLeave, TokenPayload());
            else if (!_custom && !_hosting && (_state == QuickRaceState.Traveling || _state == QuickRaceState.Launched))
                SendLeaveToRaceHost();
            if (_hosting && !keep && (_state == QuickRaceState.Preparing || _state == QuickRaceState.Gathering || (_custom && _state == QuickRaceState.Launched)))
                SendCancelToRemotes();
            if (!stay)
                LeaveRace(keepCar);
            var point = stay || _custom ? default(ReturnPoint) : _returnPoint;
            if (keep)
            {
                ReturnToLobby();
            }
            else
            {
                ResetSession();
                SetState(QuickRaceState.Idle);
            }
            _returning = false;
            if (!point.Valid)
                return;
            _pendingPlacement = point;
            if (CurrentStage == (int)point.Stage)
            {
                StartCoroutine(PlaceAfterDelay());
                return;
            }
            StartCoroutine(TravelBack(point.Stage));
        }

        private void LeaveRace(bool keepCar = false)
        {
            var online = Online;
            var raceWasActive = online != null && online.RaceActive;
            var controller = CarController.Instance;
            var waitingKart = (_state == QuickRaceState.Preparing || _state == QuickRaceState.Traveling) && controller != null && controller.CurrentCar != null && controller.CurrentCar.TimeTrialControlLocked;
            var exitCar = raceWasActive || _state == QuickRaceState.Launched || waitingKart;
            var native = Client != null ? Client.ClientLobbyManager : null;
            if (native != null && native.QueuedLobby != 0 && native.QueuedLobby == _targetLobbyId)
                native.QueueJoinLobby(0);
            if (online != null && _state == QuickRaceState.Preparing)
            {
                online.CancelLobbyCreate();
            }
            else if (online != null && online.InLobby && online.IsQuickRace)
            {
                _ignoredLobbyId = online.CurrentLobbyId;
                if (raceWasActive)
                    online.QuitRace(keepCar);
                else
                    online.LeaveLobby();
            }
            if (controller == null || controller.CurrentCar == null)
                return;
            if (keepCar)
                ReleaseKeptCar(controller.CurrentCar);
            else if (exitCar)
                controller.ExitCar();
        }

        private void ReturnToLobby()
        {
            var now = Time.unscaledTime;
            _returnPoint = default;
            _slot = 0;
            _readySent = false;
            _startRequested = false;
            _finishTime = -1f;
            _quitKeepKart = false;
            _startingAt = 0f;
            _restartInPlace = false;
            _hostStartPending = !_hosting && _hostStarting;
            _hostStarting = false;
            _lastHostId = 0;
            _arrivedTime = -1f;
            _createRequested = false;
            _targetLobbyId = 0;
            _lastLocalId = Client != null ? Client.LocalID : (ushort)0;
            if (_hosting)
            {
                for (var i = _participants.Count - 1; i >= 0; i--)
                {
                    var participant = _participants[i];
                    if (!participant.Remote)
                    {
                        _participants.RemoveAt(i);
                        continue;
                    }
                    participant.Ready = false;
                    participant.Slot = -1;
                    participant.LastSeen = now;
                }
                _lastTotal = 1 + RemoteCount();
                _playerCount = _lastTotal;
                _nextStatusTime = now;
                SetState(QuickRaceState.Gathering);
                if (_restartAfterReturn)
                {
                    _restartAfterReturn = false;
                    _startingAt = now;
                    OnCustomSettingsChanged();
                }
                return;
            }
            _participants.Clear();
            _lastStatusTime = now;
            SetState(QuickRaceState.Queued);
        }

        private IEnumerator TravelBack(Stage stage)
        {
            var end = Time.unscaledTime + LeaveLobbyWait;
            while (Time.unscaledTime < end && Client != null && Client.ClientLobbyManager != null && Client.ClientLobbyManager.CurrentLobby != null)
                yield return null;
            if (_pendingPlacement.Valid && _pendingPlacement.Stage == stage && Core.Instance != null)
                ExitStage(stage);
        }

        private void SaveReturnPoint()
        {
            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (player == null || Core.Instance == null || Core.Instance.BaseModule == null)
                return;
            _returnPoint = new ReturnPoint
            {
                Valid = true,
                Stage = Core.Instance.BaseModule.CurrentStage,
                Position = player.transform.position,
                Rotation = player.transform.rotation,
                Boost = player.boostCharge
            };
            if (_custom && !_customOrigin.Valid)
                _customOrigin = _returnPoint;
        }

        private void OnStagePostInitialization()
        {
            _initializedStage = CurrentStage;
            _promptOpen = false;
            if (_state == QuickRaceState.Preparing || _state == QuickRaceState.Traveling)
                ForceUnpause();
            if (_pendingPlacement.Valid)
                StartCoroutine(PlaceAfterDelay());
        }

        private static void ExitStage(Stage stage)
        {
            ForceUnpause();
            Core.Instance.BaseModule.StageManager.ExitCurrentStage(stage);
        }

        private static void ForceUnpause()
        {
            var core = Core.Instance;
            var baseModule = core != null ? core.BaseModule : null;
            if (baseModule == null)
                return;
            var uiManager = core.UIManager;
            var navigation = uiManager != null ? uiManager.menuNavigationController : null;
            if (baseModule.IsInGamePaused && navigation != null)
            {
                navigation.StopAllCoroutines();
                navigation.menuTransitionQueue.Clear();
                navigation.currentMenuTransitionState = navigation.DEFAULT_MENU_TRANSITION_STATE;
                var pauseMenu = uiManager.pauseMenu;
                if (pauseMenu != null)
                    pauseMenu.resumingGame = navigation.IsMenuPartOfMenuStack(pauseMenu);
                uiManager.PopAllMenusInstant();
                navigation.SetupUINavigation();
                if (baseModule.IsInGamePaused && pauseMenu != null && pauseMenu.worldHandler != null)
                    pauseMenu.ActivateGame();
            }
            if (baseModule.IsInGamePaused)
                baseModule.UnPauseGame((PauseType)65535);
        }

        private IEnumerator PlaceAfterDelay()
        {
            yield return new WaitForSecondsRealtime(PlacementDelay);
            var point = _pendingPlacement;
            if (!point.Valid || CurrentStage != (int)point.Stage)
                yield break;
            _pendingPlacement = default;
            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (player == null)
                yield break;
            world.PlaceCurrentPlayerAt(point.Position, point.Rotation, true);
            player.boostCharge = point.Boost;
        }

        private void ResetSession()
        {
            _candidates.Clear();
            _participants.Clear();
            _lobbyNames.Clear();
            _candidateIndex = 0;
            _joiningLocal = false;
            _targetStage = int.MinValue;
            _targetLobbyId = 0;
            _targetHostId = 0;
            _targetHostToken = 0;
            _slot = 0;
            _hosting = false;
            _custom = false;
            _lapCount = 0;
            _itemsEnabled = true;
            _lobbyOpen = true;
            _stayAfterRace = true;
            _stayOverride = -1;
            _quitKeepKart = false;
            _startingAt = 0f;
            _hostStarting = false;
            _hostStartPending = false;
            _raceCompleted = false;
            _hostName = null;
            _arrivedTime = -1f;
            _createRequested = false;
            _readySent = false;
            _startRequested = false;
            _finishTime = -1f;
            _lastHostId = 0;
            _noPlayersTime = -1f;
            _returnPoint = default;
            _raceEndNoticeAt = 0f;
            _playerCount = 0;
            _statusSeconds = -1;
            _successorToken = 0;
            _successorId = 0;
            _formerHostToken = 0;
            _droppedHostToken = 0;
            LaunchSequence++;
            _migrateUntil = 0f;
            _preferredStage = int.MinValue;
            _nextStage = int.MinValue;
            _nextStageFromHost = false;
            _raceEndAt = 0f;
            _finishedRaceLobbyId = 0;
            _nextSearchAt = 0f;
            _aloneAfterRace = false;
            _localQuit = false;
            _rescueBonusUsed = false;
            for (var i = 0; i < _lateJoiners.Count; i++)
                SendToPlayer(_lateJoiners[i].PlayerId, PacketCancel, null);
            _lateJoiners.Clear();
            _nextMergeQuery = 0f;
            _restartAfterReturn = false;
            _restartInPlace = false;
            _hostLeftPopupPending = false;
            _hostStartingNewTrack = false;
            _customOrigin = default;
            _hostTraveling = false;
            _hostTravelId = 0;
        }
    }
}
