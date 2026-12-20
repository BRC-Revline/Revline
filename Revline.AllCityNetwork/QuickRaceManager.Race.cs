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
        private void Launch(float now)
        {
            var remotes = new List<Participant>();
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote)
                    remotes.Add(_participants[i]);
            }
            _participants.Clear();
            _participants.Add(new Participant
            {
                Token = _token,
                PlayerId = Client.LocalID,
                Slot = 0
            });
            var slot = 1;
            if (!_returnPoint.Valid)
                SaveReturnPoint();
            var targetGuid = GetTargetGuid();
            var launched = new List<Participant>();
            for (var i = 0; i < remotes.Count; i++)
            {
                var remote = remotes[i];
                if (targetGuid != Guid.Empty && remote.MissingTrack == targetGuid)
                {
                    SendToPlayer(remote.PlayerId, PacketLaunch, LaunchPayload(0));
                    continue;
                }
                if (slot >= OnlineRaceManager.MaximumPlayers)
                {
                    SendToPlayer(remote.PlayerId, PacketJoinReject, null);
                    continue;
                }
                remote.Slot = slot++;
                remote.Ready = false;
                remote.LastSeen = now;
                _participants.Add(remote);
                launched.Add(remote);
            }
            for (var i = 0; i < launched.Count; i++)
                SendToPlayer(launched[i].PlayerId, PacketLaunch, LaunchPayload(launched[i].Slot));
            _slot = 0;
            _createRequested = false;
            _nextStatusTime = now + StatusInterval;
            _arrivedTime = CurrentStage == _targetStage ? now : -1f;
            SetState(QuickRaceState.Preparing);
            if (CurrentStage != _targetStage)
                ExitStage((Stage)_targetStage);
            else
                ForceUnpause();
        }

        private void BeginLaunched(int slot, float now)
        {
            _slot = slot;
            _launchTime = now;
            _gridDeadline = now + ReadyTimeout;
            _readySent = false;
            _startRequested = false;
            _finishTime = -1f;
            _raceCompleted = false;
            _stayOverride = -1;
            _quitKeepKart = false;
            _raceEndAt = 0f;
            _nextSearchAt = 0f;
            _aloneAfterRace = false;
            _localQuit = false;
            _rescueBonusUsed = false;
            _lateJoiners.Clear();
            _nextStage = int.MinValue;
            _nextStageFromHost = false;
            if (_custom && _hosting)
                _lobbyOpen = false;
            LaunchSequence++; // this is shit
            SetState(QuickRaceState.Launched);
        }

        private byte[] LaunchPayload(int slot)
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(GetTargetGuid().ToByteArray());
                writer.Write(_token);
                writer.Write((byte)slot);
                writer.Write((byte)_lapCount);
                writer.Write(_stayAfterRace);
                writer.Write(_itemsEnabled);
                WriteParticipants(writer);
                writer.Flush();
                return ms.ToArray();
            }
        }

        private void BroadcastParticipants()
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                WriteParticipants(writer);
                writer.Flush();
                BroadcastToLobby(PacketParticipants, ms.ToArray());
            }
            var online = Online;
            if (online != null && online.IsHost && online.QuickRaceGridActive)
                BroadcastToLobby(PacketGridDeadline, BitConverter.GetBytes(Mathf.Max(0f, _gridDeadline - Time.unscaledTime)));
        }

        private void WriteParticipants(BinaryWriter writer)
        {
            writer.Write((byte)_participants.Count);
            for (var i = 0; i < _participants.Count; i++)
            {
                var participant = _participants[i];
                writer.Write(participant.PlayerId);
                writer.Write(participant.Token);
                writer.Write((byte)participant.Slot);
                writer.Write(participant.Ready);
            }
        }

        private void StepTraveling(float now)
        {
            if (_custom)
                Online?.CancelHostMigration();
            if (!TargetStageReady || !Connected)
            {
                if (now - _stateTime > LoadTimeout)
                    Fail("Could not load the race track.");
                return;
            }
            if (_arrivedTime < 0f)
            {
                _arrivedTime = now;
                ForceUnpause();
                UpdateSearchPopup();
            }
            var online = Online;
            if (online == null)
                return;
            if (online.InLobby && online.IsQuickRace && (!_custom || online.CurrentQuickRaceToken == _targetHostToken))
            {
                BeginLaunched(_slot, now);
                StartGrid(online);
                return;
            }
            PlaceWaitingKart(online);
            var native = Client.ClientLobbyManager;
            if (native != null)
            {
                var lobbyId = online.FindQuickRaceLobby(false, _targetHostToken, _custom);
                if (lobbyId == 0 && now - _arrivedTime >= ArrivalFallbackDelay)
                    lobbyId = online.FindQuickRaceLobby(false, 0u, _custom);
                if (lobbyId != 0 && native.QueuedLobby != lobbyId && (native.CurrentLobby == null || native.CurrentLobby.LobbyState.Id != lobbyId))
                {
                    _targetLobbyId = lobbyId;
                    native.QueueJoinLobby(lobbyId);
                }
            }
            if (now - _arrivedTime > ArrivalTimeout)
                Fail("Could not find the race lobby.");
        }

        private void StepLaunched(float now)
        {
            var online = Online;
            UpdateRaceArrival();
            var gridCountdown = PopupMessage == QuickRacePopupMessage.GridCountdown;
            if (gridCountdown != _gridCountdownShown)
            {
                _gridCountdownShown = gridCountdown;
                UpdateSearchPopup();
            }
            if (_hosting && (_custom || (online != null && online.QuickRaceGridActive)) && now >= _nextStatusTime)
            {
                _nextStatusTime = now + StatusInterval;
                SendStatus();
            }
            if (_custom && _hosting && _restartInPlace && _startingAt > 0f && now >= _startingAt)
            {
                _restartInPlace = false;
                if (online != null && online.InLobby && online.IsHost && online.RaceActive && !online.QuickRaceGridActive && CurrentStage == _targetStage && AllRemotesInRace(online))
                {
                    _startingAt = 0f;
                    LaunchSequence++;
                    _lobbyOpen = false;
                    OnCustomSettingsChanged();
                    UpdateSearchPopup();
                    online.SetQuickRaceLapCount(_lapCount);
                    online.SetQuickRaceItemsEnabled(!_custom || _itemsEnabled);
                    online.RestartRace();
                }
                else
                {
                    _restartAfterReturn = true;
                }
            }
            if (_custom && _hosting && _restartAfterReturn && _startingAt > 0f && now >= _startingAt)
            {
                _startingAt = 0f;
                UpdateSearchPopup();
                BroadcastToLobby(PacketEndRace, TokenPayload());
                StartCoroutine(LeaveRaceForRestart());
            }
            if (online == null || (!online.RaceActive && !online.RaceStartPending))
            {
                ContinueAfterRace();
                return;
            }
            if (!_readySent && online.InLobby && online.QuickRaceGridIntroFinished)
            {
                _readySent = true;
                _lastHostId = online.HostId;
                MarkReady(_token, online.LocalPlayerId);
                BroadcastToLobby(PacketReady, TokenPayload());
            }
            else if (_readySent && online.InLobby && online.HostId != _lastHostId)
            {
                _lastHostId = online.HostId;
                if (!online.IsHost)
                    BroadcastToLobby(PacketReady, TokenPayload());
            }
            if (online.QuickRaceGridActive)
            {
                if (online.IsHost && online.InLobby)
                    TryStartRace(online, now);
                if (now - _launchTime > GridTimeout)
                    Fail("The race could not start.");
                return;
            }
            var racing = _finishTime < 0f || !online.AllRacersDone;
            if (online.RaceRestartIncoming || (racing && (_custom || !UpdateRaceEndCountdown(online, now))))
                return;
            if (!_custom)
            {
                if (_promptOpen)
                    return;
                if (HostingIntermission && _lateJoiners.Count > 0)
                    StepLateJoiners(now);
                var alone = online.InLobby && online.MemberCount + _lateJoiners.Count <= 1;
                if (alone != _aloneAfterRace)
                {
                    _aloneAfterRace = alone;
                    if (alone)
                        _raceEndAt = Mathf.Max(_raceEndAt, now + QuickFinishReturnDelay);
                    StatusVersion++;
                    UpdateSearchPopup();
                }
                if (_aloneAfterRace)
                {
                    if (now >= _raceEndAt)
                        ShowAloneReturnPrompt();
                    return;
                }
            }
            if (!_custom && KeepRacing)
            {
                if (now < _raceEndAt)
                    return;
                if (online.IsHost && online.InLobby)
                {
                    if (now >= _raceEndAt + RelaunchDelay)
                        RelaunchQuickRace(online, now);
                }
                else if (now - _raceEndAt >= RelaunchTimeout)
                    ContinueAfterRace();
                return;
            }
            if (racing)
            {
                if (now >= _raceEndAt)
                    Return(true);
                return;
            }
            if (now - _finishTime >= (_custom ? FinishReturnDelay : QuickFinishReturnDelay))
                Return(true);
        }

        private bool UpdateRaceEndCountdown(OnlineRaceManager online, float now)
        {
            if (_raceEndAt <= 0f && online.HalfRacersFinished)
            {
                var announcementSeconds = OnlineRaceManager.FinishAnnouncementSeconds != null ? Mathf.Max(0f, OnlineRaceManager.FinishAnnouncementSeconds()) : 0f;
                _raceEndNoticeAt = announcementSeconds > 0f ? now + announcementSeconds : 0f;
                _raceEndAt = now + announcementSeconds + RaceEndCountdownSeconds;
                SelectNextTrack(online);
                StatusVersion++;
                UpdateSearchPopup();
            }
            return _raceEndAt > 0f || (online.InLobby && online.MemberCount + _lateJoiners.Count <= 1);
        }

        private void ShowAloneReturnPrompt()
        {
            if (!_custom && CanReturnTo(_returnPoint) && ShowStayPrompt(QuickAlonePrompt, StayAfterAlone, () => Return(true, true)))
                return;
            NotifyClosed(AloneReturnMessage);
            if (!_custom && !CanReturnTo(_returnPoint))
                _returnPoint = default;
            Return(true, !_custom);
        }

        private void StayAfterAlone()
        {
            _returnPoint = default;
            Return(true, true);
        }

        private void RelaunchQuickRace(OnlineRaceManager online, float now)
        {
            var members = online.GetLobbyMembers();
            var localId = online.LocalPlayerId;
            var remotes = new List<Participant>();
            for (var i = 0; i < members.Count; i++)
            {
                if (members[i] == localId)
                    continue;
                uint token = 0;
                for (var j = 0; j < _participants.Count; j++)
                {
                    if (_participants[j].PlayerId == members[i])
                        token = _participants[j].Token;
                }
                remotes.Add(new Participant { Token = token, PlayerId = members[i], Remote = true, LastSeen = now });
            }
            remotes.AddRange(_lateJoiners);
            _lateJoiners.Clear();
            if (remotes.Count == 0)
            {
                ContinueAfterRace();
                return;
            }
            if (online.CurrentQuickRaceToken != 0)
                _token = online.CurrentQuickRaceToken;
            _participants.Clear();
            _participants.AddRange(remotes);
            _hosting = true;
            _targetStage = _trackStageList.Contains(_nextStage) ? _nextStage : CurrentStage;
            _targetLobbyId = online.CurrentLobbyId;
            _raceEndAt = 0f;
            _nextSearchAt = 0f;
            _finishedRaceLobbyId = 0;
            Launch(now);
        }

        private void ContinueAfterRace()
        {
            if (_custom || !KeepRacing || !QuickRaceEnding || _localQuit)
            {
                if (_hostLeftPopupPending)
                    FailHostLeft();
                else
                    Return(true);
                return;
            }
            var online = Online;
            if (online != null && online.InLobby && online.IsQuickRace)
            {
                _ignoredLobbyId = online.CurrentLobbyId;
                online.QuitRace(true);
            }
            _raceEndAt = 0f;
            StartNextQuickRace(online);
        }

        private void StartNextQuickRace(OnlineRaceManager online)
        {
            var point = _returnPoint;
            var nextStage = _nextStage;
            var raceEndAt = _raceEndAt;
            var raceLobbyId = online != null && online.InLobby ? online.CurrentLobbyId : 0u;
            ResetSession();
            _custom = false;
            _token = NewToken();
            _returnPoint = point;
            _preferredStage = _trackStageList.Contains(nextStage) ? nextStage : int.MinValue;
            _raceEndAt = raceEndAt;
            _finishedRaceLobbyId = raceLobbyId;
            _ignoredLobbyId = raceLobbyId;
            SetState(QuickRaceState.Searching);
            SendGlobal(PacketQuery, BuildQuickQueryPayload());
        }

        private void TeardownFinishedRace()
        {
            _raceEndAt = 0f;
            var lobbyId = _finishedRaceLobbyId;
            _finishedRaceLobbyId = 0;
            StatusVersion++;
            var online = Online;
            if (online == null || !online.InLobby || lobbyId == 0 || online.CurrentLobbyId != lobbyId)
                return;
            if (online.RaceActive)
                online.QuitRace();
            else
                online.LeaveLobby();
        }

        private void ChooseNextStage()
        {
            if (_trackStageList.Count == 0)
                return;
            _stageChoices.Clear();
            for (var i = 0; i < _trackStageList.Count; i++)
            {
                if (!_recentStages.Contains(_trackStageList[i]))
                    _stageChoices.Add(_trackStageList[i]);
            }
            if (_stageChoices.Count > 0)
            {
                _nextStage = _stageChoices[UnityEngine.Random.Range(0, _stageChoices.Count)];
                return;
            }
            var index = UnityEngine.Random.Range(0, _trackStageList.Count);
            if (_trackStageList.Count > 1 && _trackStageList[index] == _targetStage)
                index = (index + 1) % _trackStageList.Count;
            _nextStage = _trackStageList[index];
        }

        private static string GetStageName(int stage)
        {
            switch ((Stage)stage)
            {
                case Stage.hideout:
                    return "the Hideout";
                case Stage.downhill:
                    return "Versum Hill";
                case Stage.square:
                    return "Millennium Square";
                case Stage.tower:
                    return "Brink Terminal";
                case Stage.Mall:
                    return "Millennium Mall";
                case Stage.osaka:
                    return "Mataan";
                case Stage.pyramid:
                    return "Pyramid Island";
                case Stage.Prelude:
                    return "the Police Station";
                default:
                    return Instance != null && Instance._trackNames.TryGetValue(stage, out var name) && !string.IsNullOrEmpty(name) ? name : ((Stage)stage).ToString();
            }
        }

        private void TryStartRace(OnlineRaceManager online, float now)
        {
            if (online.RaceStartPending || (_startRequested && now - _startRequestTime < StartRetryDelay))
                return;
            var allReady = true;
            for (var i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].Ready)
                {
                    allReady = false;
                    break;
                }
            }
            if (!allReady && now < _gridDeadline)
                return;
            _participants.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            var ordered = new List<ushort>(_participants.Count);
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Ready && _participants[i].PlayerId != 0)
                    ordered.Add(_participants[i].PlayerId);
            }
            _startRequested = true;
            _startRequestTime = now;
            online.StartQuickRace(ordered);
        }

        private void MarkReady(uint token, ushort playerId)
        {
            var online = Online;
            Participant participant = null;
            for (var i = 0; i < _participants.Count && participant == null; i++)
            {
                if (token != 0 && _participants[i].Token == token)
                    participant = _participants[i];
            }
            for (var i = 0; i < _participants.Count && participant == null; i++)
            {
                if (_participants[i].PlayerId == playerId)
                    participant = _participants[i];
            }
            var isHost = online != null && online.IsHost;
            if (participant == null)
            {
                if (!isHost)
                    return;
                participant = new Participant { Token = token, Slot = NextFreeSlot() };
                _participants.Add(participant);
            }
            participant.PlayerId = playerId;
            participant.Ready = true;
            if (!isHost)
                return;
            if (!online.QuickRaceGridActive && playerId != online.LocalPlayerId)
            {
                SendToPlayer(playerId, PacketTooLate, null);
                return;
            }
            BroadcastParticipants();
        }

        private int NextFreeSlot()
        {
            for (var slot = 0; slot < OnlineRaceManager.MaximumPlayers; slot++)
            {
                var used = false;
                for (var i = 0; i < _participants.Count && !used; i++)
                    used = _participants[i].Slot == slot;
                if (!used)
                    return slot;
            }
            return OnlineRaceManager.MaximumPlayers - 1;
        }

        private void OnAllRacersFinished()
        {
            if (_state != QuickRaceState.Launched)
                return;
            var now = Time.unscaledTime;
            var announcementSeconds = OnlineRaceManager.FinishAnnouncementSeconds != null ? Mathf.Max(0f, OnlineRaceManager.FinishAnnouncementSeconds()) : 0f;
            _finishTime = now + announcementSeconds;
            _raceCompleted = true;
            if (_custom)
            {
                _raceEndNoticeAt = announcementSeconds > 0f ? now + announcementSeconds : 0f;
                UpdateSearchPopup();
                return;
            }
            if (_raceEndAt > 0f)
            {
                _raceEndAt = Mathf.Min(_raceEndAt, now + QuickFinishReturnDelay);
            }
            else
            {
                _raceEndNoticeAt = announcementSeconds > 0f ? now + announcementSeconds : 0f;
                _raceEndAt = now + announcementSeconds + QuickFinishReturnDelay;
            }
            SelectNextTrack(Online);
            UpdateSearchPopup();
        }

        private void SelectNextTrack(OnlineRaceManager online)
        {
            if (_targetStage != int.MinValue)
            {
                _recentStages.Remove(_targetStage);
                _recentStages.Add(_targetStage);
                if (_recentStages.Count > StaleTrackCount)
                    _recentStages.RemoveAt(0);
            }
            if (!_nextStageFromHost)
                ChooseNextStage();
            if (online != null && online.IsHost && _guidByStage.TryGetValue(_nextStage, out var guid))
            {
                _nextStageFromHost = true;
                BroadcastToLobby(PacketNextTrack, guid.ToByteArray());
            }
        }

        private void OnLocalRaceGridWaiting(DrivableCar car, double startTime)
        {
            if (_state != QuickRaceState.Launched)
                return;
            _raceCompleted = false;
            _finishTime = -1f;
            _raceEndAt = 0f;
            _raceEndNoticeAt = 0f;
            _nextSearchAt = 0f;
            UpdateSearchPopup();
        }

        internal void GetGridOrder(List<ushort> result)
        {
            for (var slot = 0; slot < OnlineRaceManager.MaximumPlayers; slot++)
            {
                for (var i = 0; i < _participants.Count; i++)
                {
                    var participant = _participants[i];
                    if (participant.Slot != slot || participant.PlayerId == 0 || result.Contains(participant.PlayerId))
                        continue;
                    result.Add(participant.PlayerId);
                    break;
                }
            }
        }

        internal int GetGridPosition(ushort playerId)
        {
            var slot = -1;
            for (var i = 0; i < _participants.Count && slot < 0; i++)
            {
                if (_participants[i].PlayerId == playerId)
                    slot = _participants[i].Slot;
            }
            if (slot < 0)
                return 0;
            var position = 1;
            for (var i = 0; i < _participants.Count; i++)
            {
                var participant = _participants[i];
                if (participant.PlayerId != 0 && participant.PlayerId != playerId && participant.Slot >= 0 && participant.Slot < slot)
                    position++;
            }
            return position;
        }

        private void OnRacerLeft(ushort playerId)
        {
            if (_state != QuickRaceState.Launched)
                return;
            for (var i = _participants.Count - 1; i >= 0; i--)
            {
                if (_participants[i].PlayerId == playerId && !_participants[i].Remote)
                    _participants.RemoveAt(i);
                else if (_participants[i].PlayerId == playerId)
                    _participants[i].Ready = true;
            }
            var online = Online;
            if (online != null && online.IsHost)
                BroadcastParticipants();
        }

        private void OnRaceMigrationFailed()
        {
            if (_missingTrackDropPending || _custom)
                return;
            if (_state == QuickRaceState.Launched && (!KeepRacing || !QuickRaceEnding || _localQuit))
                _hostLeftPopupPending = true;
            else
                NotifyClosed(QuickHostLeftMessage);
        }

        private void OnRaceHostLeft(ushort hostId)
        {
            if (_state != QuickRaceState.Launched || !_custom)
                return;
            if (_hosting || _hostTraveling || hostId != _targetHostId || (Client != null && Client.Players != null && Client.Players.ContainsKey(hostId)))
                return;
            CloseByHost(CustomHostLeftMessage, CustomHostLeftPrompt);
        }

        private bool IsTargetHostPresent()
        {
            if (!Connected || Client.LocalID != _lastLocalId || Client.Players == null)
                return true;
            return Client.Players.ContainsKey(_targetHostId);
        }

        private void OnLocalRaceEnded()
        {
            if (_state == QuickRaceState.Launched)
                _finishTime = -1f;
            if (_state == QuickRaceState.Launched && Online != null && Online.LeavingLocally)
                _localQuit = true;
            if (!_returning && _state == QuickRaceState.Launched)
                StartCoroutine(ReturnNextFrame());
        }

        private IEnumerator ReturnNextFrame()
        {
            yield return null;
            var online = Online;
            if (_state == QuickRaceState.Launched && (online == null || (!online.RaceActive && !online.RaceStartPending)))
                ContinueAfterRace();
        }
    }
}
