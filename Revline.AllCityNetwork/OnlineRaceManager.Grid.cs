using Revline.Common;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        // Starting grid and countdown
        private void BeginRace(List<ushort> members, double countdownStartMonotonic)
        {
            var gridCar = _quickRaceGridCar;
            var keepGrid = _raceActive && gridCar != null && CarController.Instance != null && CarController.Instance.CurrentCar == gridCar;
            if (_raceActive && !keepGrid)
            {
                SetRaceActive(false);
                LocalRaceEnded?.Invoke();
            }
            ResetRaceProgress();

            for (var i = 0; i < members.Count; i++)
            {
                var playerId = members[i];
                _raceRoster.Add(playerId);
                _gridOrder[playerId] = i;
                _raceProgress[playerId] = new RaceProgressState();
                var displayName = Utility.GetPlayerDisplayNameRich(playerId);
                if (!string.IsNullOrEmpty(displayName))
                    _raceDisplayNamesRich[playerId] = displayName;
            }
            var index = members.IndexOf(LocalPlayerId);
            if (index < 0 || index >= MaximumPlayers)
            {
                LeaveLobby();
                return;
            }
            if (keepGrid)
            {
                _quickRaceGridCar = null;
                _localRaceCar = gridCar;
                _scheduledCountdownStartMonotonic = countdownStartMonotonic;
                _scheduledRaceStart = StartCoroutine(StartLocalCountdownAt(gridCar));
                SeedRaceMembers();
                return;
            }
            if (ValidateRaceTrack != null && !ValidateRaceTrack())
            {
                ResetRaceProgress();
                return;
            }
            SetRaceActive(true);
            var car = ForceLocalPlayerIntoKart(index + 1);
            if (car == null)
            {
                SetRaceActive(false);
                return;
            }
            car.TimeTrialControlLocked = true;
            _localRaceCar = car;
            _scheduledCountdownStartMonotonic = countdownStartMonotonic;
            LocalRaceGridWaiting?.Invoke(car, countdownStartMonotonic);
            _scheduledRaceStart = StartCoroutine(StartLocalCountdownAt(car));
            SeedRaceMembers();
        }

        public bool BeginQuickRaceGrid(int slot)
        {
            if (!InLobby || !IsQuickRace || _raceStartSyncPending)
                return false;
            if (_raceActive)
                return QuickRaceGridActive;
            var arrivalCar = _arrivalCar;
            var arrivalIntroEnd = _arrivalIntroEnd;
            _arrivalCar = null;
            _arrivalIntroEnd = 0d;
            ResetRaceProgress();
            SetRaceActive(true);
            var car = ForceLocalPlayerIntoKart(Mathf.Clamp(slot, 0, MaximumPlayers - 1) + 1);
            if (car == null)
            {
                SetRaceActive(false);
                return false;
            }
            car.TimeTrialControlLocked = true;
            _quickRaceGridCar = car;
            _localRaceCar = car;
            var lead = ShowTrackIntro && TrackIntroLeadSeconds != null ? TrackIntroLeadSeconds() : 0f;
            var now = GetMonotonicSeconds();
            _quickRaceGridIntroEnd = arrivalCar == car ? arrivalIntroEnd : now + lead;
            SeedRaceMembers();
            LocalRaceGridWaiting?.Invoke(car, _quickRaceGridIntroEnd);
            return true;
        }

        public bool BeginQuickRaceArrival(DrivableCar car)
        {
            if (car == null || !car.Driving || !car.TimeTrialControlLocked || _arrivalCar == car || _raceActive)
                return false;
            var lead = ShowTrackIntro && TrackIntroLeadSeconds != null ? TrackIntroLeadSeconds() : 0f;
            _arrivalCar = car;
            _arrivalIntroEnd = GetMonotonicSeconds() + lead;
            LocalRaceGridWaiting?.Invoke(car, _arrivalIntroEnd);
            return true;
        }

        public void PlaceLocalPlayerOnGrid(int slot)
        {
            if (_raceActive)
                return;
            var car = ForceLocalPlayerIntoKart(Mathf.Clamp(slot, 0, MaximumPlayers - 1) + 1);
            if (car != null)
                car.TimeTrialControlLocked = true;
        }

        private IEnumerator StartLocalCountdownAt(DrivableCar car)
        {
            while (_raceActive && car != null && GetMonotonicSeconds() < _scheduledCountdownStartMonotonic)
                yield return null;
            _scheduledRaceStart = null;

            if (!_raceActive || car == null)
                yield break;
            LocalRaceGridReady?.Invoke(car, _scheduledCountdownStartMonotonic);
        }

        private DrivableCar ForceLocalPlayerIntoKart(int spawnIndex)
        {
            var controller = CarController.Instance;
            if (controller == null)
                return null;
            _suppressExitHandling = true;

            try
            {
                CarController.Config.RefreshFavoriteColor();
                var car = controller.CurrentCar;
                if (car != null)
                    CarDatabase.RememberSelectedKart(car);
                if (car == null || !car.Driving)
                {
                    if (car != null)
                    {
                        controller.ExitCar();
                        if (car != null)
                            Destroy(car.gameObject);
                    }
                    var entry = CarDatabase.GetLastSelectedKartOrPreferred();
                    if (entry == null)
                        return null;
                    var go = RevlineCarFactory.Instantiate(entry);
                    car = go.GetComponent<DrivableCar>();
                    if (car == null)
                    {
                        Destroy(go);
                        return null;
                    }
                    car.Initialize();
                    controller.EnterCar(car);
                }
                if (string.Equals(car.InternalName, "revline_kart", StringComparison.OrdinalIgnoreCase))
                {
                    var recolorable = car.GetComponent<RecolorableCar>();
                    if (recolorable != null)
                        recolorable.ApplySavedRecolor();
                }
                car.PrepareForRaceRestart();
                var spawn = FindRaceSpawn(spawnIndex);
                var player = WorldHandler.instance.GetCurrentPlayer();
                var position = spawn != null ? spawn.position : player.transform.position;
                var rotation = spawn != null ? spawn.rotation : player.transform.rotation;
                car.PlaceOnGroundAt(position, rotation);
                car.Rigidbody.velocity = Vector3.zero;
                car.Rigidbody.angularVelocity = Vector3.zero;
                return car;
            }
            finally
            {
                _suppressExitHandling = false;
            }
        }

        private static Transform FindRaceSpawn(int index)
        {
            var name = "P" + index;
            var gridSpot = TrackToolboxLookup.FindGridSpot(index);
            if (gridSpot != null)
                return gridSpot;
            var spawners = FindObjectsOfType<PlayerSpawner>();
            for (var i = 0; i < spawners.Length; i++)
            {
                if (string.Equals(spawners[i].name, name, StringComparison.OrdinalIgnoreCase))
                    return spawners[i].transform;
            }

            var transforms = FindObjectsOfType<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                if (string.Equals(transforms[i].name, name, StringComparison.OrdinalIgnoreCase))
                    return transforms[i];
            }

            for (var i = 0; i < transforms.Length; i++)
            {
                if (!string.Equals(transforms[i].name, "Player Spawn Point", StringComparison.OrdinalIgnoreCase))
                    continue;
                for (var childIndex = 0; childIndex < transforms[i].childCount; childIndex++)
                {
                    var child = transforms[i].GetChild(childIndex);
                    if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                        return child;
                }
                return transforms[i];
            }

            for (var i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].name.IndexOf("player spawn", StringComparison.OrdinalIgnoreCase) >= 0)
                    return transforms[i];
            }
            return null;
        }

        private void OnPlayerExitingCar()
        {
            if (!_suppressExitHandling)
                _arrivalCar = null;
            if (_suppressExitHandling || !InLobby)
                return;
            if (IsQuickRace && !_raceActive)
                return;
            if (IsQuickRace)
                BroadcastHostMigration();
            LeaveLobby();
        }

        private void OnPlayerSwappedCar(DrivableCar oldCar, DrivableCar newCar)
        {
            if (_arrivalCar == oldCar)
                _arrivalCar = newCar;
            if (_quickRaceGridCar == oldCar)
                _quickRaceGridCar = newCar;
            if (_localRaceCar != oldCar)
                return;
            _localRaceCar = newCar;
            if (_scheduledRaceStart == null)
                return;
            StopCoroutine(_scheduledRaceStart);
            _scheduledRaceStart = StartCoroutine(StartLocalCountdownAt(newCar));
        }

        private void SeedRaceMembers()
        {
            _departedScratch.Clear();
            if (_raceRoster.Count > 0)
            {
                foreach (var pair in _raceMembersSeen)
                {
                    if (!_raceRoster.Contains(pair.Key))
                        _departedScratch.Add(pair.Key);
                }
                for (var i = 0; i < _departedScratch.Count; i++)
                    _raceMembersSeen.Remove(_departedScratch[i]);
            }
            CheckDepartedRacers();
        }

        private void CheckDepartedRacers()
        {
            if (!_raceActive || _migrationPending || !InLobby || Time.unscaledTime < _departureCheckBlockedUntil)
                return;
            var players = CurrentNativeLobby.LobbyState.Players;
            if (players == null)
                return;
            _departedScratch.Clear();
            foreach (var pair in _raceMembersSeen)
            {
                if (!players.ContainsKey(pair.Key))
                    _departedScratch.Add(pair.Key);
            }
            for (var i = 0; i < _departedScratch.Count; i++)
                HandleRacerDeparture(_departedScratch[i]);
            var localId = LocalPlayerId;
            foreach (var pair in players)
            {
                var playerId = pair.Key;
                if (playerId == 0 || playerId == localId || _raceMembersSeen.ContainsKey(playerId))
                    continue;
                if (_raceRoster.Count > 0 && !_raceRoster.Contains(playerId))
                    continue;
                _raceMembersSeen[playerId] = GetPlayerDisplayName(playerId);
            }
        }

        private void HandleRacerDeparture(ushort playerId)
        {
            if (playerId == 0 || playerId == LocalPlayerId)
                return;
            var wasSeen = _raceMembersSeen.Remove(playerId);
            if (_raceProgress.TryGetValue(playerId, out var departedState) && departedState.Finished)
            {
                if (wasSeen)
                    RacerLeft?.Invoke(playerId);
                return;
            }
            if (_raceProgressActive && _raceRoster.Contains(playerId))
            {
                if (departedState == null)
                {
                    departedState = new RaceProgressState();
                    _raceProgress[playerId] = departedState;
                }
                if (!departedState.Departed)
                {
                    departedState.Departed = true;
                    departedState.DepartOrder = ++_departCount;
                }
                RecalculateRacePosition();
                RacerLeft?.Invoke(playerId);
                CheckAllRacersFinished();
                return;
            }
            var wasRacer = _raceRoster.Remove(playerId);
            if (!wasSeen && !wasRacer)
                return;
            _raceProgress.Remove(playerId);
            _gridOrder.Remove(playerId);
            RecalculateRacePosition();
            RacerLeft?.Invoke(playerId);
            CheckAllRacersFinished();
        }

        private void CheckAllRacersFinished()
        {
            if (_allRacersFinished || !_raceActive || !_raceProgressActive || _raceRoster.Count == 0)
                return;
            for (var i = 0; i < _raceRoster.Count; i++)
            {
                if (!_raceProgress.TryGetValue(_raceRoster[i], out var state))
                    return;
                if (state.Departed && !state.Finished)
                    continue;
                if (state.FinishPlace <= 0)
                    return;
            }
            _allRacersFinished = true;
            AllRacersFinished?.Invoke();
        }

        private IEnumerator CheckDepartedRacersAfterGrace()
        {
            yield return new WaitForSecondsRealtime(DepartureCheckGraceSeconds + 0.1f);
            CheckDepartedRacers();
        }
    }
}
