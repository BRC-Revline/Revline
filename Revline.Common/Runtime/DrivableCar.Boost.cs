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

        private float GetNormalMaximumSpeed()
        {
            if (_isRevKart)
                return CTRMapNormalMaximumSpeed * EngineTypeTuning.SpeedMultiplier;
            var configuredMaximum = SpeedCurveMax > 1f ? SpeedCurveMax : PowerSlideBoostMaximumSpeed;
            var fallback = Mathf.Min(configuredMaximum, PowerSlideBoostMaximumSpeed / RedFireSpeedMultiplier);
            var estimate = _normalMaximumSpeedEstimate > 1f ? _normalMaximumSpeedEstimate : fallback;
            return Mathf.Max(1f, Mathf.Min(configuredMaximum, estimate));
        }

        private float ScaleBoostSpeedTarget(float targetSpeed)
        {
            var normalMaximum = GetNormalMaximumSpeed();
            return normalMaximum + (Mathf.Max(0f, targetSpeed - normalMaximum) * BoostSpeedScale);
        }

        private float GetFireSpeedTarget(FireTier tier)
        {
            var multiplier = 1f;
            if (tier == FireTier.Red)
                multiplier = RedFireSpeedMultiplier;
            else if (tier == FireTier.Orange)
                multiplier = OrangeFireSpeedMultiplier;
            else if (tier == FireTier.Sacred)
                multiplier = SacredFireSpeedMultiplier;
            else if (tier == FireTier.UltraSacred)
                multiplier = UltraSacredFireSpeedMultiplier;
            return ScaleBoostSpeedTarget(GetNormalMaximumSpeed() * multiplier);
        }

        private float GetFireAcceleration(FireTier tier)
        {
            if (tier == FireTier.Red)
                return RedFireAcceleration * BoostSpeedScale;
            if (tier == FireTier.Orange)
                return OrangeFireAcceleration * BoostSpeedScale;
            if (tier == FireTier.Sacred)
                return SacredFireAcceleration * BoostSpeedScale;
            if (tier == FireTier.UltraSacred)
                return UltraSacredFireAcceleration * BoostSpeedScale;
            return 0f;
        }

        private float GetActiveFireSpeedTarget()
        {
            var normalMaximum = GetNormalMaximumSpeed();
            var tierTarget = GetFireSpeedTarget(_fireTier);
            return normalMaximum + ((tierTarget - normalMaximum) * Mathf.Clamp01(_fireSpeedScale));
        }



        // Reserves and Fire
        private void AddReserves(float seconds, FireTier tier, float speedScale = 1f)
        {
            if (seconds > 0f)
                _reserveGainPulse++;
            var reserveGainMultiplier = EngineTypeTuning.ReserveGainMultiplier;
            if (CarController.OnlineRaceActive)
                reserveGainMultiplier += Mathf.Clamp(CarController.OnlineRaceBoostChargeCount, 0, 10) * 0.001f;
            _reserves = Mathf.Min(ReserveMaximum, _reserves + (Mathf.Max(0f, seconds) * reserveGainMultiplier * GlobalReserveGainMultiplier));
            if (_reserves >= ReserveMaximum)
                RevlineChallenges.Complete(this, RevlineChallenges.NitroFueled);
            speedScale = Mathf.Clamp01(speedScale);
            if (tier > _fireTier)
            {
                _fireTier = tier;
                _fireSpeedScale = speedScale;
            }
            else if (tier == _fireTier)
            {
                _fireSpeedScale = Mathf.Max(_fireSpeedScale, speedScale);
            }
        }

        private void SetFireVisualLevel(int level)
        {
            var resolved = (FireVisualLevel)Mathf.Clamp(level, 0, (int)FireVisualLevel.UltraSacred);
            if (resolved > _fireVisualLevel)
                _fireVisualLevel = resolved;
        }

        private void CheckBoostComboChallenges()
        {
            if (_totalBoostCount == 50)
                RevlineChallenges.Complete(this, RevlineChallenges.BoostPower);
            else if (_totalBoostCount == 100)
                RevlineChallenges.Complete(this, RevlineChallenges.ChainReaction);
            else if (_totalBoostCount == 250)
                RevlineChallenges.Complete(this, RevlineChallenges.FlowState);
        }

        private void EndPowerSlideBoostChain(bool playCrowdAww)
        {
            if (_totalBoostCount <= 0)
                return;

            if (playCrowdAww && _totalBoostCount >= 50 && (CarController.IsRaceFinished == null || !CarController.IsRaceFinished()))
                PlayCrowdAwwSfx();

            _totalBoostCount = 0;
        }

        private void UpdateNormalMaximumSpeedEstimate()
        {
            if (_isRevKart || !Driving || AllWheelsOffGround || Boosting || _normalBrakeActive || ThrottleAxis < 0.5f)
                return;

            var normal = GetDrivingSurfaceNormal();
            var planarSpeed = Vector3.ProjectOnPlane(Rigidbody.velocity, normal).magnitude;
            var configuredMaximum = SpeedCurveMax > 1f ? SpeedCurveMax : planarSpeed;
            if (planarSpeed > _normalMaximumSpeedEstimate)
                _normalMaximumSpeedEstimate = Mathf.Min(configuredMaximum, Mathf.MoveTowards(_normalMaximumSpeedEstimate, planarSpeed, 2f * Time.fixedDeltaTime));
                
        }

        private void UpdateReserveFire()
        {
            var wallContactActive = _wallContactActive;
            _wallContactActive = false;
            if (!ReserveFireActive)
                EndPowerSlideBoostChain(true);

            _activeBoostTime = Mathf.Max(0f, _activeBoostTime - Time.fixedDeltaTime);
            UpdateNormalMaximumSpeedEstimate();

            if (_normalBrakeActive && !_reverseDirectionHeld && !AllWheelsOffGround)
            {
                _reserves = 0f;
                _fireTier = FireTier.None;
                _fireVisualLevel = FireVisualLevel.None;
                _fireSpeedScale = 1f;
                return;
            }

            if (_reserves <= 0f || _fireTier == FireTier.None)
            {
                _wallContactDuration = 0f;
                _reserves = 0f;
                _fireTier = FireTier.None;
                _fireVisualLevel = FireVisualLevel.None;
                _fireSpeedScale = 1f;
                return;
            }
            if (!Driving || !InputEnabled || _forcedPause)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            var drainMultiplier = (_normalBrakeActive ? ReserveBrakeDrainMultiplier : 1f) * GetFastFallReserveDrainMultiplier();
            if (wallContactActive)
            {
                _wallContactDuration += Time.fixedDeltaTime;
                var wallDrainProgress = Mathf.Clamp01(_wallContactDuration / WallReserveDrainRampDuration);
                drainMultiplier = Mathf.Max(drainMultiplier, Mathf.Lerp(WallReserveDrainInitialMultiplier, WallReserveDrainMaximumMultiplier, wallDrainProgress));
            }
            else
            {
                _wallContactDuration = 0f;
            }

            if (!PauseReserveDrainOnBoostPads || _boostPanelOverlaps.Count == 0 || Time.fixedTime - _boostPanelContactTime > Time.fixedDeltaTime * 1.5f || AllWheelsOffGround)
                _reserves = Mathf.Max(0f, _reserves - (Time.fixedDeltaTime * drainMultiplier));

            if (_reserves <= 0f)
            {
                _fireTier = FireTier.None;
                _fireVisualLevel = FireVisualLevel.None;
                _fireSpeedScale = 1f;
                return;
            }

            if (_normalBrakeActive || _reverseDirectionHeld || _uTurning)
                return;

            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;
            forward.Normalize();
            if (planarSpeed > 0.1f && Vector3.Dot(planarVelocity, forward) <= 0f)
                return;

            var direction = planarSpeed > 0.1f ? planarVelocity / planarSpeed : forward;
            var targetSpeed = GetActiveFireSpeedTarget();
            if (planarSpeed >= targetSpeed)
                return;
            var acceleration = GetFireAcceleration(_fireTier);
            var resolvedSpeed = Mathf.MoveTowards(planarSpeed, targetSpeed, acceleration * Time.fixedDeltaTime);
            Rigidbody.velocity = (direction * resolvedSpeed) + normalVelocity;

        }

        private void UpdateDJMaskAkuAkuBoost()
        {
            if (!DJMaskAkuAkuActive)
                return;

            if (!Driving || !InputEnabled || Rigidbody == null || _forcedPause || BrakeHeld)
            {
                RestoreFireVisualAfterDJMask();
                return;
            }

            if (_fireVisualLevel < FireVisualLevel.Sacred)
                _fireVisualLevel = FireVisualLevel.Sacred;
        }

        private void RestoreFireVisualAfterDJMask()
        {
            if (DJMaskAkuAkuActive && !BrakeHeld)
                return;

            if (_reserves <= 0f || _fireTier == FireTier.None)
            {
                _fireVisualLevel = FireVisualLevel.None;
                return;
            }

            if (_fireTier == FireTier.UltraSacred)
                _fireVisualLevel = FireVisualLevel.UltraSacred;
            else if (_fireTier == FireTier.Sacred)
                _fireVisualLevel = FireVisualLevel.Sacred;
            else if (_fireTier == FireTier.Orange)
                _fireVisualLevel = FireVisualLevel.PowerSlideTwo;
            else
                _fireVisualLevel = FireVisualLevel.PowerSlideOne;
        }

    
        private void UpdateCTRSpeedEnvelope()
        {
            // game/Vehicle/VehPhysProc.c
            // VehPhysProc_Driving_PhysLinear
            // PedalFrictionForward 120 each 32 ms step

            if (!_isRevKart || !Driving || _normalBrakeActive || _reverseDirectionHeld || _hopTakeoffPending)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            if (planarSpeed < 0.01f)
                return;

            var targetSpeed = GetCurrentSpeedGateTarget();
            var ceiling = Mathf.Min(_ctrSpeedEnvelopeCeiling, planarSpeed);
            if (!AllWheelsOffGround)
                ceiling -= CTRSpeedEnvelopeDeceleration * Time.fixedDeltaTime;
            ceiling = Mathf.Max(targetSpeed, ceiling);
            _ctrSpeedEnvelopeCeiling = ceiling;
            if (planarSpeed <= ceiling)
                return;

            Rigidbody.velocity = (planarVelocity * (ceiling / planarSpeed)) + normalVelocity;
        }

        private float GetCurrentSpeedGateTarget()
        {
            var targetSpeed = CTRMapNormalMaximumSpeed;
            if (ReserveFireActive)
                targetSpeed = Mathf.Max(targetSpeed, GetActiveFireSpeedTarget());
            if (_testNitroBoostTimer > 0f)
                targetSpeed = Mathf.Max(targetSpeed, _testNitroBoostTargetSpeed);
            if (_powerSlideBoostTimer > 0f)
                targetSpeed = Mathf.Max(targetSpeed, GetActiveFireSpeedTarget());
            if (_hangtimeBoostTimer > 0f)
                targetSpeed = Mathf.Max(targetSpeed, _hangtimeBoostTargetSpeed);
            if (DJMaskAkuAkuActive && !BrakeHeld)
                targetSpeed = Mathf.Max(targetSpeed, GetFireSpeedTarget(FireTier.Sacred));
            if (CarController.OnlineRaceActive)
                targetSpeed *= 1f + (Mathf.Clamp(CarController.OnlineRaceBoostChargeCount, 0, 10) * 0.001f);
            return targetSpeed;
        }

        // Ramp momentum bonus for arcade jumps
        private bool ApplyRampMomentumBonus()
        {
            if (!HasFloorBeneathCenter())
                return false;

            var normal = _lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up;
            var slopeAngle = Vector3.Angle(normal, Vector3.up);
            if (slopeAngle < RampMinimumSlopeAngle)
                return false;

            var launchSpeed = Rigidbody.velocity.magnitude;
            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, Vector3.up);
            var planarSpeed = planarVelocity.magnitude;
            if (planarSpeed < 0.0001f)
            {
                if (slopeAngle > RampMaximumSlopeAngle)
                {
                    var maximumVerticalVelocity = launchSpeed * Mathf.Sin(RampMaximumSlopeAngle * Mathf.Deg2Rad);
                    var verticalVelocity = Vector3.Dot(Rigidbody.velocity, Vector3.up);
                    if (verticalVelocity > maximumVerticalVelocity)
                        Rigidbody.velocity -= Vector3.up * (verticalVelocity - maximumVerticalVelocity);
                }
                return false;
            }

            var uphill = Vector3.ProjectOnPlane(normal, Vector3.up);
            if (uphill.sqrMagnitude < 0.0001f)
                return false;
            uphill = -uphill.normalized;
            var uphillAlignment = Vector3.Dot(planarVelocity / planarSpeed, uphill);
            if (uphillAlignment < 0.25f)
                return false;

            var rampPlanarSpeed = slopeAngle > RampMaximumSlopeAngle
                ? Mathf.Max(planarSpeed, launchSpeed * Mathf.Cos(RampMaximumSlopeAngle * Mathf.Deg2Rad))
                : planarSpeed;
            if (rampPlanarSpeed < HangtimeMinimumLaunchSpeed)
            {
                if (slopeAngle > RampMaximumSlopeAngle)
                {
                    var maximumVerticalVelocity = launchSpeed * Mathf.Sin(RampMaximumSlopeAngle * Mathf.Deg2Rad);
                    var verticalVelocity = Vector3.Dot(Rigidbody.velocity, Vector3.up);
                    if (verticalVelocity > maximumVerticalVelocity)
                        Rigidbody.velocity -= Vector3.up * (verticalVelocity - maximumVerticalVelocity);
                }
                return false;
            }

            var slopeFactor = Mathf.InverseLerp(RampMinimumSlopeAngle, RampMaximumSlopeAngle, Mathf.Min(slopeAngle, RampMaximumSlopeAngle));
            var speedFactor = Mathf.InverseLerp(HangtimeMinimumLaunchSpeed, Mathf.Max(HangtimeMinimumLaunchSpeed + 1f, GetNormalMaximumSpeed()), rampPlanarSpeed);
            var launchVelocityFactor = Mathf.InverseLerp(0.25f, 3f, Vector3.Dot(Rigidbody.velocity, Vector3.up));
            var bonus = (RampMomentumMaximum * slopeFactor * Mathf.Clamp01(uphillAlignment) * Mathf.Lerp(0.45f, 1f, speedFactor) * Mathf.Lerp(0.65f, 1f, launchVelocityFactor)) - RampHopVelocityCompensation;
            Rigidbody.velocity += Vector3.up * bonus;
            if (slopeAngle > RampMaximumSlopeAngle)
            {
                var maximumVerticalVelocity = (launchSpeed * Mathf.Sin(RampMaximumSlopeAngle * Mathf.Deg2Rad)) + Mathf.Max(0f, bonus);
                var verticalVelocity = Vector3.Dot(Rigidbody.velocity, Vector3.up);
                if (verticalVelocity > maximumVerticalVelocity)
                    Rigidbody.velocity -= Vector3.up * (verticalVelocity - maximumVerticalVelocity);
            }
            if (_hopTakeoffPending)
                _hopTakeoffTargetSpeed = Vector3.Dot(Rigidbody.velocity, _hopTakeoffDirection);
            return true;
        }


        // Hangtime tracking
        private void BeginAirborneTracking()
        {
            _hangtimeCancelledByCrash = false;
            var hopInitiated = _hangtimeHopArmTimer > 0f;
            _hangtimeHopArmTimer = 0f;
            _hangtimeLaunchSurfaceNormal = _lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up;
            _hangtimeLandingSupportCacheTime = -1f;
            _airborneTracking = Driving && InputEnabled && hopInitiated;
            _airTime = _airborneTracking ? Time.fixedDeltaTime : 0f;
            _eligibleForHangtimeBoost = _airborneTracking;
            if (_eligibleForHangtimeBoost)
                ApplyRampMomentumBonus();
        }

        private void UpdateAirborneTracking()
        {
            if (!_airborneTracking)
                return;
            _airTime += Time.fixedDeltaTime;
        }

        private bool HasHangtimeSupportBelowWheel(CarWheel wheel, Vector3 supportNormal)
        {
            if (wheel == null || supportNormal.sqrMagnitude < 0.0001f)
                return false;

            supportNormal.Normalize();
            var castDirection = -supportNormal;
            var probeRadius = Mathf.Clamp(wheel.MeshRadius * 0.18f, 0.04f, 0.12f);
            var origin = wheel.transform.position + (supportNormal * (wheel.StartLength + probeRadius));
            var distance = wheel.MaxDistance + wheel.StartLength + probeRadius + 0.12f;
            RaycastHit hit;
            if (!Physics.SphereCast(origin, probeRadius, castDirection, out hit, distance, GroundMask, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform))
                return false;

            return Vector3.Dot(hit.normal.normalized, supportNormal) >= 0.3f;
        }

        private bool HasValidHangtimeLandingSupport(int groundedWheelCount)
        {
            if (groundedWheelCount < 1 || Wheels == null)
                return false;

            if (_hangtimeLandingSupportCacheTime == Time.fixedTime)
                return _hangtimeLandingSupportCached;

            var launchNormal = _hangtimeLaunchSurfaceNormal.sqrMagnitude > 0.0001f ? _hangtimeLaunchSurfaceNormal.normalized : Vector3.up;
            var useLaunchSurfaceProbe = Vector3.Dot(launchNormal, Vector3.up) < 0.94f;
            _hangtimeLandingSupportCached = ProbeHangtimeLandingSupport(true, launchNormal, useLaunchSurfaceProbe)
                || ProbeHangtimeLandingSupport(false, launchNormal, useLaunchSurfaceProbe);
            _hangtimeLandingSupportCacheTime = Time.fixedTime;
            return _hangtimeLandingSupportCached;
        }

        private bool ProbeHangtimeLandingSupport(bool groundedWheels, Vector3 launchNormal, bool useLaunchSurfaceProbe)
        {
            foreach (var wheel in Wheels)
            {
                if (wheel == null || wheel.Grounded != groundedWheels)
                    continue;

                if (HasHangtimeSupportBelowWheel(wheel, Vector3.up))
                    return true;
                if (groundedWheels && HasHangtimeSupportBelowWheel(wheel, wheel.GroundNormal))
                    return true;
                if (useLaunchSurfaceProbe && HasHangtimeSupportBelowWheel(wheel, launchNormal))
                    return true;
            }

            return false;

        }

        private void CompleteAirborneTracking(int groundedWheelCount)
        {
            if (_airborneTracking && _eligibleForHangtimeBoost && HasValidHangtimeLandingSupport(groundedWheelCount))
                TriggerHangtimeBoost(_airTime);
            _airborneTracking = false;
            _eligibleForHangtimeBoost = false;
            _airTime = 0f;
        }

        // UI_JumpMeter_Update gives hangtime @ 640/960/1440 ms
        private void TriggerHangtimeBoost(float airTime)
        {
            if (airTime < HangtimeMinimumAirTime)
                return;

            var fireTier = FireTier.Red;
            var reserveGain = 0.96f;
            var speedGain = 1.5f;
            var minimumSpeedMultiplier = 0.95f;
            var duration = 0.42f;
            var acceleration = 16f;
            var playVoice = false;

            if (airTime >= HangtimeLargeAirTime)
            {
                fireTier = FireTier.Sacred;
                speedGain = 4f;
                minimumSpeedMultiplier = 1.08f;
                duration = 0.74f;
                acceleration = 30f;
                playVoice = true;
            }
            else if (airTime >= HangtimeMediumAirTime)
            {
                fireTier = FireTier.Orange;
                speedGain = 2.75f;
                minimumSpeedMultiplier = 1.02f;
                duration = 0.58f;
                acceleration = 22f;
                playVoice = true;
            }

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;
            forward.Normalize();
            AddReserves(reserveGain, fireTier, HangtimeSpeedScale);
            SetFireVisualLevel(fireTier == FireTier.Red ? 1 : fireTier == FireTier.Orange ? 2 : 3);

            var forwardSpeed = Mathf.Max(0f, Vector3.Dot(planarVelocity, forward));
            var lateralVelocity = planarVelocity - (forward * Vector3.Dot(planarVelocity, forward));
            speedGain *= HangtimeSpeedScale * BoostSpeedScale;
            acceleration *= HangtimeSpeedScale * BoostSpeedScale;
            var targetSpeed = GetActiveFireSpeedTarget();
            var resolvedMinimumMultiplier = minimumSpeedMultiplier > 1f ? 1f + ((minimumSpeedMultiplier - 1f) * HangtimeSpeedScale * BoostSpeedScale) : minimumSpeedMultiplier;
            var minimumSpeed = GetNormalMaximumSpeed() * resolvedMinimumMultiplier;
            if (!TryApplyPowerSlideSpeedBoost(speedGain, minimumSpeed, targetSpeed))
            {
                var boostedForwardSpeed = Mathf.Min(Mathf.Max(forwardSpeed + speedGain, minimumSpeed), targetSpeed);
                forwardSpeed = Mathf.Max(forwardSpeed, boostedForwardSpeed);
                Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * 0.75f) + normalVelocity;
            }
            Rigidbody.WakeUp();
            _hangtimeBoostTimer = Mathf.Max(_hangtimeBoostTimer, duration);
            _hangtimeBoostAcceleration = Mathf.Max(_hangtimeBoostAcceleration, acceleration);
            _hangtimeBoostTargetSpeed = Mathf.Max(_hangtimeBoostTargetSpeed, targetSpeed);
            _activeBoostTime = Mathf.Max(_activeBoostTime, duration);
            _landingBoostSquashTimer = LandingBoostSquashDuration;
            _totalBoostCount++;
            CheckBoostComboChallenges();
            if (CarController.Instance != null && CarController.Instance.CurrentCar == this && PlayerData.Instance != null)
                PlayerData.Instance.RecordBoost();
            _boostPulse++;
            if (airTime >= HangtimeLargeAirTime)
                TriggerControllerRumblePulse(0.42f, 0.68f, 0.12f);
            else if (airTime >= HangtimeMediumAirTime)
                TriggerControllerRumblePulse(0.34f, 0.56f, 0.10f);
            else
                TriggerControllerRumblePulse(0.26f, 0.44f, 0.08f);

            PlayDriverSfx(AudioClipID.boostStart);
            if (playVoice)
                PlayBoostVoice();

        }

        private void UpdateHangtimeBoost()
        {
            if (_hangtimeBoostTimer <= 0f || !Driving)
            {
                _hangtimeBoostTimer = 0f;
                _hangtimeBoostAcceleration = 0f;
                _hangtimeBoostTargetSpeed = 0f;
                return;
            }

            _hangtimeBoostTimer = Mathf.Max(0f, _hangtimeBoostTimer - Time.fixedDeltaTime);
            if (_normalBrakeActive || _uTurning)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;
            forward.Normalize();
            if (planarSpeed > 0.1f && Vector3.Dot(planarVelocity, forward) <= 0f)
                return;

            if (planarSpeed >= _hangtimeBoostTargetSpeed)
                return;
            var direction = planarSpeed > 0.1f ? planarVelocity / planarSpeed : forward;
            var resolvedSpeed = Mathf.MoveTowards(planarSpeed, _hangtimeBoostTargetSpeed, _hangtimeBoostAcceleration * Time.fixedDeltaTime);
            Rigidbody.velocity = (direction * resolvedSpeed) + normalVelocity;

        }

        private void ResetBoostStuff()
        {
            _reserves = 0f;
            _activeBoostTime = 0f;
            _fireTier = FireTier.None;
            _fireVisualLevel = FireVisualLevel.None;
            _fireSpeedScale = 1f;
            _testNitroBoostTimer = 0f;
            _testNitroBoostTargetSpeed = 0f;
            _testNitroBoostAcceleration = DebugBoostAcceleration;
            _powerSlideBoostTimer = 0f;
            _powerSlideRamp = 0f;
            _powerSlideSpinAssistPoints = 0f;
            _powerSlideVisualYaw = 0f;
            _powerSlideReleaseAssistTimer = 0f;
            _powerSlideReleaseAssistYawRate = 0f;
            _hangtimeBoostTimer = 0f;
            _hangtimeBoostAcceleration = 0f;
            _hangtimeBoostTargetSpeed = 0f;
            _airborneTracking = false;
            _eligibleForHangtimeBoost = false;
            _airTime = 0f;
            _hangtimeHopArmTimer = 0f;
            _hangtimeLaunchSurfaceNormal = Vector3.up;
            _hangtimeLandingSupportCacheTime = -1f;
            _wasAllWheelsOffGround = false;
            _wasRoadFrameSupported = false;
            _jumpAnimationActive = false;
            _jumpAnimationWasAirborne = false;
            ResetFastFall();
            AllWheelsOffGround = false;
            _boostVoiceCooldown = 0f;
            if (DriverSeat != null)
                DriverSeat.ResetJumpAnimation();
        }

        // Starting line Boost
        public void SetTimeTrialRevState(float charge, bool revving, bool overcharged = false)
        {
            _timeTrialRevCharge = Mathf.Clamp01(charge);
            _timeTrialRevving = revving;
            _timeTrialRevOvercharged = overcharged;
            _accelerateHeld = revving;
        }

        public void ApplyTimeTrialStartBoost(bool strongBoost)
        {
            if (Rigidbody == null || Damaged)
                return;

            if (strongBoost)
                TriggerStartingLineBoost(FireTier.Sacred, FireVisualLevel.Sacred, 1.6f, 1.2f, 6f, SacredFireAcceleration);
            else
                TriggerStartingLineBoost(FireTier.Red, FireVisualLevel.PowerSlideOne, 0.8f, 0.72f, 3f, RedFireAcceleration);

            if (strongBoost)
                TriggerControllerRumblePulse(0.58f, 0.86f, 0.16f);
            else
                TriggerControllerRumblePulse(0.38f, 0.62f, 0.12f);

        }

        private void TriggerStartingLineBoost(FireTier fireTier, FireVisualLevel fireVisualLevel, float reserveGain, float duration, float initialSpeedGain, float acceleration)
        {
            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var lateralVelocity = planarVelocity - (forward * forwardSpeed);

            AddReserves(reserveGain, fireTier);
            SetFireVisualLevel((int)fireVisualLevel);

            var targetSpeed = GetFireSpeedTarget(fireTier);
            forwardSpeed = Mathf.Max(forwardSpeed, targetSpeed);

            Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * 0.25f) + normalVelocity;
            Rigidbody.WakeUp();

            if (_testNitroBoostTimer <= 0f)
            {
                _testNitroBoostTargetSpeed = targetSpeed;
                _testNitroBoostAcceleration = acceleration;
            }
            else
            {
                _testNitroBoostTargetSpeed = Mathf.Max(_testNitroBoostTargetSpeed, targetSpeed);
                _testNitroBoostAcceleration = Mathf.Max(_testNitroBoostAcceleration, acceleration);
            }

            _testNitroBoostTimer = Mathf.Max(_testNitroBoostTimer, duration);
            _activeBoostTime = Mathf.Max(_activeBoostTime, duration);
            _boostPulse++;
            PlayBoostPadSfx();
            PlayDriverSfx(AudioClipID.boostStart);
            PlayBoostVoice();

        }

        private void ApplyDeathRespawnLandingBoost()
        {
            if (Rigidbody == null || Damaged)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            AddReserves(0.8f, FireTier.Orange);
            SetFireVisualLevel((int)FireVisualLevel.PowerSlideTwo);
            var maximumSpeed = ScaleBoostSpeedTarget(GetNormalMaximumSpeed() * BoostPadSpeedMultiplier);
            var boostedForwardSpeed = Mathf.Min(GetNormalMaximumSpeed() + (3f * BoostSpeedScale), maximumSpeed);
            Rigidbody.velocity = (forward * boostedForwardSpeed) + normalVelocity;
            Rigidbody.WakeUp();
            _testNitroBoostTargetSpeed = maximumSpeed;
            _testNitroBoostAcceleration = OrangeFireAcceleration;
            _testNitroBoostTimer = Mathf.Max(_testNitroBoostTimer, 0.72f);
            _activeBoostTime = Mathf.Max(_activeBoostTime, 0.72f);
            _boostPulse++;
            PlayNetworkedKartSfx(NetworkKartSfxCue.FlameBurst2, "flameburst2");
            PlayDriverSfx(AudioClipID.boostStart);
            RevlineChallenges.Complete(this, RevlineChallenges.DownButNotOut);
        }

        // Item and boost panel effects
        public void TriggerDebugItemBoost()
        {
            if (Rigidbody == null || !Driving)
                return;

            TriggerTestNitroBoost();
        }

        public void TriggerDebugItemSuperBoost()
        {
            if (Rigidbody == null || !Driving)
                return;

            TriggerTestNitroBoost(false, 0.5f);
        }

        public void TriggerDebugItemUSFBoost()
        {
            if (Rigidbody == null || !Driving)
                return;

            TriggerTurboPadBoost();
        }

        public void AddBoostPadReserves()
        {
            if (_reserves <= 0f || _fireTier == FireTier.None)
                return;
            AddReserves(BoostPadReserveGain * BoostPanelReserveGainMultiplier, _fireTier, 0f);
        }

        private void TriggerTestNitroBoost(bool countTowardsTotal = false, float reserveMultiplier = 1f, float reserveGain = BoostPadReserveGain)
        {
            TriggerPanelBoost(BoostPadSpeedMultiplier, reserveGain, DebugBoostDuration, DebugBoostInitialSpeedGain, DebugBoostAcceleration, FireTier.Sacred, FireVisualLevel.Sacred, countTowardsTotal, reserveMultiplier);
        }

        private void TriggerTurboPadBoost(bool countTowardsTotal = false, float reserveMultiplier = 1f, float reserveGain = TurboPadReserveGain, float speedMultiplier = TurboPadSpeedMultiplier)
        {
            TriggerPanelBoost(speedMultiplier, reserveGain, TurboPadBoostDuration, TurboPadInitialSpeedGain, TurboPadAcceleration, FireTier.UltraSacred, FireVisualLevel.UltraSacred, countTowardsTotal, reserveMultiplier);
        }

        private void TriggerPanelBoost(float speedMultiplier, float reserveGain, float duration, float initialSpeedGain, float acceleration, FireTier fireTier, FireVisualLevel fireVisualLevel, bool countTowardsTotal = false, float reserveMultiplier = 1f)
        {
            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var lateralVelocity = planarVelocity - (forward * forwardSpeed);
            AddReserves(reserveGain * reserveMultiplier, fireTier);
            SetFireVisualLevel((int)fireVisualLevel);
            var maximumSpeed = ScaleBoostSpeedTarget(GetNormalMaximumSpeed() * speedMultiplier);
            if (!Damaged)
            {
                var minimumLaunchSpeed = GetNormalMaximumSpeed();
                if (!TryApplyPowerSlideSpeedBoost(initialSpeedGain * BoostSpeedScale, minimumLaunchSpeed, maximumSpeed))
                {
                    var boostedForwardSpeed = Mathf.Min(Mathf.Max(Mathf.Max(0f, forwardSpeed) + (initialSpeedGain * BoostSpeedScale), minimumLaunchSpeed), maximumSpeed);
                    forwardSpeed = Mathf.Max(forwardSpeed, boostedForwardSpeed);
                    Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * 0.25f) + normalVelocity;
                }
                Rigidbody.WakeUp();
            }
            if (_testNitroBoostTimer <= 0f)
            {
                _testNitroBoostTargetSpeed = maximumSpeed;
                _testNitroBoostAcceleration = acceleration;
            }
            else
            {
                _testNitroBoostTargetSpeed = Mathf.Max(_testNitroBoostTargetSpeed, maximumSpeed);
                _testNitroBoostAcceleration = Mathf.Max(_testNitroBoostAcceleration, acceleration);
            }
            _testNitroBoostTimer = Mathf.Max(_testNitroBoostTimer, duration);
            _activeBoostTime = Mathf.Max(_activeBoostTime, duration);
            if (countTowardsTotal)
            {
                _totalBoostCount++;
                CheckBoostComboChallenges();
                if (CarController.Instance != null && CarController.Instance.CurrentCar == this && PlayerData.Instance != null)
                    PlayerData.Instance.RecordBoost();
            }
            _boostPulse++;
            PlayBoostPadSfx();
            PlayDriverSfx(AudioClipID.boostStart);
            PlayBoostVoice();

        }

        private float GetBoostPanelTargetSpeed(float speedMultiplier)
        {
            return ScaleBoostSpeedTarget(GetNormalMaximumSpeed() * speedMultiplier);
        }

        private void SustainBoostPanelSpeed(int panelType, float speedMultiplier)
        {
            if (BrakeHeld || Rigidbody == null)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var targetSpeed = GetBoostPanelTargetSpeed(speedMultiplier);
            if (!TryApplyPowerSlideSpeedBoost(0f, targetSpeed, targetSpeed) && forwardSpeed < targetSpeed)
            {
                var lateralVelocity = planarVelocity - (forward * forwardSpeed);
                Rigidbody.velocity = (forward * targetSpeed) + lateralVelocity + normalVelocity;
            }

            var tier = panelType == 2 ? FireTier.UltraSacred : FireTier.Sacred;
            var visualLevel = panelType == 2 ? FireVisualLevel.UltraSacred : FireVisualLevel.Sacred;
            if (tier >= _fireTier)
            {
                _fireTier = tier;
                _fireSpeedScale = 1f;
            }
            SetFireVisualLevel((int)visualLevel);
            _reserves = Mathf.Max(_reserves, BoostPanelReserveSustainFloor);
        }

        private void UpdateTestNitroBoost()
        {
            if (_testNitroBoostTimer <= 0f || !Driving)
            {
                _testNitroBoostTimer = 0f;
                _testNitroBoostTargetSpeed = 0f;
                _testNitroBoostAcceleration = DebugBoostAcceleration;
                return;
            }

            _testNitroBoostTimer = Mathf.Max(0f, _testNitroBoostTimer - Time.fixedDeltaTime);
            if (Damaged)
                return;

            var maximumSpeed = Mathf.Max(_testNitroBoostTargetSpeed, GetActiveFireSpeedTarget());
            if (TryAcceleratePowerSlideSpeed(maximumSpeed, _testNitroBoostAcceleration * BoostSpeedScale))
                return;
            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            var forwardSpeed = Vector3.Dot(planarVelocity, forward);
            var lateralVelocity = planarVelocity - (forward * forwardSpeed);
            if (forwardSpeed < maximumSpeed)
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, maximumSpeed, _testNitroBoostAcceleration * BoostSpeedScale * Time.fixedDeltaTime);
            Rigidbody.velocity = (forward * forwardSpeed) + (lateralVelocity * Mathf.Pow(0.4f, Time.fixedDeltaTime * 60f)) + normalVelocity;
        }

        private void ClearReserveFire()
        {
            _reserves = 0f;
            _fireTier = FireTier.None;
            _fireVisualLevel = FireVisualLevel.None;
            _fireSpeedScale = 1f;
            _wallContactDuration = 0f;
        }


    }

}
