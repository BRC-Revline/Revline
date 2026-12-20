using Reptile;
using Revline.AllCityNetwork;
using Revline.TrackToolbox;
using Revline.Common;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class ItemBowlingBomb
    {
        private static readonly List<ItemBowlingBombProjectile> ActiveBombs = new List<ItemBowlingBombProjectile>();
        private static readonly MaterialPropertyBlock BowlingBombTextureBlock = new MaterialPropertyBlock();

        internal static bool TryGetThrowPose(DrivableCar car, out Vector3 position, out Quaternion rotation)
        {
            return TryGetThrowPose(car, false, out position, out rotation);
        }

        internal static bool IsBackwardThrowInputHeld()
        {
            try
            {
                var controller = CarController.Instance;
                var car = controller != null ? controller.CurrentCar : null;
                return car != null && car.ReverseDirectionHeld;
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryGetThrowPose(DrivableCar car, bool backward, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (car == null)
                return false;

            var source = car.VisualEffectRoot != null
                ? car.VisualEffectRoot
                : car.VisualPivot != null ? car.VisualPivot : car.transform;
            if (source == null)
                return false;

            var up = car.transform.up.sqrMagnitude > 0.001f ? car.transform.up.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(car.transform.forward, up);
            if (forward.sqrMagnitude < 0.001f && car.Rigidbody != null)
                forward = Vector3.ProjectOnPlane(car.Rigidbody.velocity, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();
            var visualForward = Vector3.ProjectOnPlane(car.VisualEffectRoot.forward, up);
            if (visualForward.sqrMagnitude > 0.001f)
                forward = visualForward.normalized;

            var direction = backward ? -forward : forward;
            position = source.position + direction * 1.5f + up * 0.55f;
            rotation = Quaternion.LookRotation(direction, up);
            return true;
        }

        internal static void Spawn(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId)
        {
            Vector3 position;
            Quaternion rotation;
            if (!TryGetThrowPose(car, out position, out rotation))
                return;
            SpawnAtPose(car, networkOwnerPlayerId, networkInstanceId, position, rotation);
        }

        internal static void SpawnAtPose(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId, Vector3 position, Quaternion rotation)
        {
            if (car == null)
                return;

            var prefab = RevlineItemAssets.BowlingBombPrefab;
            if (prefab == null)
            {
                Debug.LogWarning("[Revline] BowlingBomb could not load BallPROP from revline-items!!");
                return;
            }

            var item = new GameObject("TumbleTrigger");
            item.transform.position = position;
            item.transform.rotation = rotation;

            var visualOrientationObject = new GameObject("Revline BowlingBomb Visual Orientation");
            visualOrientationObject.transform.SetParent(item.transform, false);
            var visualOrientationRoot = visualOrientationObject.transform;

            var visualSpinObject = new GameObject("Revline BowlingBomb Spin Root");
            visualSpinObject.transform.SetParent(visualOrientationRoot, false);
            var visualSpinRoot = visualSpinObject.transform;

            var visual = Object.Instantiate(prefab, visualSpinRoot, false);
            visual.name = "BallPROP";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = prefab.transform.localScale * 1.4f;
            visual.SetActive(true);

            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            var texture = RevlineItemAssets.GetBowlingBombTexture(networkOwnerPlayerId, networkInstanceId);
            for (var i = 0; i < renderers.Length; i++)
            {
                renderers[i].enabled = true;
                if (texture == null)
                    continue;
                BowlingBombTextureBlock.Clear();
                BowlingBombTextureBlock.SetTexture("_MainTex", texture);
                renderers[i].SetPropertyBlock(BowlingBombTextureBlock);
            }

            var colliders = visual.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < colliders.Length; i++)
                colliders[i].enabled = false;

            var rigidbodies = visual.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < rigidbodies.Length; i++)
            {
                rigidbodies[i].isKinematic = true;
                rigidbodies[i].detectCollisions = false;
            }

            var behaviours = visual.GetComponentsInChildren<MonoBehaviour>(true);
            for (var i = 0; i < behaviours.Length; i++)
                behaviours[i].enabled = false;

            if (renderers.Length == 0)
            {
                Object.Destroy(item);
                Debug.LogWarning("[Revline] BowlingBomb BallPROP contains no renderable mesh!!");
                return;
            }

            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var damageCollider = item.AddComponent<SphereCollider>();
            damageCollider.radius = 0.532f;
            damageCollider.isTrigger = true;

            var animators = visual.GetComponentsInChildren<Animator>(true);
            for (var i = 0; i < animators.Length; i++)
            {
                animators[i].enabled = true;
                animators[i].speed = 0.345f;
            }

            var projectile = item.AddComponent<ItemBowlingBombProjectile>();
            projectile.Initialize(car, body, damageCollider, visualOrientationRoot, visualSpinRoot, rotation * Vector3.forward, rotation * Vector3.up, networkOwnerPlayerId, networkInstanceId);
            ActiveBombs.Add(projectile);
        }

        internal static bool TryDetonate(DrivableCar ownerCar, uint networkInstanceId)
        {
            CleanupActiveBombs();
            for (var i = ActiveBombs.Count - 1; i >= 0; i--)
            {
                var bomb = ActiveBombs[i];
                if (bomb == null || bomb.OwnerCar != ownerCar)
                    continue;
                if (networkInstanceId != 0 && bomb.NetworkInstanceId != networkInstanceId)
                    continue;
                bomb.Detonate(true, true);
                return true;
            }
            return false;
        }

        internal static bool TryDetonateAt(DrivableCar ownerCar, uint networkInstanceId, NetworkItemPlacement placement)
        {
            CleanupActiveBombs();
            for (var i = ActiveBombs.Count - 1; i >= 0; i--)
            {
                var bomb = ActiveBombs[i];
                if (bomb == null || bomb.OwnerCar != ownerCar || bomb.NetworkInstanceId != networkInstanceId)
                    continue;
                if (placement.HasValue)
                    bomb.transform.position = placement.Position;
                bomb.Detonate();
                return true;
            }
            return false;
        }

        internal static bool TryDetonateLatest(DrivableCar ownerCar, out uint networkInstanceId)
        {
            networkInstanceId = 0;
            CleanupActiveBombs();
            for (var i = ActiveBombs.Count - 1; i >= 0; i--)
            {
                var bomb = ActiveBombs[i];
                if (bomb == null || bomb.OwnerCar != ownerCar)
                    continue;
                networkInstanceId = bomb.NetworkInstanceId;
                bomb.Detonate(true, true);
                return true;
            }
            return false;
        }

        internal static void Unregister(ItemBowlingBombProjectile bomb)
        {
            ActiveBombs.Remove(bomb);
        }

        internal static void RemoveAll()
        {
            for (var i = ActiveBombs.Count - 1; i >= 0; i--)
            {
                var bomb = ActiveBombs[i];
                if (bomb != null)
                    Object.Destroy(bomb.gameObject);
            }
            ActiveBombs.Clear();
        }

        private static void CleanupActiveBombs()
        {
            for (var i = ActiveBombs.Count - 1; i >= 0; i--)
            {
                if (ActiveBombs[i] == null)
                    ActiveBombs.RemoveAt(i);
            }
        }
    }

    internal sealed class ItemBowlingBombProjectile : MonoBehaviour
    {
        private const float ManualExplosionRadius = 3.25f;
        private static readonly Collider[] ManualExplosionHits = new Collider[32];
        private static readonly DrivableCar[] ManualExplosionCars = new DrivableCar[16];
        private const float Lifetime = 12f;
        private const float OwnerCollisionMinimumDelay = 0.18f;
        private const float OwnerCollisionMaximumDelay = 0.7f;
        private const float OwnerCollisionClearanceDistance = 1.8f;
        private const float GroundProbeAboveCurrent = 3f;
        private const float GroundProbeBelowCurrent = 2f;
        private const float DeepGroundProbeDistance = 30f;
        private const float GravityAcceleration = 50f;
        private const float MaxFallSpeed = 35f;
        private const float MinimumLandingUpDot = 0.1f;
        private const float MinimumSurfaceContinuityDot = 0.65f;
        private const float MinimumClimbableSurfaceUpDot = 0.24192190f;
        private const float MinimumFlightHeight = 0.35f;
        private const float MaximumFlightHeight = 1.25f;
        private const float DefaultFlightHeight = 0.55f;
        private const float WallSweepRadius = 0.364f;
        private const float VisualSurfaceAlignSpeed = 14f;
        private const float RollVisualSpeed = 740f;
        private const float BowlingBombAudioMaxDistance = 160f;
        private const float BaseSpeedMultiplier = 1.2f;
        private const float LaunchSpeedBoostDuration = 1.5f;
        private const float LaunchSpeedInheritanceAtZero = 0.55f;
        private const float LaunchSpeedInheritanceAtUltra = 0.34f;
        private const float MaximumLaunchSpeedBoostRatio = 0.75f;

        private static readonly Collider[] HazardOverlapHits = new Collider[24];
        private readonly RaycastHit[] _roadHits = new RaycastHit[16];
        private readonly RaycastHit[] _sweepHits = new RaycastHit[16];
        private DrivableCar _ownerCar;
        private Rigidbody _body;
        private SphereCollider _damageCollider;
        private Transform _visualOrientationRoot;
        private Transform _visualSpinRoot;
        private Collider[] _ownerColliders;
        private bool _ownerCollisionIgnored;
        private bool _detonated;
        private bool _carCollisionPending;
        private float _lifetime;
        private bool _isAirborne;
        private float _flightHeight = DefaultFlightHeight;
        private Vector3 _travelForward;
        private Vector3 _airVelocity;
        private Vector3 _visualSurfaceNormal = Vector3.up;
        private float _speed;
        private float _launchSpeedBoost;
        private float _launchSpeedBoostElapsed;
        private float _rollDegrees;
        private ushort _networkOwnerPlayerId;
        private uint _networkInstanceId;
        private AudioSource _oneShotSource;
        private AudioSource _loopSource;

        internal DrivableCar OwnerCar => _ownerCar;
        internal uint NetworkInstanceId => _networkInstanceId;

        internal void Initialize(DrivableCar ownerCar, Rigidbody body, SphereCollider damageCollider, Transform visualOrientationRoot, Transform visualSpinRoot, Vector3 direction, Vector3 up, ushort networkOwnerPlayerId, uint networkInstanceId)
        {
            _ownerCar = ownerCar;
            _body = body;
            _damageCollider = damageCollider;
            _visualOrientationRoot = visualOrientationRoot;
            _visualSpinRoot = visualSpinRoot;
            _networkOwnerPlayerId = networkOwnerPlayerId;
            _networkInstanceId = networkInstanceId;
            _speed = Mathf.Max(1f, ownerCar != null ? ownerCar.SacredMaximumSpeed * BaseSpeedMultiplier : 47.5008f);
            if (ownerCar != null && ownerCar.Rigidbody != null && Vector3.Dot(direction, ownerCar.VisualEffectRoot.forward) >= 0f)
            {
                var launchUp = up.sqrMagnitude > 0.001f ? up.normalized : Vector3.up;
                var ownerSpeed = Vector3.ProjectOnPlane(ownerCar.Rigidbody.velocity, launchUp).magnitude;
                var ultraSpeed = Mathf.Max(0.001f, ownerCar.UltraSacredMaximumSpeed);
                var speedProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ownerSpeed / ultraSpeed));
                var inheritance = Mathf.Lerp(LaunchSpeedInheritanceAtZero, LaunchSpeedInheritanceAtUltra, speedProgress);
                _launchSpeedBoost = Mathf.Min(ownerSpeed * inheritance, _speed * MaximumLaunchSpeedBoostRatio);
            }

            if (up.sqrMagnitude < 0.001f)
                up = Vector3.up;
            else
                up.Normalize();
            _visualSurfaceNormal = up;

            var surfaceDirection = Vector3.ProjectOnPlane(direction, up);
            if (surfaceDirection.sqrMagnitude < 0.001f)
                surfaceDirection = Vector3.ProjectOnPlane(transform.forward, up);
            if (surfaceDirection.sqrMagnitude < 0.001f)
                surfaceDirection = Vector3.forward;
            _travelForward = surfaceDirection.normalized;
            transform.rotation = Quaternion.LookRotation(_travelForward, up);

            Vector3 groundPoint;
            Vector3 groundNormal;
            if (TryGetSurfacePoint(transform.position, up, out groundPoint, out groundNormal))
            {
                _flightHeight = Mathf.Clamp(Vector3.Dot(transform.position - groundPoint, groundNormal), MinimumFlightHeight, MaximumFlightHeight);
                if (groundNormal.sqrMagnitude > 0.001f)
                {
                    _visualSurfaceNormal = groundNormal.normalized;
                    var surfaceForward = Vector3.ProjectOnPlane(_travelForward, _visualSurfaceNormal);
                    if (surfaceForward.sqrMagnitude > 0.001f)
                        _travelForward = surfaceForward.normalized;
                }
            }
            else
            {
                float groundHeight;
                if (TryGetDeepGroundHeight(transform.position, transform.position.y, out groundHeight))
                    _flightHeight = Mathf.Clamp(transform.position.y - groundHeight, MinimumFlightHeight, MaximumFlightHeight);
            }

            SetOwnerCollisionIgnored(true);
            CreateAudioSources();
            PlayLaunchAudio();
        }

        private void FixedUpdate()
        {
            if (_detonated || _body == null)
                return;

            if (TryDetonateFromDamageTrigger())
                return;

            var deltaTime = Time.fixedDeltaTime;
            var launchSpeedBoost = GetLaunchSpeedBoost();
            _launchSpeedBoostElapsed = Mathf.Min(LaunchSpeedBoostDuration, _launchSpeedBoostElapsed + deltaTime);
            var currentPosition = _body.position;
            Vector3 nextPosition;

            if (!_isAirborne)
            {
                var predictedPosition = currentPosition + (_travelForward * ((_speed + launchSpeedBoost) * deltaTime));
                Vector3 surfacePoint;
                Vector3 surfaceNormal;
                if (TryGetContinuousSurface(currentPosition, predictedPosition, _visualSurfaceNormal, out surfacePoint, out surfaceNormal))
                {
                    _visualSurfaceNormal = surfaceNormal.normalized;
                    var surfaceForward = Vector3.ProjectOnPlane(_travelForward, _visualSurfaceNormal);
                    if (surfaceForward.sqrMagnitude > 0.001f)
                        _travelForward = surfaceForward.normalized;
                    nextPosition = surfacePoint + (_visualSurfaceNormal * _flightHeight);
                }
                else
                {
                    _isAirborne = true;
                    _airVelocity = _travelForward * _speed;
                    _airVelocity.y = Mathf.Max(_airVelocity.y - (GravityAcceleration * deltaTime), -MaxFallSpeed);
                    nextPosition = currentPosition + ((_airVelocity + (_travelForward * launchSpeedBoost)) * deltaTime);
                }
            }
            else
            {
                _airVelocity.y = Mathf.Max(_airVelocity.y - (GravityAcceleration * deltaTime), -MaxFallSpeed);
                nextPosition = currentPosition + ((_airVelocity + (_travelForward * launchSpeedBoost)) * deltaTime);

                if (_airVelocity.y <= 0f)
                {
                    Vector3 landingPoint;
                    Vector3 landingNormal;
                    if (TryGetDeepGround(nextPosition, currentPosition.y, out landingPoint, out landingNormal))
                    {
                        var landingPosition = landingPoint + (landingNormal * _flightHeight);
                        if (nextPosition.y <= landingPosition.y)
                        {
                            _visualSurfaceNormal = landingNormal.normalized;
                            var surfaceForward = Vector3.ProjectOnPlane(_airVelocity, _visualSurfaceNormal);
                            if (surfaceForward.sqrMagnitude > 0.001f)
                                _travelForward = surfaceForward.normalized;
                            nextPosition = landingPosition;
                            _airVelocity = Vector3.zero;
                            _isAirborne = false;
                        }
                    }
                }
            }

            RaycastHit wallHit;
            if (TrySweepWall(currentPosition, nextPosition, out wallHit))
            {
                transform.position = wallHit.point;
                RevlineItemTargetNotifier.NotifyDirectHit(wallHit.collider, RevlineItemType.BowlingBomb, wallHit.point, _ownerCar);
                Detonate();
                return;
            }

            var rotationForward = _travelForward;
            if (_isAirborne)
            {
                var horizontalForward = Vector3.ProjectOnPlane(_airVelocity, Vector3.up);
                if (horizontalForward.sqrMagnitude > 0.001f)
                    rotationForward = horizontalForward.normalized;
            }
            var rotationUp = _isAirborne ? Vector3.up : _visualSurfaceNormal;
            if (rotationForward.sqrMagnitude > 0.001f)
                _body.MoveRotation(Quaternion.LookRotation(rotationForward, rotationUp));
            _body.MovePosition(nextPosition);
        }

        private float GetLaunchSpeedBoost()
        {
            if (_launchSpeedBoost <= 0f || _launchSpeedBoostElapsed >= LaunchSpeedBoostDuration)
                return 0f;

            var progress = Mathf.Clamp01(_launchSpeedBoostElapsed / LaunchSpeedBoostDuration);
            return _launchSpeedBoost * (1f - Mathf.SmoothStep(0f, 1f, progress));

        }

        private void Update()
        {
            if (_detonated)
                return;

            _lifetime += Time.deltaTime;
            if (_lifetime >= Lifetime)
            {
                Detonate();
                return;
            }

            UpdateOwnerCollisionProtection();
            UpdateAudioVolume();
        }

        private void LateUpdate()
        {
            if (_detonated)
                return;

            UpdateVisualSurfaceAlignment();
            _rollDegrees = Mathf.Repeat(_rollDegrees + (RollVisualSpeed * Time.deltaTime), 360f);
            if (_visualSpinRoot != null)
                _visualSpinRoot.localRotation = Quaternion.AngleAxis(_rollDegrees, Vector3.right);
        }

        private void UpdateVisualSurfaceAlignment()
        {
            if (_visualOrientationRoot == null)
                return;

            var surfaceUp = _isAirborne ? Vector3.up : (_visualSurfaceNormal.sqrMagnitude > 0.001f ? _visualSurfaceNormal.normalized : Vector3.up);
            var visualForward = Vector3.ProjectOnPlane(transform.forward, surfaceUp);
            if (visualForward.sqrMagnitude <= 0.001f)
                visualForward = Vector3.ProjectOnPlane(_travelForward, surfaceUp);
            if (visualForward.sqrMagnitude <= 0.001f)
                return;

            var targetRotation = Quaternion.LookRotation(visualForward.normalized, surfaceUp);
            var blend = 1f - Mathf.Exp(-VisualSurfaceAlignSpeed * Time.deltaTime);
            _visualOrientationRoot.rotation = Quaternion.Slerp(_visualOrientationRoot.rotation, targetRotation, blend);
        }

        private bool TryGetSurfacePoint(Vector3 referencePosition, Vector3 probeUp, out Vector3 surfacePoint, out Vector3 surfaceNormal)
        {
            surfacePoint = Vector3.zero;
            surfaceNormal = Vector3.up;
            if (probeUp.sqrMagnitude < 0.001f)
                probeUp = Vector3.up;
            else
                probeUp.Normalize();

            var origin = referencePosition + (probeUp * GroundProbeAboveCurrent);
            var groundMask = _ownerCar != null && _ownerCar.GroundMask.value != 0 ? _ownerCar.GroundMask.value : Physics.DefaultRaycastLayers;
            var hitCount = Physics.RaycastNonAlloc(origin, -probeUp, _roadHits, GroundProbeAboveCurrent + GroundProbeBelowCurrent, groundMask, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            var found = false;

            for (var i = 0; i < hitCount; i++)
            {
                var hit = _roadHits[i];
                _roadHits[i] = new RaycastHit();
                var candidate = hit.collider;
                if (!IsRoadCandidate(candidate))
                    continue;
                if (hit.normal.sqrMagnitude < 0.001f || Vector3.Dot(hit.normal.normalized, probeUp) < MinimumSurfaceContinuityDot)
                    continue;
                if (hit.normal.normalized.y < MinimumClimbableSurfaceUpDot)
                    continue;
                if (hit.distance >= bestDistance)
                    continue;

                bestDistance = hit.distance;
                surfacePoint = hit.point;
                surfaceNormal = hit.normal.normalized;
                found = true;
            }

            return found;
        }

        private bool TryGetContinuousSurface(Vector3 currentPosition, Vector3 nextPosition, Vector3 currentNormal, out Vector3 surfacePoint, out Vector3 surfaceNormal)
        {
            var midPoint = Vector3.Lerp(currentPosition, nextPosition, 0.5f);
            Vector3 midSurfacePoint;
            Vector3 midSurfaceNormal;
            if (!TryGetSurfacePoint(midPoint, currentNormal, out midSurfacePoint, out midSurfaceNormal))
            {
                surfacePoint = Vector3.zero;
                surfaceNormal = Vector3.up;
                return false;
            }

            return TryGetSurfacePoint(nextPosition, midSurfaceNormal, out surfacePoint, out surfaceNormal);
        }

        private bool TryGetDeepGroundHeight(Vector3 xzReference, float currentY, out float groundHeight)
        {
            Vector3 groundPoint;
            Vector3 groundNormal;
            var found = TryGetDeepGround(xzReference, currentY, out groundPoint, out groundNormal);
            groundHeight = found ? groundPoint.y : 0f;
            return found;
        }

        private bool TryGetDeepGround(Vector3 xzReference, float currentY, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            groundPoint = Vector3.zero;
            groundNormal = Vector3.up;
            var origin = new Vector3(xzReference.x, currentY + GroundProbeAboveCurrent, xzReference.z);
            var groundMask = _ownerCar != null && _ownerCar.GroundMask.value != 0 ? _ownerCar.GroundMask.value : Physics.DefaultRaycastLayers;
            var hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _roadHits, GroundProbeAboveCurrent + DeepGroundProbeDistance, groundMask, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            var found = false;

            for (var i = 0; i < hitCount; i++)
            {
                var hit = _roadHits[i];
                _roadHits[i] = new RaycastHit();
                var candidate = hit.collider;
                if (!IsRoadCandidate(candidate))
                    continue;
                if (hit.normal.sqrMagnitude < 0.001f || hit.normal.normalized.y < MinimumLandingUpDot)
                    continue;
                if (hit.distance >= bestDistance)
                    continue;

                bestDistance = hit.distance;
                groundPoint = hit.point;
                groundNormal = hit.normal.normalized;
                found = true;
            }

            return found;
        }

        private bool IsRoadCandidate(Collider candidate)
        {
            if (candidate == null || candidate == _damageCollider)
                return false;
            if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                return false;
            if (candidate.GetComponentInParent<DrivableCar>() != null)
                return false;
            if (candidate.GetComponentInParent<ItemVinylProjectile>() != null)
                return false;
            if (candidate.GetComponentInParent<ItemBowlingBombProjectile>() != null)
                return false;
            if (candidate.GetComponentInParent<ItemProximityMine>() != null)
                return false;
            if (candidate.GetComponentInParent<ItemMissile>() != null)
                return false;
            return !ItemHazardInteraction.IsDeathPlaneTrigger(candidate);
        }

        private bool TrySweepWall(Vector3 from, Vector3 to, out RaycastHit wallHit)
        {
            wallHit = new RaycastHit();
            var movement = to - from;
            var distance = movement.magnitude;
            if (distance <= 0.0001f)
                return false;

            var hitCount = Physics.SphereCastNonAlloc(from, WallSweepRadius, movement / distance, _sweepHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            var found = false;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _sweepHits[i];
                _sweepHits[i] = new RaycastHit();
                var candidate = hit.collider;
                if (candidate == null || candidate == _damageCollider)
                    continue;
                if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                    continue;
                if (candidate.GetComponentInParent<DrivableCar>() != null)
                    continue;
                if (candidate.GetComponentInParent<ItemVinylProjectile>() != null)
                    continue;
                if (candidate.GetComponentInParent<ItemBowlingBombProjectile>() != null)
                    continue;
                if (hit.normal.sqrMagnitude < 0.001f)
                    continue;
                if (IsSurfaceContinuation(candidate, hit.normal))
                    continue;
                if (hit.distance >= bestDistance)
                    continue;

                bestDistance = hit.distance;
                wallHit = hit;
                found = true;
            }

            return found;
        }

        private bool IsSurfaceContinuation(Collider candidate, Vector3 surfaceNormal)
        {
            if (candidate == null || surfaceNormal.sqrMagnitude < 0.001f || _visualSurfaceNormal.sqrMagnitude < 0.001f)
                return false;

            var groundMask = _ownerCar != null && _ownerCar.GroundMask.value != 0 ? _ownerCar.GroundMask.value : Physics.DefaultRaycastLayers;
            if ((groundMask & (1 << candidate.gameObject.layer)) == 0)
                return false;

            var normalizedSurface = surfaceNormal.normalized;
            if (normalizedSurface.y < MinimumClimbableSurfaceUpDot)
                return false;

            return Vector3.Dot(normalizedSurface, _visualSurfaceNormal.normalized) >= MinimumSurfaceContinuityDot;
        }

        private bool TryDetonateFromDamageTrigger()
        {
            if (_damageCollider == null || !_damageCollider.enabled)
                return false;

            var hitCount = ItemHazardInteraction.FindOverlappingDamageTriggers(_damageCollider, HazardOverlapHits);
            for (var i = 0; i < hitCount; i++)
            {
                var other = HazardOverlapHits[i];
                HazardOverlapHits[i] = null;
                if (other == null || other == _damageCollider || other.transform == transform || other.transform.IsChildOf(transform))
                    continue;
                if (DrivableCar.TryBreakItemBoxFromProjectile(other, _ownerCar, true))
                    continue;
                var boomBox = other.GetComponentInParent<ItemBoomBox>();
                if (boomBox != null && boomBox.CanBeHitByHazard)
                {
                    boomBox.ExplodeFromHazard();
                    Detonate(false);
                    return true;
                }
                var mine = other.GetComponentInParent<ItemProximityMine>();
                if (mine != null)
                {
                    if (mine.CanBeHitByHazard)
                        mine.DetonateFromHazard();
                    Detonate(false);
                    return true;
                }
                if (!ItemHazardInteraction.IsDamageTrigger(other))
                    continue;

                Detonate();
                return true;
            }

            return false;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryDetonateFromTrigger(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryDetonateFromTrigger(other);
        }

        private void TryDetonateFromTrigger(Collider other)
        {
            if (_detonated || other == null || other == _damageCollider || other.transform == transform || other.transform.IsChildOf(transform))
                return;

            if (DrivableCar.TryBreakItemBoxFromProjectile(other, _ownerCar, true))
                return;

            if (DrivableCar.IsPortalTrigger(other))
            {
                Detonate(false);
                return;
            }

            if (ItemHazardInteraction.IsDeathPlaneTrigger(other))
            {
                Detonate();
                return;
            }

            var hitCar = other.GetComponentInParent<DrivableCar>();
            if (hitCar != null)
            {
                if (ItemBoomBox.TryHandleAttachedIncomingHit(hitCar, _damageCollider))
                    return;
                if (!_carCollisionPending)
                {
                    if (!NetworkController.IsNonAuthoritativeItem(_ownerCar))
                    {
                        var applied = hitCar.TryApplyMissileHit();
                        NetworkController.Instance?.ReportProjectileItemHit(_ownerCar, hitCar, transform.position, NetworkController.ProjectileDamageTumble, applied);
                    }
                    _carCollisionPending = true;
                    Invoke(nameof(DetonateAfterCarCollision), 0.06f);
                }
                return;
            }

            var boomBox = other.GetComponentInParent<ItemBoomBox>();
            if (boomBox != null && boomBox.CanBeHitByHazard)
            {
                boomBox.ExplodeFromHazard();
                Detonate(false);
                return;
            }

            var mine = other.GetComponentInParent<ItemProximityMine>();
            if (mine != null)
            {
                if (mine.CanBeHitByHazard)
                    mine.DetonateFromHazard();
                Detonate(false);
                return;
            }

            if (other.GetComponentInParent<ItemMissile>() != null || ItemHazardInteraction.IsDamageTrigger(other))
                Detonate();
        }

        private void OnRevlineKartDamageTrigger(DrivableCar car)
        {
            if (_detonated || car == null)
                return;

            NetworkController.Instance?.ReportProjectileItemHit(_ownerCar, car, transform.position, NetworkController.ProjectileDamageTumble);
            Detonate();
        }

        private void DetonateAfterCarCollision()
        {
            if (!_detonated)
                Detonate();
        }

        internal void ConsumeFromBoomBoxCollision()
        {
            Detonate(false);
        }

        internal void Detonate(bool playExplosion = true, bool applyManualExplosionRadius = false)
        {
            if (_detonated)
                return;

            _detonated = true;
            ItemBowlingBomb.Unregister(this);
            CancelInvoke(nameof(DetonateAfterCarCollision));
            if (_damageCollider != null)
                _damageCollider.enabled = false;
            if (_body != null)
            {
                _body.detectCollisions = false;
                _body.isKinematic = true;
            }

            var renderers = GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
                renderers[i].enabled = false;

            if (playExplosion && !applyManualExplosionRadius && _networkOwnerPlayerId != 0 && !NetworkController.IsNonAuthoritativeItem(_ownerCar) && OnlineRaceManager.Instance != null && OnlineRaceManager.Instance.RaceActive)
                ItemRouletteHud.BroadcastBowlingBombImpact(_networkInstanceId, transform.position, transform.rotation);

            if (playExplosion)
            {
                ItemProximityMine.SpawnExplosion(transform.position, transform.rotation);
                if (applyManualExplosionRadius)
                {
                    ApplyManualExplosionDamage(transform.position, _ownerCar);
                    RevlineItemTargetNotifier.NotifyExplosion(transform.position, ManualExplosionRadius, RevlineItemType.BowlingBomb, _ownerCar);
                }
            }
            if (_loopSource != null)
                _loopSource.Stop();

            RevlineItemAssets.ResolveVanillaDebugItemAssets();
            var cleanupDelay = 0.05f;
            var clip = playExplosion ? RevlineItemAssets.VanillaMineExplosionClip : null;
            if (_oneShotSource != null && clip != null)
            {
                _oneShotSource.Stop();
                _oneShotSource.PlayOneShot(clip);
                cleanupDelay = Mathf.Max(cleanupDelay, clip.length + 0.05f);
            }

            Destroy(gameObject, cleanupDelay);
        }


        private static void ApplyManualExplosionDamage(Vector3 position, DrivableCar ownerCar)
        {
            var authoritative = !NetworkController.IsNonAuthoritativeItem(ownerCar);
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var count = Physics.OverlapSphereNonAlloc(position, ManualExplosionRadius, ManualExplosionHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var carCount = 0;
            for (var i = 0; i < count; i++)
            {
                var collider = ManualExplosionHits[i];
                ManualExplosionHits[i] = null;
                if (collider == null)
                    continue;

                var boomBox = collider.GetComponentInParent<ItemBoomBox>();
                if (boomBox != null)
                {
                    if (boomBox.CanBeHitByHazard)
                        boomBox.ConsumeFromBowlingBomb();
                    continue;
                }

                var mine = collider.GetComponentInParent<ItemProximityMine>();
                if (mine != null)
                {
                    if (mine.CanBeHitByHazard)
                        mine.ConsumeFromBoomBoxCollision();
                    continue;
                }

                var car = collider.GetComponentInParent<DrivableCar>();
                if (car == null)
                    continue;
                var duplicate = false;
                for (var j = 0; j < carCount; j++)
                {
                    if (ManualExplosionCars[j] == car)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate || carCount >= ManualExplosionCars.Length)
                    continue;
                ManualExplosionCars[carCount++] = car;
            }

            for (var i = 0; i < carCount; i++)
            {
                var car = ManualExplosionCars[i];
                ManualExplosionCars[i] = null;
                if (car == null || !authoritative)
                    continue;
                var applied = car.TryApplyMissileHit();
                if (car != localCar)
                    NetworkController.Instance?.ReportProjectileItemHit(ownerCar, car, position, NetworkController.ProjectileDamageTumble, applied, (byte)RevlineItemType.BowlingBomb);
            }
        }

        private void CreateAudioSources()
        {
            _oneShotSource = gameObject.AddComponent<AudioSource>();
            _oneShotSource.playOnAwake = false;
            _oneShotSource.loop = false;
            ItemMissile.ConfigureWorldAudioSource(_oneShotSource);
            _oneShotSource.maxDistance = BowlingBombAudioMaxDistance;
            _oneShotSource.volume = ItemVinyl.GetAudioVolumeTarget();

            _loopSource = gameObject.AddComponent<AudioSource>();
            _loopSource.playOnAwake = false;
            _loopSource.loop = true;
            ItemMissile.ConfigureWorldAudioSource(_loopSource);
            _loopSource.maxDistance = BowlingBombAudioMaxDistance;
            _loopSource.volume = ItemVinyl.GetAudioVolumeTarget();
        }

        private void PlayLaunchAudio()
        {
            var tossClip = RevlineSfx.Get("bombsweetener");
            if (_oneShotSource != null && tossClip != null)
                _oneShotSource.PlayOneShot(tossClip);

            var tossClip2 = RevlineSfx.Get("bombsweetener2");
            if (_oneShotSource != null && tossClip2 != null)
                _oneShotSource.PlayOneShot(tossClip2);

            var loopClip = RevlineSfx.Get("bombloop");
            if (_loopSource == null || loopClip == null)
                return;

            _loopSource.clip = loopClip;
            _loopSource.Play();
        }

        private void UpdateAudioVolume()
        {
            var targetVolume = ItemVinyl.GetAudioVolumeTarget();
            var step = ItemVinyl.AudioVolumeChangeSpeed * Time.unscaledDeltaTime;
            if (_oneShotSource != null)
                _oneShotSource.volume = Mathf.MoveTowards(_oneShotSource.volume, targetVolume, step);
            if (_loopSource != null)
                _loopSource.volume = Mathf.MoveTowards(_loopSource.volume, targetVolume, step);
        }

        private void SetOwnerCollisionIgnored(bool ignored)
        {
            if (_ownerCar == null || _damageCollider == null)
                return;

            if (_ownerColliders == null)
                _ownerColliders = _ownerCar.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < _ownerColliders.Length; i++)
            {
                var ownerCollider = _ownerColliders[i];
                if (ownerCollider != null)
                    Physics.IgnoreCollision(_damageCollider, ownerCollider, ignored);
            }
            _ownerCollisionIgnored = ignored;
        }

        private void UpdateOwnerCollisionProtection()
        {
            if (!_ownerCollisionIgnored || _lifetime < OwnerCollisionMinimumDelay)
                return;

            var ownerClear = _ownerCar == null
                || Vector3.Distance(_ownerCar.transform.position, transform.position) >= OwnerCollisionClearanceDistance;
            if (!ownerClear && _lifetime < OwnerCollisionMaximumDelay)
                return;

            SetOwnerCollisionIgnored(false);
        }

        private void OnDestroy()
        {
            if (_ownerCollisionIgnored)
                SetOwnerCollisionIgnored(false);
            ItemBowlingBomb.Unregister(this);
        }

    }
}
