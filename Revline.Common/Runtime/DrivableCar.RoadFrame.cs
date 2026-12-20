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
        // Ground contact
        private const float RoadFrameMultiWheelResponse = 18f;
        private const float RoadFrameSingleWheelResponse = 6f;
        internal const float StepHeight = 0.25f; // max ledge/step height the kart rolls over
        private const float GroundContactMaximumSpeed = 4f; // max speed into/off the ground per step
        private const float RideHeightResponse = 30f; // higher = faster rise to ride height, lower = cleaner crests
        private const float SurfaceBendBaseAngle = 30f; // min bend the kart follows between faces
        private const float SurfaceBendMaximumAngle = 80f; // max bend per step for pipes/verts
        private const float MinimumSurfaceRadius = 1.5f; // tightest curve the kart follows, lower = tighter
        private const float SurfaceFollowDistance = 1f; // road frame catches up within this distance at speed
        private const float WallRideMinimumSpeed = 12f; // speed needed for full grip on vertical walls
        private const float WallSlipStartUpDot = 0.1736482f;
        private float _surfaceGrip = 1f;
        internal float SurfaceGrip => _surfaceGrip;
        private const float CrestFollowMaximumAngle = 8f; // crests follow the road up to 8 deg per step, launch with the rest
        private const float CrestFollowLevelAngle = 5f;
        private Vector3 _groundContactNormal = Vector3.up;
        private Vector3 _previousGroundContactNormal = Vector3.up;
        private bool _groundContactValid;
        private bool _hasPreviousGroundContactNormal;
        private Vector3 _groundContactPoint = Vector3.zero;
        private Vector3[] _previousWheelNormals;
        private bool[] _previousWheelGrounded;
        private Quaternion _roadFrameBend = Quaternion.identity; // concave bend the frame turned this step
        internal bool HasRoadContact => _groundContactValid || _roadFrameHasSupport;

        private Vector3 GetDrivingSurfaceNormal()
        {
            if (_roadFrameHasSupport && _roadFrameNormal.sqrMagnitude > 0.0001f)
                return _roadFrameNormal.normalized;
            if (!AllWheelsOffGround && _lastGroundNormal.sqrMagnitude > 0.0001f)
                return _lastGroundNormal.normalized;
            return Vector3.up;
        }

        protected virtual bool CheckGrounded()
        {
            foreach (var wheel in Wheels)
            {
                if (!wheel.Grounded)
                    return false;
            }
            return true;
        }

        private bool HasFloorBeneathCenter()
        {
            if (Wheels == null || Wheels.Length == 0)
                return false;
            var totalRange = 0f;
            var count = 0;
            foreach (var wheel in Wheels)
            {
                if (wheel == null)
                    continue;
                totalRange += wheel.MaxDistance + wheel.StartLength;
                count++;
            }
            if (count == 0)
                return false;
            var probeRange = totalRange / count;
            var origin = transform.position + (Vector3.up * (probeRange * 0.25f));
            return Physics.Raycast(origin, Vector3.down, probeRange * 1.25f, GroundMask, QueryTriggerInteraction.Ignore);
        }

        private void UpdateRoadContact(Vector3 groundNormalSum, int groundedWheelCount)
        {
            _roadFrameBend = Quaternion.identity;
            if (_previousWheelNormals == null || _previousWheelNormals.Length != Wheels.Length)
            {
                _previousWheelNormals = new Vector3[Wheels.Length];
                _previousWheelGrounded = new bool[Wheels.Length];
            }
            var sharedPreviousNormal = Vector3.zero;
            var sharedNormal = Vector3.zero;
            for (var i = 0; i < Wheels.Length; i++)
            {
                var wheel = Wheels[i];
                if (wheel.Grounded && _previousWheelGrounded[i])
                {
                    sharedPreviousNormal += _previousWheelNormals[i];
                    sharedNormal += wheel.GroundNormal;
                }
                _previousWheelGrounded[i] = wheel.Grounded;
                _previousWheelNormals[i] = wheel.GroundNormal;
            }
            if (groundedWheelCount <= 0 || _hopRoadReleaseTimer > 0f || groundNormalSum.sqrMagnitude < 0.0001f)
            {
                _roadFrameSupportGraceTimer = Mathf.Max(0f, _roadFrameSupportGraceTimer - Time.fixedDeltaTime);
                _roadFrameHasSupport = _roadFrameSupportGraceTimer > 0f;
                // keep the last contact through brief wheel gaps
                if (!_roadFrameHasSupport || _hopRoadReleaseTimer > 0f)
                {
                    _groundContactValid = false;
                    _hasPreviousGroundContactNormal = false;
                }
                return;
            }

            var measuredNormal = groundNormalSum.normalized;
            var groundPoint = Vector3.zero;
            foreach (var wheel in Wheels)
            {
                if (wheel.Grounded)
                    groundPoint += wheel.GroundPoint;
            }
            _hasPreviousGroundContactNormal = _groundContactValid;
            _previousGroundContactNormal = _groundContactValid ? _groundContactNormal : measuredNormal;
            if (_groundContactValid && sharedNormal.sqrMagnitude > 0.0001f && sharedPreviousNormal.sqrMagnitude > 0.0001f)
                _previousGroundContactNormal = Quaternion.FromToRotation(sharedNormal, sharedPreviousNormal) * measuredNormal;
            _groundContactValid = true;
            _groundContactNormal = measuredNormal;
            _groundContactPoint = groundPoint / groundedWheelCount;

            if (!_roadFrameHasSupport || _roadFrameNormal.sqrMagnitude < 0.0001f)
                _roadFrameNormal = measuredNormal;
            else
            {
                // turn with bends like the velocity does, smooth the rest
                var targetNormal = measuredNormal;
                if (_hasPreviousGroundContactNormal && Rigidbody != null)
                {
                    var velocity = Rigidbody.velocity;
                    if (Vector3.Dot(velocity, measuredNormal) >= Vector3.Dot(velocity, _previousGroundContactNormal))
                    {
                        _roadFrameBend = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(_previousGroundContactNormal, measuredNormal), GetCrestFollowAngle(velocity, _previousGroundContactNormal));
                        _roadFrameNormal = (_roadFrameBend * _roadFrameNormal).normalized;
                    }
                    else if (IsFollowedConcaveBend(_previousGroundContactNormal, measuredNormal, velocity))
                    {
                        _roadFrameBend = Quaternion.FromToRotation(_previousGroundContactNormal, measuredNormal);
                        _roadFrameNormal = (_roadFrameBend * _roadFrameNormal).normalized;
                    }
                }
                var response = (groundedWheelCount >= 2 ? RoadFrameMultiWheelResponse : RoadFrameSingleWheelResponse) * GetSurfaceFollowScale();
                _roadFrameNormal = Vector3.Slerp(_roadFrameNormal, targetNormal, 1f - Mathf.Exp(-response * Time.fixedDeltaTime)).normalized;
            }

            var forward = Vector3.ProjectOnPlane(transform.forward, _roadFrameNormal);
            if (forward.sqrMagnitude > 0.0001f)
                _roadFrameForward = forward.normalized;
            _roadFrameSupportGraceTimer = RoadFrameSupportGraceDuration;
            _roadFrameHasSupport = true;
            _lastGroundNormal = _roadFrameNormal;
        }

        private void ApplyGroundContact(int groundedWheelCount)
        {
            var hasBodyRoadContact = _hasBodyRoadContact;
            _hasBodyRoadContact = false;
            if (Rigidbody == null || Still || HopTakeoffActive || _hopTakeoffPending || _damageState == DamageState.Tumble)
                return;

            var velocity = Rigidbody.velocity;
            if (groundedWheelCount > 0)
            {
                var normal = _groundContactNormal;
                // carry velocity into concave bends (pipes, verts)
                if (_hasPreviousGroundContactNormal && IsFollowedConcaveBend(_previousGroundContactNormal, normal, velocity))
                {
                    // carry into the bend, but never past the surface (bend already taken ahead)
                    var carried = Quaternion.FromToRotation(_previousGroundContactNormal, normal) * velocity;
                    var liftLimit = Mathf.Max(0f, Vector3.Dot(velocity, normal));
                    var carriedLift = Vector3.Dot(carried, normal);
                    var carriedTangent = carried - (normal * carriedLift);
                    var carriedTangentSpeed = carriedTangent.magnitude;
                    if (carriedLift > liftLimit && carriedTangentSpeed > 0.0001f)
                        carried = (carriedTangent * (Mathf.Sqrt(Mathf.Max(0f, carried.sqrMagnitude - (liftLimit * liftLimit))) / carriedTangentSpeed)) + (normal * liftLimit);
                    velocity = carried;
                }
                // keep speed when hitting the ground hard
                var normalSpeed = Vector3.Dot(velocity, normal);
                if (normalSpeed < -GroundContactMaximumSpeed)
                {
                    var planarVelocity = velocity - (normal * normalSpeed);
                    var planarSpeed = planarVelocity.magnitude;
                    if (_hasPreviousGroundContactNormal && planarSpeed > 0.0001f)
                    {
                        var excess = -normalSpeed - GroundContactMaximumSpeed;
                        planarVelocity *= Mathf.Sqrt((planarSpeed * planarSpeed) + (excess * excess)) / planarSpeed;
                    }
                    normalSpeed = -GroundContactMaximumSpeed;
                    velocity = planarVelocity + (normal * normalSpeed);
                }
                // one target: up/down speed follows the ground under the wheels, momentum carries off crests faster than gravity can follow
                var surfaceVelocity = velocity - (normal * normalSpeed);
                var riseSpeed = 0f;
                if (hasBodyRoadContact)
                {
                    var bodyAlignment = Vector3.Dot(_bodyRoadContactNormal, normal);
                    if (bodyAlignment > 0.1f)
                        riseSpeed = Mathf.Max(0f, -Vector3.Dot(_bodyRoadContactNormal, surfaceVelocity) / bodyAlignment);
                }
                var momentumSpeed = _hasPreviousGroundContactNormal ? Vector3.Dot(_expectedPostStepVelocity, normal) : normalSpeed;
                var groundAllowedSpeed = Mathf.Max(Mathf.Max(riseSpeed, GetGroundRiseSpeed(out _)), momentumSpeed);
                if (normalSpeed > groundAllowedSpeed)
                    velocity -= normal * ((normalSpeed - groundAllowedSpeed) * _surfaceGrip);
                else if (riseSpeed > 0f)
                {
                    var surfaceSpeed = surfaceVelocity.magnitude;
                    if (surfaceSpeed > 0.0001f)
                    {
                        // turn onto the slope without gaining or losing speed
                        var currentSpeed = velocity.magnitude;
                        var slope = riseSpeed / surfaceSpeed;
                        var targetRiseSpeed = currentSpeed * slope / Mathf.Sqrt(1f + (slope * slope));
                        if (normalSpeed < targetRiseSpeed)
                            velocity = (surfaceVelocity * (Mathf.Sqrt(Mathf.Max(0f, (currentSpeed * currentSpeed) - (targetRiseSpeed * targetRiseSpeed))) / surfaceSpeed)) + (normal * targetRiseSpeed);
                    }
                }
                Rigidbody.velocity = velocity;
                return;
            }

            // prevent fast landings from tunneling through the floor
            if (!AllWheelsOffGround || velocity.y >= 0f || Wheels == null)
                return;

            var speed = velocity.magnitude;
            var deltaTime = Time.fixedDeltaTime;
            if (speed <= GroundContactMaximumSpeed || deltaTime <= 0f)
                return;

            if (!TryFindLandingSurface(velocity / speed, speed * deltaTime, out var hit))
                return;

            var closingSpeed = -Vector3.Dot(velocity, hit.normal);
            if (closingSpeed <= GroundContactMaximumSpeed)
                return;

            var gap = float.MaxValue;
            foreach (var wheel in Wheels)
            {
                var bottom = wheel.transform.position - (wheel.transform.up * wheel.MaxDistance);
                gap = Mathf.Min(gap, Vector3.Dot(bottom - hit.point, hit.normal));
            }
            var allowedSpeed = Mathf.Max(GroundContactMaximumSpeed, gap / deltaTime);
            if (closingSpeed > allowedSpeed)
                Rigidbody.velocity = velocity + (hit.normal * (closingSpeed - allowedSpeed));
        }

        private bool TryFindLandingSurface(Vector3 direction, float travel, out RaycastHit hit)
        {
            hit = default;
            if (Wheels == null)
                return false;
            var center = Rigidbody.worldCenterOfMass;
            var reach = 0f;
            foreach (var wheel in Wheels)
            {
                var bottom = wheel.transform.position - (wheel.transform.up * wheel.MaxDistance);
                reach = Mathf.Max(reach, (bottom - center).magnitude);
            }
            return Physics.Raycast(center, direction, out hit, travel + reach, GroundMask, QueryTriggerInteraction.Ignore)
                && IsDrivableGroundNormal(hit.normal);
        }

        private void ApplySuspension(int groundedWheelCount)
        {
            if (Rigidbody == null || Still || groundedWheelCount <= 0 || HopTakeoffActive)
                return;

            var force = 0f;
            foreach (var wheel in Wheels)
            {
                if (wheel.Grounded)
                    force += wheel.SpringForce;
            }
            if (force <= 0f)
                return;
            if (_isRevKart && groundedWheelCount < Wheels.Length) //temp hacky fix for drooping chassis when 2 wheels off ledge
                force *= 1f + (PartialGroundSupport * (((float)Wheels.Length / groundedWheelCount) - 1f));

            var up = transform.up;
            // limit springs to ride height rise speed
            if (_damageState != DamageState.Tumble)
            {
                var normal = _groundContactNormal;
                var riseSpeed = GetGroundRiseSpeed(out var gravityNormal);
                var normalSpeed = Vector3.Dot(Rigidbody.velocity, normal);
                var maximumAcceleration = ((Mathf.Max(normalSpeed, riseSpeed) - normalSpeed) / Time.fixedDeltaTime) + gravityNormal;
                force = Mathf.Min(force, maximumAcceleration * Rigidbody.mass / Mathf.Max(0.1f, Vector3.Dot(up, normal)));
            }
            Rigidbody.AddForce(up * force, ForceMode.Force);
        }

        private float GetGroundRiseSpeed(out float gravityNormal)
        {
            var strength = 0f;
            var compression = 0f;
            var groundedWheels = 0;
            foreach (var wheel in Wheels)
            {
                if (!wheel.Grounded)
                    continue;
                strength += wheel.Strength;
                compression += wheel.Compression;
                groundedWheels++;
            }
            if (groundedWheels > 0)
                compression /= groundedWheels;
            if (_isRevKart && groundedWheels > 0 && groundedWheels < Wheels.Length)
                strength *= 1f + (PartialGroundSupport * (((float)Wheels.Length / groundedWheels) - 1f));
            var gravity = _appliedGravityAcceleration + (Rigidbody.useGravity ? Physics.gravity : Vector3.zero);
            gravityNormal = Mathf.Max(0f, -Vector3.Dot(gravity, _groundContactNormal));
            if (strength <= 0f)
                return GroundContactMaximumSpeed;
            // rise only above rest compression
            var restCompression = Rigidbody.mass * gravityNormal / strength;
            return Mathf.Clamp((compression - restCompression) * RideHeightResponse, 0f, GroundContactMaximumSpeed);
        }

        private void UpdateSurfaceGrip()
        {
            _surfaceGrip = 1f;
            if (!_roadFrameHasSupport || Rigidbody == null)
                return;
            var normal = _groundContactNormal;
            var steepness = GetSurfaceSteepness(normal);
            if (steepness <= 0f)
                return;
            var planarVelocity = Vector3.ProjectOnPlane(Rigidbody.velocity, normal);
            var fallLine = Vector3.ProjectOnPlane(Vector3.down, normal);
            var climbSpeed = fallLine.sqrMagnitude > 0.0001f ? Mathf.Abs(Vector3.Dot(planarVelocity, fallLine.normalized)) : planarVelocity.magnitude;
            var requiredSpeed = WallRideMinimumSpeed * steepness;
            // grip comes from climb speed not total speed
            // steep surfaces need speed to grip
            _surfaceGrip = Mathf.Lerp(Mathf.Clamp01(planarVelocity.magnitude / requiredSpeed), Mathf.Clamp01(climbSpeed / requiredSpeed), Mathf.InverseLerp(WallSlipStartUpDot, 0f, normal.y));
        }

        // 0 on road slopes, 1 on vertical walls
        private float GetSurfaceSteepness(Vector3 normal)
        {
            return Mathf.InverseLerp(RoadSurfaceMinimumUpDot, ContinuousRoadSurfaceMinimumWorldUpDot, normal.y);
        }

        // concave bend the kart follows this step, shared by velocity and frame
        internal bool IsFollowedConcaveBend(Vector3 from, Vector3 to, Vector3 velocity)
        {
            return Vector3.Dot(velocity, to) < Vector3.Dot(velocity, from)
                && Vector3.Angle(from, to) <= GetSurfaceBendLimit(velocity.magnitude * Time.fixedDeltaTime);
        }

        // road curving up from the contact that the kart follows at that distance, not a wall
        private float GetCrestFollowAngle(Vector3 velocity, Vector3 surfaceNormal)
        {
            var speed = velocity.magnitude;
            if (speed < 0.01f || !IsStrictRoadSurfaceNormal(surfaceNormal))
                return CrestFollowMaximumAngle;
            var naturalAngle = Mathf.Rad2Deg * GroundGravityAcceleration * _surfaceGrip * Time.fixedDeltaTime / speed;
            var climb = Mathf.InverseLerp(0f, GroundContactMaximumSpeed, velocity.y);
            var levelAngle = Mathf.Min(CrestFollowMaximumAngle, Mathf.Max(naturalAngle, CrestFollowLevelAngle));
            return Mathf.Lerp(levelAngle, Mathf.Min(CrestFollowMaximumAngle, naturalAngle), climb);
        }

        internal bool IsRoadContact(Vector3 point, Vector3 normal)
        {
            return IsDrivableGroundNormal(normal) || IsRoadCurveContact(point, normal);
        }

        internal bool IsRoadCurveContact(Vector3 point, Vector3 normal)
        {
            if (!_groundContactValid)
                return false;
            CarWheel nearestWheel = null;
            var nearestDistance = float.MaxValue;
            foreach (var wheel in Wheels)
            {
                if (!wheel.Grounded)
                    continue;
                var wheelDistance = Vector3.ProjectOnPlane(point - wheel.GroundPoint, wheel.GroundNormal).magnitude;
                if (wheelDistance >= nearestDistance)
                    continue;
                nearestWheel = wheel;
                nearestDistance = wheelDistance;
            }
            if (nearestWheel != null)
                return IsContinuousSurfaceNormal(normal, nearestWheel.GroundNormal, GetSurfaceBendLimit(nearestDistance));
            var distance = Vector3.ProjectOnPlane(point - _groundContactPoint, _groundContactNormal).magnitude;
            return IsContinuousSurfaceNormal(normal, _groundContactNormal, GetSurfaceBendLimit(distance));
        }

        internal float GetSurfaceBendLimit(float distance)
        {
            return SurfaceBendLimitAt(distance);
        }

        internal static float SurfaceBendLimitAt(float distance)
        {
            return Mathf.Min(SurfaceBendMaximumAngle, SurfaceBendBaseAngle + (Mathf.Rad2Deg * distance / MinimumSurfaceRadius));
        }

        private float GetSurfaceFollowScale()
        {
            var speed = Rigidbody != null ? Rigidbody.velocity.magnitude : 0f;
            // follow the road faster at speed
            return Mathf.Max(1f, speed / (SurfaceFollowDistance * RoadFrameMultiWheelResponse));
        }

        private bool HasFloorReference => !AllWheelsOffGround && !HopTakeoffActive;

        public bool IsDrivableGroundNormal(Vector3 normal)
        {
            return IsStrictRoadSurfaceNormal(normal) || IsContinuousRoadSurfaceNormal(normal);
        }

        public bool IsRoadSurfaceNormal(Vector3 normal)
        {
            if (normal.sqrMagnitude < 0.0001f)
                return false;
            normal.Normalize();
            var worldUpDot = Vector3.Dot(normal, Vector3.up);
            if (worldUpDot >= RoadSurfaceMinimumUpDot)
                return true;
            if (worldUpDot < AbsoluteMinimumWorldUpDot)
                return IsContinuousRoadSurfaceNormal(normal);
            return Vector3.Dot(normal, transform.up) >= MinimumSurfaceNormalAlignment;
        }

        public bool IsContinuousRoadSurfaceNormal(Vector3 normal)
        {
            if (_hopRoadReleaseTimer > 0f)
                return false;
            return (_groundContactValid && IsContinuousSurfaceNormal(normal, _groundContactNormal))
                || (_roadFrameHasSupport && IsContinuousSurfaceNormal(normal, _roadFrameNormal));
        }

        public bool IsContinuousSurfaceNormal(Vector3 normal, Vector3 reference)
        {
            return IsContinuousSurfaceNormal(normal, reference, SurfaceBendBaseAngle);
        }

        public bool IsContinuousSurfaceNormal(Vector3 normal, Vector3 reference, float maximumAngle)
        {
            if (normal.sqrMagnitude < 0.0001f || reference.sqrMagnitude < 0.0001f)
                return false;
            normal.Normalize();
            if (Vector3.Dot(normal, Vector3.up) < ContinuousRoadSurfaceMinimumWorldUpDot) // no ceilings
                return false;
            return Vector3.Angle(normal, reference) <= maximumAngle;
        }

        public bool IsStrictRoadSurfaceNormal(Vector3 normal)
        {
            if (normal.sqrMagnitude < 0.0001f)
                return false;
            normal.Normalize();
            return Vector3.Dot(normal, Vector3.up) >= RoadSurfaceMinimumUpDot;
        }

        internal bool IsSeparatingFromSurface(Vector3 normal)
        {
            if (Rigidbody == null || normal.sqrMagnitude < 0.0001f)
                return false;
            normal.Normalize();
            var gravity = _appliedGravityAcceleration + (Rigidbody.useGravity ? Physics.gravity : Vector3.zero);
            var settleSpeed = Mathf.Max(0f, -Vector3.Dot(gravity, normal)) * Time.fixedDeltaTime;
            return Vector3.Dot(Rigidbody.velocity, normal) > settleSpeed;
        }

    }
}
