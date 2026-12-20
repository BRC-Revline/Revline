using Reptile;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        public void StartQuickRace(List<ushort> orderedMembers)
        {
            if (!IsHost || !IsQuickRace || orderedMembers == null || _raceStartSyncPending || !QuickRaceGridActive)
                return;
            var members = new List<ushort>(orderedMembers.Count);
            for (var i = 0; i < orderedMembers.Count && members.Count < MaximumPlayers; i++)
            {
                var playerId = orderedMembers[i];
                if (IsMember(playerId) && !members.Contains(playerId))
                    members.Add(playerId);
            }
            if (!members.Contains(LocalPlayerId))
                return;
            StartCoroutine(SynchronizeAndStartRace(members));
        }

        private IEnumerator SynchronizeAndStartRace(List<ushort> orderedMembers = null) // sync clock
        {
            _raceStartSyncPending = true;
            var members = orderedMembers ?? GetCurrentMembers();
            if (members.Count > MaximumPlayers)
                members.RemoveRange(MaximumPlayers, members.Count - MaximumPlayers);
            if (orderedMembers == null)
            {
                for (var i = members.Count - 1; i > 0; i--)
                {
                    var swapIndex = UnityEngine.Random.Range(0, i + 1);
                    var value = members[i];
                    members[i] = members[swapIndex];
                    members[swapIndex] = value;
                }
            }

            _clockSyncSession++;
            if (_clockSyncSession == 0)
                _clockSyncSession = 1;
            _clockSyncStates.Clear();
            for (var i = 0; i < members.Count; i++)
            {
                var playerId = members[i];
                if (playerId != LocalPlayerId)
                    _clockSyncStates[playerId] = new ClockSyncState();
            }

            for (var probe = 0; probe < ClockSyncProbeCount; probe++)
            {
                foreach (var pair in _clockSyncStates)
                    SendClockProbe(pair.Key, _clockSyncSession, probe);
                if (probe + 1 < ClockSyncProbeCount)
                    yield return new WaitForSecondsRealtime(ClockSyncProbeInterval);
            }

            var timeout = GetMonotonicSeconds() + ClockSyncTimeoutSeconds;
            while (GetMonotonicSeconds() < timeout)
            {
                var complete = true;
                foreach (var pair in _clockSyncStates)
                {
                    if (pair.Value.Samples < ClockSyncProbeCount)
                    {
                        complete = false;
                        break;
                    }
                }
                if (complete)
                    break;
                yield return null;
            }

            if (!IsHost || (_raceActive && _quickRaceGridCar == null))
            {
                _raceStartSyncPending = false;
                yield break;
            }

            foreach (var pair in _clockSyncStates)
            {
                if (pair.Value.Samples <= 0)
                {
                    if (orderedMembers != null)
                    {
                        members.Remove(pair.Key);
                        continue;
                    }
                    _raceStartSyncPending = false;
                    Core.Instance.UIManager.ShowNotification("Could not synchronize all racers. Try restarting the race.");
                    yield break;
                }
            }

            SetLobbyOpen(false);
            var trackIntroLead = orderedMembers == null && ShowTrackIntro && TrackIntroLeadSeconds != null ? TrackIntroLeadSeconds() : 0f;
            var hostCountdownStart = GetMonotonicSeconds() + (trackIntroLead > 0f ? trackIntroLead : members.Count > 1 ? RaceCountdownSyncLeadSeconds : SoloRaceCountdownSyncLeadSeconds);
            for (var i = 0; i < members.Count; i++)
            {
                var playerId = members[i];
                if (playerId == LocalPlayerId)
                    continue;
                var localCountdownStart = hostCountdownStart + _clockSyncStates[playerId].BestOffsetSeconds;
                SendStartRace(playerId, localCountdownStart, members);
            }

            _raceStartSyncPending = false;
            BeginRace(members, hostCountdownStart);
        }

        private void SendClockProbe(ushort playerId, int session, int probe)
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(session);
                writer.Write((byte)probe);
                writer.Write(GetMonotonicSeconds());
                writer.Flush();
                SendControlToPlayer(playerId, PacketClockProbe, ms.ToArray());
            }
        }

        private void SendStartRace(ushort playerId, double localCountdownStart, List<ushort> members)
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(localCountdownStart);
                writer.Write(members.Count);
                for (var i = 0; i < members.Count; i++)
                    writer.Write(members[i]);
                writer.Write((byte)_lapCountOverride);
                writer.Write(_itemsEnabled);
                writer.Flush();
                SendControlToPlayer(playerId, PacketStartRace, ms.ToArray());
            }
        }

        public void NotifyRaceIntroSkipped()
        {
            if (_arrivalCar != null)
            {
                var arrivalSkipEnd = GetMonotonicSeconds() + QuickRaceIntroSkipSeconds;
                if (arrivalSkipEnd < _arrivalIntroEnd)
                    _arrivalIntroEnd = arrivalSkipEnd;
                return;
            }
            if (!InLobby || !_raceActive || _raceProgressActive || _raceStartAccelerated)
                return;
            if (_quickRaceGridCar != null)
            {
                var skipEnd = GetMonotonicSeconds() + QuickRaceIntroSkipSeconds;
                if (skipEnd < _quickRaceGridIntroEnd)
                    _quickRaceGridIntroEnd = skipEnd;
                return;
            }
            var localId = LocalPlayerId;
            if (localId == 0 || !_raceIntroSkippedPlayers.Add(localId))
                return;
            if (IsHost)
            {
                TryAccelerateRaceStart();
                return;
            }
            SendControlToPlayer(CurrentNativeLobby.LobbyState.HostId, PacketIntroSkipped, null);
        }

        public void BroadcastSpecialItemCooldownReset()
        {
            if (!InLobby || !_raceActive)
                return;
            SpecialItemCooldownReset?.Invoke();
            BroadcastControl(PacketSpecialItemCooldown, null);
        }

        private void TryAccelerateRaceStart()
        {
            if (!IsHost || _raceStartAccelerated || !_raceActive || _raceProgressActive || _raceRoster.Count == 0)
                return;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                if (!_raceIntroSkippedPlayers.Contains(_raceRoster[i]))
                    return;
            }
            _raceStartAccelerated = true;
            var hostCountdownStart = GetMonotonicSeconds() + SoloRaceCountdownSyncLeadSeconds;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                var playerId = _raceRoster[i];
                if (playerId == LocalPlayerId)
                    continue;
                var offset = _clockSyncStates.TryGetValue(playerId, out var syncState) ? syncState.BestOffsetSeconds : 0d;
                using (var ms = new MemoryStream())
                using (var writer = new BinaryWriter(ms))
                {
                    writer.Write(hostCountdownStart + offset);
                    writer.Flush();
                    SendControlToPlayer(playerId, PacketAccelerateRaceStart, ms.ToArray());
                }
            }
            AdjustScheduledRaceStart(hostCountdownStart);
        }

        private void AdjustScheduledRaceStart(double countdownStartMonotonic)
        {
            if (!_raceActive || _raceProgressActive || countdownStartMonotonic <= 0d)
                return;
            if (_scheduledCountdownStartMonotonic > 0d && countdownStartMonotonic >= _scheduledCountdownStartMonotonic)
                return;
            _scheduledCountdownStartMonotonic = countdownStartMonotonic;
            if (_localRaceCar != null)
                LocalRaceGridStartAdjusted?.Invoke(_localRaceCar, countdownStartMonotonic);
        }

        private void QueueFinishPlacementFinalization(ushort playerId)
        {
            if (!IsHost || playerId == 0 || _finishPlacementQueued.ContainsKey(playerId))
                return;
            _finishPlacementQueued[playerId] = Time.unscaledTime;
            if (_finishPlacementRoutine == null)
                _finishPlacementRoutine = StartCoroutine(FinalizeFinishPlacements());
        }

        private IEnumerator FinalizeFinishPlacements()
        {
            while (_raceActive && IsHost && FinalizeSettledFinishPlacements())
                yield return null;
            _finishPlacementRoutine = null;
        }

        private bool FinalizeSettledFinishPlacements()
        {
            while (true)
            {
                ushort nextId = 0;
                RaceProgressState next = null;
                var placed = 0;
                for (var i = 0; i < _raceRoster.Count; i++)
                {
                    var playerId = _raceRoster[i];
                    if (!_raceProgress.TryGetValue(playerId, out var state) || !state.Finished)
                        continue;
                    if (state.FinishPlace > 0)
                    {
                        placed++;
                        continue;
                    }
                    if (next == null || state.FinishTime < next.FinishTime || (state.FinishTime == next.FinishTime && CompareGridOrder(playerId, nextId) < 0))
                    {
                        next = state;
                        nextId = playerId;
                    }
                }
                if (next == null)
                    return false;
                if (!_finishPlacementQueued.TryGetValue(nextId, out var queuedAt))
                {
                    queuedAt = Time.unscaledTime;
                    _finishPlacementQueued[nextId] = queuedAt;
                }
                if (!IsFinishPlacementSettled(nextId, next.FinishTime) && Time.unscaledTime - queuedAt < FinishPlacementTimeout)
                    return true;
                ApplyFinishPlacement(nextId, placed + 1);
                BroadcastFinishPlacements();
            }
        }

        private int CompareGridOrder(ushort a, ushort b)
        {
            var aGrid = _gridOrder.TryGetValue(a, out var ag) ? ag : int.MaxValue;
            var bGrid = _gridOrder.TryGetValue(b, out var bg) ? bg : int.MaxValue;
            var gridCompare = aGrid.CompareTo(bGrid);
            return gridCompare != 0 ? gridCompare : a.CompareTo(b);
        }

        private bool IsFinishPlacementSettled(ushort playerId, float finishTime)
        {
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                var otherId = _raceRoster[i];
                if (otherId == playerId)
                    continue;
                if (!_raceProgress.TryGetValue(otherId, out var other))
                    return false;
                if (other.Finished || other.Departed)
                    continue;
                if (!other.HasProgressSample || other.RaceTime < finishTime)
                    return false;
            }
            return true;
        }

        private void TryFinalizeLocalFinishPlacement()
        {
            var localId = LocalPlayerId;
            if (localId == 0 || !_raceProgress.TryGetValue(localId, out var state) || !state.Finished || state.FinishPlace > 0)
                return;
            if (!IsFinishPlacementSettled(localId, state.FinishTime))
                return;
            var place = 1;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                var otherId = _raceRoster[i];
                if (otherId == localId || !_raceProgress.TryGetValue(otherId, out var other) || !other.Finished)
                    continue;
                if (other.FinishTime < state.FinishTime || (other.FinishTime == state.FinishTime && CompareGridOrder(otherId, localId) < 0))
                    place++;
            }
            ApplyFinishPlacement(localId, place);
        }

        private void BroadcastFinishPlacements()
        {
            if (!IsHost || !_raceActive)
                return;
            var count = 0;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                if (_raceProgress.TryGetValue(_raceRoster[i], out var state) && state.FinishPlace > 0)
                    count++;
            }
            if (count == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write((byte)count);
                for (var i = 0; i < _raceRoster.Count; i++)
                {
                    if (!_raceProgress.TryGetValue(_raceRoster[i], out var state) || state.FinishPlace <= 0)
                        continue;
                    writer.Write(_raceRoster[i]);
                    writer.Write(state.FinishPlace);
                    writer.Write(state.FinishTime);
                }
                writer.Flush();
                BroadcastControl(PacketFinishPlacement, ms.ToArray());
            }
        }

        private void ApplyHostFinishPlacement(ushort playerId, int place, float finishTime)
        {
            if (place <= 0 || !_raceRoster.Contains(playerId))
                return;
            if (!_raceProgress.TryGetValue(playerId, out var state))
            {
                state = new RaceProgressState();
                _raceProgress[playerId] = state;
            }
            if (state.FinishPlace <= 0)
                state.FinishTime = finishTime;
            state.Finished = true;
            ApplyFinishPlacement(playerId, place);
        }

        public void BroadcastItemTargets(ushort sourcePlayerId, byte itemType, List<ushort> targets)
        {
            if (!IsHost || !_raceActive || targets == null)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(sourcePlayerId);
                writer.Write(itemType);
                writer.Write((byte)targets.Count);
                for (var i = 0; i < targets.Count; i++)
                    writer.Write(targets[i]);
                writer.Flush();
                BroadcastControl(PacketItemTargets, ms.ToArray());
            }
            ItemTargetsResolved?.Invoke(sourcePlayerId, itemType, targets);
        }

        private void ApplyFinishPlacement(ushort playerId, int place)
        {
            if (place <= 0 || !_raceProgress.TryGetValue(playerId, out var state))
                return;
            if (state.FinishPlace > 0)
                return;
            state.FinishPlace = place;
            RecalculateRacePosition();
            RaisePlayerFinishedRace(playerId, place);
            if (playerId == LocalPlayerId)
                LocalPlayerFinishPlacementFinalized?.Invoke(place);
            CheckAllRacersFinished();
        }
    }
}
