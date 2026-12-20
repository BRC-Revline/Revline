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
    public partial class DrivableCar : MonoBehaviour
    {
        private const float RevKartVisualTiltCatchupMaximumSpeed = 720f;
        private const float RevKartVisualTiltSmoothingDistance = 0.5f;
        private const float RevKartVisualTiltMinimumResponse = 12f;
        private Vector3 _visualRoadUp = Vector3.up;
        private bool _visualRoadUpInitialized;
        private float _engineRattlePhase;

        private bool IsWheelVisualTransform(Transform candidate)
        {
            if (candidate == null)
                return false;

            foreach (var wheel in Wheels)
            {
                if (wheel == null || wheel.Mesh == null)
                    continue;

                var wheelVisual = wheel.Mesh.transform;
                if (candidate == wheelVisual || candidate.IsChildOf(wheelVisual))
                    return true;
            }

            return false;
        }
        private bool ContainsWheelVisual(Transform candidate)
        {
            if (candidate == null)
                return false;

            foreach (var wheel in Wheels)
            {
                if (wheel == null || wheel.Mesh == null)
                    continue;

                var wheelVisual = wheel.Mesh.transform;
                if (candidate == wheelVisual || wheelVisual.IsChildOf(candidate))
                    return true;
            }

            return false;
        }
        private bool ContainsDriverSeat(Transform candidate)
        {
            if (candidate == null || DriverSeat == null)
                return false;

            var seat = DriverSeat.transform;
            return candidate == seat || seat.IsChildOf(candidate);
        }
        private bool IsDriverSeatTransform(Transform candidate)
        {
            if (candidate == null || DriverSeat == null)
                return false;

            var seat = DriverSeat.transform;
            return candidate == seat || candidate.IsChildOf(seat);
        }
        private bool IsSafeVisualRoot(Transform candidate)
        {
            if (candidate == null || candidate == transform || candidate == _visualPivot || candidate == _bodyVisualPivot)
                return false;
            if (ContainsDriverSeat(candidate) || ContainsWheelVisual(candidate))
                return false;
            if (candidate.GetComponentInChildren<Rigidbody>(true) != null)
                return false;
            if (candidate.GetComponentInChildren<Collider>(true) != null)
                return false;
            if (candidate.GetComponentInChildren<CarWheel>(true) != null)
                return false;
            return candidate.GetComponentInChildren<Renderer>(true) != null;
        }
        private void CopyRendererSettings(Renderer source, Renderer target)
        {
            target.sharedMaterials = source.sharedMaterials;
            target.shadowCastingMode = source.shadowCastingMode;
            target.receiveShadows = source.receiveShadows;
            target.lightProbeUsage = source.lightProbeUsage;
            target.reflectionProbeUsage = source.reflectionProbeUsage;
            target.probeAnchor = source.probeAnchor;
            target.sortingLayerID = source.sortingLayerID;
            target.sortingOrder = source.sortingOrder;
            target.enabled = source.enabled;
        }
        private bool CreateDetachedVisual(Transform candidate)
        {
            var meshRenderer = candidate.GetComponent<MeshRenderer>();
            var meshFilter = candidate.GetComponent<MeshFilter>();
            var skinnedRenderer = candidate.GetComponent<SkinnedMeshRenderer>();
            if ((meshRenderer == null || meshFilter == null || meshFilter.sharedMesh == null) && (skinnedRenderer == null || skinnedRenderer.sharedMesh == null))
                return false;

            var visualObject = new GameObject(candidate.gameObject.name + " Drift Visual");
            visualObject.layer = candidate.gameObject.layer;
            visualObject.SetActive(candidate.gameObject.activeSelf);
            var visualTransform = visualObject.transform;
            visualTransform.SetParent(candidate.parent, false);
            visualTransform.localPosition = candidate.localPosition;
            visualTransform.localRotation = candidate.localRotation;
            visualTransform.localScale = candidate.localScale;

            if (meshRenderer != null && meshFilter != null && meshFilter.sharedMesh != null)
            {
                var visualFilter = visualObject.AddComponent<MeshFilter>();
                visualFilter.sharedMesh = meshFilter.sharedMesh;
                var visualRenderer = visualObject.AddComponent<MeshRenderer>();
                CopyRendererSettings(meshRenderer, visualRenderer);
                meshRenderer.enabled = false;
            }
            else
            {
                var visualRenderer = visualObject.AddComponent<SkinnedMeshRenderer>();
                visualRenderer.sharedMesh = skinnedRenderer.sharedMesh;
                visualRenderer.bones = skinnedRenderer.bones;
                visualRenderer.rootBone = skinnedRenderer.rootBone;
                visualRenderer.quality = skinnedRenderer.quality;
                visualRenderer.updateWhenOffscreen = skinnedRenderer.updateWhenOffscreen;
                visualRenderer.localBounds = skinnedRenderer.localBounds;
                CopyRendererSettings(skinnedRenderer, visualRenderer);
                skinnedRenderer.enabled = false;
            }

            visualTransform.SetParent(_bodyVisualPivot, true);
            return true;
        }
        private void CollectVisualRoots(Transform candidate, List<Transform> roots)
        {
            if (candidate == null || candidate == transform || candidate == _visualPivot || candidate == _bodyVisualPivot)
                return;
            if (IsDriverSeatTransform(candidate) || IsWheelVisualTransform(candidate))
                return;

            if (IsSafeVisualRoot(candidate))
            {
                roots.Add(candidate);
                return;
            }

            CreateDetachedVisual(candidate);

            var children = new Transform[candidate.childCount];
            for (var i = 0; i < candidate.childCount; i++)
                children[i] = candidate.GetChild(i);

            foreach (var child in children)
                CollectVisualRoots(child, roots);
        }
        private void InitializeVisualHandling()
        {
            _engineRattlePhase = (GetInstanceID() & 1023) * 0.013f;
            var pivotObject = new GameObject("Revline Visual Pivot");
            _visualPivot = pivotObject.transform;
            _visualPivot.SetParent(transform, false);
            _visualPivot.localPosition = Vector3.zero;
            _visualPivot.localRotation = Quaternion.identity;
            _visualPivot.localScale = Vector3.one;

            var bodyPivotObject = new GameObject("Revline Body Visual Pivot");
            _bodyVisualPivot = bodyPivotObject.transform;
            _bodyVisualPivot.SetParent(_visualPivot, false);
            _bodyVisualPivot.localPosition = Vector3.zero;
            _bodyVisualPivot.localRotation = Quaternion.identity;
            _bodyVisualPivot.localScale = Vector3.one;

            var roots = new List<Transform>();
            if (VisualRoot != null)
            {
                CollectVisualRoots(VisualRoot, roots);
            }
            else
            {
                var children = new Transform[transform.childCount];
                for (var i = 0; i < transform.childCount; i++)
                    children[i] = transform.GetChild(i);

                foreach (var child in children)
                    CollectVisualRoots(child, roots);
            }

            foreach (var root in roots)
            {
                if (root != null && root != _visualPivot && root != _bodyVisualPivot && !root.IsChildOf(_bodyVisualPivot))
                    root.SetParent(_bodyVisualPivot, true);
            }

            if (DriverSeat != null && !DriverSeat.transform.IsChildOf(_bodyVisualPivot))
                DriverSeat.transform.SetParent(_bodyVisualPivot, true);

            var wheelBindings = new List<WheelVisualBinding>();
            foreach (var wheel in Wheels)
            {
                if (wheel == null || wheel.Mesh == null)
                    continue;

                var visual = wheel.Mesh.transform;
                var proxyObject = new GameObject(visual.gameObject.name + " Visual Proxy");
                proxyObject.layer = visual.gameObject.layer;
                var proxy = proxyObject.transform;
                proxy.SetParent(visual.parent, false);
                proxy.localPosition = visual.localPosition;
                proxy.localRotation = visual.localRotation;
                proxy.localScale = visual.localScale;
                if (wheel.SkidVisual == null)
                    wheel.SkidVisual = visual;
                if (wheel.SkidVisualRadius <= 0f)
                    wheel.SkidVisualRadius = wheel.MeshRadius;
                visual.SetParent(_visualPivot, true);
                wheel.Mesh = proxyObject;
                wheelBindings.Add(new WheelVisualBinding
                {
                    Wheel = wheel,
                    Visual = visual,
                    Proxy = proxy
                });
            }
            _wheelVisualBindings = wheelBindings.ToArray();
            _visualRoadUp = transform.up.sqrMagnitude > 0.0001f ? transform.up.normalized : Vector3.up;
            _visualRoadUpInitialized = true;
        }
        private Quaternion GetRoadTransitionVisualRotation()
        {
            if (!_isRevKart)
                return Quaternion.identity;

            var targetUp = transform.up.sqrMagnitude > 0.0001f ? transform.up.normalized : Vector3.up;
            if (!_visualRoadUpInitialized)
            {
                _visualRoadUp = targetUp;
                _visualRoadUpInitialized = true;
                return Quaternion.identity;
            }

            if (_respawning || _damageState != DamageState.None || _networkVisualStateActive || AllWheelsOffGround || _genuineLandingThisStep)
            {
                _visualRoadUp = targetUp;
                return Quaternion.identity;
            }

            var maximumSpeed = RevKartVisualTiltCatchupMaximumSpeed;
            var tiltDirection = targetUp - _visualRoadUp;
            var curveSpeed = Rigidbody != null && tiltDirection.sqrMagnitude > 0.00000001f
                ? Mathf.Abs(Vector3.Dot(Rigidbody.velocity, tiltDirection.normalized))
                : 0f;
            var response = Mathf.Max(RevKartVisualTiltMinimumResponse, curveSpeed / RevKartVisualTiltSmoothingDistance);
            var smoothedStep = Vector3.Angle(_visualRoadUp, targetUp) * Mathf.Deg2Rad * (1f - Mathf.Exp(-response * Time.deltaTime));
            _visualRoadUp = Vector3.RotateTowards(
                _visualRoadUp,
                targetUp,
                Mathf.Min(maximumSpeed * Mathf.Deg2Rad * Time.deltaTime, smoothedStep),
                0f).normalized;
            if (Vector3.Angle(_visualRoadUp, targetUp) <= 0.05f)
                _visualRoadUp = targetUp;

            var visualForward = Vector3.ProjectOnPlane(transform.forward, _visualRoadUp);
            if (visualForward.sqrMagnitude < 0.0001f)
                visualForward = Vector3.Cross(transform.right, _visualRoadUp);
            if (visualForward.sqrMagnitude < 0.0001f)
                return Quaternion.identity;

            var visualWorldRotation = Quaternion.LookRotation(visualForward.normalized, _visualRoadUp);
            return Quaternion.Inverse(transform.rotation) * visualWorldRotation;
        }
        private Quaternion GetAirVisualLevelRotation()
        {
            if (!_isRevKart || _airVisualLevelAmount <= 0.0001f)
                return Quaternion.identity;

            var forwardUp = Mathf.Clamp(Vector3.Dot(transform.forward, Vector3.up), -1f, 1f);
            var pitch = Mathf.Asin(forwardUp) * Mathf.Rad2Deg;
            return Quaternion.AngleAxis(pitch * _airVisualLevelAmount, Vector3.right);
        }
        private void GetLandingBoostVisualTransform(out Vector3 position, out Vector3 scale)
        {
            position = Vector3.zero;
            scale = Vector3.one;
            if (_landingBoostSquashTimer <= 0f)
                return;

            var progress = 1f - Mathf.Clamp01(_landingBoostSquashTimer / LandingBoostSquashDuration);
            if (progress < 0.34f)
            {
                var squash = Mathf.SmoothStep(0f, 1f, progress / 0.34f);
                scale = Vector3.Lerp(Vector3.one, new Vector3(1.065f, 0.87f, 1.065f), squash);
                position = Vector3.down * (0.022f * squash);
            }
            else if (progress < 0.68f)
            {
                var stretch = Mathf.SmoothStep(0f, 1f, (progress - 0.34f) / 0.34f);
                scale = Vector3.Lerp(new Vector3(1.065f, 0.87f, 1.065f), new Vector3(0.98f, 1.07f, 0.98f), stretch);
                position = Vector3.Lerp(Vector3.down * 0.022f, Vector3.up * 0.007f, stretch);
            }
            else
            {
                var settle = Mathf.SmoothStep(0f, 1f, (progress - 0.68f) / 0.32f);
                scale = Vector3.Lerp(new Vector3(0.98f, 1.07f, 0.98f), Vector3.one, settle);
                position = Vector3.Lerp(Vector3.up * 0.007f, Vector3.zero, settle);
            }
        }
        private void GetWallImpactTransform(out Vector3 position, out Vector3 scale)
        {
            position = Vector3.zero;
            scale = Vector3.one;
            if (_hardWallImpactSquashTimer <= 0f)
                return;

            var duration = Mathf.Max(0.01f, _hardWallImpactSquashDuration);
            var intensity = Mathf.Clamp(_hardWallImpactSquashIntensity, 0.8f, 1.65f);
            var progress = 1f - Mathf.Clamp01(_hardWallImpactSquashTimer / duration);
            var squashScale = new Vector3(
                1f + (0.17f * intensity),
                1f - (0.10f * intensity),
                1f - (0.30f * intensity));
            var reboundScale = new Vector3(
                1f - (0.035f * intensity),
                1f + (0.065f * intensity),
                1f + (0.15f * intensity));
            var secondaryScale = new Vector3(
                1f + (0.025f * intensity),
                1f - (0.025f * intensity),
                1f - (0.045f * intensity));
            var squashOffset = Vector3.back * (0.075f * intensity);
            var reboundOffset = Vector3.forward * (0.026f * intensity);
            var secondaryOffset = Vector3.back * (0.008f * intensity);
            if (progress < 0.24f)
            {
                var squash = Mathf.SmoothStep(0f, 1f, progress / 0.24f);
                scale = Vector3.Lerp(Vector3.one, squashScale, squash);
                position = Vector3.Lerp(Vector3.zero, squashOffset, squash);
            }
            else if (progress < 0.50f)
            {
                var rebound = Mathf.SmoothStep(0f, 1f, (progress - 0.24f) / 0.26f);
                scale = Vector3.Lerp(squashScale, reboundScale, rebound);
                position = Vector3.Lerp(squashOffset, reboundOffset, rebound);
            }
            else if (progress < 0.72f)
            {
                var secondary = Mathf.SmoothStep(0f, 1f, (progress - 0.50f) / 0.22f);
                scale = Vector3.Lerp(reboundScale, secondaryScale, secondary);
                position = Vector3.Lerp(reboundOffset, secondaryOffset, secondary);
            }
            else
            {
                var settle = Mathf.SmoothStep(0f, 1f, (progress - 0.72f) / 0.28f);
                scale = Vector3.Lerp(secondaryScale, Vector3.one, settle);
                position = Vector3.Lerp(secondaryOffset, Vector3.zero, settle);
            }
        }
        private void LateUpdate()
        {
#if PLUGIN
            if (Core.Instance.IsCorePaused)
                return;
#endif
            if (_visualPivot == null)
                return;

            var visualJumpActive = _networkVisualStateActive ? _networkJumpAnimationActive : _jumpAnimationActive;
            var shouldLevelVisuals = _isRevKart && AllWheelsOffGround && visualJumpActive && _damageState == DamageState.None && !_respawning;
            var hopSlopeVisualLevel = _slopeTakeoffFromHop ? _hopSlopeTakeoffBlend : 1f;
            var targetAirVisualLevel = shouldLevelVisuals ? RevKartAirVisualLevelMaximum * (1f - _nitroFueledPitchVisualRelease) * hopSlopeVisualLevel : 0f;
            var airVisualLevelResponse = targetAirVisualLevel > _airVisualLevelAmount
                ? RevKartAirVisualLevelResponse
                : RevKartAirVisualLevelReturnResponse;
            var airVisualLevelBlend = 1f - Mathf.Exp(-airVisualLevelResponse * Time.deltaTime);
            _airVisualLevelAmount = Mathf.Lerp(_airVisualLevelAmount, targetAirVisualLevel, airVisualLevelBlend);
            var targetJumpStretch = AllowJumpStretch && shouldLevelVisuals ? 1f : 0f;
            var jumpStretchResponse = targetJumpStretch > _jumpStretchAmount
                ? RevKartJumpStretchResponse
                : RevKartJumpStretchReturnResponse;
            _jumpStretchAmount = Mathf.Lerp(_jumpStretchAmount, targetJumpStretch, 1f - Mathf.Exp(-jumpStretchResponse * Time.deltaTime));
            _landingBoostSquashTimer = Mathf.Max(0f, _landingBoostSquashTimer - Time.deltaTime);
            _hardWallImpactSquashTimer = Mathf.Max(0f, _hardWallImpactSquashTimer - Time.deltaTime);

            var targetYaw = 0f;
            var targetTilt = 0f;
            var reversing = ShouldInvertReverseSteering();
            if (_networkVisualStateActive)
            {
                targetYaw = _networkDriftVisualYaw;
                targetTilt = _networkDriftVisualTilt;
                reversing = false;
            }
            else if (Driving && InputEnabled && !_respawning && _powerSlideActive && !reversing)
            {
                var yawMagnitude = Mathf.Abs(_powerSlideVisualYaw);
                var counterSteer = Mathf.InverseLerp(DriftVisualCounterSteerThreshold, 1f, -SteerAxis * _powerSlideDirection);
                var counterSteering = counterSteer > 0f;
                var currentTiltFactor = Mathf.Clamp01(Mathf.Abs(_driftVisualTilt) / DriftVisualTiltAngle);
                if (counterSteering)
                {
                    if (!_driftVisualCounterSteering)
                    {
                        _driftVisualTiltEnvelopeFactor = Mathf.Min(_driftVisualLockedTiltFactor, currentTiltFactor);
                        _driftVisualTiltRising = false;
                    }
                    targetTilt = _powerSlideDirection * DriftVisualTiltAngle * _driftVisualTiltEnvelopeFactor;
                }
                else if (_driftVisualTiltRising)
                {
                    targetTilt = _powerSlideDirection * DriftVisualTiltAngle * _driftVisualLockedTiltFactor;
                    if (currentTiltFactor >= _driftVisualLockedTiltFactor * DriftVisualTiltPeakThreshold)
                    {
                        _driftVisualTiltRising = false;
                        targetTilt = 0f;
                    }
                }
                else
                {
                    targetTilt = 0f;
                }
                _driftVisualCounterSteering = counterSteering;
                targetYaw = _powerSlideDirection * yawMagnitude;
            }
            else
            {
                _driftVisualTiltEnvelopeFactor = 0f;
                _driftVisualTiltRising = false;
                _driftVisualCounterSteering = false;
            }

            if (reversing)
            {
                _driftVisualYaw = 0f;
                _driftVisualTilt = 0f;
                _driftVisualTiltVelocity = 0f;
            }
            else
            {
                var yawResponse = Mathf.Abs(targetYaw) > Mathf.Abs(_driftVisualYaw) ? DriftVisualYawResponse : DriftVisualReturnResponse;
                var yawBlend = 1f - Mathf.Exp(-yawResponse * Time.deltaTime);
                _driftVisualYaw = Mathf.LerpAngle(_driftVisualYaw, targetYaw, yawBlend);
                if (DisableKartTilt)
                {
                    _driftVisualTilt = 0f;
                    _driftVisualTiltVelocity = 0f;
                }
                else
                {
                    var tiltSmoothTime = Mathf.Abs(targetTilt) > Mathf.Abs(_driftVisualTilt)
                        ? DriftVisualTiltEnterSmoothTime
                        : DriftVisualTiltExitSmoothTime;
                    _driftVisualTilt = Mathf.SmoothDampAngle(
                        _driftVisualTilt,
                        targetTilt,
                        ref _driftVisualTiltVelocity,
                        tiltSmoothTime,
                        DriftVisualTiltMaximumSpeed,
                        Time.deltaTime);
                }
            }

            _visualPivot.localRotation = Quaternion.identity;
            _visualPivot.localPosition = Vector3.zero;
            _visualPivot.localScale = Vector3.one;
            var suspensionTravelTotal = 0f;
            var suspensionStrengthTotal = 0f;
            var suspensionWheelCount = 0;
            var frontCompressionTotal = 0f;
            var rearCompressionTotal = 0f;
            var leftCompressionTotal = 0f;
            var rightCompressionTotal = 0f;
            var frontWheelCount = 0;
            var rearWheelCount = 0;
            var leftWheelCount = 0;
            var rightWheelCount = 0;
            if (_isRevKart && !AllWheelsOffGround && !HopTakeoffActive)
            {
                foreach (var wheel in Wheels)
                {
                    if (wheel == null || !wheel.Grounded)
                        continue;
                    var visualDistance = wheel.VisualSuspensionDistance > 0f ? wheel.VisualSuspensionDistance : wheel.CurrentDistance;
                    var suspensionTravel = visualDistance - wheel.RestDistance;
                    var compression = -suspensionTravel;
                    suspensionTravelTotal += suspensionTravel;
                    suspensionStrengthTotal += wheel.Strength;
                    suspensionWheelCount++;
                    var localWheelPosition = transform.InverseTransformPoint(wheel.transform.position);
                    if (localWheelPosition.z >= 0f)
                    {
                        frontCompressionTotal += compression;
                        frontWheelCount++;
                    }
                    else
                    {
                        rearCompressionTotal += compression;
                        rearWheelCount++;
                    }
                    if (localWheelPosition.x >= 0f)
                    {
                        rightCompressionTotal += compression;
                        rightWheelCount++;
                    }
                    else
                    {
                        leftCompressionTotal += compression;
                        leftWheelCount++;
                    }
                }
            }
            var targetBodySuspensionOffset = 0f;
            var targetBodySuspensionPitch = 0f;
            var targetBodySuspensionRoll = 0f;
            if (suspensionWheelCount > 0 && suspensionStrengthTotal > 0f)
            {
                var averageSuspensionTravel = suspensionTravelTotal / suspensionWheelCount;
                suspensionStrengthTotal *= 1f + (PartialGroundSupport * (((float)Wheels.Length / suspensionWheelCount) - 1f));
                var restSuspensionTravel = -(Rigidbody.mass * (GroundGravityAcceleration + (Rigidbody.useGravity ? Physics.gravity.magnitude : 0f)) / suspensionStrengthTotal);
                targetBodySuspensionOffset = Mathf.Clamp(
                    -((averageSuspensionTravel - restSuspensionTravel) * RevKartBodySuspensionFollowAmount),
                    -RevKartBodySuspensionMaximumOffset,
                    RevKartBodySuspensionMaximumOffset);
                if (frontWheelCount > 0 && rearWheelCount > 0)
                {
                    var frontCompression = frontCompressionTotal / frontWheelCount;
                    var rearCompression = rearCompressionTotal / rearWheelCount;
                    targetBodySuspensionPitch = Mathf.Clamp(
                        (frontCompression - rearCompression) * RevKartBodySuspensionPitchDegreesPerMeter,
                        -RevKartBodySuspensionMaximumPitch,
                        RevKartBodySuspensionMaximumPitch);
                }
                if (leftWheelCount > 0 && rightWheelCount > 0)
                {
                    var leftCompression = leftCompressionTotal / leftWheelCount;
                    var rightCompression = rightCompressionTotal / rightWheelCount;
                    targetBodySuspensionRoll = Mathf.Clamp(
                        -(rightCompression - leftCompression) * RevKartBodySuspensionRollDegreesPerMeter,
                        -RevKartBodySuspensionMaximumRoll,
                        RevKartBodySuspensionMaximumRoll);
                }
            }
            var suspensionBlend = 1f - Mathf.Exp(-RevKartBodySuspensionResponse * Time.deltaTime);
            _bodySuspensionOffset = Mathf.Lerp(_bodySuspensionOffset, targetBodySuspensionOffset, suspensionBlend);
            var suspensionTiltSmoothTime = suspensionWheelCount > 0
                ? RevKartBodySuspensionTiltSmoothTime
                : RevKartBodySuspensionTiltReturnSmoothTime;
            _bodySuspensionPitch = Mathf.SmoothDampAngle(
                _bodySuspensionPitch,
                targetBodySuspensionPitch,
                ref _bodySuspensionPitchVelocity,
                suspensionTiltSmoothTime,
                RevKartBodySuspensionTiltMaximumSpeed,
                Time.deltaTime);
            _bodySuspensionRoll = Mathf.SmoothDampAngle(
                _bodySuspensionRoll,
                targetBodySuspensionRoll,
                ref _bodySuspensionRollVelocity,
                suspensionTiltSmoothTime,
                RevKartBodySuspensionTiltMaximumSpeed,
                Time.deltaTime);
            if (_bodyVisualPivot != null)
            {
                var rattleTime = (Time.time * 11f) + _engineRattlePhase;
                var rattleIntensity = 1.15f;
                var rattlePosition = new Vector3(
                    Mathf.Sin(rattleTime * 1.7f) * 0.0006f * rattleIntensity,
                    Mathf.Sin((rattleTime * 2.3f) + 1.3f) * 0.0008f * rattleIntensity,
                    Mathf.Sin((rattleTime * 1.3f) + 2.6f) * 0.0005f * rattleIntensity);
                var rattleRotation = Quaternion.Euler(
                    Mathf.Sin((rattleTime * 2.1f) + 0.7f) * 0.175f * rattleIntensity,
                    Mathf.Sin((rattleTime * 1.9f) + 1.9f) * 0.15f * rattleIntensity,
                    Mathf.Sin((rattleTime * 2.6f) + 3.1f) * 0.175f * rattleIntensity);
                _bodyVisualPivot.localPosition = (Vector3.up * (_bodySuspensionOffset + (RevKartJumpStretchBodyLift * _jumpStretchAmount))) + rattlePosition;
                _bodyVisualPivot.localScale = new Vector3(
                    1f - (RevKartJumpStretchBodySideSquish * _jumpStretchAmount),
                    1f + (RevKartJumpStretchBodyVerticalStretch * _jumpStretchAmount),
                    1f);
                _bodyVisualPivot.localRotation = Quaternion.Euler(_bodySuspensionPitch, 0f, _bodySuspensionRoll) * rattleRotation;
            }
            var targetJumpWheelVisualLift = _isRevKart && _jumpAnimationActive ? RevKartJumpWheelVisualLift : 0f;
            _jumpWheelVisualLift = Mathf.MoveTowards(_jumpWheelVisualLift, targetJumpWheelVisualLift, RevKartJumpWheelVisualLiftSpeed * Time.deltaTime);
            foreach (var binding in _wheelVisualBindings)
            {
                if (binding == null || binding.Visual == null || binding.Proxy == null)
                    continue;
                var wheelSide = 0f;
                if (_jumpStretchAmount > 0.0001f)
                {
                    var lateral = Vector3.Dot(binding.Proxy.position - transform.position, transform.right);
                    wheelSide = lateral > 0.01f ? 1f : lateral < -0.01f ? -1f : 0f;
                }
                binding.Visual.position = binding.Proxy.position + (transform.up * _jumpWheelVisualLift);
                var targetVisualSteerOffset = 0f;
                var targetDriftToeOffset = 0f;
                if (_isRevKart && binding.Wheel != null && binding.Wheel.Steer)
                {
                    var targetVisualSteer = binding.Wheel.SteerAngle * VisualWheelSteerAxis * RevKartVisualWheelSteerMultiplier;
                    targetVisualSteerOffset = Mathf.DeltaAngle(binding.Wheel.VisualSteerAngle, targetVisualSteer);
                    var visualPowerSlideDirection = _networkVisualStateActive
                        ? Mathf.Sign(_networkDriftVisualYaw)
                        : PowerSlideDirection;
                    if (Mathf.Abs(visualPowerSlideDirection) > 0.01f)
                        targetDriftToeOffset = visualPowerSlideDirection * RevKartVisualWheelDriftToeDegrees;
                }
                binding.VisualSteerOffset = Mathf.SmoothDampAngle(
                    binding.VisualSteerOffset,
                    targetVisualSteerOffset,
                    ref binding.VisualSteerVelocity,
                    RevKartVisualWheelSteerSmoothTime,
                    RevKartVisualWheelSteerMaximumSpeed,
                    Time.deltaTime);
                binding.DriftToeOffset = Mathf.SmoothDampAngle(
                    binding.DriftToeOffset,
                    targetDriftToeOffset,
                    ref binding.DriftToeVelocity,
                    RevKartVisualWheelDriftToeSmoothTime,
                    RevKartVisualWheelDriftToeMaximumSpeed,
                    Time.deltaTime);
                var totalVisualSteer = binding.VisualSteerOffset + binding.DriftToeOffset;
                binding.Visual.rotation = Quaternion.AngleAxis(totalVisualSteer, transform.up) * binding.Proxy.rotation;
                if (wheelSide != 0f)
                    binding.Visual.rotation = Quaternion.AngleAxis(wheelSide * RevKartJumpStretchWheelCamber * _jumpStretchAmount, transform.forward) * binding.Visual.rotation;
            }
            Vector3 damagePosition;
            Quaternion damageRotation;
            Vector3 damageScale;
            GetDamageVisualTransform(out damagePosition, out damageRotation, out damageScale);
            Vector3 landingBoostPosition;
            Vector3 landingBoostScale;
            GetLandingBoostVisualTransform(out landingBoostPosition, out landingBoostScale);
            Vector3 hardWallImpactPosition;
            Vector3 hardWallImpactScale;
            GetWallImpactTransform(out hardWallImpactPosition, out hardWallImpactScale);
            Vector3 fastFallPosition;
            Vector3 fastFallScale;
            GetFastFallVisualTransform(out fastFallPosition, out fastFallScale);
            _visualPivot.localPosition = damagePosition + landingBoostPosition + hardWallImpactPosition + fastFallPosition;
            _visualPivot.localScale = Vector3.Scale(Vector3.Scale(Vector3.Scale(damageScale, landingBoostScale), hardWallImpactScale), fastFallScale);
            var tractionWobbleRotation = Quaternion.identity;
            if (AllowPowerslideSpinout && !_networkVisualStateActive && _powerSlideActive && _powerSlideWobbleIntensity > 0f)
            {
                var wobbleAmplitude = Mathf.Lerp(DriftVisualTractionWobbleMinimumYaw, DriftVisualTractionWobbleMaximumYaw, _powerSlideWobbleIntensity);
                var wobbleYaw = Mathf.Sin(_powerSlideVisualWobblePhase) * wobbleAmplitude;
                tractionWobbleRotation = Quaternion.Euler(0f, wobbleYaw, 0f);
            }
            _visualPivot.localRotation = GetRoadTransitionVisualRotation() * GetAirVisualLevelRotation() * damageRotation * Quaternion.Euler(0f, _driftVisualYaw, _driftVisualTilt) * tractionWobbleRotation;
            foreach (var binding in _wheelVisualBindings)
            {
                if (binding == null || binding.Visual == null || binding.Wheel == null)
                    continue;

                var wheel = binding.Wheel;
                var referenceNormal = wheel.Grounded && wheel.GroundNormal.sqrMagnitude > 0.0001f
                    ? wheel.GroundNormal.normalized
                    : (_roadFrameNormal.sqrMagnitude > 0.0001f ? _roadFrameNormal.normalized : transform.up);
                RaycastHit visualHit = new RaycastHit();
                var hasVisualContact = !HopTakeoffActive
                    && _jumpWheelVisualLift <= 0.0001f
                    && TryGetVisualWheelContact(binding, referenceNormal, out visualHit);

                var targetOffset = 0f;
                if (hasVisualContact && !DisablePerWheelGroundCorrection)
                {
                    var hitNormal = visualHit.normal.sqrMagnitude > 0.0001f ? visualHit.normal.normalized : referenceNormal;
                    var radius = wheel.SkidVisualRadius > 0f ? wheel.SkidVisualRadius : wheel.MeshRadius;
                    var visibleBottom = binding.Visual.position - (hitNormal * radius);
                    var contactHeight = Vector3.Dot(visibleBottom - visualHit.point, hitNormal);
                    targetOffset = Mathf.Clamp(-contactHeight, -RevKartVisualWheelContactMaximumCorrection, RevKartVisualWheelContactMaximumCorrection);
                }

                var smoothTime = hasVisualContact
                    ? RevKartVisualWheelContactSmoothTime
                    : RevKartVisualWheelContactReturnSmoothTime;
                binding.ContactOffset = Mathf.SmoothDamp(
                    binding.ContactOffset,
                    targetOffset,
                    ref binding.ContactOffsetVelocity,
                    smoothTime,
                    RevKartVisualWheelContactMaximumSpeed,
                    Time.deltaTime);

                if (Mathf.Abs(binding.ContactOffset) > 0.00001f)
                    binding.Visual.position += referenceNormal * binding.ContactOffset;

                if (hasVisualContact)
                {
                    var hitNormal = visualHit.normal.sqrMagnitude > 0.0001f ? visualHit.normal.normalized : referenceNormal;
                    wheel.VisualGroundPoint = visualHit.point;
                    wheel.VisualGroundNormal = hitNormal;
                    wheel.VisualGrounded = true;
                }
                else
                {
                    var radius = wheel.SkidVisualRadius > 0f ? wheel.SkidVisualRadius : wheel.MeshRadius;
                    wheel.VisualGroundPoint = binding.Visual.position - (referenceNormal * radius);
                    wheel.VisualGroundNormal = referenceNormal;
                    wheel.VisualGrounded = false;
                }
            }
            if (_skidMarks != null)
                _skidMarks.UpdateMarks();
            if (_damageSkidMarks != null)
                _damageSkidMarks.UpdateMarks();
        }
        private bool TryGetVisualWheelContact(WheelVisualBinding binding, Vector3 referenceNormal, out RaycastHit bestHit)
        {
            bestHit = new RaycastHit();
            if (binding == null || binding.Visual == null || binding.Wheel == null)
                return false;

            if (referenceNormal.sqrMagnitude < 0.0001f)
                referenceNormal = transform.up;
            referenceNormal.Normalize();

            var wheel = binding.Wheel;
            var radius = wheel.SkidVisualRadius > 0f ? wheel.SkidVisualRadius : wheel.MeshRadius;
            var startHeight = radius + RevKartVisualWheelProbeStart;
            var origin = binding.Visual.position + (referenceNormal * RevKartVisualWheelProbeStart);
            var distance = startHeight + RevKartVisualWheelProbeExtraDistance;
            var hitCount = Physics.RaycastNonAlloc(
                origin,
                -referenceNormal,
                _revKartVisualWheelProbeHits,
                distance,
                GroundMask,
                QueryTriggerInteraction.Ignore);

            var carRoot = transform.root;
            var bestScore = float.MaxValue;
            var found = false;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _revKartVisualWheelProbeHits[i];
                if (hit.collider == null || hit.collider.transform.root == carRoot || !IsRoadSurfaceNormal(hit.normal))
                    continue;

                var hitNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : referenceNormal;
                var normalPenalty = (1f - Mathf.Clamp01(Vector3.Dot(hitNormal, referenceNormal))) * RevKartVisualWheelNormalPenalty;
                var expectedDistance = Mathf.Max(0f, RevKartVisualWheelProbeStart + radius);
                var distancePenalty = Mathf.Abs(hit.distance - expectedDistance);
                var score = distancePenalty + normalPenalty;
                if (score >= bestScore)
                    continue;

                bestScore = score;
                bestHit = hit;
                found = true;
            }

            return found;
        }
    }
}
