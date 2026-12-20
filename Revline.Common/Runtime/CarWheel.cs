using System;
using Unity.Collections;
using UnityEngine;

namespace Revline.Common
{
    public class CarWheel : MonoBehaviour
    {
        [NonSerialized]
        public bool Grounded = false;
        [NonSerialized]
        public Vector3 GroundNormal = Vector3.up;
        [NonSerialized]
        public Vector3 GroundPoint = Vector3.zero;
        [NonSerialized]
        public Collider GroundCollider = null;
        [NonSerialized]
        public Vector3 VisualGroundPoint = Vector3.zero;
        [NonSerialized]
        public Vector3 VisualGroundNormal = Vector3.up;
        [NonSerialized]
        public bool VisualGrounded = false;

        [Header("Suspension")]
        public float Damping = 0f;
        public float Strength = 0f;
        public float StartLength = 0f;
        public float MaxDistance = 0f;
        public float RestDistance = 0f;
        public float CurrentDistance { get; private set; }
        public float Compression { get; private set; }
        public float SpringForce { get; private set; }

        [Header("Visuals")]
        public GameObject Mesh;
        public float MeshRadius = 0.5f;
        public float RotationAcceleration = 100f;
        public float RotationDeacceleration = 1f;
        public float RotationMultiplier = 1f;
        [NonSerialized]
        public Transform SkidVisual;
        [NonSerialized]
        public float SkidVisualRadius;
        [NonSerialized]
        public float VisualRollDirection = 1f;

        [Header("Stats")]
        public float Mass = 10f;
        public float Traction = 0.5f;
        public float SteerAngle = 45f;
        public float SteerSpeed = 5f;
        public float ReverseSpeed = 400f;
        public float Speed = 10f;

        [Header("Functionality")]
        public bool Throttle = false;
        public bool Steer = false;
        public bool HandBrake = false;
        
        
        [NonSerialized]
        public float CurrentSpeed = 0f;

        private float _currentRoll = 0f;
        private float _visualRollingSpeed = 0f;
        
        private float _currentSteerAngle = 0f;
        public float VisualSteerAngle { get; private set; }
        private DrivableCar _car;
        private float SlipSpeed = 5f;
        private const float MinimumSidewaysSpeedForSlip = 4f;
        private const float SidewaysSlipMultiplier = 0.05f;
        private const float MaximumSuspensionOffsetForRest = 0.5f;
        public float Slipping => _currentSlip;
        public float VisualSuspensionDistance => _smoothedVisualDistance;
        private float _currentSlip = 0f;

        private const float WheelSpinSlip = 0.35f;
        private const float WheelSpinSlipThreshold = 5f;
        private const float MaxSlipTractionLoss = 0.9f;
        private const float SuspensionProbeRadiusMultiplier = 0.2f;
        private const float SuspensionProbeMinimumRadius = 0.05f;
        private const float SuspensionProbeMaximumRadius = 0.14f;
        private const float MinimumProbeNormalAlignment = 0.15f;
        private const float FaceNormalProbeDistance = 0.05f; // real face normal instead of edge normal
        private const float LastFaceGraceDuration = 0.1f;
        private const float TravelProbeLift = 0.02f;
        private const float VisualDistanceSmoothingResponse = 12f;
        private const float VisualDistanceCompressionResponse = 18f;
        private const float VisualDistanceExtensionResponse = 7.5f;
        private readonly RaycastHit[] _groundProbeHits = new RaycastHit[8];
        private float _smoothedVisualDistance;
        private float _previousVisualDistance;
        private float _previousVisualSteerAngle;
        private bool _hasLastDirectVisualDistance;
        private bool _hasLastFaceNormal;
        private Vector3 _lastFaceNormal = Vector3.up;
        private Vector3 _lastFacePoint;
        private float _lastFaceTime;
        private float _lastDirectVisualDistance;
        private Collider _surfaceNameCollider;
        private bool _groundIsIceRoad;
        private bool _groundIsOffroad;

        public bool GroundIsIceRoad
        {
            get
            {
                RefreshGroundSurfaceNameFlags();
                return _groundIsIceRoad;
            }
        }

        public bool GroundIsOffroad
        {
            get
            {
                RefreshGroundSurfaceNameFlags();
                return _groundIsOffroad;
            }
        }

        private void RefreshGroundSurfaceNameFlags()
        {
            if (ReferenceEquals(_surfaceNameCollider, GroundCollider))
                return;
            _surfaceNameCollider = GroundCollider;
            _groundIsIceRoad = false;
            _groundIsOffroad = false;
            if (GroundCollider == null)
                return;
            var surfaceName = GroundCollider.gameObject.name;
            var markers = TrackToolboxLookup.Get(GroundCollider.transform);
            _groundIsIceRoad = markers.IceRoad || surfaceName.IndexOf("IceRoad", StringComparison.OrdinalIgnoreCase) >= 0;
            _groundIsOffroad = markers.Offroad || surfaceName.IndexOf("Offroad", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void Initialize(DrivableCar car)
        {
            _car = car;
        }

        public void ForceImmediateGroundSettle()
        {
            if (!TryGetGroundHit(out var hit, out var measuredDistance))
                return;

            CurrentDistance = Mathf.Max(0f, measuredDistance);
            GroundNormal = hit.normal;
            GroundPoint = hit.point;
            GroundCollider = hit.collider;
            Grounded = true;
            _smoothedVisualDistance = CurrentDistance;
            _previousVisualDistance = CurrentDistance;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(transform.position, MeshRadius);
            Gizmos.color = Color.red;
            Gizmos.DrawLine(transform.position + transform.up * StartLength, transform.position - transform.up * MaxDistance);
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, transform.position - transform.up * RestDistance);
        }

        public void DoVisualGroundProbe()
        {
            _previousVisualDistance = _smoothedVisualDistance;
            Grounded = TryGetGroundHit(out var hit, out var measuredDistance);
            CurrentDistance = Grounded ? Mathf.Max(0f, measuredDistance) : MaxDistance;
            if (Grounded)
            {
                GroundNormal = hit.normal;
                GroundPoint = hit.point;
            }
            SmoothVisualDistance(CurrentDistance);
            if (Grounded)
            {
                _lastDirectVisualDistance = _smoothedVisualDistance;
                _hasLastDirectVisualDistance = true;
            }
            if (_car.NetworkJumpVisualHold)
                _smoothedVisualDistance = Mathf.Min(RestDistance, MaxDistance);
        }

        public void DoPhysics(ref bool resting)
        {
            _previousVisualDistance = _smoothedVisualDistance;
            _previousVisualSteerAngle = VisualSteerAngle;
            CalculateSlip();

            var tooSteep = false;
            CurrentDistance = MaxDistance;
            Compression = 0f;
            SpringForce = 0f;
            Grounded = false;
            GroundNormal = Vector3.up;
            GroundPoint = transform.position - (transform.up * MaxDistance);
            GroundCollider = null;
            VisualGroundPoint = GroundPoint;
            VisualGroundNormal = GroundNormal;
            VisualGrounded = false;

            var hasHit = TryGetGroundHit(out var hit, out var measuredDistance);
            if (hasHit && !_car.HopTakeoffActive)
            {
                _hasLastFaceNormal = true;
                _lastFaceNormal = hit.normal;
                _lastFacePoint = hit.point;
                _lastFaceTime = Time.fixedTime;
            }
            else if (_car.HopTakeoffActive || Time.fixedTime - _lastFaceTime > LastFaceGraceDuration)
                _hasLastFaceNormal = false;
            if (hasHit)
            {
                if (_car.HopTakeoffActive)
                {
                    CurrentDistance = Mathf.Min(RestDistance, MaxDistance);
                    _smoothedVisualDistance = CurrentDistance;
                    resting = false;
                }
                else
                {
                    GroundNormal = GetTravelGroundNormal(hit);
                    GroundPoint = hit.point;
                    GroundCollider = hit.collider;
                    CurrentDistance = Mathf.Max(0f, measuredDistance);
                    Compression = RestDistance - measuredDistance;
                    Grounded = true;

                    if (_car.HasSurfaceAngleLimit && Vector3.Angle(transform.up, GroundNormal) >= _car.SurfaceAngleLimit)
                    {
                        tooSteep = true;
                        resting = false;
                    }

                    var velocity = Vector3.Dot(_car.Rigidbody.GetPointVelocity(transform.position), transform.up);
                    SpringForce = Mathf.Clamp((Compression * Strength) - (velocity * Damping), 0f, Strength * MaxDistance * 2f); // Strength/Damping spring
                    if (!tooSteep && Mathf.Abs(Compression) > MaximumSuspensionOffsetForRest)
                        resting = false;

                    SmoothVisualDistance(CurrentDistance);
                    _lastDirectVisualDistance = _smoothedVisualDistance;
                    _hasLastDirectVisualDistance = true;
                }
            }
            else
                SmoothVisualDistance(CurrentDistance);

            if (_car.NetworkJumpVisualHold)
                _smoothedVisualDistance = Mathf.Min(RestDistance, MaxDistance);

            DoInput(tooSteep);

        }

        private bool IsUsableGroundHit(RaycastHit hit)
        {
            if (hit.distance <= 0f || Vector3.Dot(hit.normal, transform.up) <= MinimumProbeNormalAlignment)
                return false;
            // same surface, a curve continuing from this wheel's last face
            if (_hasLastFaceNormal && _car.IsContinuousSurfaceNormal(hit.normal, _lastFaceNormal, _car.GetSurfaceBendLimit(Vector3.Distance(hit.point, _lastFacePoint))))
                return true;
            // new surface only when moving into it, so decks past a vert lip can't catch a jump
            // OLD: checked after the road match, so a deck matching the road kept from the ramp below still caught
            // NEW: checked first, a surface the kart is flying away from is never ground
            if (_car.IsSeparatingFromSurface(hit.normal))
                return false;
            return _car.IsContinuousRoadSurfaceNormal(hit.normal) || _car.IsStrictRoadSurfaceNormal(hit.normal) || (!_car.HasRoadContact && _car.IsContinuousSurfaceNormal(hit.normal, transform.up));
        }

        private float SuspensionProbeRadius => Mathf.Clamp(MeshRadius * SuspensionProbeRadiusMultiplier, SuspensionProbeMinimumRadius, SuspensionProbeMaximumRadius);

        private Vector3 GetTravelGroundNormal(RaycastHit hit)
        {
            var velocity = _car.Rigidbody.GetPointVelocity(transform.position);
            var travel = Vector3.ProjectOnPlane(velocity, hit.normal) * Time.fixedDeltaTime;
            var distance = travel.magnitude;
            var probeRadius = SuspensionProbeRadius;
            if (distance <= probeRadius)
                return hit.normal;
            var direction = travel / distance;
            var hitCount = Physics.SphereCastNonAlloc(hit.point + (hit.normal * (probeRadius + TravelProbeLift)), probeRadius, direction, _groundProbeHits, distance, _car.GroundMask, QueryTriggerInteraction.Ignore);
            var nearest = -1;
            for (var i = 0; i < hitCount; i++)
            {
                var candidate = _groundProbeHits[i];
                if (candidate.distance <= 0f || (candidate.collider != null && candidate.collider.attachedRigidbody == _car.Rigidbody))
                    continue;
                if (nearest < 0 || candidate.distance < _groundProbeHits[nearest].distance)
                    nearest = i;
            }
            if (nearest < 0)
                return hit.normal;
            var ahead = _groundProbeHits[nearest];
            RefineGroundNormal(ref ahead, direction);
            if (!IsUsableGroundHit(ahead) || !_car.IsFollowedConcaveBend(hit.normal, ahead.normal, velocity))
                return hit.normal;
            return Vector3.Slerp(hit.normal, ahead.normal, (distance - ahead.distance) / distance).normalized;
        }

        private float GetMeasuredSuspensionDistance(RaycastHit hit, Vector3 suspensionOrigin, Vector3 suspensionDirection, float stepLift)
        {
            return Mathf.Clamp(Vector3.Dot(hit.point - suspensionOrigin, suspensionDirection), -stepLift, MaxDistance);
        }

        private void RefineGroundNormal(ref RaycastHit candidate, Vector3 direction)
        {
            if (candidate.collider != null && candidate.collider.Raycast(new Ray(candidate.point - (direction * FaceNormalProbeDistance), direction), out var faceHit, FaceNormalProbeDistance * 2f))
                candidate.normal = faceHit.normal;
            else if (_hasLastFaceNormal)
                candidate.normal = _lastFaceNormal;
        }

        private bool TryGetClosestGroundHit(int hitCount, Vector3 direction, bool refineNormal, out RaycastHit hit)
        {
            hit = new RaycastHit();
            var found = false;
            var nearestDistance = float.MaxValue;
            for (var i = 0; i < hitCount; i++)
            {
                var candidate = _groundProbeHits[i];
                if (candidate.distance >= nearestDistance || candidate.distance <= 0f)
                    continue;
                if (refineNormal)
                    RefineGroundNormal(ref candidate, direction);
                if (!IsUsableGroundHit(candidate))
                    continue;
                nearestDistance = candidate.distance;
                hit = candidate;
                found = true;
            }
            return found;
        }

        private bool IsProbeEmbedded(Vector3 probeStart)
        {
            var from = _car.Rigidbody.worldCenterOfMass;
            var offset = probeStart - from;
            var distance = offset.magnitude;
            if (distance <= 0.0001f)
                return false;
            var hitCount = Physics.RaycastNonAlloc(new Ray(from, offset / distance), _groundProbeHits, distance, _car.GroundMask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < hitCount; i++)
            {
                var collider = _groundProbeHits[i].collider;
                if (collider != null && collider.attachedRigidbody != _car.Rigidbody)
                    return true;
            }
            return false;
        }

        private bool TryGetGroundHit(out RaycastHit hit, out float measuredDistance)
        {
            var stepLift = Mathf.Max(0f, DrivableCar.StepHeight - RestDistance); // probe from above so wheels roll up steps
            var castDistance = MaxDistance + StartLength + stepLift;
            var probeRadius = SuspensionProbeRadius;
            var suspensionOrigin = transform.position + (transform.up * StartLength);
            var suspensionDirection = -transform.up;
            var castOrigin = suspensionOrigin + (transform.up * stepLift);
            if (IsProbeEmbedded(castOrigin + (transform.up * probeRadius)))
            {
                hit = new RaycastHit();
                measuredDistance = MaxDistance;
                return false;
            }
            var hitCount = Physics.SphereCastNonAlloc(castOrigin + (transform.up * probeRadius), probeRadius, suspensionDirection, _groundProbeHits, castDistance, _car.GroundMask, QueryTriggerInteraction.Ignore);
            if (!TryGetClosestGroundHit(hitCount, suspensionDirection, true, out hit))
            {
                hitCount = Physics.RaycastNonAlloc(new Ray(castOrigin, suspensionDirection), _groundProbeHits, castDistance, _car.GroundMask, QueryTriggerInteraction.Ignore);
                if (!TryGetClosestGroundHit(hitCount, suspensionDirection, false, out hit))
                {
                    measuredDistance = MaxDistance;
                    return false;
                }
            }
            measuredDistance = GetMeasuredSuspensionDistance(hit, suspensionOrigin, suspensionDirection, stepLift);
            return true;
        }

        private void SmoothVisualDistance(float targetDistance)
        {
            if (_smoothedVisualDistance <= 0f)
            {
                _smoothedVisualDistance = targetDistance;
                return;
            }

            var response = targetDistance < _smoothedVisualDistance
                ? VisualDistanceCompressionResponse
                : VisualDistanceExtensionResponse;
            if (Mathf.Abs(targetDistance - _smoothedVisualDistance) < 0.01f)
                response = VisualDistanceSmoothingResponse;
            var blend = 1f - Mathf.Exp(-response * Time.fixedDeltaTime);
            _smoothedVisualDistance = Mathf.Lerp(_smoothedVisualDistance, targetDistance, blend);
        }

        private float Evaluate(AnimationCurve curve, float value, float maxValue)
        {
            value = Mathf.Abs(value);
            var t = Mathf.Min(value, maxValue) / maxValue;
            return curve.Evaluate(t);
        }

        // slip + drive input
        private void CalculateSlip()
        {
            if (_car.HopTakeoffActive || _car.LandingStabilityActive || _car.PowerSliding || _car.UTurning || _car.GroundBrakeTurning)
            {
                _currentSlip = 0f;
                return;
            }

            var wheelVelocity = _car.Rigidbody.GetPointVelocity(transform.position);
            var fwWheelVelocity = Vector3.Dot(wheelVelocity, transform.forward);
            var wheelVelocityDifference = Mathf.Abs(CurrentSpeed - fwWheelVelocity);
            var slip = 0f;
            if (wheelVelocityDifference >= WheelSpinSlipThreshold)
            {
                slip = WheelSpinSlip;
            }                

            var sideWaysVelocity = Mathf.Abs(Vector3.Dot(wheelVelocity, transform.right));

            sideWaysVelocity = Mathf.Max(0f, sideWaysVelocity - MinimumSidewaysSpeedForSlip);
            slip += sideWaysVelocity * SidewaysSlipMultiplier * _car.SlipMultiplier;

            slip = Mathf.Clamp(slip, 0f, MaxSlipTractionLoss);

            if (_currentSlip < slip)
                _currentSlip = slip;

            _currentSlip = Mathf.Lerp(_currentSlip, slip, SlipSpeed * Time.fixedDeltaTime);
        }

        private void DoInput(bool tooSteep)
        {
            var wheelVelocity = _car.Rigidbody.GetPointVelocity(transform.position);
            var wheelVelocityWithoutUp = (wheelVelocity - Vector3.Project(wheelVelocity, transform.up));
            var wheelVelocityWithoutUpMagnitude = wheelVelocityWithoutUp.magnitude;
            var driveForward = Grounded ? Vector3.ProjectOnPlane(transform.forward, GroundNormal) : transform.forward;
            if (driveForward.sqrMagnitude < 0.0001f)
                driveForward = transform.forward;
            driveForward.Normalize();
            var wheelForwardVelocity = Vector3.Dot(wheelVelocity, driveForward);

            var throttleAxis = _car.ThrottleAxis;
            var steerAxis = _car.WheelSteerAxis;
            var icePhysics = _car.IcePhysicsActive || (Grounded && GroundIsIceRoad);

            if (Grounded && !_car.UTurning && !_car.GroundBrakeTurning && !_car.AuthoritativeBrakeActive)
            {
                var deaccelerationAmount = 1f-Mathf.Abs(throttleAxis);

                if (!_car.BrakeHeld && Mathf.Abs(throttleAxis) < 0.0001f)
                {
                    var slopeAngle = Vector3.Angle(GroundNormal, Vector3.up);
                    deaccelerationAmount *= 1f - Mathf.InverseLerp(DrivableCar.SlopeCoastGravityStartAngle, DrivableCar.SlopeCoastGravityFullAngle, slopeAngle);
                }

                if (wheelForwardVelocity > 0f)
                {
                    _car.Rigidbody.AddForce(-driveForward * _car.Deacceleration * EngineTypeTuning.CoastingFrictionMultiplier * (icePhysics ? _car.IceFrictionMultiplier : 1f) * deaccelerationAmount * _car.SurfaceGrip, ForceMode.Force);
                }
                else
                {
                    _car.Rigidbody.AddForce(driveForward * _car.Deacceleration * EngineTypeTuning.CoastingFrictionMultiplier * (icePhysics ? _car.IceFrictionMultiplier : 1f) * deaccelerationAmount * _car.SurfaceGrip, ForceMode.Force);
                }
            }

            if (Throttle && (!Grounded || tooSteep))
            {
                if (Mathf.Abs(CurrentSpeed) < 100f)
                    CurrentSpeed += throttleAxis * RotationAcceleration * Time.deltaTime;
            }

            var forwardDot = Vector3.Dot(wheelVelocity, driveForward);

            var braking = ((forwardDot > DrivableCar.MaximumSpeedForStill && throttleAxis < 0f) || (forwardDot < -DrivableCar.MaximumSpeedForStill && throttleAxis > 0f)) && !_car.Still;

            if (Grounded && !tooSteep)
            {
                var addForce = false;

                var speed = Speed;
                var speedT = Mathf.Min(Mathf.Abs(wheelForwardVelocity), _car.SpeedCurveMax) / _car.SpeedCurveMax;
                var curve = _car.SpeedCurve.Evaluate(speedT);
                speed *= curve;

                if (throttleAxis < 0f)
                {
                    speed = ReverseSpeed;
                    speedT = Mathf.Min(Mathf.Abs(wheelForwardVelocity), _car.ReverseCurveMax) / _car.ReverseCurveMax;
                    curve = _car.ReverseCurve.Evaluate(speedT);
                    speed *= curve;
                }

                if (braking)
                {
                    speed = _car.BrakeForce;
                    if (_car.Rigidbody.velocity.magnitude <= DrivableCar.MaximumSpeedForStill || _car.Still)
                        speed = 0f;
                }

                var finalSpeed = throttleAxis * speed;
                if (finalSpeed > 0f && !braking)
                    finalSpeed *= EngineTypeTuning.AccelerationMultiplier * (icePhysics ? _car.IceAccelerationMultiplier : 1f);

                if (finalSpeed > 0f && _car.ForwardSpeedGateReached)
                    finalSpeed = 0f;

                if (Throttle && !(braking && _car.AuthoritativeBrakeActive))
                    addForce = true;

                if (braking && !_car.AuthoritativeBrakeActive)
                    addForce = true;

                if (addForce)
                    _car.Rigidbody.AddForce(driveForward * (finalSpeed * _car.SurfaceGrip), ForceMode.Force);
            }

            if (Steer)
            {
                var steerAngle = SteerAngle;
                var curve = Evaluate(_car.SteerCurve, wheelForwardVelocity, _car.SteerCurveMax);
                steerAngle *= curve;

                var targetSteerAngle = steerAngle * steerAxis;
                _currentSteerAngle = targetSteerAngle;
                var counterSteer = 0f;
                if (Grounded)
                    counterSteer = _car.CounterSteering;
                VisualSteerAngle = _currentSteerAngle + counterSteer;
                transform.localRotation = Quaternion.Euler(0f, VisualSteerAngle, 0f);
            }

        }

        public void DoUpdate()
        {
            float interpolation = 0f;
            if (Mesh != null)
            {
                var fixedDelta = Mathf.Max(Time.fixedDeltaTime, 0.0001f);
                interpolation = Mathf.Clamp01((Time.time - Time.fixedTime) / fixedDelta);
                var visualMaxDistance = MaxDistance;
                if (!_car.AllWheelsOffGround && !Grounded && _hasLastDirectVisualDistance)
                    visualMaxDistance = Mathf.Min(visualMaxDistance, _lastDirectVisualDistance + 0.02f);
                var visualDistance = Mathf.Min(Mathf.Lerp(_previousVisualDistance, _smoothedVisualDistance, interpolation), visualMaxDistance);
                Mesh.transform.position = transform.position - ((visualDistance - MeshRadius) * transform.up);
            }

            if (Grounded)
            {
                var wheelVelocity = _car.GetDrivingPointVelocity(transform.position);
                var wheelVelocityFw = Vector3.Dot(wheelVelocity, transform.forward);

                var wheelFwAbs = Mathf.Abs(wheelVelocityFw);
                var throttle = Mathf.Abs(_car.ThrottleAxis);
                CurrentSpeed = wheelVelocityFw;
                _visualRollingSpeed = wheelVelocityFw;

                if (throttle >= 0.9f && wheelFwAbs <= throttle * 4f && Mathf.Sign(wheelVelocityFw) == Mathf.Sign(_car.ThrottleAxis) && Throttle)
                {
                    CurrentSpeed = 50f * Mathf.Sign(_car.ThrottleAxis);
                }
            }
            else
            {
                if (CurrentSpeed > 0f)
                    CurrentSpeed = Mathf.Max(CurrentSpeed - (RotationDeacceleration * Time.deltaTime), 0f);
                else
                    CurrentSpeed = Mathf.Min(CurrentSpeed + (RotationDeacceleration * Time.deltaTime), 0f);

                if (_visualRollingSpeed > 0f)
                    _visualRollingSpeed = Mathf.Max(_visualRollingSpeed - (RotationDeacceleration * Time.deltaTime), 0f);
                else
                    _visualRollingSpeed = Mathf.Min(_visualRollingSpeed + (RotationDeacceleration * Time.deltaTime), 0f);
            }

            var rollDegreesPerSecond = _visualRollingSpeed * RotationMultiplier * VisualRollDirection;
            _currentRoll += rollDegreesPerSecond * Time.deltaTime;
            _currentRoll -= Mathf.Floor(_currentRoll / 360f) * 360f;
            if (Mesh != null)
            {
                var interpolatedSteerAngle = Mathf.LerpAngle(_previousVisualSteerAngle, VisualSteerAngle, interpolation);
                var steerCorrection = Mathf.DeltaAngle(VisualSteerAngle, interpolatedSteerAngle);
                Mesh.transform.localRotation = Quaternion.Euler(_currentRoll, steerCorrection, 0f);
            }

        }

    }
}
