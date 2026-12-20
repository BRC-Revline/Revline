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
        private const float GroundAlignRate = 18f; // tilt to road speed
        private const float SingleWheelAlignAuthority = 0.35f; // softer tilt on one wheel
        private const float MaximumAlignAngularSpeed = 30f; // max tilt speed rad/s

        private void StabilizeLanding()
        {
            var normal = _lastGroundNormal.sqrMagnitude > 0.0001f ? _lastGroundNormal.normalized : Vector3.up;
            _landingStabilityNormal = normal;
            var yawAngularVelocity = Vector3.Project(Rigidbody.angularVelocity, normal);
            var tiltAngularVelocity = Rigidbody.angularVelocity - yawAngularVelocity;
            var preserveYaw = _powerSlideActive || _uTurning || _groundBrakeTurning || (Driving && Mathf.Abs(SteerAxis) >= 0.05f);
            if (_powerSlideActive && Mathf.Abs(_powerSlideDirection) > 0.01f)
            {
                var intendedYawRate = _powerSlideDirection *
                    (EngineTypeTuning.CTRDriftTurnBase * Mathf.Lerp(DriftStartupScale, 1f, _powerSlideRamp) * DriftDegreesPerSecondPerPoint) *
                    Mathf.Deg2Rad;
                yawAngularVelocity = normal * intendedYawRate;
            }
            var landingImpact = Mathf.Max(0f, -Vector3.Dot(Rigidbody.velocity, normal));
            var landingSeverity = Mathf.Clamp01((landingImpact - 2f) / 12f);
            Rigidbody.angularVelocity = (tiltAngularVelocity * Mathf.Lerp(1f, LandingTiltRetention, landingSeverity)) + (yawAngularVelocity * (preserveYaw ? 1f : Mathf.Lerp(1f, LandingYawRetention, landingSeverity)));

            var currentForward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (currentForward.sqrMagnitude > 0.0001f)
                currentForward.Normalize();

            var normalVelocity = Vector3.Project(Rigidbody.velocity, normal);
            if (Vector3.Dot(normalVelocity, normal) > 0f)
                normalVelocity *= LandingNormalVelocityRetention;
            var planarVelocity = Rigidbody.velocity - normalVelocity;

            if (preserveYaw || planarVelocity.sqrMagnitude < 0.01f || currentForward.sqrMagnitude < 0.0001f)
            {
                Rigidbody.velocity = planarVelocity + normalVelocity;
                return;
            }

            var targetDirection = Vector3.Dot(planarVelocity, currentForward) < 0f ? -currentForward : currentForward;
            var directionError = Vector3.Angle(planarVelocity, targetDirection);
            var alignment = LandingVelocityAlignment * landingSeverity * Mathf.Clamp01(directionError / 45f);
            var alignedDirection = Vector3.Slerp(planarVelocity.normalized, targetDirection, alignment).normalized;
            Rigidbody.velocity = (alignedDirection * planarVelocity.magnitude) + normalVelocity;
        }

        private void UpdateOrientation(int groundedWheelCount)
        {
            if (Rigidbody == null || Still)
                return;

            Vector3 target;
            Vector3 yawAxis;
            float rate;
            if (_roadFrameHasSupport && !HopTakeoffActive) // same support as takeoff/landing, no leveling on brief wheel gaps
            {
                target = _roadFrameNormal;
                yawAxis = _roadFrameNormal;
                rate = GroundAlignRate * (groundedWheelCount >= 2 ? 1f : SingleWheelAlignAuthority) * GetSurfaceFollowScale();
            }
            else
            {
                target = GetAirUprightTarget(out rate);
                yawAxis = Vector3.up;
            }

            var up = transform.up;
            var grounded = _roadFrameHasSupport && !HopTakeoffActive;
            // catch up on the lag from before this step's bend
            if (grounded)
                target = Quaternion.Inverse(_roadFrameBend) * target;
            // tilt only, keep yaw
            var axis = Vector3.Cross(up, target);
            var tilt = Vector3.zero;
            if (axis.sqrMagnitude > 0.00000001f)
            {
                var angle = Vector3.Angle(up, target) * Mathf.Deg2Rad;
                tilt = axis.normalized * Mathf.Min(angle * rate, MaximumAlignAngularSpeed);
            }
            // turn with the road frame's bend so the body doesn't trail the curve
            var bendSpeed = 0f;
            if (grounded)
            {
                _roadFrameBend.ToAngleAxis(out var bendAngle, out var bendAxis);
                if (bendAngle > 180f)
                    bendAngle -= 360f;
                if (Mathf.Abs(bendAngle) > 0.001f && Time.fixedDeltaTime > 0f)
                {
                    bendSpeed = Mathf.Abs(bendAngle) * Mathf.Deg2Rad / Time.fixedDeltaTime;
                    tilt += bendAxis * (bendAngle * Mathf.Deg2Rad / Time.fixedDeltaTime);
                }
            }
            tilt = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(tilt, yawAxis), MaximumAlignAngularSpeed);
            // OLD: Unity's default angular speed cap (7 rad/s), the body trailed fast verts by 30-40 deg and its nose dug into them
            // NEW: Unity's cap plus the curve's own turn, the body keeps up with the bend, leveling and corrections stay as before
            Rigidbody.maxAngularVelocity = Mathf.Min(Physics.defaultMaxAngularSpeed + bendSpeed, MaximumAlignAngularSpeed);
            Rigidbody.angularVelocity = Vector3.Project(Rigidbody.angularVelocity, yawAxis) + tilt;
        }

        private void UpdateStill()
        {
            _still = false;
            if (IsStill())
            {
                if (_stillTimer >= StillTime)
                {
                    Rigidbody.velocity = Vector3.zero;
                    Rigidbody.angularVelocity = Vector3.zero;
                    if (!_groundPlatformMoving)
                        Rigidbody.Sleep();
                    _still = true;
                }
                else
                    _stillTimer += Time.deltaTime;
            }
            else
            {
                Rigidbody.WakeUp();
                _stillTimer = 0f;
            }
        }

        private bool IsStill()
        {
            if (HopTakeoffActive) return false;
            if (!_resting) return false;
            if (!_grounded) return false;
            if (_steep) return false;
            if (ThrottleAxis != 0f) return false;
            if (_isRevKart)
            {
                if (Boosting || Rigidbody.velocity.magnitude >= RevKartLowSpeedStopThreshold) return false;
            }
            else
            {
                var vel = Rigidbody.velocity.magnitude + Rigidbody.angularVelocity.magnitude;
                if (vel > MaximumSpeedForStill) return false;
            }
            var angle = Vector3.Angle(Vector3.up, transform.up);
            if (angle >= MaximumAngleForStill) return false;
            return true;
        }


    }
}
