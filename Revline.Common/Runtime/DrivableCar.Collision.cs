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
        private const float WallCrashAudioEpisodeGap = 0.15f;
        private const bool AllowCeilingCrashes = false;
        private const float SpeculativeContactTolerance = 0.02f; // gap still counted as touching
        private const float StepWallProbeDistance = 0.1f;
        private const float StepWallProbeHalfHeight = 0.02f;
        private readonly RaycastHit[] _stepWallProbeHits = new RaycastHit[8];
        private float _lastWallCrashContactTime = -10f;
        private SeamContactModifier.WallNormals _wallNormals;
        private SeamContactModifier.WheelSurfaces _roadSurfaces;
        private float _lastWallCrashSfxContactTime = -10f;

        private const string GlassPaneName = "glassPane";
        private const float PassThroughProbeMargin = 0.1f;
        private static readonly List<Collider> _passThroughColliders = new List<Collider>();
        private static readonly List<Collider> _pushedJunkColliders = new List<Collider>();
        private static readonly List<Collider> _wallrunColliders = new List<Collider>();
        private static readonly HashSet<int> _glassPaneColliderIds = new HashSet<int>();
        private static int _cachedPassThroughSceneSignature = int.MinValue;
        private static int _passThroughLayerMask;
        private readonly Collider[] _passThroughProbeHits = new Collider[16];
        private Bounds _passThroughProbeLocalBounds;
        private bool _passThroughProbeBoundsResolved;

        private static void RefreshPassThroughRegistry()
        {
            var sceneSignature = GetTrackSegmentSceneSignature();
            if (_cachedPassThroughSceneSignature == sceneSignature)
                return;
            _cachedPassThroughSceneSignature = sceneSignature;
            _passThroughColliders.Clear();
            _pushedJunkColliders.Clear();
            _glassPaneColliderIds.Clear();
            _wallrunColliders.Clear();
            _passThroughLayerMask = 1 << Layers.Junk;
            var colliders = Resources.FindObjectsOfTypeAll<Collider>();
            for (var i = 0; i < colliders.Length; i++)
            {
                var collider = colliders[i];
                if (collider == null || collider.isTrigger || !collider.gameObject.scene.IsValid())
                    continue;
                if (collider.gameObject.layer == Layers.Wallrun)
                {
                    _wallrunColliders.Add(collider);
                    continue;
                }
                var junk = collider.gameObject.layer == Layers.Junk;
                var glass = IsGlassPaneCollider(collider);
                if (!junk && !glass)
                    continue;
                if (glass)
                {
                    _glassPaneColliderIds.Add(collider.GetInstanceID());
                    _passThroughColliders.Add(collider);
                }
                else
                    _pushedJunkColliders.Add(collider);
                _passThroughLayerMask |= 1 << collider.gameObject.layer;
            }
            SeamContactModifier.SetPassThroughSurfaces(_passThroughColliders, _pushedJunkColliders);
            SeamContactModifier.SetWallSurfaces(_wallrunColliders);
        }

        private void KnockJunk(Collider hit)
        {
            var junkHolder = hit.GetComponentInParent<JunkHolder>();
            if (junkHolder != null)
            {
                if (!junkHolder.moved)
                    junkHolder.FallApart(hit.ClosestPoint(Rigidbody.worldCenterOfMass), false);
                return;
            }
            var junk = hit.GetComponentInParent<Junk>();
            if (junk != null && junk.junkBehaviour != null)
                junk.FallApart(junk.interactOn != Junk.Interact.ON_HITBOX);
        }


#if PLUGIN
        private void TryHitVendingMachine(Collider hit)
        {
            if (hit == null || !CarController.CanInteract || _previousVelocity.magnitude < 5f || CarController.Instance == null || CarController.Instance.CurrentCar != this)
                return;
            var vendingMachine = hit.GetComponentInParent<VendingMachine>();
            if (vendingMachine == null || vendingMachine.state != VendingMachine.State.NONE)
                return;
            if (vendingMachine.rewards.Length > vendingMachine.rewardCount && vendingMachine.RewardIsValid(vendingMachine.rewardCount))
                vendingMachine.SetState(VendingMachine.State.SHAKE);
            else
                vendingMachine.SetState(VendingMachine.State.EMPTY_SHAKE);
        }
#endif

        private static bool IsGlassPaneCollider(Collider collider)
        {
            if (collider.gameObject.name.IndexOf(GlassPaneName, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            for (var current = collider.transform; current != null; current = current.parent)
            {
                var breakable = current.GetComponent<BreakableObject>();
                if (breakable == null)
                    continue;
                return current.gameObject.name.IndexOf(GlassPaneName, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return false;
        }


        private void ResolvePassThroughProbeBounds()
        {
            _passThroughProbeBoundsResolved = true;
            if (_powerSlideSolidColliders == null || _powerSlideSolidColliders.Length == 0)
                CachePowerSlideSolidColliders();
            var hasBounds = false;
            var localBounds = new Bounds();
            for (var i = 0; i < _powerSlideSolidColliders.Length; i++)
            {
                var collider = _powerSlideSolidColliders[i];
                if (collider == null)
                    continue;
                Bounds colliderLocalBounds;
                if (collider is BoxCollider box)
                    colliderLocalBounds = new Bounds(box.center, box.size);
                else if (collider is SphereCollider sphere)
                    colliderLocalBounds = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                else if (collider is CapsuleCollider capsule)
                {
                    var size = Vector3.one * (capsule.radius * 2f);
                    size[Mathf.Clamp(capsule.direction, 0, 2)] = Mathf.Max(capsule.height, capsule.radius * 2f);
                    colliderLocalBounds = new Bounds(capsule.center, size);
                }
                else if (collider is MeshCollider meshCollider && meshCollider.sharedMesh != null)
                    colliderLocalBounds = meshCollider.sharedMesh.bounds;
                else
                    continue;

                var extents = colliderLocalBounds.extents;
                for (var corner = 0; corner < 8; corner++)
                {
                    var offset = new Vector3(
                        (corner & 1) == 0 ? -extents.x : extents.x,
                        (corner & 2) == 0 ? -extents.y : extents.y,
                        (corner & 4) == 0 ? -extents.z : extents.z);
                    var point = transform.InverseTransformPoint(collider.transform.TransformPoint(colliderLocalBounds.center + offset));
                    if (!hasBounds)
                    {
                        localBounds = new Bounds(point, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                        localBounds.Encapsulate(point);
                }
            }

            _passThroughProbeLocalBounds = hasBounds ? localBounds : new Bounds(Vector3.up * 0.5f, new Vector3(1.2f, 1f, 2f));

        }

        private void UpdatePassThroughBreaking()
        {
            RefreshPassThroughRegistry();
            if (_passThroughLayerMask == 0 || Rigidbody == null)
                return;
            if (!_passThroughProbeBoundsResolved)
                ResolvePassThroughProbeBounds();

            var lookahead = transform.InverseTransformDirection(Rigidbody.velocity) * Time.fixedDeltaTime;
            var lossyScale = transform.lossyScale;
            var localCenter = _passThroughProbeLocalBounds.center;
            var center = transform.TransformPoint(localCenter) + (transform.rotation * (lookahead * 0.5f));
            var extents = Vector3.Scale(_passThroughProbeLocalBounds.extents, lossyScale);
            var halfExtents = new Vector3(
                Mathf.Abs(extents.x) + (Mathf.Abs(lookahead.x) * 0.5f) + PassThroughProbeMargin,
                Mathf.Abs(extents.y) + (Mathf.Abs(lookahead.y) * 0.5f) + PassThroughProbeMargin,
                Mathf.Abs(extents.z) + (Mathf.Abs(lookahead.z) * 0.5f) + PassThroughProbeMargin);
            var hitCount = Physics.OverlapBoxNonAlloc(center, halfExtents, _passThroughProbeHits, transform.rotation, _passThroughLayerMask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _passThroughProbeHits[i];
                _passThroughProbeHits[i] = null;
                if (hit == null || !hit.enabled)
                    continue;
                if (_glassPaneColliderIds.Contains(hit.GetInstanceID()))
                {
                    var breakable = hit.GetComponentInParent<BreakableObject>();
                    if (breakable != null)
                        breakable.Break(false);
                }
                else if (hit.gameObject.layer == Layers.Junk)
                    KnockJunk(hit);
            }

        }

        private static bool IsPassThroughCollision(Collision other)
        {
            if (other == null || other.collider == null)
                return false;
            return SeamContactModifier.IsPassThroughSurface(other.collider)
                || SeamContactModifier.IsKartCollider(other.collider)
                || other.collider.gameObject.layer == Layers.Junk
                || other.gameObject.layer == Layers.Junk;
        }

        private bool BeginWallCrashAudioEpisode()
        {
            var isContinuing = Time.fixedTime - _lastWallCrashContactTime <= WallCrashAudioEpisodeGap;
            _lastWallCrashContactTime = Time.fixedTime;
            return !isContinuing;
        }

        private void RefreshWallCrashAudioEpisode()
        {
            _lastWallCrashContactTime = Time.fixedTime;
            if (Time.fixedTime - _lastWallCrashSfxContactTime <= WallCrashAudioEpisodeGap)
                _lastWallCrashSfxContactTime = Time.fixedTime;
        }

        private void OnCrash(float force, Vector3 point, Vector3 normal)
        {
            if (DJMaskAkuAkuActive)
                return;
            if (force < 4f)
                return;
            if (_crashAudioCooldown > 0f)
                return;

            if (CarResources.Instance == null || _oneShotAudioSource == null)
                return;

            var crashSFX = CarResources.Instance.GetCrashSFX();
            if (crashSFX == null)
                return;

            _oneShotAudioSource.Play(crashSFX);
            _crashAudioCooldown = 0.5f;

        }

        private int FindWallContact(Collision other, out float impactSpeed)
        {
            impactSpeed = 0f;
            var wallIndex = -1;
            if (other == null)
                return wallIndex;

            for (var index = 0; index < other.contactCount; index++)
            {
                var contact = other.GetContact(index);
                if (!IsWallContact(contact))
                    continue;

                var normal = contact.normal.normalized;
                _wallNormals.Add(normal);
                var contactImpactSpeed = Mathf.Max(-Vector3.Dot(_previousVelocity, normal), -Vector3.Dot(_expectedPostStepVelocity, normal));
                if (wallIndex >= 0 && contactImpactSpeed <= impactSpeed)
                    continue;
                wallIndex = index;
                impactSpeed = contactImpactSpeed;
            }
            return wallIndex;
        }

        private bool IsWallContact(ContactPoint contact)
        {
            var normal = contact.normal;
            if (normal.sqrMagnitude < 0.0001f)
                return false;
            normal.Normalize();
            var forcedBonkWall = contact.otherCollider != null && TrackToolboxLookup.Get(contact.otherCollider.transform).ForcedBonkWall;
            if (!forcedBonkWall && IsRoadContact(contact.point, normal)) // roads, steps and road curves aren't walls
                return false;
            if (!forcedBonkWall && HasFloorReference && SeamContactModifier.PushesIntoRoad(contact.point - (normal * contact.separation), normal, _groundContactPoint, _groundContactNormal, GetUnderBodyHeight()))
                return false;
            // speculative contacts further than the kart travels this step never touch, they aren't walls
            var touching = contact.separation <= (Mathf.Abs(Vector3.Dot(_previousVelocity, normal)) * Time.fixedDeltaTime) + SpeculativeContactTolerance;
            if (forcedBonkWall)
            {
                _wallNormals.Add(normal);
                return touching;
            }

            var upAngle = Vector3.Angle(normal, Vector3.up);
            if (!AllowCeilingCrashes && upAngle >= WallCeilingMinimumAngle)
                return false;
            if (upAngle < WallGroundedMinimumAngle)
                return false;

            if (!_roadFrameHasSupport && upAngle < WallSurfaceMinimumAngle)
                return false;

            return IsWallAboveStepHeight(contact, normal) && touching;
        }

        private bool IsWallAboveStepHeight(ContactPoint contact, Vector3 normal)
        {
            var collider = contact.otherCollider;
            if (collider == null)
                return false;
            var up = HasFloorReference ? _groundContactNormal : Vector3.up;
            var lift = HasFloorReference ? Mathf.Max(0f, StepHeight - Vector3.Dot(contact.point - _groundContactPoint, _groundContactNormal)) : StepHeight;
            var origin = contact.point + (up * lift) + (normal * (StepWallProbeDistance + Mathf.Max(0f, -Vector3.Dot(up * lift, normal))));
            if (!collider.Raycast(new Ray(origin, -normal), out var hit, Vector3.Dot(origin - contact.point, normal) + StepWallProbeDistance)
                || IsDrivableGroundNormal(hit.normal))
                return false;
            _wallNormals.Add(normal);
            return true;
        }

        private void RegisterWallContact(Vector3 normal)
        {
            _wallContactActive = true;
        }

        private void HandleHardWallImpact(Collision other, int wallIndex, float strongestNormalImpactSpeed)
        {
            if (DJMaskAkuAkuActive || wallIndex < 0)
                return;
            if (Time.fixedTime - _lastWallCrashSfxContactTime <= WallCrashAudioEpisodeGap)
                return;

            var previousImpactSpeed = Mathf.Max(_previousVelocity.magnitude, _expectedPostStepVelocity.magnitude);
            // OLD: impact speed predicted from the velocity going in, so ramp/vert contacts that never stopped the kart could bonk
            // NEW: the speed the hit actually took off into the wall this step, like CarJack's crash check uses the real velocity change
            var wallImpulse = Vector3.ProjectOnPlane(other.impulse, HasFloorReference ? _groundContactNormal : Vector3.up);
            var hitImpactSpeed = Mathf.Min(strongestNormalImpactSpeed, Mathf.Abs(Vector3.Dot(wallImpulse, other.GetContact(wallIndex).normal.normalized)) / Rigidbody.mass);
            if (!(previousImpactSpeed >= WallReserveLossMinimumImpactSpeed && hitImpactSpeed >= WallReserveLossMinimumNormalSpeed)
                || float.IsInfinity(previousImpactSpeed) || float.IsInfinity(hitImpactSpeed))
                return;

            if (CarController.Instance != null && CarController.Instance.CurrentCar == this && PlayerData.Instance != null)
            {
                PlayerData.Instance.RecordCrash();
                RevlineChallenges.RecordRaceBonk();
            }

            if (PreventCrashHangtime)
            {
                _eligibleForHangtimeBoost = false;
                _airTime = 0f;
                _hangtimeCancelledByCrash = true;
            }

            var crashed = ReserveFireActive;
            if (crashed)
                ClearReserveFire();

            if (_damageState == DamageState.None && !_respawning)
            {
                crashed = true;
                var referenceSpeed = Mathf.Max(WallReserveLossMinimumImpactSpeed + 1f, NormalMaximumSpeed);
                var speedIntensity = Mathf.Clamp01(Mathf.InverseLerp(WallReserveLossMinimumImpactSpeed, referenceSpeed * 1.15f, previousImpactSpeed));
                var normalIntensity = Mathf.Clamp01(Mathf.InverseLerp(WallReserveLossMinimumNormalSpeed, referenceSpeed, hitImpactSpeed));
                _hardWallImpactSquashIntensity = Mathf.Lerp(0.8f, 1.65f, Mathf.Max(speedIntensity, normalIntensity));
                _hardWallImpactSquashDuration = Mathf.Lerp(HardWallImpactSquashDuration, HardWallImpactSquashMaximumDuration, speedIntensity);
                _hardWallImpactSquashTimer = _hardWallImpactSquashDuration;
                var impactRumbleIntensity = Mathf.Clamp01((_hardWallImpactSquashIntensity - 0.8f) / 0.85f);
                TriggerControllerRumblePulse(Mathf.Lerp(0.72f, 1f, impactRumbleIntensity), Mathf.Lerp(0.88f, 1f, impactRumbleIntensity), Mathf.Lerp(0.09f, 0.14f, impactRumbleIntensity));
            }

            if (!crashed || _respawning)
                return;

            StopPowerSlide();
            PlayCollisionSfx(2f);
            _lastWallCrashSfxContactTime = Time.fixedTime;
        }

        private void InitializeSeamContactModification()
        {
            if (Chassis == null || Rigidbody == null || _seamContactModifier != null)
                return;

            _seamContactModifier = SeamContactModifier.Create(Chassis, Rigidbody);
        }

        private void DisposeSeamContactModification()
        {
            _seamContactModifier?.Dispose();
            _seamContactModifier = null;
        }

        // Seam Fixes
        // OLD: road level only (MaximumFlushSeamPenetration 0.02f)
        // NEW: 1f (center of mass)
        private const float FloorSeamCenterOfMassMargin = 0.05f; // above center of mass, so the body's lower edge is under the line

        private void RegisterStepHeightWall(RaycastHit hit)
        {
            var collider = hit.collider;
            if (collider == null || collider.attachedRigidbody == Rigidbody || SeamContactModifier.IsPassThroughSurface(collider))
                return;
            if (IsRoadContact(hit.point, hit.normal))
            {
                if (collider.Raycast(new Ray(hit.point + (hit.normal * StepWallProbeDistance), -hit.normal), out var faceHit, StepWallProbeDistance * 2f) && IsDrivableGroundNormal(faceHit.normal))
                    _roadSurfaces.Add(faceHit.point, faceHit.normal);
                return;
            }
            _wallNormals.Add(hit.normal);
        }

        private void RegisterStepHeightWalls(Vector3 floorPoint, Vector3 floorNormal)
        {
            if (!_passThroughProbeBoundsResolved)
                ResolvePassThroughProbeBounds();
            var extents = Vector3.Scale(_passThroughProbeLocalBounds.extents, transform.lossyScale);
            var footprint = transform.TransformPoint(_passThroughProbeLocalBounds.center);
            var center = footprint + (floorNormal * (StepHeight + StepWallProbeHalfHeight - Vector3.Dot(footprint - floorPoint, floorNormal)));
            var halfWidth = Mathf.Abs(extents.x);
            var halfExtents = new Vector3(Mathf.Max(0.01f, halfWidth - StepWallProbeDistance), StepWallProbeHalfHeight, Mathf.Max(0.01f, Mathf.Abs(extents.z) - StepWallProbeDistance));
            var velocity = Rigidbody.velocity;
            var speed = velocity.magnitude;
            if (speed > 0.01f)
            {
                var hitCount = Physics.BoxCastNonAlloc(center, halfExtents, velocity / speed, _stepWallProbeHits, transform.rotation, (speed * Time.fixedDeltaTime) + (StepWallProbeDistance * 2f), GroundMask, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < hitCount; i++)
                {
                    if (_stepWallProbeHits[i].distance > 0f)
                        RegisterStepHeightWall(_stepWallProbeHits[i]);
                    _stepWallProbeHits[i] = default;
                }
            }
            var sideDistance = halfWidth + StepWallProbeDistance;
            var sideSpacing = transform.forward * Mathf.Max(0f, Mathf.Abs(extents.z) - StepWallProbeDistance);
            for (var side = -1; side <= 1; side++)
            {
                var origin = center + (sideSpacing * side);
                if (Physics.Raycast(origin, transform.right, out var rightHit, sideDistance, GroundMask, QueryTriggerInteraction.Ignore))
                    RegisterStepHeightWall(rightHit);
                if (Physics.Raycast(origin, -transform.right, out var leftHit, sideDistance, GroundMask, QueryTriggerInteraction.Ignore))
                    RegisterStepHeightWall(leftHit);
            }
        }

        private float GetUnderBodyHeight()
        {
            return GetUnderBodyHeight(_groundContactPoint, _groundContactNormal);
        }

        private float GetUnderBodyHeight(Vector3 floorPoint, Vector3 floorNormal)
        {
            return Mathf.Max(StepHeight, Vector3.Dot(Rigidbody.worldCenterOfMass - floorPoint, floorNormal) + FloorSeamCenterOfMassMargin);
        }

        private bool TryFindAirborneFloor(out RaycastHit hit)
        {
            var velocity = Rigidbody.velocity;
            var speed = velocity.magnitude;
            if (speed > 0.01f && TryFindLandingSurface(velocity / speed, speed * Time.fixedDeltaTime, out hit))
                return true;
            var gravity = _appliedGravityAcceleration + (Rigidbody.useGravity ? Physics.gravity : Vector3.zero);
            var fall = gravity.sqrMagnitude > 0.0001f ? gravity.normalized : Vector3.down;
            return TryFindLandingSurface(fall, Mathf.Max(0f, Vector3.Dot(velocity, fall)) * Time.fixedDeltaTime, out hit);
        }

        private void UpdateFloorEdgeContactState()
        {
            if (_seamContactModifier == null)
                return;
            var active = false;
            var floorPoint = _groundContactPoint;
            var floorNormal = _groundContactNormal;
            var underBodyHeight = 0f;
            var wheelSupported = false;
            _roadSurfaces = default;
            if (_damageState != DamageState.Tumble)
            {
                if (HasFloorReference)
                {
                    active = true;
                    wheelSupported = true;
                    foreach (var wheel in Wheels)
                    {
                        if (wheel.Grounded)
                            _roadSurfaces.Add(wheel.GroundPoint, wheel.GroundNormal);
                    }
                }
                else if (AllWheelsOffGround && TryFindAirborneFloor(out var landing))
                {
                    active = true;
                    floorPoint = landing.point;
                    floorNormal = landing.normal;
                    _roadSurfaces.Add(landing.point, landing.normal);
                }
            }
            if (active)
            {
                underBodyHeight = GetUnderBodyHeight(floorPoint, floorNormal);
                RegisterStepHeightWalls(floorPoint, floorNormal);
            }
            _seamContactModifier.SetFloor(active, floorPoint, floorNormal, underBodyHeight, _wallNormals, _roadSurfaces, wheelSupported);
            _wallNormals = default;
        }

        private void SuppressAirBrakeSurfaceLift(Collision other)
        {
            if (!_airBrakeActive || other == null || other.contactCount == 0 || Rigidbody == null)
                return;

            for (var index = 0; index < other.contactCount; index++)
            {
                var contact = other.GetContact(index);
                var normal = contact.normal;
                if (normal.sqrMagnitude < 0.0001f)
                    continue;

                normal.Normalize();
                if (Vector3.Angle(normal, Vector3.up) < SurfaceAngleLimit)
                    continue;
                if (Vector3.Dot(_previousVelocity, normal) >= -0.05f)
                    continue;

                var planarNormal = Vector3.ProjectOnPlane(normal, Vector3.up);
                if (planarNormal.sqrMagnitude > 0.0001f)
                {
                    planarNormal.Normalize();
                    var lockedInwardSpeed = Vector3.Dot(_airBrakeLockedPlanarVelocity, planarNormal);
                    if (lockedInwardSpeed < 0f)
                        _airBrakeLockedPlanarVelocity -= planarNormal * lockedInwardSpeed;
                }

                var previousVerticalSpeed = Vector3.Dot(_previousVelocity, Vector3.up);
                var currentVerticalSpeed = Vector3.Dot(Rigidbody.velocity, Vector3.up);
                if (currentVerticalSpeed > previousVerticalSpeed)
                    Rigidbody.velocity -= Vector3.up * (currentVerticalSpeed - previousVerticalSpeed);

                return;
            }
        }

        private bool HandleDJMaskAkuAkuWallCollision(Collision other, Vector3 contactPush)
        {
            if (!DJMaskAkuAkuActive || other == null || other.contactCount == 0 || Rigidbody == null)
                return false;

            float impactSpeed;
            if (FindWallContact(other, out impactSpeed) < 0)
                return false;

            UndoContactPush(contactPush);
            _wallContactActive = false;
            _wallContactDuration = 0f;
            return true;
        }

        // road curves turn the kart without braking it, like transport does
        private const float BodyRoadFaceProbeDistance = 0.5f;

        private void PreserveRoadCurveSpeed(Collision other)
        {
            if (Rigidbody == null || other == null || _damageState != DamageState.None || !_roadFrameHasSupport)
                return;
            var velocity = Rigidbody.velocity;
            var speed = velocity.magnitude;
            var expectedSpeed = _expectedPostStepVelocity.magnitude;
            for (var i = 0; i < other.contactCount; i++)
            {
                var contact = other.GetContact(i);
                var normal = contact.normal;
                if (Vector3.Angle(normal, _groundContactNormal) > CrestFollowMaximumAngle // a bend, not the floor itself
                    && Vector3.Dot(_expectedPostStepVelocity, normal) < 0f
                    && IsRoadContact(contact.point, normal))
                {
                    // the body touching road ahead of the wheels is ground for the one target, the real face only, not a seam's edge normal
                    if (contact.separation <= 0f
                        && Physics.Raycast(contact.point + (normal * BodyRoadFaceProbeDistance), -normal, out var faceHit, BodyRoadFaceProbeDistance * 2f, GroundMask, QueryTriggerInteraction.Ignore)
                        && faceHit.collider == other.collider
                        && Vector3.Angle(faceHit.normal, _groundContactNormal) > CrestFollowMaximumAngle
                        && IsRoadContact(faceHit.point, faceHit.normal)
                        && (!_hasBodyRoadContact || Vector3.Dot(_expectedPostStepVelocity, faceHit.normal) < Vector3.Dot(_expectedPostStepVelocity, _bodyRoadContactNormal)))
                    {
                        _bodyRoadContactNormal = faceHit.normal;
                        _hasBodyRoadContact = true;
                    }
                    if (speed < expectedSpeed && speed >= 0.01f && Vector3.Dot(velocity, _expectedPostStepVelocity) > 0f)
                        Rigidbody.velocity = velocity * (Mathf.Min(expectedSpeed, speed + (other.impulse.magnitude / Rigidbody.mass)) / speed);
                    return;
                }
            }
        }

        private const float ContactKnockbackAllowance = 2f;
        // failsafe to actually cap knockback fr fr
        private void ApplyHardVelocityLimit()
        {
            if (!ForceHardVelocityLimit || Rigidbody.isKinematic)
                return;
            var velocity = Rigidbody.velocity;
            var speedSquared = velocity.sqrMagnitude;
            if (float.IsNaN(speedSquared) || float.IsInfinity(speedSquared))
            {
                Rigidbody.velocity = Vector3.zero;
                return;
            }
            var limit = Mathf.Max(GetNormalMaximumSpeed(), CTRMapNormalMaximumSpeed) * HardVelocityLimitMultiplier;
            if (speedSquared > limit * limit)
                Rigidbody.velocity = velocity * (limit / Mathf.Sqrt(speedSquared));
        }

        private Vector3 CapContactKnockback(Collision other)
        {
            if (Rigidbody == null || Rigidbody.isKinematic || Rigidbody.mass <= 0f || other.contactCount == 0)
                return Vector3.zero;
            var impulse = other.impulse;
            var impulseSize = impulse.magnitude;
            if (impulseSize < 0.0001f || float.IsNaN(impulseSize) || float.IsInfinity(impulseSize))
                return Vector3.zero;
            var contactNormal = Vector3.zero;
            var contactPoint = Vector3.zero;
            for (var i = 0; i < other.contactCount; i++)
            {
                var contact = other.GetContact(i);
                contactNormal += contact.normal;
                contactPoint += contact.point;
            }
            var push = impulse / impulseSize;
            if (Vector3.Dot(push, contactNormal) < 0f)
                push = -push;
            var surfaceVelocity = other.rigidbody != null ? other.rigidbody.GetPointVelocity(contactPoint / other.contactCount) : Vector3.zero;
            var approachSpeed = Mathf.Max(0f, Mathf.Max(-Vector3.Dot(_previousVelocity - surfaceVelocity, push), -Vector3.Dot(_expectedPostStepVelocity - surfaceVelocity, push)));
            var allowedSpeed = approachSpeed + Rigidbody.maxDepenetrationVelocity + ContactKnockbackAllowance;
            var pushSpeed = impulseSize / Rigidbody.mass;
            if (pushSpeed > allowedSpeed)
            {
                Rigidbody.velocity -= push * (pushSpeed - allowedSpeed);
                pushSpeed = allowedSpeed;
            }
            return push * pushSpeed;
        }

        private void UndoContactPush(Vector3 contactPush)
        {
            Rigidbody.velocity -= contactPush;
            Rigidbody.angularVelocity = _expectedPostStepAngularVelocity;
        }

        private void OnCollisionStay(Collision other)
        {
            if (IsPassThroughCollision(other))
                return;
            var contactPush = CapContactKnockback(other);
            PreserveRoadCurveSpeed(other);
            if (TryHandleDamageTrigger(other.collider))
                return;
            if (HandleDJMaskAkuAkuWallCollision(other, contactPush))
                return;
            SuppressAirBrakeSurfaceLift(other);
            float wallImpactSpeed;
            var wallIndex = FindWallContact(other, out wallImpactSpeed);
            if (wallIndex >= 0)
            {
                RegisterWallContact(other.GetContact(wallIndex).normal);
                RefreshWallCrashAudioEpisode();
                HandleHardWallImpact(other, wallIndex, wallImpactSpeed);
            }
            if (_scrapeAudio != null)
                _scrapeAudio.OnScrape(other);
        }

        private void OnCollisionEnter(Collision other)
        {
            if (IsPassThroughCollision(other))
                return;
            var contactPush = CapContactKnockback(other);
            PreserveRoadCurveSpeed(other);
            if (HandleDJMaskAkuAkuWallCollision(other, contactPush))
                return;

            SuppressAirBrakeSurfaceLift(other);

            float wallImpactSpeed;
            var wallIndex = FindWallContact(other, out wallImpactSpeed);
            if (wallIndex >= 0)
                RegisterWallContact(other.GetContact(wallIndex).normal);

            var allowWallCrashAudio = wallIndex < 0 || BeginWallCrashAudioEpisode();
            // OLD: any change in velocity or spin, so a ramp or vert turning the kart played the crash sound
            // NEW: speed the hit actually took off this step, same measure as the bonk, turning along a curve keeps speed
            var speedDifference = Mathf.Max(0f, _expectedPostStepVelocity.magnitude - Rigidbody.velocity.magnitude);
            if (other.contactCount > 0 && allowWallCrashAudio)
            {
                var contact = other.GetContact(0);
                OnCrash(speedDifference, contact.point, contact.normal);
            }

            if (TryHandleDamageTrigger(other.collider))
                return;

            var impactVelocity = _previousVelocity.magnitude;
            var breakable = other.gameObject.GetComponent<BreakableObject>();
            if (breakable != null && impactVelocity >= 5f)
            {
                UndoContactPush(contactPush);
                breakable.Break(false);
                return;
            }
#if PLUGIN
            TryHitVendingMachine(other.collider);
#endif
            if (other.gameObject.layer == Layers.Enemies)
            {
                var enemy = other.gameObject.GetComponentInParent<BasicCop>();
                if (enemy != null)
                {
                    UndoContactPush(contactPush);
                    if (impactVelocity >= 5f && enemy.hitBoxResponse.State == EnemyHitResponse.HitResponseState.NONE)
                    {
                        var heading = (enemy.transform.position - transform.position).normalized;
                        enemy.hitBoxResponse.ManualDamage(EnemyHitResponse.HitType.EXPLOSION, heading, impactVelocity * 0.1f, 1f, 2f, 2);
                        TimedCollisionIgnore.Create(other.collider, Chassis.GetComponentInChildren<Collider>(), 1.5f);
                    }
                    return;
                }
            }
            if (other.gameObject.layer == Layers.Junk)
            {
                var junkHolder = other.gameObject.GetComponentInParent<JunkHolder>();
                if (junkHolder != null)
                {
                    if (!junkHolder.moved)
                        UndoContactPush(contactPush);
                    if (other.contactCount > 0)
                        junkHolder.FallApart(other.GetContact(0).point, false);
                    else
                        junkHolder.FallApart(other.collider.ClosestPoint(Rigidbody.position), false);
                    return;
                }
                var junk = other.gameObject.GetComponent<Junk>();
                if (junk)
                {
                    if (junk.rigidBody.isKinematic)
                        UndoContactPush(contactPush);
                    if (junk.interactOn == Junk.Interact.ON_HITBOX)
                        junk.FallApart(false);
                    else
                        junk.FallApart(true);
                }
            }

            HandleHardWallImpact(other, wallIndex, wallImpactSpeed);
        }

    }


}
