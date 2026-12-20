using BombRushMP.Common.Networking;
using BombRushMP.Plugin;
using Revline.Common;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        // Current standings / Rank
        public void UpdateLocalRaceProgress(int completedLaps, int checkpointIndex, float segmentProgress, bool finished, float raceTime)
        {
            if (!InLobby || !_raceActive || !_raceProgressActive)
                return;

            var localId = LocalPlayerId;
            if (localId == 0)
                return;

            if (!_raceProgress.TryGetValue(localId, out var state))
            {
                state = new RaceProgressState();
                _raceProgress[localId] = state;
            }

            var checkpointChanged = state.CompletedLaps != completedLaps || state.CheckpointIndex != checkpointIndex || state.Finished != finished;

            var justFinished = finished && !state.Finished;
            var previousState = new RaceProgressState
            {
                CompletedLaps = state.CompletedLaps,
                CheckpointIndex = state.CheckpointIndex,
                SegmentProgress = state.SegmentProgress,
                Finished = state.Finished,
                FinishTime = state.FinishTime,
                ContinuousProgress = state.ContinuousProgress,
                HasProgressSample = state.HasProgressSample
            };
            state.CompletedLaps = completedLaps;
            state.CheckpointIndex = checkpointIndex;
            state.SegmentProgress = Mathf.Clamp01(segmentProgress);
            state.Finished = finished;
            state.FinishTime = finished ? raceTime : 0f;
            state.RaceTime = raceTime;
            state.ReceivedAt = Time.unscaledTime;

            UpdateContinuousProgress(state, previousState);
            RecalculateRacePosition();
            
            if (justFinished && IsHost)
                QueueFinishPlacementFinalization(localId);

            var now = Time.unscaledTime;
            if (!checkpointChanged && now < _nextProgressBroadcastTime)
                return;
            _nextProgressBroadcastTime = now + ProgressBroadcastInterval;

            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(PacketVersion);
                writer.Write(PacketRaceProgress);
                writer.Write(completedLaps);
                writer.Write(checkpointIndex);
                writer.Write(Mathf.Clamp01(segmentProgress));
                writer.Write(finished);
                writer.Write(raceTime);
                writer.Flush();

                var sendMode = justFinished ? IMessage.SendModes.ReliableUnordered : IMessage.SendModes.Unreliable;
                ClientController.Instance?.BroadcastCustomPacketToCurrentLobby(ms.ToArray(), PacketGuid, sendMode);
            }
        }

        private void ResetRaceProgress()
        {
            if (_scheduledRaceStart != null)
            {
                StopCoroutine(_scheduledRaceStart);
                _scheduledRaceStart = null;
            }

            _raceProgress.Clear();
            _gridOrder.Clear();
            _raceRoster.Clear();
            _departCount = 0;
            _raceDisplayNamesRich.Clear();
            _raceIntroSkippedPlayers.Clear();
            _finishPlacementQueued.Clear();
            _nextFinishPlacementResend = 0f;
            _nextProgressBroadcastTime = 0f;
            _currentRacePosition = 0;
            _racePositionOrderFrame = -1;
            _scheduledCountdownStartMonotonic = 0d;
            _localRaceCar = null;
            _raceStartAccelerated = false;
            _raceProgressActive = false;
            _allRacersFinished = false;
        }

        private void SetRaceActive(bool active)
        {
            var changed = _raceActive != active;
            _raceActive = active;
            CarController.OnlineRaceActive = active;
            CarController.OnlineRaceItemsEnabled = !active || _itemsEnabled;
            if (changed && IsHost)
                TagCurrentLobby();
            if (active)
                return;
            _quickRaceGridCar = null;
            _raceMembersSeen.Clear();
            _migrationNewHostId = 0;
            if (_migrationPending)
            {
                _migrationPending = false;
                if (_migrationCoroutine != null)
                {
                    StopCoroutine(_migrationCoroutine);
                    _migrationCoroutine = null;
                }
            }
        }

        public List<ushort> GetRaceStandings()
        {
            if ((!InLobby && !_migrationPending) || !_raceActive)
                return new List<ushort>();

            var members = new List<ushort>(_raceRoster);
            if (members.Count == 0 && QuickRaceGridActive && QuickRaceManager.Instance != null)
                QuickRaceManager.Instance.GetGridOrder(members);
            if (_raceProgressActive)
                members.Sort(CompareRaceProgress);
            return members;
        }

        private void RecalculateRacePosition()
        {
            _racePositionOrderFrame = -1;
            if (!InLobby || !_raceActive || !_raceProgressActive)
            {
                _currentRacePosition = 0;
                return;
            }

            _currentRacePosition = ComputeRacePosition(LocalPlayerId);
        }

        private int ComputeRacePosition(ushort playerId)
        {
            if (!InLobby || !_raceActive || !_raceProgressActive)
                return 0;

            RefreshRacePositionOrder();
            var index = _racePositionOrder.IndexOf(playerId);
            return index >= 0 ? index + 1 : 0;
        }

        private void RefreshRacePositionOrder()
        {
            if (_racePositionOrderFrame == Time.frameCount)
                return;
            _racePositionOrderFrame = Time.frameCount;
            _racePositionOrder.Clear();
            _racePositionOrder.AddRange(_raceRoster);
            _racePositionOrder.Sort(CompareRaceProgress);
        }

        public bool TryGetRaceLeaders(int count, List<ushort> leaders)
        {
            leaders.Clear();
            if (!InLobby || !RaceStarted)
                return false;
            foreach (var state in _raceProgress.Values)
            {
                if (state.Finished || state.FinishPlace > 0)
                    return false;
            }
            RefreshRacePositionOrder();
            for (var index = 0; index < count && index < _racePositionOrder.Count; index++)
                leaders.Add(_racePositionOrder[index]);
            return leaders.Count > 0;
        }

        public void MarkRaceStarted()
        {
            if (!InLobby || !_raceActive || _raceProgressActive)
                return;

            _raceProgressActive = true;
            for (var i = 0; i < _raceRoster.Count; i++)
                _raceProgress[_raceRoster[i]] = new RaceProgressState();
            _nextProgressBroadcastTime = 0f;
            RecalculateRacePosition();
        }

        public static string GetRacePlaceSuffix(int place)
        {
            if (place % 100 >= 11 && place % 100 <= 13)
                return place + "th";
            switch (place % 10)
            {
                case 1: return place + "st";
                case 2: return place + "nd";
                case 3: return place + "rd";
                default: return place + "th";
            }
        }

        private void RaisePlayerFinishedRace(ushort playerId, int place)
        {
            if (place <= 0)
                return;
            var displayName = playerId == LocalPlayerId ? Utility.GetLocalPlayerDisplayName() : Utility.GetPlayerDisplayName(playerId);
            if (string.IsNullOrEmpty(displayName) && _raceDisplayNamesRich.TryGetValue(playerId, out var cachedDisplayName))
                displayName = Utility.SanitizeDisplayName(cachedDisplayName);
            if (string.IsNullOrEmpty(displayName))
                return;
            PlayerFinishedRace?.Invoke(displayName, place);
        }


        private static void UpdateContinuousProgress(RaceProgressState state, RaceProgressState previousState)
        {
            if (state == null)
                return;

            var rawProgress = Mathf.Repeat(state.SegmentProgress, 1f);
            if (previousState == null || !previousState.HasProgressSample)
            {
                state.ContinuousProgress = GetInitialContinuousProgress(state.CompletedLaps, rawProgress);
                state.HasProgressSample = true;
                return;
            }

            var previousRawProgress = Mathf.Repeat(previousState.SegmentProgress, 1f);
            var delta = rawProgress - previousRawProgress;
            if (delta > 0.5f)
                delta -= 1f;
            else if (delta < -0.5f)
                delta += 1f;

            state.ContinuousProgress = previousState.ContinuousProgress + delta;
            state.HasProgressSample = true;

            if (state.CompletedLaps > previousState.CompletedLaps)
            {
                var minimumProgress = state.CompletedLaps - 0.25f;
                if (state.ContinuousProgress < minimumProgress)
                    state.ContinuousProgress = state.CompletedLaps + rawProgress;
            }
        }

        private static float GetInitialContinuousProgress(int completedLaps, float rawProgress)
        {
            if (completedLaps <= 0 && rawProgress > 0.5f)
                return rawProgress - 1f;
            return completedLaps + rawProgress;
        }

        private int CompareRaceProgress(ushort a, ushort b)
        {
            _raceProgress.TryGetValue(a, out var aState);
            _raceProgress.TryGetValue(b, out var bState);

            var aDeparted = aState != null && aState.Departed && !aState.Finished;
            var bDeparted = bState != null && bState.Departed && !bState.Finished;
            if (aDeparted != bDeparted)
                return aDeparted ? 1 : -1;
            if (aDeparted)
                return bState.DepartOrder.CompareTo(aState.DepartOrder);

            if (aState != null && bState != null)
            {
                if (aState.Finished != bState.Finished)
                    return aState.Finished ? -1 : 1;
                if (aState.Finished && bState.Finished)
                {
                    if ((aState.FinishPlace > 0) != (bState.FinishPlace > 0))
                        return aState.FinishPlace > 0 ? -1 : 1;
                    if (aState.FinishPlace > 0 && bState.FinishPlace > 0)
                    {
                        var placeCompare = aState.FinishPlace.CompareTo(bState.FinishPlace);
                        if (placeCompare != 0)
                            return placeCompare;
                    }
                    var finishCompare = aState.FinishTime.CompareTo(bState.FinishTime);
                    if (finishCompare != 0)
                        return finishCompare;
                }
                else
                {
                    var lapCompare = bState.CompletedLaps.CompareTo(aState.CompletedLaps);
                    if (lapCompare != 0)
                        return lapCompare;
                    var checkpointCompare = bState.CheckpointIndex.CompareTo(aState.CheckpointIndex);
                    if (checkpointCompare != 0)
                        return checkpointCompare;
                    var trackCompare = bState.ContinuousProgress.CompareTo(aState.ContinuousProgress);
                    if (trackCompare != 0)
                        return trackCompare;
                }
            }
            else if (aState != null)
            {
                return -1;
            }
            else if (bState != null)
            {
                return 1;
            }

            return CompareGridOrder(a, b);
        }
    }
}
