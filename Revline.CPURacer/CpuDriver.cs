using System.Collections.Generic;
using Revline.Common;
using UnityEngine;

namespace Revline.CPURacer
{
    public sealed class CpuDriver : ICarDriver
    {
        private const float LookAheadBase = 7f;
        private const float LookAheadSpeedScale = 0.45f;
        private const float CornerScanDistance = 22f;
        private const float SteerFullAngle = 32f;
        private const float SteerResponse = 7f;
        private const float LaneWander = 2.2f;
        private const float LaneWanderRate = 0.12f;
        private const float OffPathDistance = 30f;
        private const float OffPathRescanInterval = 1f;
        private const float PathSearchBehindDistance = 4f;
        private const float PathSearchAheadDistance = 8f;
        private const float PathHeightWeight = 3f;
        private const float PathCorridorWidth = 3.5f;
        private const float DriftCornerAngle = 38f;
        private const float DriftExitAngle = 14f;
        private const float DriftEntrySteer = 0.7f;
        private const float DriftArmTimeout = 0.8f;
        private const float DriftMaximumDuration = 5f;
        private const float DriftChainDelay = 0.1f;
        private const float DriftEntryTargetAngle = 6f;
        private const float DriftOutsideAngle = 20f;
        private const float DriftCorridorWidth = 3f;
        private const float DriftSpeedMargin = 1.15f;
        private const float BoostChargeMinimum = 0.72f;
        private const float BoostChargeMaximum = 0.95f;
        private const float RampPitch = 8f;
        private const float RampLookAheadTime = 0.12f;
        private const float RampProbeHeight = 1f;
        private const float RampProbeDepth = 2.5f;
        private const float RampMinimumSpeed = 8f;
        private const float HopCooldown = 0.6f;
        private const float AvoidDistanceBase = 6f;
        private const float AvoidSpeedScale = 0.35f;
        private const float AvoidRadius = 0.4f;
        private const float AvoidSideAngle = 25f;
        private const float AvoidStrength = 1.2f;
        private const float AvoidWallUpDot = 0.6f;
        private const float StuckSpeed = 1.5f;
        private const float StuckTime = 1.2f;
        private const float ReverseTime = 1f;

        private static readonly RaycastHit[] AvoidHits = new RaycastHit[8];

        private readonly DrivableCar _car;
        private readonly List<Vector3> _path;
        private readonly bool _pathClosed;
        private readonly float _laneSeed;
        private int _pathIndex = -1;
        private float _pathRescanTimer;
        private float _laneTime;
        private float _steer;
        private int _driftDirection;
        private float _driftTimer;
        private bool _driftStarted;
        private float _boostTarget;
        private float _lateralOffset;
        private float _hopCooldownTimer;
        private float _stuckTimer;
        private float _reverseTimer;
        private float _reverseSteer;
        private bool _leftWasHeld;
        private bool _rightWasHeld;

        public CpuDriver(DrivableCar car, List<Vector3> path)
        {
            _car = car;
            _path = path;
            _pathClosed = IsPathClosed(path);
            _laneSeed = Random.value * 100f;
            _boostTarget = Random.Range(BoostChargeMinimum, BoostChargeMaximum);
        }

        public CarDriverInput Poll(DrivableCar car)
        {
            var dt = Time.fixedDeltaTime;
            _hopCooldownTimer = Mathf.Max(0f, _hopCooldownTimer - dt);
            _laneTime += dt;

            var grounded = GetGroundState(out var up);
            var speed = Vector3.ProjectOnPlane(_car.Rigidbody.velocity, up).magnitude;

            var target = GetTarget(speed, out var cornerAngle);
            var local = _car.transform.InverseTransformPoint(target);
            var targetAngle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            var desiredSteer = Mathf.Clamp(targetAngle / SteerFullAngle, -1f, 1f);
            desiredSteer = Mathf.Clamp(desiredSteer + GetAvoidSteer(speed, up), -1f, 1f);

            var leftHeld = false;
            var rightHeld = false;
            var boostTap = false;
            var travel = Vector3.ProjectOnPlane(_car.Rigidbody.velocity, Vector3.up);
            var toTarget = Vector3.ProjectOnPlane(target - _car.transform.position, Vector3.up);
            var travelAngle = travel.sqrMagnitude > 0.01f ? Vector3.SignedAngle(travel, toTarget, Vector3.up) : targetAngle;
            UpdateDrift(grounded, speed, cornerAngle, targetAngle, travelAngle, ref desiredSteer, ref boostTap);
            if (_driftDirection > 0)
                rightHeld = true;
            else if (_driftDirection < 0)
                leftHeld = true;
            if (boostTap)
            {
                if (_driftDirection > 0)
                    leftHeld = true;
                else
                    rightHeld = true;
            }
            else if (_driftDirection == 0 && ShouldHop(grounded, speed))
            {
                rightHeld = true;
                _hopCooldownTimer = HopCooldown;
            }

            _steer = Mathf.MoveTowards(_steer, desiredSteer, SteerResponse * dt);
            var steer = _steer;
            var accelerate = true;
            var reverse = false;
            UpdateStuck(grounded, speed, ref accelerate, ref reverse, ref steer);

            _leftWasHeld = leftHeld;
            _rightWasHeld = rightHeld;
            return new CarDriverInput
            {
                Steer = steer,
                Accelerate = accelerate,
                Reverse = reverse,
                LeftBumper = leftHeld,
                RightBumper = rightHeld
            };
        }

        public Vector3 PredictPosition(float seconds)
        {
            if (_pathIndex < 0)
                return _car.transform.position + (_car.Rigidbody.velocity * seconds);
            return _path[AdvancePath(_pathIndex, _car.Rigidbody.velocity.magnitude * seconds)];
        }

        private bool GetGroundState(out Vector3 up)
        {
            var normal = Vector3.zero;
            var grounded = false;
            var wheels = _car.Wheels;
            for (var i = 0; i < wheels.Length; i++)
            {
                var wheel = wheels[i];
                if (wheel == null || !wheel.Grounded)
                    continue;
                grounded = true;
                normal += wheel.GroundNormal;
            }
            up = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            return grounded;
        }

        private static bool IsPathClosed(List<Vector3> path)
        {
            var length = 0f;
            for (var i = 1; i < path.Count; i++)
                length += Vector3.Distance(path[i - 1], path[i]);
            var spacing = length / (path.Count - 1);
            return Vector3.Distance(path[path.Count - 1], path[0]) <= spacing * 4f;
        }

        private Vector3 GetTarget(float speed, out float cornerAngle)
        {
            cornerAngle = 0f;
            var position = _car.transform.position;
            var lookAhead = LookAheadBase + (speed * LookAheadSpeedScale);
            var nearest = FindPathIndex(position, out var nearestDistance);
            if (nearestDistance > OffPathDistance)
            {
                _lateralOffset = nearestDistance;
                return _path[nearest];
            }
            _lateralOffset = Vector3.Dot(position - _path[nearest], Vector3.Cross(Vector3.up, GetPathTangent(nearest)));

            var targetIndex = GetCorridorTarget(position, nearest, lookAhead);
            var scanIndex = AdvancePath(AdvancePath(nearest, lookAhead), CornerScanDistance);
            cornerAngle = Vector3.SignedAngle(GetPathTangent(nearest), GetPathTangent(scanIndex), Vector3.up);

            var cornerFactor = Mathf.Clamp01(Mathf.Abs(cornerAngle) / DriftCornerAngle);
            var lane = ((Mathf.PerlinNoise(_laneSeed, _laneTime * LaneWanderRate) * 2f) - 1f) * LaneWander * (1f - cornerFactor);
            var right = Vector3.Cross(Vector3.up, GetPathTangent(targetIndex));
            return _path[targetIndex] + (right * lane);
        }

        private int FindPathIndex(Vector3 position, out float distance)
        {
            _pathRescanTimer = Mathf.Max(0f, _pathRescanTimer - Time.fixedDeltaTime);
            var fullScan = _pathIndex < 0 || (_pathRescanTimer <= 0f && (_path[_pathIndex] - position).sqrMagnitude > OffPathDistance * OffPathDistance);
            var best = _pathIndex < 0 ? 0 : _pathIndex;
            var bestScore = float.MaxValue;
            if (fullScan)
            {
                for (var i = 0; i < _path.Count; i++)
                    ConsiderPathIndex(i, position, ref best, ref bestScore);
                _pathRescanTimer = OffPathRescanInterval;
            }
            else
            {
                ConsiderPathIndex(_pathIndex, position, ref best, ref bestScore);
                var index = _pathIndex;
                var travelled = 0f;
                while (travelled < PathSearchAheadDistance)
                {
                    var next = WrapPathIndex(index + 1);
                    if (next == index || next == _pathIndex)
                        break;
                    travelled += Vector3.Distance(_path[index], _path[next]);
                    index = next;
                    ConsiderPathIndex(index, position, ref best, ref bestScore);
                }
                index = _pathIndex;
                travelled = 0f;
                while (travelled < PathSearchBehindDistance)
                {
                    var previous = WrapPathIndex(index - 1);
                    if (previous == index || previous == _pathIndex)
                        break;
                    travelled += Vector3.Distance(_path[index], _path[previous]);
                    index = previous;
                    ConsiderPathIndex(index, position, ref best, ref bestScore);
                }
            }
            _pathIndex = best;
            distance = Vector3.Distance(_path[best], position);
            return best;
        }

        private void ConsiderPathIndex(int index, Vector3 position, ref int best, ref float bestScore)
        {
            var offset = _path[index] - position;
            var height = offset.y * PathHeightWeight;
            var score = (offset.x * offset.x) + (offset.z * offset.z) + (height * height);
            if (score >= bestScore)
                return;
            bestScore = score;
            best = index;
        }

        private int GetCorridorTarget(Vector3 position, int nearest, float lookAhead)
        {
            var origin = new Vector2(position.x, position.z);
            var target = WrapPathIndex(nearest + 1);
            var index = nearest;
            var travelled = 0f;
            while (travelled < lookAhead)
            {
                var next = WrapPathIndex(index + 1);
                if (next == index || next == nearest)
                    break;
                travelled += Vector3.Distance(_path[index], _path[next]);
                index = next;
                if (!IsChordInsideCorridor(origin, nearest, index))
                    break;
                target = index;
            }
            return target;
        }

        private bool IsChordInsideCorridor(Vector2 origin, int from, int to)
        {
            var end = new Vector2(_path[to].x, _path[to].z);
            var chord = end - origin;
            var chordLengthSquared = chord.sqrMagnitude;
            var limit = PathCorridorWidth * PathCorridorWidth;
            for (var index = WrapPathIndex(from + 1); index != to; index = WrapPathIndex(index + 1))
            {
                var point = new Vector2(_path[index].x, _path[index].z);
                var t = chordLengthSquared > 0.0001f ? Mathf.Clamp01(Vector2.Dot(point - origin, chord) / chordLengthSquared) : 0f;
                if ((origin + (chord * t) - point).sqrMagnitude > limit)
                    return false;
            }
            return true;
        }

        private int WrapPathIndex(int index)
        {
            var count = _path.Count;
            if (_pathClosed)
                return ((index % count) + count) % count;
            return Mathf.Clamp(index, 0, count - 1);
        }

        private int AdvancePath(int index, float distance)
        {
            var travelled = 0f;
            for (var step = 0; step < _path.Count && travelled < distance; step++)
            {
                var next = WrapPathIndex(index + 1);
                if (next == index)
                    break;
                travelled += Vector3.Distance(_path[index], _path[next]);
                index = next;
            }
            return index;
        }

        private Vector3 GetPathTangent(int index)
        {
            var next = WrapPathIndex(index + 1);
            var from = next == index ? _path[WrapPathIndex(index - 1)] : _path[index];
            var to = next == index ? _path[index] : _path[next];
            var tangent = Vector3.ProjectOnPlane(to - from, Vector3.up);
            return tangent.sqrMagnitude > 0.0001f ? tangent.normalized : Vector3.ProjectOnPlane(_car.transform.forward, Vector3.up).normalized;
        }

        private float GetAvoidSteer(float speed, Vector3 up)
        {
            var distance = AvoidDistanceBase + (speed * AvoidSpeedScale);
            var forward = Vector3.ProjectOnPlane(_car.transform.forward, up).normalized;
            if (forward.sqrMagnitude < 0.0001f)
                return 0f;
            var origin = _car.transform.position + (up * 0.5f);
            var mask = _car.GroundMask | (1 << _car.gameObject.layer);
            var left = ProbeObstacle(origin, Quaternion.AngleAxis(-AvoidSideAngle, up) * forward, distance, mask, up);
            var center = ProbeObstacle(origin, forward, distance, mask, up);
            var right = ProbeObstacle(origin, Quaternion.AngleAxis(AvoidSideAngle, up) * forward, distance, mask, up);
            var avoid = (left - right) * AvoidStrength;
            if (center > 0f)
                avoid += (left > right ? 1f : -1f) * center * AvoidStrength;
            return avoid;
        }

        private float ProbeObstacle(Vector3 origin, Vector3 direction, float distance, int mask, Vector3 up)
        {
            var hitCount = Physics.SphereCastNonAlloc(origin, AvoidRadius, direction, AvoidHits, distance, mask, QueryTriggerInteraction.Ignore);
            var nearest = float.MaxValue;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = AvoidHits[i];
                if (hit.collider == null || hit.distance <= 0f || hit.distance >= nearest || hit.collider.transform.IsChildOf(_car.transform))
                    continue;
                if (Vector3.Dot(hit.normal, up) >= AvoidWallUpDot)
                    continue;
                nearest = hit.distance;
            }
            return nearest < distance ? 1f - (nearest / distance) : 0f;
        }

        private void UpdateDrift(bool grounded, float speed, float cornerAngle, float targetAngle, float travelAngle, ref float steer, ref bool boostTap)
        {
            var minimumDriftSpeed = _car.PowerSlideMinimumSpeed * DriftSpeedMargin;
            if (_driftDirection == 0)
            {
                if (!grounded || _hopCooldownTimer > 0f || Mathf.Abs(cornerAngle) < DriftCornerAngle || speed < minimumDriftSpeed)
                    return;
                if (targetAngle * Mathf.Sign(cornerAngle) < DriftEntryTargetAngle || Mathf.Abs(_lateralOffset) > DriftCorridorWidth)
                    return;
                _driftDirection = cornerAngle > 0f ? 1 : -1;
                _driftTimer = 0f;
                _driftStarted = false;
                _boostTarget = Random.Range(BoostChargeMinimum, BoostChargeMaximum);
            }

            _driftTimer += Time.fixedDeltaTime;
            if (!_driftStarted)
            {
                if (_car.PowerSliding)
                {
                    _driftStarted = true;
                }
                else
                {
                    if (_driftTimer > DriftArmTimeout || Mathf.Abs(_lateralOffset) > DriftCorridorWidth)
                    {
                        EndDrift(HopCooldown);
                        return;
                    }
                    if (steer * _driftDirection < DriftEntrySteer)
                        steer = DriftEntrySteer * _driftDirection;
                    return;
                }
            }

            if (!_car.PowerSliding || _driftTimer > DriftMaximumDuration
                || (Mathf.Abs(cornerAngle) < DriftExitAngle && Mathf.Abs(targetAngle) < DriftExitAngle)
                || travelAngle * _driftDirection < -DriftOutsideAngle
                || Mathf.Abs(_lateralOffset) > DriftCorridorWidth)
            {
                EndDrift(HopCooldown);
                return;
            }

            if (IsRampEdgeAhead(speed))
            {
                EndDrift(0f);
                return;
            }

            if (_car.PowerSlideBoostsExhausted)
            {
                var stillCornering = Mathf.Abs(cornerAngle) >= DriftCornerAngle && speed >= minimumDriftSpeed;
                EndDrift(stillCornering ? DriftChainDelay : HopCooldown);
                return;
            }

            if (_car.PowerSlideBoostReady && _car.PowerSlideBoostCharge >= _boostTarget)
            {
                boostTap = !(_driftDirection > 0 ? _leftWasHeld : _rightWasHeld);
                if (boostTap)
                    _boostTarget = Random.Range(BoostChargeMinimum, BoostChargeMaximum);
            }
        }

        private void EndDrift(float hopCooldown)
        {
            _driftDirection = 0;
            _driftTimer = 0f;
            _driftStarted = false;
            _hopCooldownTimer = hopCooldown;
        }

        private bool ShouldHop(bool grounded, float speed)
        {
            if (!grounded || _hopCooldownTimer > 0f || _car.PowerSliding)
                return false;
            return IsRampEdgeAhead(speed);
        }

        private bool IsRampEdgeAhead(float speed)
        {
            if (speed < RampMinimumSpeed)
                return false;
            var transform = _car.transform;
            if (Vector3.Dot(transform.forward, Vector3.up) < Mathf.Sin(RampPitch * Mathf.Deg2Rad))
                return false;
            var travel = Vector3.ProjectOnPlane(_car.Rigidbody.velocity, Vector3.up);
            var forward = travel.sqrMagnitude > 0.01f ? travel.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var ahead = transform.position + (forward * ((speed * RampLookAheadTime) + 1f)) + (Vector3.up * RampProbeHeight);
            return !Physics.Raycast(ahead, Vector3.down, RampProbeHeight + RampProbeDepth, _car.GroundMask, QueryTriggerInteraction.Ignore);
        }

        private void UpdateStuck(bool grounded, float speed, ref bool accelerate, ref bool reverse, ref float steer)
        {
            var dt = Time.fixedDeltaTime;
            if (_reverseTimer > 0f)
            {
                _reverseTimer -= dt;
                accelerate = false;
                reverse = true;
                steer = _reverseSteer;
                return;
            }
            if (grounded && speed < StuckSpeed && !_car.Damaged && !_car.Respawning)
                _stuckTimer += dt;
            else
                _stuckTimer = 0f;
            if (_stuckTimer < StuckTime)
                return;
            _stuckTimer = 0f;
            _reverseTimer = ReverseTime;
            _reverseSteer = steer >= 0f ? -1f : 1f;
            EndDrift(HopCooldown);
        }
    }
}
