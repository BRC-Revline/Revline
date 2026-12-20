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
        private const float CTRInputWeight = 0.784f; //1.2 near NF but too high
        private float _weightedSteerAxis; // temp

        private void UpdateWeightedSteerAxis()
        {
            var weight = Mathf.Max(0f, CTRInputWeight);
            if (weight <= 0f || !Driving || !InputEnabled || _respawning)
            {
                _weightedSteerAxis = SteerAxis;
                return;
            }

            var target = Mathf.Clamp(SteerAxis, -1f, 1f);
            var response = Mathf.Abs(target) > Mathf.Abs(_weightedSteerAxis) && target * _weightedSteerAxis >= 0f ? 10f : 7f;
            var blend = 1f - Mathf.Exp(-response * Time.fixedDeltaTime / Mathf.Max(0.01f, weight));
            _weightedSteerAxis += (target - _weightedSteerAxis) * blend;
            if (Mathf.Abs(_weightedSteerAxis) < 0.0001f && Mathf.Abs(target) < 0.0001f)
                _weightedSteerAxis = 0f;
        }

        private float GetResolvedDriveSteerAxis()
        {
            if (ShouldInvertReverseSteering())
                return -_weightedSteerAxis * ReverseSteeringMultiplier;
            return _weightedSteerAxis;
        }

        private bool ShouldInvertReverseSteering()
        {
            return Driving && _reverseDirectionHeld && !_normalBrakeActive && !_uTurning && ThrottleAxis < -0.01f;
        }

        // advances the steer hold timer
        private float GetArcadeSteeringBuildup(float steer)
        {
            var absSteer = Mathf.Abs(steer);
            if (absSteer < ArcadeSteeringDirectionDeadzone)
            {
                _arcadeSteeringHoldTime = 0f;
                _arcadeSteeringHoldDirection = 0f;
                return steer;
            }

            var direction = Mathf.Sign(steer);
            if (_arcadeSteeringHoldDirection == 0f || direction != _arcadeSteeringHoldDirection)
            {
                _arcadeSteeringHoldDirection = direction;
                _arcadeSteeringHoldTime = 0f;
            }
            else
            {
                _arcadeSteeringHoldTime += Time.fixedDeltaTime * Mathf.Max(0.01f, EngineTypeTuning.SteeringResponseMultiplier);
            }

            var normalizedTime = Mathf.Clamp01(_arcadeSteeringHoldTime / ArcadeSteeringBuildupTime);
            var easedTime = Mathf.Pow(normalizedTime, ArcadeSteeringBuildupExponent);
            var authority = Mathf.Lerp(ArcadeSteeringInitialAuthority, 1f, easedTime);
            return steer * authority;
        }

        private void UpdateArcadeSteering()
        {
            if (!_powerSlideActive && _powerSlideExitTractionTimer > 0f)
                _powerSlideExitTractionTimer = Mathf.Max(0f, _powerSlideExitTractionTimer - Time.fixedDeltaTime);

            var squashSteeringActive = _damageState == DamageState.Squash && _damageControlTimer <= 0f;
            if (!Driving || (_damageState != DamageState.None && !squashSteeringActive) || _uTurning || _groundBrakeTurning || _powerSlideActive || Still)
            {
                _arcadeSteeringHoldTime = 0f;
                _arcadeSteeringHoldDirection = 0f;
                return;
            }

            var targetNormal = _roadFrameHasSupport && _roadFrameNormal.sqrMagnitude > 0.0001f ? _roadFrameNormal.normalized : Vector3.up;
            if (AllWheelsOffGround && !_airBrakeActive)
            {
                _arcadeSteeringNormal = Vector3.up;
            }
            else if (_roadFrameHasSupport)
            {
                _arcadeSteeringNormal = targetNormal;
            }
            else
            {
                var normalBlend = 1f - Mathf.Exp(-ArcadeSteeringNormalResponse * Time.fixedDeltaTime);
                _arcadeSteeringNormal = Vector3.Slerp(_arcadeSteeringNormal, targetNormal, normalBlend);
                if (_arcadeSteeringNormal.sqrMagnitude < 0.0001f)
                    _arcadeSteeringNormal = Vector3.up;
                _arcadeSteeringNormal.Normalize();
            }

            var normal = _arcadeSteeringNormal;
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            var planarSpeed = planarVelocity.magnitude;
            var reverseSteering = ShouldInvertReverseSteering();
            var maximumSteerInput = reverseSteering ? ReverseSteeringMultiplier : 1f;
            var steer = Mathf.Clamp(GetResolvedDriveSteerAxis(), -maximumSteerInput, maximumSteerInput);
            var airBraking = _airBrakeActive;
            if (!airBraking)
                steer = GetArcadeSteeringBuildup(steer);
            else
            {
                _arcadeSteeringHoldTime = 0f;
                _arcadeSteeringHoldDirection = 0f;
            }
            var speedAuthority = Mathf.Clamp01(planarSpeed / ArcadeSteeringMinimumSpeed) * _surfaceGrip;

            var releaseAssistYawRate = 0f;
            if (!airBraking && _powerSlideReleaseAssistTimer > 0f)
            {
                var releaseAssistFactor = Mathf.Clamp01(_powerSlideReleaseAssistTimer / DriftReleaseAssistDur);
                releaseAssistYawRate = _powerSlideReleaseAssistYawRate * releaseAssistFactor;
                _powerSlideReleaseAssistTimer = Mathf.Max(0f, _powerSlideReleaseAssistTimer - Time.fixedDeltaTime);
            }

            var yawVelocity = Vector3.Dot(Rigidbody.angularVelocity, normal);
            var tiltAngularVelocity = Rigidbody.angularVelocity - (normal * yawVelocity);
            var icePhysics = IcePhysicsActive && !airBraking;
            var targetYawRate = airBraking ? UTurnYawRate : ArcadeSteerYawRate * EngineTypeTuning.TurnMultiplier;
            if (icePhysics)
                targetYawRate *= CTRIceTurnAngleMultiplier;
            var targetYawVelocity = (steer * targetYawRate * (airBraking ? 1f : speedAuthority)) + (releaseAssistYawRate * Mathf.Deg2Rad);
            var yawAcceleration = airBraking
                ? UTurnMaxYawAcceleration * EngineTypeTuning.UTurnResponseMultiplier
                : ArcadeSteerMaxAcceleration * EngineTypeTuning.SteeringResponseMultiplier * (icePhysics ? CTRIceSteeringResponseMultiplier : 1f);
            var resolvedYawVelocity = Mathf.MoveTowards(yawVelocity, targetYawVelocity, yawAcceleration * Time.fixedDeltaTime);
            Rigidbody.angularVelocity = tiltAngularVelocity + (normal * resolvedYawVelocity);

            if (airBraking || planarSpeed < ArcadeSteeringMinimumSpeed)
                return;

            if (!icePhysics && (Mathf.Abs(steer) >= 0.01f || Mathf.Abs(releaseAssistYawRate) >= 0.01f))
            {
                var velocityTurnRate = ((steer * ArcadeVelocityTurnRate * EngineTypeTuning.TurnMultiplier) + releaseAssistYawRate) * _surfaceGrip;
                planarVelocity = Quaternion.AngleAxis(velocityTurnRate * Time.fixedDeltaTime, normal) * planarVelocity;
            }

            var surfaceForward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (surfaceForward.sqrMagnitude > 0.0001f)
            {
                surfaceForward.Normalize();
                if (Vector3.Dot(planarVelocity, surfaceForward) < 0f)
                    surfaceForward = -surfaceForward;
                var surfaceRight = Vector3.Cross(normal, surfaceForward).normalized;
                var forwardSpeed = Vector3.Dot(planarVelocity, surfaceForward);
                var lateralSpeed = Vector3.Dot(planarVelocity, surfaceRight);
                var normalLateralResponse = Mathf.Max(1f, ArcadeSteeringNormalResponse * Mathf.Clamp(SlipMultiplier, 0.25f, 1.5f));
                var lateralResponse = normalLateralResponse;
                if (_powerSlideExitTractionTimer > 0f)
                {
                    var exitProgress = 1f - Mathf.Clamp01(_powerSlideExitTractionTimer / PowerSlideExitTractionBlendDuration);
                    var easedExitProgress = exitProgress * exitProgress * (3f - (2f * exitProgress));
                    var initialLateralResponse = Mathf.Min(normalLateralResponse, PowerSlideExitInitialLateralResponse);
                    lateralResponse = Mathf.Lerp(initialLateralResponse, normalLateralResponse, easedExitProgress);
                }
                if (icePhysics)
                    lateralResponse *= CTRIceFrictionMultiplier;
                lateralResponse *= _surfaceGrip; // slide off steep slow walls
                lateralSpeed *= Mathf.Exp(-lateralResponse * Time.fixedDeltaTime);
                var resolvedPlanarVelocity = (surfaceForward * forwardSpeed) + (surfaceRight * lateralSpeed);
                var speedBefore = planarVelocity.magnitude;
                if (resolvedPlanarVelocity.sqrMagnitude > 0.0001f && speedBefore > resolvedPlanarVelocity.magnitude)
                {
                    var compensation = (speedBefore - resolvedPlanarVelocity.magnitude) * RoadFramePlaneBlendStrength;
                    resolvedPlanarVelocity += surfaceForward * compensation;
                }
                planarVelocity = resolvedPlanarVelocity;
            }

            var steeringLoss = Mathf.Abs(steer) * EngineTypeTuning.SteeringSpeedLossMultiplier * 0.55f * (icePhysics ? CTRIceFrictionMultiplier : 1f) * Time.fixedDeltaTime;
            if (steeringLoss > 0f)
                planarVelocity = Vector3.MoveTowards(planarVelocity, Vector3.zero, steeringLoss);
            Rigidbody.velocity = planarVelocity + normalVelocity;
        }

        private void ApplyRevKartBrakeDeceleration()
        {
            if (!_isRevKart || !Driving || !_roadFrameHasSupport || _uTurning || _groundBrakeTurning)
                return;
            if (Still)
                return;

            var normal = GetDrivingSurfaceNormal();
            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var planarVelocity = Rigidbody.velocity - normalVelocity;
            if (!_normalBrakeActive || _reverseDirectionHeld)
                return;

            var brakeDeceleration = (IcePhysicsActive ? RevKartBrakePlanarDeceleration * 0.1f : GetBrakeDeceleration(planarVelocity.magnitude)) * _surfaceGrip * (1f - GetSurfaceSteepness(normal)); // needs more than half
            planarVelocity = Vector3.MoveTowards(planarVelocity, Vector3.zero, brakeDeceleration * Time.fixedDeltaTime);
            Rigidbody.velocity = planarVelocity + normalVelocity;
        }

        private float GetBrakeDeceleration(float planarSpeed)
        {
            var speedRatio = Mathf.Max(1f, planarSpeed / GetNormalMaximumSpeed());
            return EngineTypeTuning.GroundBrakeDeceleration * (1f + ((speedRatio - 1f) * 10f));
        }

        private void UpdateCounterSteer()
        {
            CounterSteering = 0f;
            if (IcePhysicsActive)
                return;
            if (Rigidbody == null)
                return;
            if (ShouldInvertReverseSteering())
                return;
            if (_powerSlideActive || (LandingStabilityActive && !_uTurning))
                return;
            if (Rigidbody.velocity.magnitude < 5f) return;
            var backwards = Vector3.Dot(transform.forward, Rigidbody.velocity.normalized) < 0f;
            var steeringNormal = _roadFrameHasSupport && _roadFrameNormal.sqrMagnitude > 0.0001f ? _roadFrameNormal.normalized : transform.up;
            var angle = Vector3.SignedAngle(backwards ? -transform.forward : transform.forward, Rigidbody.velocity.normalized, steeringNormal);
            var multiplier = CounterSteerMultiplier * (-Mathf.Abs(SteerAxis) + 1f);
            CounterSteering = angle * multiplier * (backwards ? -1f : 1f);
        }
    }
}
