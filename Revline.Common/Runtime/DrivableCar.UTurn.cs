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
        private void UpdateUTurnHeldInputBuffer()
        {
            if (_reverseDirectionHeld)
                _uTurnReverseInputGrace = UTurnHeldInputGraceDuration;
            else
                _uTurnReverseInputGrace = Mathf.Max(0f, _uTurnReverseInputGrace - Time.fixedDeltaTime);

            if (Mathf.Abs(SteerAxis) >= UTurnSteerThreshold)
            {
                _uTurnBufferedSteerAxis = SteerAxis;
                _uTurnSteerInputGrace = UTurnHeldInputGraceDuration;
            }
            else
            {
                _uTurnSteerInputGrace = Mathf.Max(0f, _uTurnSteerInputGrace - Time.fixedDeltaTime);
                if (_uTurnSteerInputGrace <= 0f)
                    _uTurnBufferedSteerAxis = 0f;
            }
        }

        private float GetUTurnSteerAxis()
        {
            return Mathf.Abs(SteerAxis) >= UTurnSteerThreshold ? SteerAxis : _uTurnBufferedSteerAxis;
        }

        private bool CanStartUTurn()
        {
            var steer = GetUTurnSteerAxis();
            if (!Driving || !BrakeHeld || _uTurnReverseInputGrace <= 0f || Mathf.Abs(steer) < UTurnSteerThreshold)
                return false;

            var normal = AllWheelsOffGround ? Vector3.up : _lastGroundNormal;
            if (normal.sqrMagnitude < 0.0001f)
                normal = Vector3.up;
            normal.Normalize();

            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, normal);
            if (planarVelocity.magnitude < UTurnMinimumSpeed)
                return false;

            if (AllWheelsOffGround)
                return true;

            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            return forward.sqrMagnitude > 0.0001f && Vector3.Dot(forward.normalized, planarVelocity.normalized) >= UTurnMinimumVelocityAlignment;
        }

        private void UpdateUTurnInputState()
        {
            var steer = GetUTurnSteerAxis();
            var chordHeld = Driving && BrakeHeld && _uTurnReverseInputGrace > 0f && Mathf.Abs(steer) >= UTurnSteerThreshold;
            if (!chordHeld)
            {
                _uTurnSuppressedUntilChordRelease = false;
                _uTurnEngaged = false;
                _uTurning = false;
                return;
            }

            if (_uTurnSuppressedUntilChordRelease)
            {
                var canOverrideHopSuppressionInAir = AllWheelsOffGround && !_powerSlideActive;
                if (!canOverrideHopSuppressionInAir && (_hopRequested || _powerSlideArmed || _powerSlideActive || _powerSlideStarter != 0))
                {
                    _uTurnEngaged = false;
                    _uTurning = false;
                    return;
                }
                _uTurnSuppressedUntilChordRelease = false;
            }

            if (!_uTurnEngaged)
                _uTurnEngaged = CanStartUTurn();

            _uTurning = _uTurnEngaged;
        }

        private void UpdateAirBrakeState()
        {
            if (!AllWheelsOffGround)
            {
                _airBrakeActive = false;
                _airBrakeLockedPlanarVelocity = Vector3.zero;
                return;
            }

            if (_airBrakeActive)
            {
                if (BrakeHeld && !_reverseDirectionHeld)
                    return;

                if (!BrakeHeld)
                    RedirectAirMomentumToFacing();
                _airBrakeActive = false;
                _airBrakeLockedPlanarVelocity = Vector3.zero;
                return;
            }

            if (BrakeHeld && !_reverseDirectionHeld && Mathf.Abs(SteerAxis) >= UTurnSteerThreshold)
            {
                if (_powerSlideActive)
                    StopPowerSlide();
                _airBrakeActive = true;
                _airBrakeLockedPlanarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, Vector3.up);
            }
        }

        private void UpdateGroundBrakeTurnState()
        {
            _groundBrakeTurning = Driving && !AllWheelsOffGround && BrakeHeld && Mathf.Abs(SteerAxis) >= UTurnSteerThreshold;
        }

        private void EnforceAirBrakeTrajectory()
        {
            if (!_airBrakeActive || _airBrakeLockedPlanarVelocity.sqrMagnitude < 0.0001f)
                return;

            var verticalVelocity = Vector3.Project(Rigidbody.velocity, Vector3.up);
            Rigidbody.velocity = _airBrakeLockedPlanarVelocity + verticalVelocity;
        }

        private void RedirectAirMomentumToFacing()
        {
            var verticalVelocity = Vector3.Project(Rigidbody.velocity, Vector3.up);
            var planarVelocity = Rigidbody.velocity - verticalVelocity;
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (planarVelocity.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f)
                return;

            Rigidbody.velocity = (forward.normalized * planarVelocity.magnitude) + verticalVelocity;
        }

        private void UpdateUTurn()
        {
            if (!_uTurning && !_groundBrakeTurning)
                return;

            var airborne = AllWheelsOffGround;
            if (airborne && !_uTurning)
                return;
            var normal = airborne ? Vector3.up : _lastGroundNormal;
            if (normal.sqrMagnitude < 0.0001f)
                normal = Vector3.up;
            normal.Normalize();

            // game/Vehicle/VehPhysGeneral.c
            // VehPhysGeneral_PhysAngular uses const_TurnInputDelay for class steering response
            var steer = Mathf.Clamp(_weightedSteerAxis, -1f, 1f);
            var yawVelocity = Vector3.Dot(Rigidbody.angularVelocity, normal);
            var targetYawVelocity = steer * (airborne ? UTurnYawRate : GroundBrakeTurnYawRate);
            var tiltAngularVelocity = Rigidbody.angularVelocity - (normal * yawVelocity);
            var yawAcceleration = UTurnMaxYawAcceleration * EngineTypeTuning.UTurnResponseMultiplier;
            if (!airborne && _groundBrakeTurning && !_uTurning && IcePhysicsActive)
                yawAcceleration *= CTRIceSteeringResponseMultiplier;
            var resolvedYawVelocity = Mathf.MoveTowards(
                yawVelocity,
                targetYawVelocity,
                yawAcceleration * Time.fixedDeltaTime);
            Rigidbody.angularVelocity = tiltAngularVelocity + (normal * resolvedYawVelocity);

            if (airborne)
            {
                RedirectAirMomentumToFacing();
                return;
            }

            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            var groundPlanarVelocity = Rigidbody.velocity - normalVelocity;
            if (groundPlanarVelocity.sqrMagnitude < 0.01f)
                return;

            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            var groundPlanarSpeed = groundPlanarVelocity.magnitude;
            var planarDeceleration = _isRevKart && _groundBrakeTurning && !_uTurning && !IcePhysicsActive ? GetBrakeDeceleration(groundPlanarSpeed) : GroundUTurnPlanarDeceleration;
            var resolvedSpeed = Mathf.Max(0f, groundPlanarSpeed - (planarDeceleration * Time.fixedDeltaTime));
            groundPlanarVelocity = Vector3.Lerp(groundPlanarVelocity, forward.normalized * resolvedSpeed, _surfaceGrip); // no redirect on steep slow walls
            Rigidbody.velocity = groundPlanarVelocity + normalVelocity;

        }

    }
}
