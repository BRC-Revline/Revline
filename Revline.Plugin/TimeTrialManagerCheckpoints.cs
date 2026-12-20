using Revline.Common;
using Revline.AllCityNetwork;
using Revline.Common.WhipRemix;
using Revline.Plugin.Ghost;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using HarmonyLib;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private readonly List<Collider> _ignoreWrongWayColliders = new List<Collider>();
        private int _checkpointSceneSignature = int.MinValue;

        private void RegisterCheckpoints()
        {
            var sceneSignature = GetActivationSceneSignature();
            if (_checkpointSceneSignature == sceneSignature)
                return;
            _checkpointSceneSignature = sceneSignature;
            var checkpoints = new SortedDictionary<int, TimeTrialCheckpoint>();
            var checkpointColliders = new SortedDictionary<int, Collider>();
            _ignoreWrongWayColliders.Clear();
            foreach (var collider in FindObjectsOfType<Collider>())
            {
                if (!collider.isTrigger)
                    continue;
                var markers = TrackToolboxLookup.Get(collider.transform);
                if (markers.IgnoreWrongWay || IsIgnoreWrongWayName(collider.gameObject.name))
                {
                    _ignoreWrongWayColliders.Add(collider);
                    continue;
                }
                int index;
                if (markers.Checkpoint != null)
                    index = markers.Checkpoint.Index;
                else if (!TryParseCheckpointIndex(collider.gameObject.name, out index))
                    continue;
                var checkpoint = collider.GetComponent<TimeTrialCheckpoint>();
                if (checkpoint == null)
                    checkpoint = collider.gameObject.AddComponent<TimeTrialCheckpoint>();
                checkpoint.Configure(this, index);
                if (!checkpoints.ContainsKey(index))
                {
                    checkpoints.Add(index, checkpoint);
                    checkpointColliders.Add(index, collider);
                }
            }

            _checkpointCount = 0;
            while (checkpoints.ContainsKey(_checkpointCount))
                _checkpointCount++;

            _checkpointColliders.Clear();
            for (var index = 0; index < _checkpointCount; index++)
                _checkpointColliders.Add(checkpointColliders[index]);
        }

        private static bool IsIgnoreWrongWayName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.Trim().StartsWith("IgnoreWrongWay", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsCarInIgnoreWrongWayRegion()
        {
            if (_car == null || _ignoreWrongWayColliders.Count == 0)
                return false;
            var position = _car.transform.position;
            for (var i = 0; i < _ignoreWrongWayColliders.Count; i++)
            {
                var region = _ignoreWrongWayColliders[i];
                if (region == null || !region.enabled || !region.gameObject.activeInHierarchy)
                    continue;
                if (!region.bounds.Contains(position))
                    continue;
                if ((region.ClosestPoint(position) - position).sqrMagnitude <= 0.0001f)
                    return true;
            }
            return false;
        }

        private static bool TryParseCheckpointIndex(string name, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(name))
                return false;
            var normalized = name.Trim();
            string number;
            if (normalized.StartsWith("CP", StringComparison.OrdinalIgnoreCase))
                number = normalized.Substring(2);
            else if (normalized.StartsWith("Checkpoint", StringComparison.OrdinalIgnoreCase))
                number = normalized.Substring(10);
            else
                return false;
            number = number.Trim(' ', '_', '-');
            return int.TryParse(number, out index) && index >= 0;
        }

        internal void EnterCheckpoint(int checkpointIndex, Transform checkpointTransform)
        {
            if (!_active || !_counting || _finished || _car == null)
                return;
            var expected = (_currentCheckpoint + 1) % _checkpointCount;
            if (checkpointIndex != expected)
            {
                if (!_onlineRaceSessionActive || OnlineRaceManager.Instance == null || OnlineRaceManager.Instance.RacerCount < 2 ||
                    _checkpointCount < 4 || expected == 0 || checkpointIndex != (expected + 1) % _checkpointCount)
                    return;
                _currentCheckpoint = expected;
                RevlineRaceAPI.RaiseCheckpointReached(expected);
            }

            // Prevent counting the lap if going through the checkpoint backwards
            // too strict, removed for now
            
            /*
            if (checkpointIndex == 0)
            {
                var planarVelocity = Vector3.ProjectOnPlane(_car.Rigidbody.velocity, Vector3.up);
                var forward = Vector3.ProjectOnPlane(checkpointTransform.forward, Vector3.up);
                if (forward.sqrMagnitude >= 0.0001f && planarVelocity.sqrMagnitude >= 0.01f && Vector3.Dot(planarVelocity.normalized, forward.normalized) < -0.25f)
                    return;
            }
            */

            _currentCheckpoint = checkpointIndex;
            _raceSplineLastProgress = -1f;
            if (_onlineRaceSessionActive)
                UpdateOnlineRaceProgress();
            RevlineRaceAPI.RaiseCheckpointReached(checkpointIndex);
            if (checkpointIndex != 0)
                return;

            _completedLaps++;
            if (_completedLaps < _totalLaps)
                SetLapActivationState(_completedLaps + 1);
            var lapTime = Mathf.Max(0f, _raceTimer - _lapStartTime);
            _lapTimes.Add(lapTime);
            _lapStartTime = _raceTimer;
            if (!_onlineRaceSessionActive)
                ShowLapDifference(_completedLaps - 1);
            if (_completedLaps < _totalLaps)
                PlayTimeTrialSfx("lap_change");
            if (_completedLaps >= _totalLaps)
            {
                if (!_onlineRaceSessionActive)
                    RestoreActivationDefaults();
                _finished = true;
                _counting = false;
                ResetWrongWayState();
                if (_onlineRaceSessionActive)
                    UpdateOnlineRaceProgress();
                _car.TimeTrialControlLocked = false;
                if (_onlineRaceSessionActive)
                {
                    RevlineChallenges.FinishRace(_car);
                    PlayFinishSfx();
                    _onlineRaceNewPersonalBest = FinishGhostRecording(out _);
                    if (PlayerData.Instance != null)
                    {
                        var quickRace = QuickRaceManager.Instance;
                        if (quickRace != null && quickRace.IsQuickRaceActive)
                            PlayerData.Instance.RecordQuickRace();
                        else
                            PlayerData.Instance.RecordOnlineRace();
                    }
                    RevetteMessages.RecordRace();
                }
                else
                {
                    var newPersonalBest = FinishGhostRecording(out var newTrackRecord);
                    PlayFinishSfx(newPersonalBest && newTrackRecord);
                    RevlineRaceEvents.RaiseRaceCompleted(false, 1, newPersonalBest);
                    RevlineRaceEvents.RaiseRaceEnded();
                }
            }
            else if (_completedLaps == _totalLaps - 1)
            {
                var rvaDuration = PlayRvaSfx("rva-finallap");
                ShowLapBanner(true, _totalLaps);
                RevlineRaceEvents.RaiseFinalLapStarted(rvaDuration);
                RevlineRaceEvents.RaiseLapVoiceStarted(rvaDuration);
            }
            else
            {
                var lapNumber = _completedLaps + 1;
                if (lapNumber <= 9)
                {
                    ShowLapBanner(false, lapNumber);
                    var rvaDuration = PlayRvaSfx("rva-lap" + lapNumber);
                    RevlineRaceEvents.RaiseLapVoiceStarted(rvaDuration);
                }
            }
            if (!_finished)
                RevlineRaceAPI.RaiseLapChanged(_completedLaps + 1, _totalLaps);

        }

        private static Transform FindPlayerSpawnPoint()
        {
            var sceneSignature = GetActivationSceneSignature();
            if (_spawnPointSceneSignature != sceneSignature)
            {
                _spawnPoint = ScanPlayerSpawnPoint();
                _spawnPointSceneSignature = sceneSignature;
            }
            return _spawnPoint;
        }

        private static Transform ScanPlayerSpawnPoint()
        {
            const string name = "P1";
            var gridSpot = TrackToolboxLookup.FindGridSpot(1);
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

        private static readonly string[] MapHazardTriggerNames = { "spinouttrigger", "squashtrigger", "squishtrigger", "tumbletrigger" };
        private const string GlassPaneName = "glassPane";

        private static void RestoreGlassPanes()
        {
            for (var i = 0; i < _glassPanes.Count; i++)
            {
                var breakable = _glassPanes[i];
                if (breakable == null)
                    continue;
                var colliders = breakable.breakableColliders;
                if (colliders[0] == null || colliders[0].enabled)
                    continue;
                breakable.StopAllCoroutines();
                breakable.gameObject.SetActive(true);
                breakable.ToggleRenderers(true);
                breakable.ToggleColliders(true);
            }
        }

        private static bool IsGlassPane(BreakableObject breakable, Collider[] colliders)
        {
            if (breakable.gameObject.name.IndexOf(GlassPaneName, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            for (var i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && colliders[i].gameObject.name.IndexOf(GlassPaneName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static void ScanMapHazards()
        {
            _glassPanes.Clear();
            var breakables = FindObjectsOfType<BreakableObject>(true);
            for (var i = 0; i < breakables.Length; i++)
            {
                var colliders = breakables[i].breakableColliders;
                if (colliders != null && colliders.Length > 0 && IsGlassPane(breakables[i], colliders))
                    _glassPanes.Add(breakables[i]);
            }

            _hazardTriggers.Clear();
            var transforms = FindObjectsOfType<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                var candidate = transforms[i];
                var normalizedName = candidate.name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty).ToLowerInvariant();
                var isHazardTrigger = false;
                for (var j = 0; j < MapHazardTriggerNames.Length; j++)
                {
                    if (normalizedName == MapHazardTriggerNames[j])
                    {
                        isHazardTrigger = true;
                        break;
                    }
                }
                if (isHazardTrigger && candidate.GetComponent<Revline.TrackToolbox.RevlineHazard>() == null)
                    _hazardTriggers.Add(candidate);
            }
        }

        private static void ResetMapHazards()
        {
            var sceneSignature = GetActivationSceneSignature();
            if (_hazardSceneSignature != sceneSignature)
            {
                ScanMapHazards();
                _hazardSceneSignature = sceneSignature;
            }
            RestoreGlassPanes();
            var hazards = FindObjectsOfType<Revline.TrackToolbox.RevlineHazard>();
            var unsyncedRoots = new List<Transform>();
            for (var i = 0; i < hazards.Length; i++)
            {
                if (!hazards[i].SyncHazard)
                    unsyncedRoots.Add(hazards[i].SyncRoot);
            }

            var movers = FindObjectsOfType<MoveAlongPoints>();
            for (var i = 0; i < movers.Length; i++)
            {
                if (!IsUnderAny(movers[i].transform, unsyncedRoots))
                    ToggleHazardObject(movers[i].gameObject);
            }

            var rotators = FindObjectsOfType<RotateObject>();
            for (var i = 0; i < rotators.Length; i++)
            {
                if (!IsUnderAny(rotators[i].transform, unsyncedRoots))
                    ToggleHazardObject(rotators[i].gameObject);
            }

            for (var i = 0; i < _hazardTriggers.Count; i++)
            {
                if (_hazardTriggers[i] != null)
                    ToggleHazardAnimators(_hazardTriggers[i]);
            }

            var restartedRoots = new HashSet<Transform>();
            for (var i = 0; i < hazards.Length; i++)
            {
                if (hazards[i] != null && hazards[i].SyncHazard && restartedRoots.Add(hazards[i].SyncRoot))
                    hazards[i].RestartForRace();
            }
            Revline.TrackToolbox.RevlineItemTarget.ResetAll();
        }

        private static bool IsUnderAny(Transform candidate, List<Transform> roots)
        {
            for (var i = 0; i < roots.Count; i++)
            {
                if (roots[i] != null && candidate.IsChildOf(roots[i]))
                    return true;
            }
            return false;
        }

        private static void ToggleHazardAnimators(Transform hazard)
        {
            var hazardRoot = hazard.parent != null ? hazard.parent : hazard;
            var animators = hazardRoot.GetComponentsInChildren<Animator>();
            for (var j = 0; j < animators.Length; j++)
                ToggleHazardObject(animators[j].gameObject);
        }

        private static void ToggleHazardObject(GameObject hazardObject)
        {
            hazardObject.SetActive(false);
            hazardObject.SetActive(true);
        }

        private static int ResolveTotalLapCount()
        {
            var sceneSignature = GetActivationSceneSignature();
            if (_lapCountSceneSignature != sceneSignature)
            {
                _lapCount = ScanTotalLapCount();
                _lapCountSceneSignature = sceneSignature;
            }
            return _lapCount;
        }

        private static int ScanTotalLapCount()
        {
            if (TrackToolboxLookup.TryGetTotalLaps(out var trackLaps) && trackLaps >= MinimumTotalLaps && trackLaps <= MaximumTotalLaps)
                return trackLaps;
            var transforms = FindObjectsOfType<Transform>();
            const string prefix = "LapCountTotal";
            for (var index = 0; index < transforms.Length; index++)
            {
                var candidate = transforms[index];
                if (candidate == null || string.IsNullOrEmpty(candidate.name) || !candidate.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                var suffix = candidate.name.Substring(prefix.Length).Trim();
                if (int.TryParse(suffix, out var lapCount) && lapCount >= MinimumTotalLaps && lapCount <= MaximumTotalLaps)
                    return lapCount;
            }
            return DefaultTotalLaps;
        }

        // Wrong Waying
        private void UpdateWrongWayState(float trackProgress)
        {
            if (!_hasAuthoredRaceSpline || !_counting || _finished || trackProgress < 0f || _raceSplineLapLengthMeters <= 0.0001f || IsCarInIgnoreWrongWayRegion())
            {
                ResetWrongWayState();
                return;
            }

            if (_wrongWayPreviousProgress < 0f)
            {
                _wrongWayPreviousProgress = trackProgress;
                _wrongWayContinuousDistance = trackProgress * _raceSplineLapLengthMeters;
                _wrongWayFurthestDistance = _wrongWayContinuousDistance;
                _wrongWayLowestDistance = _wrongWayContinuousDistance;
                SetTextVisible(_wrongWayText, false);
                return;
            }

            var progressDelta = GetSignedLoopProgressDelta(trackProgress, _wrongWayPreviousProgress);
            _wrongWayPreviousProgress = trackProgress;
            var distanceDelta = progressDelta * _raceSplineLapLengthMeters;

            if (Mathf.Abs(distanceDelta) > WrongWayMaximumFrameDistance)
            {
                _wrongWayContinuousDistance = trackProgress * _raceSplineLapLengthMeters;
                _wrongWayFurthestDistance = _wrongWayContinuousDistance;
                _wrongWayLowestDistance = _wrongWayContinuousDistance;
                _wrongWayForwardRecoveryDistance = 0f;
                SetTextVisible(_wrongWayText, false);
                return;
            }

            _wrongWayContinuousDistance += distanceDelta;

            if (!_wrongWayActive)
            {
                var facingForward = false;
                if (_currentRaceSplineTangent.sqrMagnitude > 0.0001f)
                {
                    var carForward = _car.transform.forward.normalized;
                    facingForward = Vector3.Dot(carForward, _currentRaceSplineTangent) >= WrongWayFacingReleaseDot;
                }

                if (facingForward)
                {
                    _wrongWayFurthestDistance = _wrongWayContinuousDistance;
                    _wrongWayLowestDistance = _wrongWayContinuousDistance;
                    _wrongWayForwardRecoveryDistance = 0f;
                }
                else
                {
                    if (_wrongWayContinuousDistance > _wrongWayFurthestDistance)
                        _wrongWayFurthestDistance = _wrongWayContinuousDistance;

                    if (_wrongWayFurthestDistance - _wrongWayContinuousDistance >= WrongWayRegressionDistance)
                    {
                        _wrongWayLowestDistance = _wrongWayContinuousDistance;
                        BeginWrongWayWarning();
                    }
                }
            }
            else
            {
                if (_wrongWayContinuousDistance < _wrongWayLowestDistance)
                {
                    _wrongWayLowestDistance = _wrongWayContinuousDistance;
                    _wrongWayForwardRecoveryDistance = 0f;
                }
                else if (distanceDelta > WrongWayProgressEpsilon * _raceSplineLapLengthMeters)
                {
                    _wrongWayForwardRecoveryDistance = _wrongWayContinuousDistance - _wrongWayLowestDistance;
                }

                var facingForward = false;
                if (_currentRaceSplineTangent.sqrMagnitude > 0.0001f)
                {
                    var carForward = _car.transform.forward.normalized;
                    facingForward = Vector3.Dot(carForward, _currentRaceSplineTangent) >= WrongWayFacingReleaseDot;
                }

                if (facingForward || _wrongWayForwardRecoveryDistance >= WrongWayForwardReleaseDistance)
                {
                    _wrongWayActive = false;
                    _wrongWayFlashTimer = 0f;
                    _wrongWayFurthestDistance = _wrongWayContinuousDistance;
                    _wrongWayLowestDistance = _wrongWayContinuousDistance;
                    _wrongWayForwardRecoveryDistance = 0f;
                    _wrongWaySfxPending = false;
                    SetTextVisible(_wrongWayText, false);
                    return;
                }
            }

            if (_wrongWayActive)
            {
                _wrongWayFlashTimer += Time.deltaTime;
                var flashTime = Mathf.Repeat(_wrongWayFlashTimer, WrongWayFlashPeriod);
                SetTextVisible(_wrongWayText, flashTime < WrongWayFlashVisibleDuration);

                if (_wrongWaySfxPending && _wrongWayFlashTimer >= WrongWaySfxDelay)
                {
                    _wrongWaySfxPending = false;
                    var now = Time.unscaledTime;
                    if (now >= _wrongWaySfxEndTime)
                    {
                        var wrongWayRoll = UnityEngine.Random.value;
                        var wrongWayClip = wrongWayRoll < 0.05f
                            ? "rva-whereareyougoing" // heheh
                            : wrongWayRoll < 0.525f
                                ? "rva-wrongway"
                                : "rva-nononowrongway";
                        var rvaDuration = PlayRvaSfx(wrongWayClip);
                        _wrongWaySfxEndTime = now + rvaDuration;
                    }
                }
            }
            else
            {
                SetTextVisible(_wrongWayText, false);
            }
        }

        private void BeginWrongWayWarning()
        {
            if (_wrongWayActive)
                return;
            _wrongWayActive = true;
            _wrongWayFlashTimer = 0f;
            _wrongWayForwardRecoveryDistance = 0f;
            SetText(_wrongWayText, "WRONG WAY!");
            SetTextVisible(_wrongWayText, true);
            _wrongWaySfxPending = true;
        }

        private void ResetWrongWayState()
        {
            _wrongWayActive = false;
            _wrongWayFlashTimer = 0f;
            _wrongWayPreviousProgress = -1f;
            _wrongWayContinuousDistance = 0f;
            _wrongWayFurthestDistance = 0f;
            _wrongWayLowestDistance = 0f;
            _wrongWayForwardRecoveryDistance = 0f;
            _wrongWaySfxPending = false;
            SetTextVisible(_wrongWayText, false);
        }

        private static float GetSignedLoopProgressDelta(float current, float previous)
        {
            if (previous < 0f)
                return 0f;
            var delta = current - previous;
            if (delta > 0.5f)
                delta -= 1f;
            else if (delta < -0.5f)
                delta += 1f;
            return delta;
        }

        internal static void TriggerRacePositionDebugPulse(int position)
        {
            if (_instance == null || _instance._racePositionText == null)
                return;
            if (position < 1 || position > 8)
                return;
            if (_instance._racePositionDisplayed < 0)
            {
                _instance._racePositionDisplayed = position == 1 ? 2 : 1;
                _instance.SetText(_instance._racePositionText, FormatRacePosition(_instance._racePositionDisplayed));
                _instance.ApplyRacePositionGradient(_instance._racePositionDisplayed);
                _instance.SetTextScaleAndAlpha(_instance._racePositionText, 1f, 1f);
            }
            _instance._racePositionPending = position;
            _instance._racePositionPulseTimer = RacePositionPulseDuration;
        }

        private static string FormatRacePosition(int position)
        {
            return position >= 1 && position <= RacePositionTexts.Length ? RacePositionTexts[position - 1] : string.Empty;
        }

        private static string[] CreateRacePositionTexts(params string[] suffixes)
        {
            var texts = new string[suffixes.Length];
            for (var index = 0; index < suffixes.Length; index++)
                texts[index] = "<size=130%>" + (index + 1) + "</size><size=70%><material=\"" + RacePositionSuffixMaterialName + "\">" + suffixes[index] + "</material></size>";
            return texts;
        }

        private void ApplyRacePositionGradient(int position)
        {
            switch (position)
            {
                case 1: ApplyGradient(_racePositionText, "#ffe36a", "#d99a00"); break;
                case 2: ApplyGradient(_racePositionText, "#f8f8f8", "#a8a8a8"); break;
                case 3: ApplyGradient(_racePositionText, "#e0a06a", "#8f4f2a"); break;
                case 4: ApplyGradient(_racePositionText, "#dfff73", "#7bcb3b"); break;
                case 5: ApplyGradient(_racePositionText, "#ffd18a", "#e87a38"); break;
                case 6: ApplyGradient(_racePositionText, "#a9eaff", "#4c9fdf"); break;
                case 7: ApplyGradient(_racePositionText, "#70e97a", "#1f9e4e"); break;
                case 8: ApplyGradient(_racePositionText, "#d6a0ff", "#7b42c4"); break;
                default: ApplyGradient(_racePositionText, "#ffe36a", "#d99a00"); break;
            }
        }

        private void ApplyRaceFinishGradient(int position)
        {
            switch (position)
            {
                case 1: ApplyGradient(_raceFinishText, "#ffe36a", "#d99a00"); break;
                case 2: ApplyGradient(_raceFinishText, "#f8f8f8", "#a8a8a8"); break;
                case 3: ApplyGradient(_raceFinishText, "#e0a06a", "#8f4f2a"); break;
                case 4: ApplyGradient(_raceFinishText, "#dfff73", "#7bcb3b"); break;
                case 5: ApplyGradient(_raceFinishText, "#ffd18a", "#e87a38"); break;
                case 6: ApplyGradient(_raceFinishText, "#a9eaff", "#4c9fdf"); break;
                case 7: ApplyGradient(_raceFinishText, "#70e97a", "#1f9e4e"); break;
                case 8: ApplyGradient(_raceFinishText, "#d6a0ff", "#7b42c4"); break;
                default: ApplyGradient(_raceFinishText, "#ffe36a", "#d99a00"); break;
            }
        }
    }

    internal sealed class TimeTrialCheckpoint : MonoBehaviour
    {
        private TimeTrialManager _manager;
        private int _index;

        internal void Configure(TimeTrialManager manager, int index)
        {
            _manager = manager;
            _index = index;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryEnterCheckpoint(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryEnterCheckpoint(other);
        }

        private void TryEnterCheckpoint(Collider other)
        {
            if (_manager == null)
                return;
            var car = other.GetComponentInParent<DrivableCar>();
            if (car == null || CarController.Instance == null || CarController.Instance.CurrentCar != car)
                return;
            _manager.EnterCheckpoint(_index, transform);
        }

    }

}
