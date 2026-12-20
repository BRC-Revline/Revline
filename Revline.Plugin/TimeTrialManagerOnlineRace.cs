using Revline.Common;
using Revline.AllCityNetwork;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using System.Linq;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        // Online race grid/Countdown sequence
        private void OnPlayerSwappedCar(DrivableCar oldCar, DrivableCar newCar)
        {
            if (_car == oldCar)
                _car = newCar;
        }

        private void BeginOnlineRaceWaiting(DrivableCar car, double countdownStartMonotonic)
        {
            if (car == null)
                return;
            if (_onlineRaceWaiting && _onlineRaceSessionActive && _car == car)
            {
                RefreshOnlineRaceLapCount();
                if (_raceIntroActive)
                    UpdateRaceIntroLapsText();
                UpdateOnlineRaceStartUi();
                return;
            }
            if (_active && !_onlineRaceStartSequence)
            {
                if (_onlineRaceSessionActive)
                    return;
                QuitLocalTimeTrial(false);
            }
            if (_onlineRaceStartSequence)
                EndOnlineRaceStartSequence(false);

            _onlineRaceCheckpointValidationFailed = false;
            _car = car;
            RespawnDJMaskEffect.CancelForRaceStart(_car); // leave, need to actually clear the DJMask
            _car.SetCurrentRaceSplinePoint(string.Empty);
            _car.TimeTrialControlLocked = true;
            _car.TimeTrialRevInputEnabled = false;
            RegisterCheckpoints();
            RegisterRaceSpline();
            var onlineRaceManager = OnlineRaceManager.Instance;
            _totalLaps = onlineRaceManager != null && onlineRaceManager.LapCountOverride > 0 ? onlineRaceManager.LapCountOverride : ResolveTotalLapCount();
            ResetWrongWayState();
            var missingMinimap = _checkpointCount >= 2 && !MinimapHud.HasMinimap((int)Core.Instance.BaseModule.CurrentStage);
            if (_checkpointCount < 2 || missingMinimap)
            {
                _car.TimeTrialControlLocked = false;
                _car.TimeTrialRevInputEnabled = true;
                _onlineRaceSessionActive = false;
                MinimapController.SetRaceSuppressed(false);
                _onlineRaceCheckpointValidationFailed = true;
                Core.Instance.UIManager.ShowNotification(missingMinimap ? "The Online Race cannot start because this track is missing a minimap." : "This map does not have enough checkpoints.");
                return;
            }
            RegisterActivationObjects();
            _lapTimes.Clear();
            _countdownTimer = 0f;
            _countdownStartStage = 0;
            _goTimer = 0f;
            _raceTimer = 0f;
            _lapStartTime = 0f;
            _startCharge = 0f;
            _currentCheckpoint = 0;
            _completedLaps = 0;
            _overRevved = false;
            _revInputHeld = false;
            _revInputHeldPrevious = false;
            _revLockedOut = false;
            _revPedalHeldLockout = false;
            _revDecayLockout = false;
            _revChargeActive = false;
            _revReleasedAboveAccel = false;
            _revStage = 0;
            _revTarget = GetRevStageTarget(_revStage);
            _revOverTimer = 0f;
            _revReleaseCooldown = 0f;
            _revEmptyCooldown = 0f;
            _revProgressIdleTimer = 0f;
            _finished = false;
            _counting = false;
            _raceStarted = false;
            _onlineRaceCompletionAnnounced = false;
            _onlineRaceNewPersonalBest = false;
            _lastCountdownNumber = 0;
            _finishSfxPlayed = false;
            _rvaExtendedCountdown = UnityEngine.Random.value < 0.5f;
            _quickRetryQueued = false;
            _ghostSaveBlocked = onlineRaceManager != null && onlineRaceManager.LapCountOverride > 0 && _totalLaps != ResolveTotalLapCount();
            _lapDifferencePending = false;
            var stage = Core.Instance.BaseModule.CurrentStage;
            _onlineRaceStartSequence = true;
            _onlineRaceSessionActive = true;
            MinimapController.SetRaceSuppressed(true);
            _onlineRaceWaiting = true;
            _onlineRaceRaceStartMonotonic = countdownStartMonotonic + CountdownDuration;
            _onlineRaceWaitingAnimTimer = 0f;
            _onlineRaceWaitingAnimStep = 0;
            CarController.TimeTrialActive = false;
            if (ReplayModeGhost)
                _ghostRecorder.Begin(_car, stage);
            else
                _ghostRecorder.Cancel();
            CreateTimeTrialSfxSource();
            CreateTimeTrialUi();
            _timeTrialCanvas.gameObject.SetActive(true);
            _active = true;
            RevlineRaceEvents.RaiseCountdownStarted();
            ResetMapHazards();
            SetLapActivationState(1);
            BeginRaceIntro(countdownStartMonotonic);
            UpdateOnlineRaceStartUi();
        }

        private void RefreshOnlineRaceLapCount()
        {
            var onlineRaceManager = OnlineRaceManager.Instance;
            _totalLaps = onlineRaceManager != null && onlineRaceManager.LapCountOverride > 0 ? onlineRaceManager.LapCountOverride : ResolveTotalLapCount();
            _ghostSaveBlocked = onlineRaceManager != null && onlineRaceManager.LapCountOverride > 0 && _totalLaps != ResolveTotalLapCount();
        }

        private void AdjustOnlineRaceGridStart(DrivableCar car, double countdownStartMonotonic)
        {
            if (!_onlineRaceWaiting || _car != car)
                return;
            _onlineRaceRaceStartMonotonic = countdownStartMonotonic + CountdownDuration;
            AdjustRaceIntroEnd(countdownStartMonotonic);
            UpdateOnlineRaceStartUi();
        }

        private void OnLocalPlayerFinishPlacementFinalized(int placement)
        {
            if (!_onlineRaceSessionActive || !_finished || _onlineRaceCompletionAnnounced || placement <= 0)
                return;
            _onlineRaceCompletionAnnounced = true;
            if (placement == 1)
            {
                PlayerData.Instance?.RecordRaceWon();
                RevlineChallenges.RecordRaceWin();
            }
            else
                RevlineChallenges.RecordRaceLoss();
            RevlineRaceEvents.RaiseRaceCompleted(true, placement, _onlineRaceNewPersonalBest);
        }

        private void BeginOnlineRaceCountdown(DrivableCar car, double countdownStartMonotonic)
        {
            if (car == null)
                return;
            if (_onlineRaceCheckpointValidationFailed && _car == car)
                return;
            if (!_onlineRaceWaiting || _car != car)
                BeginOnlineRaceWaiting(car, countdownStartMonotonic);
            if (!_active || _car != car)
                return;

            StopRaceIntro();
            _onlineRaceWaiting = false;
            _car.TimeTrialRevInputEnabled = true;
            _onlineRaceRaceStartMonotonic = countdownStartMonotonic + CountdownDuration;
            _countdownTimer = GetOnlineRaceCountdownRemaining();
            _lastCountdownNumber = 0;
            RevlineRaceEvents.RaiseCountdownStarted();
            if (_countdownTimer > 0f)
                PlayCountdownNumber(Mathf.CeilToInt(_countdownTimer));
            else
                StartRace();
            UpdateOnlineRaceStartUi();
        }

        private float GetOnlineRaceCountdownRemaining()
        {
            if (_onlineRaceRaceStartMonotonic <= 0d)
                return 0f;
            return Mathf.Max(0f, (float)(_onlineRaceRaceStartMonotonic - GetMonotonicSeconds()));
        }

        private static double GetMonotonicSeconds()
        {
            return System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        }

        private void UpdateOnlineRaceWaitingAnimation()
        {
            _onlineRaceWaitingAnimTimer += Time.unscaledDeltaTime;
            if (_onlineRaceWaitingAnimTimer < 0.35f)
                return;
            _onlineRaceWaitingAnimTimer = 0f;
            _onlineRaceWaitingAnimStep = (_onlineRaceWaitingAnimStep + 1) % 4;
        }

        private string GetOnlineRaceWaitingText()
        {
            switch (_onlineRaceWaitingAnimStep)
            {
                case 1: return "Waiting  for  players.";
                case 2: return "Waiting  for  players..";
                case 3: return "Waiting  for  players...";
                default: return "Waiting  for  players";
            }
        }

        private void EndOnlineRaceStartSequence(bool raiseRaceEnded)
        {
            if (!_onlineRaceStartSequence)
                return;
            StopRaceIntro();
            if (_car != null)
            {
                _car.SetTimeTrialRevState(0f, false);
                _car.SetCurrentRaceSplinePoint(string.Empty);
                _car.TimeTrialControlLocked = false;
                _car.TimeTrialRevInputEnabled = true;
            }
            _onlineRaceStartSequence = false;
            _onlineRaceWaiting = false;
            _onlineRaceRaceStartMonotonic = 0d;
            _onlineRaceWaitingAnimTimer = 0f;
            _onlineRaceWaitingAnimStep = 0;
            _onlineRaceCheckpointValidationFailed = false;
            _active = false;
            _counting = false;
            _countdownTimer = 0f;
            _goTimer = 0f;
            SetTextVisible(_racePositionText, false);
            ResetWrongWayState();
            if (_timeTrialCanvas != null)
                _timeTrialCanvas.gameObject.SetActive(false);
            if (raiseRaceEnded)
            {
                RestoreActivationDefaults();
                RevlineRaceEvents.RaiseRaceEnded();
            }
            _car = null;
        }

        private void EndOnlineRaceSession()
        {
            if (!_onlineRaceSessionActive)
                return;
            _onlineRaceSessionActive = false;
            RevlineChallenges.EndRace();
            StopRaceIntro();
            ItemDebugController.RemoveItems();
            MinimapController.SetRaceSuppressed(false);
            if (_car != null)
            {
                _car.SetTimeTrialRevState(0f, false);
                _car.SetCurrentRaceSplinePoint(string.Empty);
                _car.TimeTrialControlLocked = false;
                _car.TimeTrialRevInputEnabled = true;
            }
            _onlineRaceStartSequence = false;
            _onlineRaceWaiting = false;
            _onlineRaceRaceStartMonotonic = 0d;
            _onlineRaceWaitingAnimTimer = 0f;
            _onlineRaceWaitingAnimStep = 0;
            _onlineRaceCheckpointValidationFailed = false;
            _active = false;
            _counting = false;
            _countdownTimer = 0f;
            _goTimer = 0f;
            _lapDifferencePending = false;
            if (_lapBannerCoroutine != null)
            {
                StopCoroutine(_lapBannerCoroutine);
                _lapBannerCoroutine = null;
            }
            SetTextVisible(_lapBannerLeftText, false);
            SetTextVisible(_lapBannerRightText, false);
            SetTextVisible(_lapDifferenceText, false);
            SetTextVisible(_racePositionText, false);
            _raceFinishQueue.Clear();
            if (_raceFinishCoroutine != null)
            {
                StopCoroutine(_raceFinishCoroutine);
                _raceFinishCoroutine = null;
            }
            SetTextVisible(_raceFinishText, false);
            ResetWrongWayState();
            if (_timeTrialCanvas != null)
                _timeTrialCanvas.gameObject.SetActive(false);
            _ghostRecorder.Cancel();
            RestoreActivationDefaults();
            RevlineRaceEvents.RaiseSessionExited();
            RevlineRaceEvents.RaiseRaceEnded();
            _car = null;
        }

        private bool ValidateOnlineRaceTrack()
        {
            var sceneSignature = GetActivationSceneSignature();
            if (_raceTrackSceneSignature != sceneSignature)
            {
                RegisterCheckpoints();
                _raceTrackValid = _checkpointCount >= 2;
                _raceTrackSceneSignature = sceneSignature;
            }
            if (_raceTrackValid)
                return true;
            EnterFreeRoam("This map does not have enough checkpoints.");
            return false;
        }

        private void EnterFreeRoam(string message)
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car != null)
            {
                car.TimeTrialControlLocked = false;
                car.TimeTrialRevInputEnabled = true;
            }
            else if (controller != null)
            {
                var entry = CarDatabase.GetLastSelectedKartOrPreferred();
                if (entry != null)
                {
                    var player = WorldHandler.instance.GetCurrentPlayer();
                    CarController.Config.RefreshFavoriteColor();
                    var carObject = RevlineCarFactory.Instantiate(entry);
                    carObject.transform.SetPositionAndRotation(player.transform.position, player.transform.rotation);
                    car = carObject.GetComponent<DrivableCar>();
                    if (car == null)
                    {
                        Destroy(carObject);
                    }
                    else
                    {
                        car.Initialize();
                        var recolorable = car.GetComponent<RecolorableCar>();
                        if (recolorable != null)
                            recolorable.ApplySavedRecolor();
                        controller.EnterCar(car);
                    }
                }
            }
            Core.Instance.UIManager.ShowNotification(message);
        }

        // Starting line rev meter stuff
        private void UpdateStartCharge(float deltaTime)
        {
            _revInputHeld = _car.ReadTimeTrialAccelerateInput();
            _revReleaseCooldown = Mathf.Max(0f, _revReleaseCooldown - deltaTime);
            _revEmptyCooldown = Mathf.Max(0f, _revEmptyCooldown - deltaTime);

            if (!_revInputHeld)
                _revPedalHeldLockout = false;

            _revLockedOut = _revPedalHeldLockout || _revDecayLockout;
            var canCharge = _revInputHeld && _revReleaseCooldown <= 0f && _revEmptyCooldown <= 0f && !_revLockedOut;

            if (_revInputHeld || _startCharge > 0.001f || _revLockedOut)
            {
                _revProgressIdleTimer = 0f;
            }
            else if (_revStage > 0)
            {
                _revProgressIdleTimer += deltaTime;
                if (_revProgressIdleTimer >= RevProgressIdleTimeout)
                {
                    _revProgressIdleTimer = 0f;
                    _revStage = 0;
                    _revTarget = GetRevStageTarget(_revStage);
                    _revReleasedAboveAccel = false;
                    _revOverTimer = 0f;
                }
            }
            else
            {
                _revProgressIdleTimer = 0f;
            }

            if (canCharge)
            {
                var distanceToTarget = Mathf.Abs(_revTarget - _startCharge);
                var fillStep = Mathf.Clamp(distanceToTarget * 22f, RevFillStepMinimum, RevFillStepMaximum);
                _startCharge = Mathf.MoveTowards(_startCharge, _revTarget, deltaTime * fillStep);
                _revChargeActive = true;

                if (_startCharge < _revTarget - 0.001f)
                {
                    _revOverTimer = 0f;
                }
                else
                {
                    _revOverTimer += deltaTime;
                    if (_revOverTimer > RevOverTimeLimit)
                    {
                        _revChargeActive = false;
                        _revPedalHeldLockout = true;
                        _revDecayLockout = true;
                        _revLockedOut = true;
                        _overRevved = true;
                        PlayTimeTrialSfx("driftmeterfail1", 1.5f);
                    }
                }
            }
            else
            {
                _revOverTimer = 0f;

                if (_revChargeActive)
                {
                    _revReleaseCooldown = RevReleaseCooldownDuration;
                    _revChargeActive = false;
                    if (_startCharge > RevBoostThreshold)
                        _revReleasedAboveAccel = true;
                }

                if (_revReleasedAboveAccel && _startCharge < RevBoostThreshold)
                {
                    _revReleasedAboveAccel = false;
                    if (_revStage < 2)
                        _revStage++;
                    _revTarget = GetRevStageTarget(_revStage);
                }

                if (_startCharge < 0.001f)
                {
                    var resetStages = _revDecayLockout;
                    var reachedEmpty = _startCharge > 0f || resetStages;
                    _startCharge = 0f;
                    _revDecayLockout = false;
                    if (resetStages)
                    {
                        _revStage = 0;
                        _revTarget = RevStageOneTarget;
                        _revReleasedAboveAccel = false;
                        _revOverTimer = 0f;
                    }
                    if (reachedEmpty)
                        _revEmptyCooldown = RevEmptyCooldownDuration;
                }
                else
                {
                    var maximumDecay = _revDecayLockout ? RevLockedDecayStepMaximum : RevDecayStepMaximum;
                    var decayStep = Mathf.Clamp(_startCharge * 30f, RevDecayStepMinimum, maximumDecay);
                    _startCharge = Mathf.Max(0f, _startCharge - deltaTime * decayStep);
                    if (_startCharge <= 0f)
                    {
                        var resetStages = _revDecayLockout;
                        _revDecayLockout = false;
                        if (resetStages)
                        {
                            _revStage = 0;
                            _revTarget = RevStageOneTarget;
                            _revReleasedAboveAccel = false;
                            _revOverTimer = 0f;
                        }
                        _revEmptyCooldown = RevEmptyCooldownDuration;
                    }
                }

                _revLockedOut = _revPedalHeldLockout || _revDecayLockout;
                if (!_revLockedOut)
                    _overRevved = false;
            }

            _revInputHeldPrevious = _revInputHeld;
            _car.SetTimeTrialRevState(_startCharge, canCharge, _overRevved);
        }

        private static float GetRevStageTarget(int stage)
        {
            if (stage <= 0)
                return RevStageOneTarget;
            if (stage == 1)
                return RevStageTwoTarget;
            return RevStageThreeTarget;
        }

        private void StartRace()
        {
            _car.SetTimeTrialRevState(0f, false);
            _car.TimeTrialControlLocked = false;
            _car.TimeTrialRevInputEnabled = true;
            _goTimer = GoDisplayDuration;
            PlayTimeTrialSfx("countdown_go");
            PlayRvaSfx(_rvaExtendedCountdown ? "rva-goforit" : "rva-go");
            _counting = true;
            _raceStarted = true;
            if (_onlineRaceSessionActive)
                OnlineRaceManager.Instance?.MarkRaceStarted();
            _ghostRecorder.MarkRaceStarted();
            if (!_onlineRaceSessionActive)
            {
                for (var i = 0; i < _ghostPlayers.Count; i++)
                    _ghostPlayers[i].SynchronizeRaceStart();
            }
            if (_onlineRaceStartSequence)
                _onlineRaceStartSequence = false;
            _onlineRaceWaiting = false;
            var synchronizedElapsed = _onlineRaceSessionActive && _onlineRaceRaceStartMonotonic > 0d
                ? Mathf.Max(0f, (float)(GetMonotonicSeconds() - _onlineRaceRaceStartMonotonic))
                : 0f;
            _raceTimer = synchronizedElapsed;
            _lapStartTime = synchronizedElapsed;
            if (_onlineRaceSessionActive)
                RevlineChallenges.BeginRace(OnlineRaceManager.Instance != null ? OnlineRaceManager.Instance.RacerCount : 0);
            RevlineRaceEvents.RaiseRaceStarted();
            RevlineRaceAPI.RaiseLapChanged(1, _totalLaps);
            if (_revLockedOut || _startCharge <= RevBoostThreshold)
                return;
            _car.ApplyTimeTrialStartBoost(_revTarget >= RevStageThreeTarget - 0.001f);
            RevlineChallenges.Complete(_car, RevlineChallenges.RollingStart);
        }
    }
}
