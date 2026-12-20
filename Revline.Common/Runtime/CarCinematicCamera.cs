#if PLUGIN
using System;
using System.Collections.Generic;
using Reptile;
using UnityEngine;

namespace Revline.Common
{
    public sealed class CarCinematicCamera : MonoBehaviour
    {
        private const float MedFov = 40f;
        private const float MinTopDownDistance = 3f;
        private const float MaxDistance = 30f;
        private const float CameraRadius = 0.25f;
        private const float MinPreviousCameraDistance = 1f;
        private const float GridExtent = 8f;
        private const float GridSpacing = 2f;
        private const float ShotMinimumDuration = 3f;
        private const float ShotMaximumDuration = 5f;
        private const float LookAheadMinimum = 1f;
        private const float LookAheadMaximum = 3f;
        private const float LookTargetHeight = 1f;
        private const float GroundCameraHeight = 1.5f;
        private const float MedHeightMinimum = 2f;
        private const float MedHeightMaximum = 5f;
        private const float LowShotChanceGrounded = 0.35f;
        private const float LowShotChanceAirborne = 0.2f;
        private const float GroundProbeDistance = 10f;
        private const int ShotAttempts = 3;
        private const float FollowChance = 0.35f;
        private const float OrbitChance = 0.25f;
        private const float TrackPathChance = 0.25f;
        private const float OrbitSpeed = 12f;
        private const float TrackPathCatchUpRate = 0.5f;
        private const float PositionResponse = 4f;
        private const float RotationResponse = 8f;
        private const float BlockedGraceTime = 0.75f;

        private enum ShotMotion
        {
            Static,
            Follow,
            Orbit,
            TrackPath
        }

        private static CarCinematicCamera _instance;
        private static readonly RaycastHit[] ViewHits = new RaycastHit[16];

        private readonly CameraBlocker _blocker = new CameraBlocker();
        private readonly List<Vector3> _candidates = new List<Vector3>();
        private DrivableCar _target;
        private Func<float, Vector3> _predictPosition;
        private Camera _camera;
        private bool _lookAtActive;
        private float _shotEndTime;
        private float _shotStartTime;
        private float _blockedTime;
        private bool _snapRotation;
        private Vector3 _cameraPosition;
        private ShotMotion _motion;
        private Vector3 _motionOffset;
        private float _motionTimeAhead;
        private float _orbitDirection;

        public static bool Active => _instance != null && _instance._target != null;

        public static void Begin(DrivableCar target, Func<float, Vector3> predictPosition)
        {
            if (target == null)
                return;
            if (_instance == null)
            {
                var gameObject = new GameObject("Revline Cinematic Camera");
                DontDestroyOnLoad(gameObject);
                _instance = gameObject.AddComponent<CarCinematicCamera>();
            }
            _instance._target = target;
            _instance._predictPosition = predictPosition;
            _instance._shotEndTime = 0f;
            if (!CarCamera.Blockers.Contains(_instance._blocker))
                CarCamera.Blockers.Add(_instance._blocker);
        }

        public static void End()
        {
            if (_instance == null)
                return;
            _instance.EndLookAt(true);
            _instance._target = null;
            _instance._predictPosition = null;
            CarCamera.Blockers.Remove(_instance._blocker);
        }

        private void OnDestroy()
        {
            CarCamera.Blockers.Remove(_blocker);
            _blocker.Enabled = false;
            if (_instance == this)
                _instance = null;
        }

        private void LateUpdate()
        {
            if (_target == null)
                return;
            var carCamera = CarCamera.Instance;
            if (carCamera == null || carCamera.Target != _target)
            {
                End();
                return;
            }
            if (Core.Instance != null && Core.Instance.IsCorePaused)
                return;
            if (IsOtherBlockerActive())
            {
                EndLookAt(false);
                _shotEndTime = 0f;
                return;
            }
            if (_camera == null || _camera.gameObject != carCamera.gameObject)
                _camera = carCamera.GetComponent<Camera>();
            if (_camera == null)
                return;

            if (Time.time >= _shotEndTime)
                NewShot();
            if (!_lookAtActive)
                return;

            var deltaTime = Time.deltaTime;
            var lookTarget = GetLookTarget(_target.transform.position);
            UpdateShotMotion(deltaTime);
            if (Vector3.Distance(lookTarget, _cameraPosition) >= MaxDistance)
            {
                NewShot();
            }
            else if (!CheckSpot(_cameraPosition, lookTarget))
            {
                _blockedTime += deltaTime;
                if (_blockedTime >= BlockedGraceTime)
                    NewShot();
            }
            else
            {
                _blockedTime = 0f;
            }
            if (!_lookAtActive)
                return;

            var heading = lookTarget - _cameraPosition;
            if (heading.sqrMagnitude < 0.0001f)
                return;
            var desiredRotation = Quaternion.LookRotation(heading.normalized, Vector3.up);
            var rotation = _snapRotation ? desiredRotation : Quaternion.Slerp(_camera.transform.rotation, desiredRotation, 1f - Mathf.Exp(-RotationResponse * deltaTime));
            _snapRotation = false;
            _camera.transform.SetPositionAndRotation(_cameraPosition, rotation);
            _camera.fieldOfView = MedFov;
        }

        private void UpdateShotMotion(float deltaTime)
        {
            if (_motion == ShotMotion.Static)
                return;
            var kartPosition = _target.transform.position;
            Vector3 desired;
            switch (_motion)
            {
                case ShotMotion.Follow:
                    desired = kartPosition + _motionOffset;
                    break;
                case ShotMotion.Orbit:
                    _motionOffset = Quaternion.AngleAxis(OrbitSpeed * _orbitDirection * deltaTime, Vector3.up) * _motionOffset;
                    desired = kartPosition + _motionOffset;
                    break;
                default:
                    var timeAhead = _motionTimeAhead - ((Time.time - _shotStartTime) * TrackPathCatchUpRate);
                    if (timeAhead <= 0f || _predictPosition == null)
                        return;
                    desired = _predictPosition(timeAhead) + _motionOffset;
                    break;
            }
            _cameraPosition = Vector3.Lerp(_cameraPosition, desired, 1f - Mathf.Exp(-PositionResponse * deltaTime));
        }

        private bool IsOtherBlockerActive()
        {
            var blockers = CarCamera.Blockers;
            for (var i = 0; i < blockers.Count; i++)
            {
                if (blockers[i] != _blocker && blockers[i] != null && blockers[i].Enabled)
                    return true;
            }
            return false;
        }

        private void NewShot()
        {
            var duration = UnityEngine.Random.Range(ShotMinimumDuration, ShotMaximumDuration);
            _shotEndTime = Time.time + duration;
            for (var i = 0; i < ShotAttempts; i++)
            {
                if (TryShot())
                    return;
            }
            EndLookAt(true);
        }

        private bool TryShot()
        {
            var height = UnityEngine.Random.Range(MedHeightMinimum, MedHeightMaximum);
            var timeAhead = UnityEngine.Random.Range(LookAheadMinimum, LookAheadMaximum);
            var aheadMed = FindSpot(out var medSpot, height, timeAhead, false);
            var canDoMed = aheadMed || FindSpot(out medSpot, height, 0f, false);

            /*
            var canDoLowCamera = FindSpot(out var lowSpot, height, timeAhead, true) || FindSpot(out lowSpot, height, 0f, true);
            var doLowCamera = false;
            if (canDoLowCamera)
            {
                doLowCamera = UnityEngine.Random.value < (_target.Grounded ? LowShotChanceGrounded : LowShotChanceAirborne);
                if (!canDoMed)
                    doLowCamera = true;
            }
            if (doLowCamera)
            {
                StartLookAt(lowSpot, 0f, ShotMotion.Static);
                return true;
            }
            */

            if (canDoMed)
            {
                StartLookAt(medSpot, aheadMed ? timeAhead : 0f, PickMotion(aheadMed));
                return true;
            }
            return false;
        }

        private ShotMotion PickMotion(bool hasTimeAhead)
        {
            var roll = UnityEngine.Random.value;
            if (roll < FollowChance)
                return ShotMotion.Follow;
            if (roll < FollowChance + OrbitChance)
                return ShotMotion.Orbit;
            if (roll < FollowChance + OrbitChance + TrackPathChance && hasTimeAhead && _predictPosition != null)
                return ShotMotion.TrackPath;
            return ShotMotion.Static;
        }

        private void StartLookAt(Vector3 spot, float timeAhead, ShotMotion motion)
        {
            _cameraPosition = spot;
            _lookAtActive = true;
            _blocker.Enabled = true;
            _shotStartTime = Time.time;
            _blockedTime = 0f;
            _snapRotation = true;
            _motion = motion;
            _motionTimeAhead = timeAhead;
            _orbitDirection = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            _motionOffset = motion == ShotMotion.TrackPath ? spot - _predictPosition(timeAhead) : spot - _target.transform.position;
        }

        private void EndLookAt(bool snapBehindTarget)
        {
            var wasActive = _lookAtActive;
            _lookAtActive = false;
            _blocker.Enabled = false;
            if (!wasActive || !snapBehindTarget)
                return;
            var carCamera = CarCamera.Instance;
            var target = carCamera != null ? carCamera.Target : null;
            if (target == null)
                return;
            var forward = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            var rotation = Quaternion.Euler(carCamera.Pitch, Quaternion.LookRotation(forward, Vector3.up).eulerAngles.y, 0f);
            var focus = target.transform.position + Vector3.up * carCamera.Height;
            var distance = Mathf.Max(carCamera.Radius, carCamera.Distance + carCamera.CameraDistanceAdjustment);
            carCamera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
            carCamera.SetTarget(target);
        }

        private bool FindSpot(out Vector3 spot, float height, float timeAhead, bool onGround)
        {
            var target = GetLookTarget(_target.transform.position);
            var reference = timeAhead > 0f && _predictPosition != null ? GetLookTarget(_predictPosition(timeAhead)) : target;
            if (Vector3.Distance(reference, target) >= MaxDistance)
                reference = target;
            var mask = (int)_target.GroundMask;
            _candidates.Clear();
            for (var x = -GridExtent; x <= GridExtent; x += GridSpacing)
            {
                for (var z = -GridExtent; z <= GridExtent; z += GridSpacing)
                {
                    var position = reference + new Vector3(x, height, z);
                    if (new Vector2(x, z).magnitude < MinTopDownDistance)
                        continue;
                    if (onGround && Physics.Raycast(position, Vector3.down, out var hit, GroundProbeDistance, mask, QueryTriggerInteraction.Ignore))
                        position = hit.point + (Vector3.up * GroundCameraHeight);
                    if (_lookAtActive && Vector3.Distance(position, _cameraPosition) < MinPreviousCameraDistance)
                        continue;
                    if (CheckSpot(position, target))
                        _candidates.Add(position);
                }
            }
            spot = Vector3.zero;
            if (_candidates.Count == 0)
                return false;
            spot = _candidates[UnityEngine.Random.Range(0, _candidates.Count)];
            return true;
        }

        private bool CheckSpot(Vector3 spot, Vector3 lookTarget)
        {
            var mask = (int)_target.GroundMask;
            var previousBackfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                if (Physics.CheckSphere(spot, CameraRadius, mask, QueryTriggerInteraction.Ignore))
                    return false;
                var difference = lookTarget - spot;
                var distance = difference.magnitude - 1f;
                if (distance <= 0f)
                    return true;
                var hitCount = Physics.RaycastNonAlloc(spot, difference.normalized, ViewHits, distance, mask, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < hitCount; i++)
                {
                    var collider = ViewHits[i].collider;
                    if (collider != null && !collider.transform.IsChildOf(_target.transform))
                        return false;
                }
                return true;
            }
            finally
            {
                Physics.queriesHitBackfaces = previousBackfaces;
            }
        }

        private static Vector3 GetLookTarget(Vector3 position)
        {
            return position + (Vector3.up * LookTargetHeight);
        }
    }
}
#endif
