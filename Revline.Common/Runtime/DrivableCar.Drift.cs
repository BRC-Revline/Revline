#if PLUGIN
using DG.Tweening;
using Rewired;
#endif
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.SceneManagement;

namespace Revline.Common
{
    public partial class DrivableCar
    {
        // Powerslide state
        private float GetPowerSlideMinimumSpeed()
        {
            return GetNormalMaximumSpeed() * PowerSlideMinimumSpeedRatio;
        }

        private bool CanPowerSlide()
        {
            if (_uTurning || !_powerSlideActive || !_powerSlideHeld)
                return false;

            var normal = AllWheelsOffGround ? Vector3.up : _lastGroundNormal;
            if (normal.sqrMagnitude < 0.0001f)
                normal = Vector3.up;
            normal.Normalize();

            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, normal);
            return planarVelocity.magnitude >= GetPowerSlideMinimumSpeed();

        }

        private void StopPowerSlide()
        {
            var wasPowerSliding = _powerSlideActive;
            if (wasPowerSliding)
            {
                _powerSlideExitTractionTimer = PowerSlideExitTractionBlendDuration;
                if (Mathf.Abs(_powerSlideDirection) > 0.01f)
                {
                    _powerSlideReleaseAssistTimer = DriftReleaseAssistDur;
                    _powerSlideReleaseAssistYawRate = _powerSlideDirection * EngineTypeTuning.CTRDriftTurnBase * DriftDegreesPerSecondPerPoint;
                }
            }

            _powerSlideActive = false;
            _powerSlideArmed = false;
            _powerSlideWasAirborne = false;
            _powerSlideOpportunityActive = false;
            _powerSlideBoostRequested = false;
            _powerSlideStarter = 0;
            _powerSlideBoostCount = 0;
            _powerSlidePerfectBoostCount = 0;
            _powerSlideBoostAttempts = 0;
            _powerSlideBoostWindowExpired = false;
            _powerSlideLandingTimer = 0f;
            _powerSlideBoostCharge = 0f;
            _powerSlideDirection = 0f;
            _powerSlideRamp = 0f;
            _powerSlideSpinAssistPoints = 0f;
            _powerSlideVisualYaw = 0f;
            _powerSlideDriftFrames = 0f;
            _powerSlideWobbleAngle = 0f;
            _powerSlideWobbleVel = 0f;
            _powerSlideWobbleTimer = 0f;
            _powerSlideWobbleIntensity = 0f;
            _powerSlideVisualWobblePhase = 0f;
            StopPowerSlideTractionLossSfx();
            _driftVisualLockedTiltFactor = 0f;
            _driftVisualTiltEnvelopeFactor = 0f;
            _driftVisualTiltRising = false;
            _driftVisualCounterSteering = false;
        }

        private void ArmAirbornePowerSlide(int starter)
        {
            _hopInputBufferTimer = 0f;
            _powerSlideStarter = starter;
            _powerSlideArmed = true;
            _powerSlideActive = false;
            _powerSlideWasAirborne = true;
            _powerSlideOpportunityActive = true;
            _powerSlideBoostRequested = false;
            _powerSlideLandingTimer = 0f;
            _powerSlideBoostCharge = 0f;
            _powerSlideBoostCount = 0;
            _powerSlidePerfectBoostCount = 0;
            _powerSlideBoostAttempts = 0;
            _powerSlideBoostWindowExpired = false;
            _powerSlideDirection = 0f;
            _powerSlideRamp = 0f;
            _powerSlideSpinAssistPoints = 0f;
            _powerSlideVisualYaw = 0f;
            _powerSlideDriftFrames = 0f;
            _powerSlideWobbleAngle = 0f;
            _powerSlideWobbleVel = 0f;
            _powerSlideWobbleTimer = 0f;
            _powerSlideWobbleIntensity = 0f;
            _powerSlideVisualWobblePhase = 0f;
            StopPowerSlideTractionLossSfx();
            _powerSlideReleaseAssistTimer = 0f;
            _powerSlideReleaseAssistYawRate = 0f;
            _uTurnSuppressedUntilChordRelease = true;
            _uTurnEngaged = false;
            _uTurning = false;
        }

        private void StartPowerSlide()
        {
            _powerSlideExitTractionTimer = 0f;
            _powerSlideActive = true;
            _powerSlideArmed = false;
            _powerSlideOpportunityActive = false;
            _powerSlideLandingTimer = 0f;
            _powerSlideBoostCharge = 0f;
            _powerSlideBoostCount = 0;
            _powerSlidePerfectBoostCount = 0;
            _powerSlideBoostAttempts = 0;
            _powerSlideBoostWindowExpired = false;
            _powerSlideDirection = Mathf.Sign(SteerAxis);
            _powerSlideRamp = 0f;
            _powerSlideSpinAssistPoints = 0f;
            _powerSlideVisualYaw = _powerSlideDirection * (DriftTurnAngleScale * DriftStartupScale);
            _powerSlideDriftFrames = 0f;
            _powerSlideWobbleAngle = 0f;
            _powerSlideWobbleVel = 0f;
            _powerSlideWobbleTimer = 0f;
            _powerSlideWobbleIntensity = 0f;
            _powerSlideVisualWobblePhase = 0f;
            StopPowerSlideTractionLossSfx();
            _powerSlideReleaseAssistTimer = 0f;
            _powerSlideReleaseAssistYawRate = 0f;

            var visualSurfaceNormal = LandingStabilityActive && _landingStabilityNormal.sqrMagnitude > 0.0001f
                ? _landingStabilityNormal.normalized
                : (_lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up);

            var angularYaw = Vector3.Project(Rigidbody.angularVelocity, visualSurfaceNormal);
            var angularTilt = Rigidbody.angularVelocity - angularYaw;
            var initialYawRate = _powerSlideDirection *
                (EngineTypeTuning.CTRDriftTurnBase * DriftStartupScale * DriftDegreesPerSecondPerPoint) *
                Mathf.Deg2Rad;
            Rigidbody.angularVelocity = angularTilt + (visualSurfaceNormal * initialYawRate);

            var normalVelocity = Vector3.Project(Rigidbody.velocity, visualSurfaceNormal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            if (planarSpeed > 0.0001f)
            {
                var driftForward = Vector3.ProjectOnPlane(transform.forward, visualSurfaceNormal);
                if (driftForward.sqrMagnitude > 0.0001f)
                {
                    driftForward.Normalize();
                    if (Vector3.Dot(planarVelocity, driftForward) < 0f)
                        driftForward = -driftForward;

                    var driftRight = Vector3.Cross(visualSurfaceNormal, driftForward).normalized;
                    var forwardSpeed = Mathf.Max(0f, Vector3.Dot(planarVelocity, driftForward));
                    var lateralSpeed = Vector3.Dot(planarVelocity, driftRight);
                    var minimumPowerSlideSpeed = Mathf.Max(0.001f, GetPowerSlideMinimumSpeed());
                    var entrySpeedFactor = Mathf.Lerp(
                        PowerSlideEntryMinimumSpeedFactor,
                        1f,
                        Mathf.Clamp01((planarSpeed - minimumPowerSlideSpeed) / minimumPowerSlideSpeed));
                    var desiredLateralSpeed = -_powerSlideDirection * planarSpeed * PowerSlideDriftAmount * PowerSlideEntryLateralScale * entrySpeedFactor;

                    if (Mathf.Abs(desiredLateralSpeed) > Mathf.Abs(lateralSpeed) || Mathf.Sign(desiredLateralSpeed) != Mathf.Sign(lateralSpeed))
                        lateralSpeed = desiredLateralSpeed;

                    var lateralAbs = Mathf.Min(Mathf.Abs(lateralSpeed), planarSpeed * 0.35f);
                    lateralSpeed = Mathf.Sign(lateralSpeed) * lateralAbs;
                    forwardSpeed = Mathf.Sqrt(Mathf.Max(0f, (planarSpeed * planarSpeed) - (lateralSpeed * lateralSpeed)));
                    Rigidbody.velocity = (driftForward * forwardSpeed) + (driftRight * lateralSpeed) + normalVelocity;
                }
            }

            var configuredPowerSlideSpeed = _isRevKart
                ? CTRMapNormalMaximumSpeed
                : Mathf.Max(PowerSlideBoostMaximumSpeed, SpeedCurveMax);
            var maximumPowerSlideSpeed = Mathf.Max(configuredPowerSlideSpeed, GetActiveFireSpeedTarget());
            var speedRatio = Mathf.Clamp01(planarSpeed / Mathf.Max(1f, maximumPowerSlideSpeed));
            _driftVisualLockedTiltFactor = speedRatio * speedRatio * speedRatio;
            _driftVisualTiltEnvelopeFactor = _driftVisualLockedTiltFactor;
            _driftVisualTiltRising = _driftVisualLockedTiltFactor > 0f;
            _driftVisualCounterSteering = false;
            DriftingAmount = PowerSlideDriftAmount;
        }

        private void UpdatePowerSlideState()
        {
            var landingOpportunityWasActive = _powerSlideLandingTimer > 0f;
            _powerSlideLandingTimer = Mathf.Max(0f, _powerSlideLandingTimer - Time.fixedDeltaTime);

            if (_uTurning || !Driving || _powerSlideStarter == 0)
            {
                StopPowerSlide();
                return;
            }

            if (_powerSlideArmed && AllWheelsOffGround)
                _powerSlideWasAirborne = true;

            if (_powerSlideWasAirborne && !AllWheelsOffGround)
            {
                _powerSlideLandingTimer = PowerSlideLandingGraceDuration;
                _powerSlideWasAirborne = false;
            }

            if (_powerSlideActive)
            {
                if (!_powerSlideHeld || !CanPowerSlide())
                    StopPowerSlide();
                return;
            }

            if (_powerSlideOpportunityActive && landingOpportunityWasActive && _powerSlideLandingTimer <= 0f)
            {
                StopPowerSlide();
                return;
            }

            if (!_powerSlideHeld)
                return;
            if (!_powerSlideArmed || AllWheelsOffGround || _powerSlideLandingTimer <= 0f)
                return;
            if (Mathf.Abs(SteerAxis) < PowerSlideSteerThreshold * EngineTypeTuning.PowerSlideSteerThresholdMultiplier)
                return;

            var normal = _lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up;
            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, normal);
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (planarVelocity.magnitude < GetPowerSlideMinimumSpeed() || forward.sqrMagnitude < 0.0001f)
                return;
            if (Vector3.Dot(forward.normalized, planarVelocity.normalized) < 0f)
                return;

            StartPowerSlide();

        }

        private void TriggerPowerSlideBoost(float meterCharge)
        {
            var normal = AllWheelsOffGround ? Vector3.up : GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var chainStrength = _powerSlideBoostCount;
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var lateralVelocity = planarVelocity - (forward * forwardSpeed);
            var speedGain = (PowerSlideBoostInitialSpeedGain + (chainStrength * 0.9f)) * BoostSpeedScale;
            var fireTier = chainStrength >= 2 ? FireTier.Sacred : chainStrength == 1 ? FireTier.Orange : FireTier.Red;
            var reserveStrength = Mathf.Clamp01(Mathf.InverseLerp(PowerSlideBoostMinimumCharge, 1f, meterCharge));
            AddReserves(PowerSlideFullReserveGain * reserveStrength * PowerSlideReserveGainMultiplier, fireTier);
            SetFireVisualLevel(chainStrength + 1);
            var maximumSpeed = GetFireSpeedTarget(fireTier);
            if (!TryApplyPowerSlideSpeedBoost(speedGain, 0f, maximumSpeed))
            {
                if (AllWheelsOffGround && planarVelocity.sqrMagnitude > 0.01f)
                {
                    var speed = planarVelocity.magnitude;
                    var boostedSpeed = Mathf.Min(speed + speedGain, maximumSpeed);
                    if (boostedSpeed > speed)
                        Rigidbody.velocity = (planarVelocity * (boostedSpeed / speed)) + normalVelocity;
                }
                else if (!AllWheelsOffGround)
                {
                    var boostedForwardSpeed = Mathf.Min(Mathf.Max(0f, forwardSpeed) + speedGain, maximumSpeed);
                    forwardSpeed = Mathf.Max(forwardSpeed, boostedForwardSpeed);
                    Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * 0.55f) + normalVelocity;
                }
            }
            Rigidbody.WakeUp();

            _powerSlideBoostTimer = Mathf.Max(_powerSlideBoostTimer, PowerSlideBoostDuration);
            _activeBoostTime = Mathf.Max(_activeBoostTime, _powerSlideBoostTimer);
            _powerSlideBoostCount++;
            _totalBoostCount++;
            CheckBoostComboChallenges();
            RevlineChallenges.RecordPowerSlideBoost(this);
            if (CarController.Instance != null && CarController.Instance.CurrentCar == this && PlayerData.Instance != null)
                PlayerData.Instance.RecordBoost();
            var flameBurstStep = Mathf.Clamp(_powerSlideBoostCount, 1, 3);
            PlayNetworkedKartSfx((NetworkKartSfxCue)((int)NetworkKartSfxCue.FlameBurst1 + flameBurstStep - 1), "flameburst" + flameBurstStep);
            if (meterCharge >= 0.95f)
            {
                _powerSlidePerfectBoostCount++;
                PlayRevlineSfx("perfect" + Mathf.Clamp(_powerSlideBoostCount, 1, 3));
                OnPerfectPowerSlideBoost?.Invoke(this);
                if (_powerSlideBoostCount == PowerSlideMaximumBoosts && _powerSlidePerfectBoostCount == PowerSlideMaximumBoosts)
                {
                    PlayRevlineSfx("crowd_cheer");
                    RevlineChallenges.Complete(this, RevlineChallenges.CrowdFavorite);
                }
            }
            _boostPulse++;

            var rumbleStep = Mathf.Clamp(_powerSlideBoostCount, 1, PowerSlideMaximumBoosts);
            TriggerControllerRumblePulse(0.36f + (rumbleStep * 0.04f), 0.60f + (rumbleStep * 0.05f), 0.11f);
            PlayDriverSfx(AudioClipID.boostStart);
            PlayBoostVoice();

        }

        private void UpdatePowerSlideBoostMeter()
        {
            if (!_powerSlideActive || _powerSlideBoostAttempts >= PowerSlideMaximumBoosts || _powerSlideBoostWindowExpired)
                return;

            if (_powerSlideBoostRequested)
            {
                _powerSlideDriftFrames = 0f;
                var attemptedStep = _powerSlideBoostAttempts;
                _powerSlideBoostAttempts++;
                if (_powerSlideBoostCharge > PowerSlideBoostMinimumCharge && _powerSlideBoostCharge < 1f)
                    TriggerPowerSlideBoost(_powerSlideBoostCharge);
                else
                    PlayMissedPowerSlideSfx(Mathf.Clamp(attemptedStep + 1, 1, 3));

                _powerSlideBoostCharge = 0f;
                _powerSlideMeterResetPulse++;
                return;

            }

            _powerSlideBoostCharge += Time.fixedDeltaTime / PowerSlideBoostChargeDuration;
            if (_powerSlideBoostCharge >= 1f)
            {
                _powerSlideBoostCharge = 1f;
                _powerSlideBoostAttempts = PowerSlideMaximumBoosts;
                _powerSlideBoostWindowExpired = true;

                PlayMissedPowerSlideSfx(Mathf.Clamp(_powerSlideBoostCount + 1, 1, 3));

            }


        }

        private void UpdatePowerSlideBoost()
        {
            if (_powerSlideBoostTimer <= 0f || !Driving)
            {
                _powerSlideBoostTimer = 0f;
                return;
            }

            _powerSlideBoostTimer = Mathf.Max(0f, _powerSlideBoostTimer - Time.fixedDeltaTime);
            var maximumSpeed = GetActiveFireSpeedTarget();
            if (TryAcceleratePowerSlideSpeed(maximumSpeed, PowerSlideBoostAcceleration * BoostSpeedScale))
                return;
            var normal = AllWheelsOffGround ? Vector3.up : GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var lateralVelocity = planarVelocity - (forward * forwardSpeed);
            if (AllWheelsOffGround)
            {
                if (planarVelocity.sqrMagnitude > 0.01f)
                {
                    var speed = planarVelocity.magnitude;
                    var targetSpeed = Mathf.MoveTowards(speed, maximumSpeed, PowerSlideBoostAcceleration * BoostSpeedScale * Time.fixedDeltaTime);
                    if (targetSpeed > speed)
                        Rigidbody.velocity = (planarVelocity * (targetSpeed / speed)) + normalVelocity;
                }
                return;
            }
            if (forwardSpeed < maximumSpeed)
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, maximumSpeed, PowerSlideBoostAcceleration * BoostSpeedScale * Time.fixedDeltaTime);
            Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * Mathf.Pow(0.8f, Time.fixedDeltaTime * 60f)) + normalVelocity;

        }

        private bool IsPowerSlideMomentumActive()
        {
            return _powerSlideActive || _powerSlideExitTractionTimer > 0f;
        }

        private bool TryGetPowerSlidePlanarVelocity(out Vector3 planarVelocity, out Vector3 normalVelocity, out float planarSpeed)
        {
            var normal = AllWheelsOffGround ? Vector3.up : GetDrivingSurfaceNormal();
            normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            planarVelocity = Rigidbody.velocity - normalVelocity;
            planarSpeed = planarVelocity.magnitude;
            if (planarSpeed < 0.1f)
                return false;
            return Vector3.Dot(planarVelocity, Vector3.ProjectOnPlane(transform.forward, normal)) > 0f;
        }

        private bool TryApplyPowerSlideSpeedBoost(float speedGain, float minimumSpeed, float maximumSpeed)
        {
            if (!IsPowerSlideMomentumActive())
                return false;
            Vector3 planarVelocity;
            Vector3 normalVelocity;
            float planarSpeed;
            if (!TryGetPowerSlidePlanarVelocity(out planarVelocity, out normalVelocity, out planarSpeed))
                return false;

            var boostedSpeed = Mathf.Min(Mathf.Max(planarSpeed + speedGain, minimumSpeed), maximumSpeed);
            if (boostedSpeed > planarSpeed)
                Rigidbody.velocity = (planarVelocity * (boostedSpeed / planarSpeed)) + normalVelocity;
            return true;
        }

        private bool TryAcceleratePowerSlideSpeed(float maximumSpeed, float acceleration)
        {
            if (!IsPowerSlideMomentumActive())
                return false;
            Vector3 planarVelocity;
            Vector3 normalVelocity;
            float planarSpeed;
            if (!TryGetPowerSlidePlanarVelocity(out planarVelocity, out normalVelocity, out planarSpeed))
                return false;

            if (planarSpeed < maximumSpeed)
            {
                var resolvedSpeed = Mathf.MoveTowards(planarSpeed, maximumSpeed, acceleration * Time.fixedDeltaTime);
                Rigidbody.velocity = (planarVelocity * (resolvedSpeed / planarSpeed)) + normalVelocity;
            }
            return true;
        }

        private bool UpdatePowerSlideCTRLimit(float steerRelationship)
        {
            // signed drift frames control spinout wobble threshold
            // 8 frame wobble timer
            if (!AllowPowerslideSpinout || EngineTypeTuning.Current == EngineType.Turning)
            {
                _powerSlideDriftFrames = 0f;
                _powerSlideWobbleAngle = 0f;
                _powerSlideWobbleVel = 0f;
                _powerSlideWobbleTimer = 0f;
                _powerSlideWobbleIntensity = 0f;
                _powerSlideVisualWobblePhase = 0f;
                StopPowerSlideTractionLossSfx();
                return false;
            }

            var wobbleStartFrames = EngineTypeTuning.Current == EngineType.Drift
                ? DriftWobbleStartFrames * 1.05f
                : DriftWobbleStartFrames;
            var frameStep = Time.fixedDeltaTime / DriftFrameDuration;
            if (Mathf.Abs(steerRelationship) < 0.01f)
                _powerSlideDriftFrames = Mathf.MoveTowards(_powerSlideDriftFrames, 0f, frameStep);
            else if (steerRelationship > 0f)
            {
                _powerSlideDriftFrames += frameStep;
                if (_powerSlideDriftFrames < 0f)
                    _powerSlideDriftFrames = 0f;
            }
            else
            {
                _powerSlideDriftFrames -= frameStep;
                if (_powerSlideDriftFrames > 0f)
                    _powerSlideDriftFrames = 0f;
            }

            if (Mathf.Abs(_powerSlideDriftFrames) > wobbleStartFrames)
            {
                _powerSlideWobbleIntensity = Mathf.InverseLerp(
                    wobbleStartFrames,
                    DriftSpinoutFrames,
                    Mathf.Abs(_powerSlideDriftFrames));
                UpdatePowerSlideTractionLossSfx(_powerSlideWobbleIntensity);
                _powerSlideVisualWobblePhase += Time.fixedDeltaTime * DriftVisualTractionWobbleFrequency * Mathf.PI * 2f;
                if (_powerSlideVisualWobblePhase > Mathf.PI * 2f)
                    _powerSlideVisualWobblePhase -= Mathf.PI * 2f;
                if (Mathf.Abs(_powerSlideWobbleAngle) < DriftWobbleStartAngle)
                {
                    _powerSlideWobbleTimer = DriftWobbleStartDuration;
                    _powerSlideWobbleVel = _powerSlideDirection * DriftWobbleStartDegreesPerSecond;
                }
            }
            else
            {
                _powerSlideWobbleTimer = 0f;
                _powerSlideWobbleIntensity = 0f;
                _powerSlideVisualWobblePhase = 0f;
                StopPowerSlideTractionLossSfx();
            }

            if (Mathf.Abs(_powerSlideWobbleAngle) > DriftWobbleMaximumAngle)
                _powerSlideWobbleTimer = 0f;

            if (_powerSlideWobbleTimer > 0f)
            {
                _powerSlideWobbleTimer = Mathf.Max(0f, _powerSlideWobbleTimer - Time.fixedDeltaTime);
                _powerSlideWobbleAngle += _powerSlideWobbleVel * Time.fixedDeltaTime;
            }
            else
            {
                _powerSlideWobbleVel = _powerSlideWobbleAngle > 0f
                    ? -DriftWobbleReturnDegreesPerSecond
                    : DriftWobbleReturnDegreesPerSecond;
                _powerSlideWobbleAngle = Mathf.MoveTowards(
                    _powerSlideWobbleAngle,
                    0f,
                    DriftWobbleReturnDegreesPerSecond * Time.fixedDeltaTime);
            }

            if (_powerSlideDriftFrames > DriftSpinoutFrames)
            {
                RevlineChallenges.Complete(this, RevlineChallenges.SpinCycle);
                BeginDamage(DamageState.Spinout);
                return true;
            }

            if (_powerSlideDriftFrames < -DriftSpinoutFrames)
            {
                StopPowerSlide();
                return true;
            }

            return false;
        }


        // Powerslide audio
        private void UpdatePowerSlideTractionLossSfx(float intensity)
        {
            if (_powerSlideTractionLossSource == null)
            {
                _powerSlideTractionLossSource = CreateRevlineSfxSource("Revline Powerslide Traction Loss", true);
                ConfigureNetworkWorldAudio(_powerSlideTractionLossSource);
            }

            var volumeRamp = 1f - Mathf.Pow(1f - intensity, 3f);
            _powerSlideTractionLossSource.volume = Mathf.Lerp(
                DriftTractionLossMinimumVolume,
                DriftTractionLossMaximumVolume,
                volumeRamp);

            _powerSlideTractionLossSource.loop = true;
            if (!_powerSlideTractionLossSource.isPlaying)
            {
                var clip = RevlineSfx.Get("driftlosetraction" + UnityEngine.Random.Range(1, 4));
                if (clip == null)
                    return;
                _powerSlideTractionLossSource.clip = clip;
                _powerSlideTractionLossSource.Play();
            }
        }

        private void StopPowerSlideTractionLossSfx()
        {
            if (_powerSlideTractionLossSource == null)
                return;
            _powerSlideTractionLossSource.Stop();
            _powerSlideTractionLossSource.clip = null;
            _powerSlideTractionLossSource.volume = DriftTractionLossMaximumVolume;
        }

        private void UpdatePowerSlide()
        {
            if (!CanPowerSlide())
                return;

            var airborneSlide = AllWheelsOffGround;
            var normal = airborneSlide
                ? Vector3.up
                : (LandingStabilityActive && _landingStabilityNormal.sqrMagnitude > 0.0001f
                    ? _landingStabilityNormal.normalized
                    : (_lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up));

            _powerSlideRamp = Mathf.MoveTowards(_powerSlideRamp, 1f, Time.fixedDeltaTime / DriftRampDuration);

            var steerRelationship = Mathf.Clamp(_weightedSteerAxis * _powerSlideDirection, -1f, 1f);
            if (UpdatePowerSlideCTRLimit(steerRelationship))
                return;

            var desiredRelativeAssistPoints = steerRelationship >= 0f
                ? steerRelationship * DriftStandardSteerLimit
                : steerRelationship * DriftSwitchWaySteerLimit;
            var desiredSpinAssistPoints = desiredRelativeAssistPoints * _powerSlideDirection;

            var currentAssistAbs = Mathf.Abs(_powerSlideSpinAssistPoints);
            var desiredAssistAbs = Mathf.Abs(desiredSpinAssistPoints);
            var sameAssistDirection =
                Mathf.Abs(_powerSlideSpinAssistPoints) < 0.001f ||
                Mathf.Abs(desiredSpinAssistPoints) < 0.001f ||
                Mathf.Sign(_powerSlideSpinAssistPoints) == Mathf.Sign(desiredSpinAssistPoints);
            var increasingAssist = sameAssistDirection && desiredAssistAbs > currentAssistAbs;
            var assistResponse = increasingAssist
                ? DriftSpinRateAccelPointsPerSecond
                : DriftSpinRateDecelPointsPerSecond;
            _powerSlideSpinAssistPoints = Mathf.MoveTowards(
                _powerSlideSpinAssistPoints,
                desiredSpinAssistPoints,
                assistResponse * Time.fixedDeltaTime);

            var driftBasePoints = EngineTypeTuning.CTRDriftTurnBase;
            var rampedBasePoints = Mathf.Lerp(driftBasePoints * DriftStartupScale, driftBasePoints, _powerSlideRamp);
            var signedBasePoints = rampedBasePoints * _powerSlideDirection;
            var combinedTurnPoints = signedBasePoints + _powerSlideSpinAssistPoints;
            var driftTurnRate = combinedTurnPoints * DriftDegreesPerSecondPerPoint;
            var velocityTurnRate = driftTurnRate * (airborneSlide ? 0.25f : 1f);
            if (_powerSlideBoostTimer > 0f)
                velocityTurnRate += _powerSlideDirection * DriftBoostAxisKickDegreesPerSecond * (airborneSlide ? 0.25f : 1f);

            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            if (planarVelocity.sqrMagnitude < 0.01f)
                return;

            var slideTurn = Quaternion.AngleAxis(velocityTurnRate * Time.fixedDeltaTime, normal);
            planarVelocity = slideTurn * planarVelocity;
            var driftForward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (!airborneSlide && driftForward.sqrMagnitude > 0.0001f)
            {
                driftForward.Normalize();
                if (Vector3.Dot(planarVelocity, driftForward) < 0f)
                    driftForward = -driftForward;
                var driftRight = Vector3.Cross(normal, driftForward).normalized;
                var driftForwardSpeed = Vector3.Dot(planarVelocity, driftForward);
                var driftLateralSpeed = Vector3.Dot(planarVelocity, driftRight);
                var lateralRetention = Mathf.Lerp(0.72f, 0.92f, Mathf.Abs(steerRelationship));
                driftLateralSpeed *= Mathf.Pow(lateralRetention, Time.fixedDeltaTime * 60f);
                planarVelocity = (driftForward * driftForwardSpeed) + (driftRight * driftLateralSpeed);
            }
            Rigidbody.velocity = planarVelocity + normalVelocity;

            var baseVisualYaw = driftBasePoints > 0.001f
                ? (rampedBasePoints / driftBasePoints) * DriftTurnAngleScale
                : 0f;
            var spinAssistInDriftDirection = _powerSlideSpinAssistPoints * _powerSlideDirection;
            var visualAssistYaw = spinAssistInDriftDirection >= 0f
                ? Mathf.InverseLerp(0f, DriftStandardSteerLimit, spinAssistInDriftDirection) * DriftSameDirectionAngle
                : Mathf.InverseLerp(0f, DriftSwitchWaySteerLimit, -spinAssistInDriftDirection) * DriftOppositeDirectionAngle;
            var visualYawMagnitude = Mathf.Clamp(baseVisualYaw + visualAssistYaw, 0f, DriftVisualYawMaximum);
            _powerSlideVisualYaw = (_powerSlideDirection * visualYawMagnitude) + _powerSlideWobbleAngle;

            var currentForward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (currentForward.sqrMagnitude < 0.0001f)
                return;

            var headingErrorDegrees = Vector3.SignedAngle(currentForward.normalized, planarVelocity.normalized, normal);
            var catchupBlend = Mathf.Min(1f, (Time.fixedDeltaTime / DriftFrameDuration) * DriftFacingCatchupFractionPerFrame);
            var headingStepDegrees = headingErrorDegrees * catchupBlend;
            var maximumHeadingStepDegrees = DriftFacingCatchupMaximumDegreesPerSecond * Time.fixedDeltaTime;
            headingStepDegrees = Mathf.Clamp(headingStepDegrees, -maximumHeadingStepDegrees, maximumHeadingStepDegrees);
            var headingAssist = headingStepDegrees * Mathf.Deg2Rad / Mathf.Max(Time.fixedDeltaTime, 0.0001f) * (airborneSlide ? 0.35f : 1f);
            var targetYawVelocity = Mathf.Clamp(
                (driftTurnRate * (airborneSlide ? 0.7f : 1f) * Mathf.Deg2Rad) + headingAssist,
                -PowerSlideMaxYawRate,
                PowerSlideMaxYawRate);
            var yawVelocity = Vector3.Dot(Rigidbody.angularVelocity, normal);
            var yawError = targetYawVelocity - yawVelocity;
            var resolvedYawVelocity = Mathf.Abs(yawError) >= PowerSlidePhysicalYawSnapThreshold
                ? targetYawVelocity
                : Mathf.MoveTowards(
                    yawVelocity,
                    targetYawVelocity,
                    PowerSlidePhysicalYawResponse * Time.fixedDeltaTime);

            var yawComponent = normal * resolvedYawVelocity;
            var tiltComponent = Rigidbody.angularVelocity - (normal * yawVelocity);
            Rigidbody.angularVelocity = tiltComponent + yawComponent;
        }

        // CarJack fallback drift amount used by shared wheel/audio effects
        private void UpdateDrift()
        {
            if (LandingStabilityActive && !_uTurning && !CanPowerSlide())
            {
                DriftingAmount = 0f;
                return;
            }

            var targetDrift = GetTargetDrift();
            if (targetDrift < DriftingAmount)
                DriftingAmount = Mathf.Lerp(DriftingAmount, targetDrift, DriftingLerp * Time.deltaTime);
            else
                DriftingAmount = targetDrift;
        }

        private float GetTargetDrift()
        {
            if (_uTurning || _normalBrakeActive)
                return 0f;
            if (CanPowerSlide())
                return PowerSlideDriftAmount;
            //if (!Grounded) return 0f;
            var sidewaysVelocity = Vector3.Dot(Rigidbody.velocity, transform.right);
            var backwards = Vector3.Dot(transform.forward, Rigidbody.velocity.normalized) < 0f;
            if (backwards) return 0f;
            var angle = Vector3.Angle(backwards ? -transform.forward : transform.forward, Rigidbody.velocity.normalized);
            if (Mathf.Abs(sidewaysVelocity) < MinimumSidewaysVelocityForDrift) return 0f;
            if (angle < DriftMinimumAngle) return 0f;
            return Mathf.Abs(ThrottleAxis);
        }

        private void CachePowerSlideSolidColliders()
        {
            var colliders = Chassis != null
                ? Chassis.GetComponentsInChildren<Collider>(true)
                : Array.Empty<Collider>();

            var solidCount = 0;
            for (var i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && !colliders[i].isTrigger)
                    solidCount++;
            }

            _powerSlideSolidColliders = new Collider[solidCount];

            var index = 0;
            for (var i = 0; i < colliders.Length; i++)
            {
                var collider = colliders[i];
                if (collider == null || collider.isTrigger)
                    continue;

                _powerSlideSolidColliders[index] = collider;
                index++;
            }

        }



    }

}
