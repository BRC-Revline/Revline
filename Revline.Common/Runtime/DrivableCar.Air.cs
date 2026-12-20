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
        private const float HopSlopeTakeoffMinimumAngle = 8f;
        private bool _slopeTakeoffFromHop;
        private const float CTRAirLevelRate = 4f;
        private const float SlopeTakeoffSettledAngle = 1f;
        private const float SlopeTakeoffVisualLevelAngle = 15f;
        private float _hopSlopeTakeoffBlend = 1f;
        private const float CTRRampJumpStrength = 1f;
        private const float CTRRampJumpMaximumBonus = 2.5f;
        private const float CTRJumpVerticalSpeedCapRatio = 3.0635f;
        private const float NitroFueledPitchAlignThresholdUpDot = 0.9902681f;
        private const float LandingAssistStartTime = 0.3f;
        private const float LandingAssistFullTime = 0.1f;
        private const float LandingAssistProbeMargin = 0.6f;
        private const float LandingAssistMinimumSpeed = 1f;
        private const float LandingAssistSlewMultiplier = 4f;
        private void UpdateAirAero()
        {
            if (_airBrakeActive)
                return;

            var fwVelocity = Vector3.Dot(Rigidbody.velocity, transform.forward);
            var velocityMinusForward = Rigidbody.velocity - Vector3.Project(Rigidbody.velocity, transform.forward);

            velocityMinusForward = Vector3.Lerp(velocityMinusForward, Vector3.zero, AirAerodynamics * Time.deltaTime);

            Rigidbody.velocity = velocityMinusForward + (fwVelocity * transform.forward);

        }

        // force kart upright
        private Vector3 GetAirUprightTarget(out float rate)
        {
            _nitroFueledRotationWeight = 0f;
            var target = GetNitroFueledPitchTarget(); // air upright target and turn speed + updates the air tilt state
            rate = CTRAirLevelRate * Mathf.Lerp(1f, Mathf.Max(1f, NitroFueledRotationSpeed), _nitroFueledRotationWeight);
            if (_slopeTakeoffFromHop)
            {
                var remainingAngle = Vector3.Angle(transform.up, target);
                _hopSlopeTakeoffBlend = 1f - Mathf.Clamp01(remainingAngle / SlopeTakeoffVisualLevelAngle);
                if (remainingAngle <= SlopeTakeoffSettledAngle)
                    _slopeTakeoffFromHop = false;
            }
            var landingWeight = GetLandingAssistNormal(out var landingNormal);
            if (landingWeight > 0f)
            {
                target = Vector3.Slerp(target, landingNormal, landingWeight);
                rate = Mathf.Lerp(rate, rate * LandingAssistSlewMultiplier, landingWeight);
            }
            return target;
        }

        private float GetLandingAssistNormal(out Vector3 landingNormal)
        {
            landingNormal = Vector3.up;
            if (_respawning || _damageState != DamageState.None)
                return 0f;
            if (!AllWheelsOffGround)
            {
                if (Wheels == null)
                    return 0f;
                var airborneWheels = 0;
                for (var i = 0; i < Wheels.Length; i++)
                {
                    if (Wheels[i] != null && !Wheels[i].Grounded)
                        airborneWheels++;
                }
                if (airborneWheels < Mathf.Min(3, Wheels.Length))
                    return 0f;
            }
            var velocity = Rigidbody.velocity;
            var speed = velocity.magnitude;
            if (speed < LandingAssistMinimumSpeed)
                return 0f;
            var direction = velocity / speed;
            var hitCount = Physics.RaycastNonAlloc(Rigidbody.worldCenterOfMass, direction, _nitroFueledPitchProbeHits, (speed * LandingAssistStartTime) + LandingAssistProbeMargin, GroundMask, QueryTriggerInteraction.Ignore);
            var nearestDistance = float.MaxValue;
            var nearestNormal = Vector3.up;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _nitroFueledPitchProbeHits[i];
                if (hit.distance >= nearestDistance || hit.collider == null || hit.collider.transform.IsChildOf(transform))
                    continue;
                nearestDistance = hit.distance;
                nearestNormal = hit.normal;
            }
            if (nearestDistance == float.MaxValue || Vector3.Dot(nearestNormal, direction) >= 0f)
                return 0f;
            if (!IsLandableAirSurface(nearestNormal))
                return 0f;
            var contactTime = Mathf.Max(0f, nearestDistance - LandingAssistProbeMargin) / speed;
            var weight = Mathf.InverseLerp(LandingAssistStartTime, LandingAssistFullTime, contactTime);
            landingNormal = nearestNormal;
            return weight * weight * (3f - (2f * weight));
        }

        // prevent kart from tilting into walls
        private bool IsLandableAirSurface(Vector3 normal)
        {
            return IsStrictRoadSurfaceNormal(normal) || IsContinuousSurfaceNormal(normal, transform.up);
        }

        // sets the rotation weight and pitch visual release, so the kart tilts to match the slope it's about to land on, like NF
        private Vector3 GetNitroFueledPitchTarget()
        {
            if (_respawning || _damageState != DamageState.None)
                return Vector3.up;
            if (!AllWheelsOffGround)
                return GetDrivingSurfaceNormal();

            var velocity = Rigidbody.velocity;
            if (velocity.y > -NitroFueledPitchMinimumFallSpeed)
                return Vector3.up;

            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                return Vector3.up;
            forward.Normalize();

            var travel = velocity.normalized;
            float nearestDistance;
            Vector3 nearestNormal;
            var found = ProbeNitroFueledSurface(Rigidbody.worldCenterOfMass, travel, out nearestDistance, out nearestNormal)
                && IsLandableAirSurface(nearestNormal)
                && Vector3.Dot(nearestNormal, travel) < 0f;
            float kartDownDistance;
            Vector3 kartDownNormal;
            var origin = Rigidbody.worldCenterOfMass + (new Vector3(velocity.x, 0f, velocity.z) * NitroFueledPitchProbeLeadTime);
            if (ProbeNitroFueledSurface(origin, -transform.up, out kartDownDistance, out kartDownNormal)
                && (!found || kartDownDistance < nearestDistance)
                && IsLandableAirSurface(kartDownNormal))
            {
                nearestDistance = kartDownDistance;
                nearestNormal = kartDownNormal;
                found = true;
            }
            if (!found)
                return Vector3.up;

            if (nearestNormal.y > NitroFueledPitchAlignThresholdUpDot)
                return Vector3.up;

            var weight = Mathf.InverseLerp(NitroFueledPitchProbeDistance, NitroFueledPitchFullDistance, nearestDistance);
            if (weight <= 0f)
                return Vector3.up;
            weight = 1f - ((1f - weight) * (1f - weight));

            var right = Vector3.Cross(Vector3.up, forward);
            var maximumRollAngle = Mathf.Clamp(NitroFueledRollMaximumAngle, 0f, 89f);
            var roll = Mathf.Asin(Mathf.Clamp(Vector3.Dot(nearestNormal, right), -1f, 1f)) * Mathf.Rad2Deg;
            if (Mathf.Abs(roll) > maximumRollAngle)
                return Vector3.up;
            var maximumAngle = Mathf.Clamp(NitroFueledPitchMaximumAngle, 0f, 89f);
            var pitch = Mathf.Atan2(Vector3.Dot(nearestNormal, forward), nearestNormal.y) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -maximumAngle, maximumAngle);
            if (_jumpAnimationActive)
                _nitroFueledPitchVisualRelease = weight * Mathf.Clamp01(Mathf.Abs(pitch) / NitroFueledPitchVisualReleaseAngle);
            var pitchRadians = pitch * weight * Mathf.Deg2Rad;
            var rollRadians = roll * weight * Mathf.Deg2Rad;
            var pitchedUp = (Vector3.up * Mathf.Cos(pitchRadians)) + (forward * Mathf.Sin(pitchRadians));
            var target = ((pitchedUp * Mathf.Cos(rollRadians)) + (right * Mathf.Sin(rollRadians))).normalized;
            _nitroFueledRotationWeight = weight * Mathf.Clamp01(Vector3.Angle(target, Vector3.up) / NitroFueledPitchVisualReleaseAngle);
            return target;
        }

        private bool ProbeNitroFueledSurface(Vector3 origin, Vector3 direction, out float nearestDistance, out Vector3 nearestNormal)
        {
            var hitCount = Physics.RaycastNonAlloc(origin, direction, _nitroFueledPitchProbeHits, NitroFueledPitchProbeDistance, GroundMask, QueryTriggerInteraction.Ignore);
            nearestDistance = float.MaxValue;
            nearestNormal = Vector3.up;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _nitroFueledPitchProbeHits[i];
                if (hit.distance >= nearestDistance || hit.collider == null || hit.collider.transform.IsChildOf(transform))
                    continue;
                nearestDistance = hit.distance;
                nearestNormal = hit.normal;
            }
            return nearestDistance != float.MaxValue;
        }

        private void UpdateGravity()
        {
            _appliedGravityAcceleration = Vector3.zero;
            if (Still || (_damageState == DamageState.Tumble && _tumbleGravityGraceTimer > 0f))
                return;

            var airborne = AllWheelsOffGround || HopTakeoffActive;
            if (CustomGravity)
            {
                _appliedGravityAcceleration = airborne ? CustomGravityInAir : CustomGravityOnGround;
                Rigidbody.AddForce(_appliedGravityAcceleration, ForceMode.Acceleration);
                return;
            }

            if (airborne)
            {
                var falling = Rigidbody.velocity.y < 0f;
                var acceleration = falling ? AirFallGravityAcceleration : AirRiseGravityAcceleration;
                if (_isRevKart)
                    acceleration *= RevKartAirGravityMultiplier;
                if (_damageState == DamageState.Tumble)
                    acceleration *= TumbleGravityMultiplier;
                if (_fastFallActive)
                    acceleration *= GetFastFallSpeedMultiplier();

                _appliedGravityAcceleration = Vector3.down * acceleration;
                Rigidbody.AddForce(_appliedGravityAcceleration, ForceMode.Acceleration);
                return;
            }

            var roadNormal = _roadFrameNormal.sqrMagnitude > 0.0001f ? _roadFrameNormal.normalized : Vector3.up;
            var groundGravity = -roadNormal * (GroundGravityAcceleration * _surfaceGrip); // less magnet on steep slow walls, surface grip may be too strong rn
            var slopeGravity = Vector3.ProjectOnPlane(Physics.gravity, roadNormal);
            // CTR slope gravity, same up and down
            var slopeAcceleration = AirRiseGravityAcceleration * (_isRevKart ? RevKartAirGravityMultiplier : 1f);
            var slopePull = Vector3.ProjectOnPlane(Vector3.down, roadNormal) * slopeAcceleration;
            var surfaceForward = Vector3.ProjectOnPlane(transform.forward, roadNormal);
            if (surfaceForward.sqrMagnitude > 0.0001f)
            {
                surfaceForward.Normalize();
                var steepness = GetSurfaceSteepness(roadNormal);
                var forwardPull = Vector3.Dot(slopePull, surfaceForward);
                var forwardSpeed = Vector3.Dot(Rigidbody.velocity, surfaceForward);
                var throttle = Mathf.Abs(ThrottleAxis) > 0.01f ? Mathf.Sign(ThrottleAxis) : 0f;
                if (throttle * forwardSpeed < 0f)
                    slopePull *= steepness; // throttle against motion, no slope pull
                else
                {
                    // OLD: full sideways pull, a slope crossed at an angle dragged the kart downhill and turned it
                    // NEW: sideways pull only on walls, same steepness rule as uphill, ramps pull along the kart like CTR
                    var lateralPull = (slopePull - (surfaceForward * forwardPull)) * steepness;
                    if (forwardPull * throttle < 0f)
                        forwardPull *= steepness; // throttle holds speed uphill, walls still pull
                    if (steepness <= 0f && !IcePhysicsActive && (AuthoritativeBrakeActive || (_isRevKart && _groundBrakeTurning && !_uTurning)))
                        forwardPull = 0f;
                    var deltaTime = Mathf.Max(0.0001f, Time.fixedDeltaTime);
                    var maximumForwardSpeed = GetNormalMaximumSpeed() + CTRSlopeForwardSpeedBonus; // downhill up to top speed + bonus
                    if (forwardPull > 0f)
                        forwardPull = Mathf.Min(forwardPull, Mathf.Max(0f, (maximumForwardSpeed - forwardSpeed) / deltaTime));
                    else if (throttle >= 0f)
                        forwardPull = Mathf.Lerp(Mathf.Max(forwardPull, Mathf.Min(0f, (-CTRSlopeRollbackSpeedLimit - forwardSpeed) / deltaTime)), forwardPull, steepness); // tail first rollback cap
                    slopePull = lateralPull + (surfaceForward * forwardPull);
                }
            }
            groundGravity += slopePull - (Rigidbody.useGravity ? slopeGravity : Vector3.zero);
            _appliedGravityAcceleration = groundGravity;
            Rigidbody.AddForce(groundGravity, ForceMode.Acceleration);
        }

        private void UpdateHop(int groundedWheelCount, bool hasHopSupport)
        {
            _hopRoadReleaseTimer = Mathf.Max(0f, _hopRoadReleaseTimer - Time.fixedDeltaTime);
            _hangtimeHopArmTimer = Mathf.Max(0f, _hangtimeHopArmTimer - Time.fixedDeltaTime);
            var hopEligible = hasHopSupport || _hopCoyoteTimeTimer > 0f;
            if (!_hopRequested)
            {
                if (_hopInputBufferTimer <= 0f)
                    return;
                if (!hopEligible)
                {
                    _hopInputBufferTimer = Mathf.Max(0f, _hopInputBufferTimer - Time.fixedDeltaTime);
                    return;
                }
            }

            _hopRequested = false;
            _hopInputBufferTimer = 0f;
            if (!hopEligible)
                return;


            _hopCoyoteTimeTimer = 0f;
            BeginFastFallJumpTracking();

            var velocity = Rigidbody.velocity;
            var hopDirection = Vector3.up;
            if (CustomGravity && CustomGravityInAir.sqrMagnitude > 0.0001f)
                hopDirection = -CustomGravityInAir.normalized;
            var upwardSpeed = Vector3.Dot(velocity, hopDirection);
            var climbSpeed = Mathf.Max(0f, upwardSpeed);
            var targetUpwardSpeed = climbSpeed + HopVelocity;
            if (climbSpeed > 0f && CTRRampJumpStrength > 0f)
            {
                var ctrUpwardSpeed = climbSpeed + Mathf.Sqrt((climbSpeed * climbSpeed) + (HopVelocity * HopVelocity));
                ctrUpwardSpeed = Mathf.Min(ctrUpwardSpeed, HopVelocity * CTRJumpVerticalSpeedCapRatio);
                var ctrBonus = Mathf.Clamp((ctrUpwardSpeed - targetUpwardSpeed) * CTRRampJumpStrength, 0f, CTRRampJumpMaximumBonus);
                targetUpwardSpeed += ctrBonus;
            }
            velocity += hopDirection * (targetUpwardSpeed - upwardSpeed);
            Rigidbody.velocity = velocity;
            _hopTakeoffPending = true;
            _hopTakeoffDirection = hopDirection;
            _hopTakeoffTargetSpeed = targetUpwardSpeed;

            var takeoffUp = transform.up;
            if (_damageState == DamageState.None && !_respawning
                && Vector3.Dot(takeoffUp, Vector3.up) > 0.5f
                && Vector3.Angle(takeoffUp, Vector3.up) >= HopSlopeTakeoffMinimumAngle)
            {
                _slopeTakeoffFromHop = true;
                _hopSlopeTakeoffBlend = 0f;
            }

            if (_jumpAnimationActive)
            {
                if (DriverSeat != null)
                    DriverSeat.BeginLandingAnimation();
                _jumpAnimationActive = false;
                _jumpAnimationWasAirborne = false;
            }

            PlayNetworkedKartSfx(NetworkKartSfxCue.Jump, "jump");
            if (DriverSeat != null)
                DriverSeat.BeginJumpAnimation();
            _jumpAnimationActive = true;
            _jumpAnimationWasAirborne = groundedWheelCount <= 0;

            Rigidbody.WakeUp();
            _still = false;
            _stillTimer = 0f;
            _roadFrameSupportGraceTimer = 0f;
            _roadFrameHasSupport = false;
            _hopRoadReleaseTimer = HopRoadReleaseDuration;
            _hangtimeHopArmTimer = HangtimeHopArmDuration;
            _powerSlideArmed = _powerSlideStarter != 0;
            _powerSlideActive = false;
            _powerSlideWasAirborne = false;
            _powerSlideOpportunityActive = _powerSlideArmed;
            _powerSlideLandingTimer = 0f;
            _powerSlideBoostCharge = 0f;
            _powerSlideBoostCount = 0;
            _powerSlidePerfectBoostCount = 0;
            _powerSlideBoostAttempts = 0;
            _powerSlideBoostWindowExpired = false;
            _powerSlideDirection = 0f;

        }

        private void ApplyHopTakeoffVelocity()
        {
            if (!_hopTakeoffPending)
                return;
            _hopTakeoffPending = false;
            var velocity = Rigidbody.velocity;
            var upwardSpeed = Vector3.Dot(velocity, _hopTakeoffDirection);
            if (upwardSpeed < _hopTakeoffTargetSpeed)
            {
                velocity += _hopTakeoffDirection * (_hopTakeoffTargetSpeed - upwardSpeed);
                Rigidbody.velocity = velocity;
            }
        }

        public void SetCustomGravity(Vector3 groundGravity, Vector3 airGravity)
        {
            Rigidbody.useGravity = false;
            CustomGravity = true;
            CustomGravityInAir = airGravity;
            CustomGravityOnGround = groundGravity;
        }

        public void RestoreGravity()
        {
            Rigidbody.useGravity = true;
            CustomGravity = false;
            CustomGravityInAir = Vector3.zero;
            CustomGravityOnGround = Vector3.zero;
        }

    }
}
