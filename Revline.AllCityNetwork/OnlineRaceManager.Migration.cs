using BombRushMP.Plugin;
using System;
using System.Collections;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        private void BroadcastHostMigration()
        {
            if (!IsHost || !IsQuickRace || !_raceActive || _allRacersFinished)
                return;
            var localId = LocalPlayerId;
            ushort newHostId = 0;
            for (var i = 0; i < _raceRoster.Count && newHostId == 0; i++)
            {
                if (_raceRoster[i] != localId && IsMember(_raceRoster[i]))
                    newHostId = _raceRoster[i];
            }
            if (newHostId == 0)
            {
                var members = GetCurrentMembers();
                for (var i = 0; i < members.Count && newHostId == 0; i++)
                {
                    if (members[i] != localId)
                        newHostId = members[i];
                }
            }
            if (newHostId == 0)
                return;
            BroadcastControl(PacketHostMigrate, BitConverter.GetBytes(newHostId));
        }

        private void BeginHostMigration(ushort previousHostId, ushort newHostId)
        {
            if (newHostId != 0)
                _migrationNewHostId = newHostId;
            if (!_migrationPending)
            {
                _migrationPending = true;
                _migrationPreviousHostId = previousHostId;
                HandleRacerDeparture(previousHostId);
                RaceHostLeft?.Invoke(previousHostId);
                if (_migrationCoroutine != null)
                    StopCoroutine(_migrationCoroutine);
                _migrationCoroutine = StartCoroutine(MigrationTimeout());
            }
            if (_migrationNewHostId == 0)
                _migrationNewHostId = ElectMigrationHost(previousHostId);
            if (_migrationNewHostId == LocalPlayerId && !_hostCreatePending && CurrentNativeLobby == null)
                CreateMigratedLobby();
        }

        private ushort ElectMigrationHost(ushort previousHostId)
        {
            var client = ClientController.Instance;
            if (client == null || client.Players == null)
                return 0;
            var localId = LocalPlayerId;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                var playerId = _raceRoster[i];
                if (playerId == 0 || playerId == previousHostId)
                    continue;
                if (_raceProgress.TryGetValue(playerId, out var state) && state.Departed)
                    continue;
                if (playerId == localId || client.Players.ContainsKey(playerId))
                    return playerId;
            }
            if (_raceRoster.Count > 0 || QuickRaceManager.Instance == null)
                return 0;
            _migrationCandidates.Clear();
            QuickRaceManager.Instance.GetGridOrder(_migrationCandidates);
            for (var i = 0; i < _migrationCandidates.Count; i++)
            {
                var playerId = _migrationCandidates[i];
                if (playerId == 0 || playerId == previousHostId)
                    continue;
                if (playerId == localId || (_raceMembersSeen.ContainsKey(playerId) && client.Players.ContainsKey(playerId)))
                    return playerId;
            }
            return 0;
        }

        public void EndOrphanedRace()
        {
            if (InLobby || !_raceActive)
                return;
            SetRaceActive(false);
            ResetRaceProgress();
            LocalRaceEnded?.Invoke();
        }

        public void CancelHostMigration()
        {
            if (!_migrationPending)
                return;
            _migrationPending = false;
            _migrationNewHostId = 0;
            if (_migrationCoroutine != null)
            {
                StopCoroutine(_migrationCoroutine);
                _migrationCoroutine = null;
            }
        }

        private void CreateMigratedLobby()
        {
            var native = NativeLobbyManager;
            if (native == null || !native.CanJoinLobby())
                return;
            _hostCreatePending = true;
            _lobbyOpen = false;
            _quickRaceLobby = true;
            _customRaceLobby = _wasCustomRaceLobby;
            _quickRaceToken = _lastQuickRaceToken;
            SendCreateTaggedLobby();
        }

        private void SendMigrateLobby(uint lobbyId)
        {
            var payload = BitConverter.GetBytes(lobbyId);
            foreach (var pair in _raceMembersSeen)
            {
                if (pair.Key != LocalPlayerId && pair.Key != _migrationPreviousHostId)
                    SendControlToPlayer(pair.Key, PacketMigrateLobby, payload);
            }
        }

        private void OnMigrationPacketReceived(ushort senderId, byte[] data)
        {
            if (data.Length < 2 || data[0] != PacketVersion)
                return;
            var type = data[1];
            if (type == PacketHostMigrate && data.Length >= 4)
            {
                if (!_migrationPending || senderId != _migrationPreviousHostId)
                    return;
                BeginHostMigration(senderId, BitConverter.ToUInt16(data, 2));
                return;
            }
            if (type != PacketMigrateLobby || data.Length < 6 || !_migrationPending)
                return;
            if (_migrationNewHostId != 0 && senderId != _migrationNewHostId)
                return;
            _migrationNewHostId = senderId;
            NativeLobbyManager?.QueueJoinLobby(BitConverter.ToUInt32(data, 2));
        }

        private void CheckMigrationComplete()
        {
            if (!_migrationPending || !InLobby)
                return;
            _migrationPending = false;
            _migrationNewHostId = 0;
            if (_migrationCoroutine != null)
            {
                StopCoroutine(_migrationCoroutine);
                _migrationCoroutine = null;
            }
            _departureCheckBlockedUntil = Time.unscaledTime + DepartureCheckGraceSeconds;
            StartCoroutine(CheckDepartedRacersAfterGrace());
            if (!IsHost)
                return;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                if (_raceProgress.TryGetValue(_raceRoster[i], out var state) && state.Finished && state.FinishPlace <= 0)
                    QueueFinishPlacementFinalization(_raceRoster[i]);
            }
        }

        private IEnumerator MigrationTimeout()
        {
            yield return new WaitForSecondsRealtime(MigrationTimeoutSeconds);
            _migrationCoroutine = null;
            if (!_migrationPending)
                yield break;
            _migrationPending = false;
            _migrationNewHostId = 0;
            var raceWasActive = _raceActive;
            if (_wasQuickRaceLobby && !_wasCustomRaceLobby)
                RaceMigrationFailed?.Invoke();
            else
                ShowHostClosedNotification();
            if (NativeLobbyManager != null && NativeLobbyManager.QueuedLobby != 0)
                NativeLobbyManager.QueueJoinLobby(0);
            if (CurrentNativeLobby != null)
            {
                _localLeavePending = true;
                NativeLobbyManager?.LeaveLobby();
            }
            SetRaceActive(false);
            ResetRaceProgress();
            if (raceWasActive)
                LocalRaceEnded?.Invoke();
        }
    }
}
