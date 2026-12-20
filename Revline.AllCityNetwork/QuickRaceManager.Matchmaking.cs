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
        private void StepQueued(float now)
        {
            if (_migrateUntil > 0f)
            {
                if (now > _migrateUntil)
                {
                    OnHostLeft();
                    return;
                }
                if (now >= _nextMigrateRetry)
                {
                    _nextMigrateRetry = now + MigrateRetryInterval;
                    SendToPlayer(_targetHostId, PacketJoinRequest, JoinRequestPayload());
                }
                return;
            }
            if (now - _lastStatusTime > RemoteTimeout || (now - _lastStatusTime > HostMissingTimeout && !IsTargetHostPresent()))
                OnQueuedHostLost(now);
        }

        private void OnQueuedHostLost(float now)
        {
            if (!TryMigrateQueuedHost(now))
                OnHostLeft();
        }

        private bool TryMigrateQueuedHost(float now)
        {
            if (_custom || _state != QuickRaceState.Queued || _successorToken == 0 || _successorToken == _targetHostToken)
                return false;
            if (_successorToken == _token)
            {
                BecomeMigratedHost(now);
                return true;
            }
            if (_successorId == 0)
                return false;
            _targetHostId = _successorId;
            _targetHostToken = _successorToken;
            _successorToken = 0;
            _successorId = 0;
            _migrateUntil = now + MigrateTimeout;
            _nextMigrateRetry = now;
            _lastStatusTime = now;
            return true;
        }

        private void BecomeMigratedHost(float now)
        {
            var remaining = SecondsRemaining;
            _formerHostToken = _targetHostToken;
            _hosting = true;
            _participants.Clear();
            _targetLobbyId = 0;
            _targetHostId = 0;
            _targetHostToken = 0;
            _successorToken = 0;
            _successorId = 0;
            _migrateUntil = 0f;
            _createRequested = false;
            _playerCount = 1;
            _lastTotal = 1;
            _gatherStart = now;
            _shortenedDeadline = remaining >= 0 ? now + remaining : float.MaxValue;
            _noPlayersTime = -1f;
            _fullTime = -1f;
            _statusSeconds = -1;
            _nextStatusTime = now;
            _lastLocalId = Client != null ? Client.LocalID : (ushort)0;
            SetState(QuickRaceState.Gathering);
        }

        private void ChooseCandidate(bool waitForLobby)
        {
            var online = Online;
            var currentStage = CurrentStage;
            if (online != null && _guidByStage.ContainsKey(currentStage) && (_preferredStage == int.MinValue || _preferredStage == currentStage))
            {
                var lobbies = online.Lobbies;
                for (var i = 0; i < lobbies.Count; i++)
                {
                    var lobby = lobbies[i];
                    if (!lobby.QuickRace || lobby.MemberCount >= OnlineRaceManager.MaximumPlayers || FindCandidate(lobby.LobbyId) != null || lobby.LobbyId == _finishedRaceLobbyId || (online.InLobby && lobby.LobbyId == online.CurrentLobbyId))
                        continue;
                    _candidates.Add(new Candidate
                    {
                        HostId = lobby.HostId,
                        Stage = currentStage,
                        LobbyId = lobby.LobbyId,
                        Count = lobby.MemberCount,
                        Local = true
                    });
                }
            }
            if (_preferredStage != int.MinValue)
                _candidates.RemoveAll(c => c.Stage != _preferredStage);
            if (waitForLobby && _candidates.Count == 0)
                return;
            _candidates.Sort((a, b) => a.Local != b.Local ? (a.Local ? -1 : 1) : a.Intermission != b.Intermission ? (a.Intermission ? -1 : 1) : b.Count.CompareTo(a.Count));
            _candidateIndex = 0;
            TryNextCandidate();
        }

        private Candidate FindCandidate(uint lobbyId)
        {
            for (var i = 0; i < _candidates.Count; i++)
            {
                if (_candidates[i].LobbyId == lobbyId)
                    return _candidates[i];
            }
            return null;
        }

        private void TryNextCandidate()
        {
            var online = Online;
            while (_candidateIndex < _candidates.Count)
            {
                var candidate = _candidates[_candidateIndex++];
                _targetStage = candidate.Stage;
                _targetLobbyId = candidate.LobbyId;
                _targetHostId = candidate.HostId;
                _playerCount = candidate.Count;
                if (candidate.Local)
                {
                    if (online == null)
                        continue;
                    _joiningLocal = true;
                    online.JoinLobby(candidate.LobbyId);
                    SetState(QuickRaceState.Joining);
                    return;
                }
                if (!Connected)
                    continue;
                _joiningLocal = false;
                SendToPlayer(candidate.HostId, PacketJoinRequest, JoinRequestPayload());
                SetState(QuickRaceState.Joining);
                return;
            }
            BecomeHost();
        }

        private void StepJoining(float now)
        {
            if (_joiningLocal)
            {
                var online = Online;
                if (online != null && online.InLobby && online.IsQuickRace && online.CurrentLobbyId == _targetLobbyId)
                {
                    EnterGatheringAsMember(online);
                    return;
                }
            }
            if (now - _stateTime < JoinResponseTimeout)
                return;
            if (_custom)
                Fail("Could not join that race lobby.");
            else
                TryNextCandidate();
        }

        private void EnterGatheringAsMember(OnlineRaceManager online)
        {
            _hosting = false;
            _targetStage = CurrentStage;
            _targetLobbyId = online.CurrentLobbyId;
            _targetHostId = online.HostId;
            _playerCount = online.MemberCount;
            SetState(QuickRaceState.Gathering);
        }

        private void TryAdopt()
        {
            var online = Online;
            if (online == null || !online.InLobby || !online.IsQuickRace || online.IsCustomRace || online.IsHost || online.RaceActive || online.CurrentLobbyId == _ignoredLobbyId)
                return;
            ResetSession();
            _custom = false;
            _token = NewToken();
            EnterGatheringAsMember(online);
        }

        private void BecomeHost()
        {
            _hosting = true;
            _targetStage = _trackStageList.Contains(_preferredStage) ? _preferredStage : _trackStageList[UnityEngine.Random.Range(0, _trackStageList.Count)];
            _targetLobbyId = 0;
            _createRequested = false;
            _playerCount = 1;
            var now = Time.unscaledTime;
            _gatherStart = now;
            _shortenedDeadline = float.MaxValue;
            _noPlayersTime = -1f;
            _fullTime = -1f;
            _lastTotal = 1;
            _nextStatusTime = now;
            _lastLocalId = Client != null ? Client.LocalID : (ushort)0;
            SetState(QuickRaceState.Gathering);
        }

        private void StepPreparing(float now)
        {
            if (!TargetStageReady || !Connected)
            {
                if (now - _stateTime > LoadTimeout || (_arrivedTime >= 0f && now - _arrivedTime > PrepareTimeout))
                    Fail("Could not create the race lobby.");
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
            if (online.InLobby && online.IsHost && online.IsQuickRace)
            {
                _targetLobbyId = online.CurrentLobbyId;
                if (online.IsLobbyOpen)
                    online.SetLobbyOpen(false);
                for (var i = 0; i < _participants.Count; i++)
                {
                    if (_participants[i].Token == _token)
                        _participants[i].PlayerId = online.LocalPlayerId;
                }
                BroadcastParticipants();
                BeginLaunched(0, now);
                StartGrid(online);
                return;
            }
            PlaceWaitingKart(online);
            if (!online.InLobby && (!_createRequested || now - _createTime >= CreateRetryInterval))
            {
                _createRequested = true;
                _createTime = now;
                online.CreateLobby(true, _token, _custom);
            }
            if (now - _arrivedTime > PrepareTimeout)
                Fail("Could not create the race lobby.");
        }

        private void PlaceWaitingKart(OnlineRaceManager online)
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (!(car != null && car.Driving && car.TimeTrialControlLocked))
            {
                online.PlaceLocalPlayerOnGrid(_slot);
                car = controller != null ? controller.CurrentCar : null;
            }
            if (online.BeginQuickRaceArrival(car))
                UpdateSearchPopup();
        }

        private void StartGrid(OnlineRaceManager online)
        {
            if (online.RaceActive && !online.QuickRaceGridActive)
                online.EndRaceForNextGrid();
            online.SetQuickRaceLapCount(_lapCount);
            online.SetQuickRaceItemsEnabled(!_custom || _itemsEnabled);
            if (!online.BeginQuickRaceGrid(_slot))
                Fail("Could not start the race.");
        }

        private void StepGathering(float now)
        {
            var online = Online;
            if (!_hosting)
            {
                if (online == null || !online.InLobby || !online.IsQuickRace)
                {
                    if (CurrentStage != _targetStage)
                        _returnPoint = default;
                    FailHostLeft();
                }
                return;
            }
            if (_noPlayersTime >= 0f)
            {
                if (now - _noPlayersTime >= NoPlayersMessageSeconds)
                    Return();
                return;
            }
            PruneRemotes(now);
            var total = 1 + RemoteCount();
            if (!_custom && ContinuousSearch && total <= 1 && !QuickRaceForceLaunch)
            {
                _gatherStart = now;
                _shortenedDeadline = float.MaxValue;
            }
            if (!_custom && total > _lastTotal && total >= CountdownMinimumPlayers)
            {
                var window = total >= 6 ? GatherSixPlayerTimeout : total >= 4 ? GatherFourPlayerTimeout : GatherTwoPlayerTimeout;
                _shortenedDeadline = Mathf.Min(_shortenedDeadline, now + window);
            }
            if (!_custom && total <= 1 && _noPlayersTime < 0f && Connected && now >= _nextMergeQuery)
            {
                _nextMergeQuery = now + MergeQueryInterval;
                SendGlobal(PacketQuery, BuildQuickQueryPayload());
            }
            if (total != _lastTotal)
            {
                _lastTotal = total;
                _playerCount = total;
                _nextStatusTime = now;
                StatusVersion++;
            }
            if (total >= OnlineRaceManager.MaximumPlayers)
            {
                if (_fullTime < 0f)
                    _fullTime = now;
            }
            else
            {
                _fullTime = -1f;
            }
            if (now >= _nextStatusTime)
            {
                _nextStatusTime = now + StatusInterval;
                SendStatus();
            }
            if (_custom)
            {
                if (_startingAt > 0f && now >= _startingAt && Connected)
                {
                    _startingAt = 0f;
                    Launch(now);
                }
                return;
            }
            if (now < GetLaunchDeadline() || !Connected)
                return;
            if (total <= 1 && !QuickRaceForceLaunch)
            {
                _noPlayersTime = now;
                StatusVersion++;
                return;
            }
            Launch(now);
        }

        private float GetLaunchDeadline()
        {
            var deadline = _gatherStart + GetGatherTimeout();
            deadline = Mathf.Min(deadline, _shortenedDeadline);
            if (_fullTime >= 0f)
                deadline = Mathf.Min(deadline, _fullTime + GetReadySeconds);
            return deadline;
        }

        private static float GetGatherTimeout()
        {
            return QuickRaceTimeOutTest ? GatherTimeoutTest : GatherTimeout;
        }

        private int RemoteCount()
        {
            var count = 0;
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote)
                    count++;
            }
            return count;
        }

        private void MergeIntoLobby(ushort hostId)
        {
            _preferredStage = _targetStage;
            _hosting = false;
            _participants.Clear();
            _candidates.Clear();
            _candidateIndex = 0;
            _joiningLocal = false;
            _targetLobbyId = 0;
            _targetHostId = hostId;
            _targetHostToken = 0;
            _shortenedDeadline = float.MaxValue;
            _fullTime = -1f;
            SendToPlayer(hostId, PacketJoinRequest, JoinRequestPayload());
            SetState(QuickRaceState.Joining);
        }

        private void MergeIntoHost(ushort hostId, uint hostToken, float now)
        {
            SendStatus();
            SendCancelToRemotes();
            _hosting = false;
            _participants.Clear();
            _targetLobbyId = 0;
            _targetHostId = hostId;
            _targetHostToken = hostToken;
            _formerHostToken = 0;
            _successorToken = 0;
            _successorId = 0;
            _noPlayersTime = -1f;
            _fullTime = -1f;
            _statusSeconds = -1;
            _migrateUntil = now + MigrateTimeout;
            _nextMigrateRetry = now;
            _lastStatusTime = now;
            _lastLocalId = Client != null ? Client.LocalID : (ushort)0;
            SetState(QuickRaceState.Queued);
        }

        private void PruneRemotes(float now)
        {
            if (!Connected)
                return;
            for (var i = _participants.Count - 1; i >= 0; i--)
            {
                if (_participants[i].Remote && now - _participants[i].LastSeen > RemoteTimeout)
                {
                    _participants.RemoveAt(i);
                    StatusVersion++;
                }
            }
        }

        private void SendStatus()
        {
            byte[] payload;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write((byte)Mathf.Clamp(PlayerCount, 0, byte.MaxValue));
                writer.Write((ushort)Mathf.Clamp(SecondsRemaining, 0, ushort.MaxValue));
                writer.Write(_token);
                writer.Write(GetTargetGuid().ToByteArray());
                writer.Write((byte)_lapCount);
                writer.Write(_lobbyOpen);
                writer.Write(_stayAfterRace);
                writer.Write(_startingAt > 0f);
                var successor = _state == QuickRaceState.Launched ? null : FindSuccessor();
                writer.Write(successor != null ? successor.Token : 0u);
                writer.Write(successor != null ? successor.PlayerId : (ushort)0);
                var names = GetLobbyPlayerNames();
                writer.Write((byte)Mathf.Min(names.Count, OnlineRaceManager.MaximumPlayers));
                for (var i = 0; i < names.Count && i < OnlineRaceManager.MaximumPlayers; i++)
                    writer.Write(names[i]);
                writer.Write(_itemsEnabled);
                writer.Flush();
                payload = ms.ToArray();
            }
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote)
                    SendToPlayer(_participants[i].PlayerId, PacketStatus, payload);
            }
            for (var i = 0; i < _lateJoiners.Count; i++)
                SendToPlayer(_lateJoiners[i].PlayerId, PacketStatus, payload);
            if (!_custom)
                BroadcastToLobby(PacketStatus, payload);
        }

        private Participant FindSuccessor()
        {
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote && _participants[i].PlayerId != 0)
                    return _participants[i];
            }
            return null;
        }

        private void SendCancelToRemotes()
        {
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote)
                    SendToPlayer(_participants[i].PlayerId, PacketCancel, null);
            }
        }
    }
}
