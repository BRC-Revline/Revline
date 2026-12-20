using Revline.Common;
using Revline.AllCityNetwork;
using Revline.TrackToolbox;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;


namespace Revline.Plugin
{
    internal class ItemMissile : MonoBehaviour
    {
        internal static void Spawn()
        {
            var controller = CarController.Instance;
            Spawn(controller != null ? controller.CurrentCar : null);
        }

        internal static void Spawn(DrivableCar car, ushort networkOwnerPlayerId = 0, uint networkInstanceId = 0)
        {
            Vector3 position;
            Quaternion rotation;
            if (!TryGetSpawnPose(car, out position, out rotation))
                return;
            SpawnAtPose(car, position, rotation, networkOwnerPlayerId, networkInstanceId);
        }

        private struct PendingTarget
        {
            public DrivableCar Owner;
            public uint InstanceId;
            public DrivableCar Target;
            public float ExpiresAt;
        }

        private const float PendingTargetLifetime = 3f;
        private static readonly List<ItemMissile> ActiveMissiles = new List<ItemMissile>();
        private static readonly List<PendingTarget> PendingTargets = new List<PendingTarget>();

        private static ItemMissile FindActive(DrivableCar ownerCar, uint networkInstanceId)
        {
            for (var i = ActiveMissiles.Count - 1; i >= 0; i--)
            {
                var missile = ActiveMissiles[i];
                if (missile == null)
                {
                    ActiveMissiles.RemoveAt(i);
                    continue;
                }
                if (missile._ownerCar == ownerCar && missile._networkInstanceId == networkInstanceId)
                    return missile;
            }
            return null;
        }

        internal static bool TryDetonateAt(DrivableCar ownerCar, uint networkInstanceId, NetworkItemPlacement placement)
        {
            if (ownerCar == null || networkInstanceId == 0)
                return true;
            var missile = FindActive(ownerCar, networkInstanceId);
            if (missile == null)
                return false;
            missile.Detonate(true, placement.HasValue ? placement.Position : missile.transform.position);
            return true;
        }

        internal static void LockNetworkTarget(DrivableCar ownerCar, uint networkInstanceId, DrivableCar target)
        {
            if (ownerCar == null || target == null || target == ownerCar || networkInstanceId == 0)
                return;
            var missile = FindActive(ownerCar, networkInstanceId);
            if (missile != null)
            {
                missile.ApplyNetworkTarget(target);
                return;
            }
            var now = Time.unscaledTime;
            for (var i = PendingTargets.Count - 1; i >= 0; i--)
            {
                if (PendingTargets[i].ExpiresAt <= now || PendingTargets[i].Owner == null)
                    PendingTargets.RemoveAt(i);
            }
            PendingTargets.Add(new PendingTarget
            {
                Owner = ownerCar,
                InstanceId = networkInstanceId,
                Target = target,
                ExpiresAt = now + PendingTargetLifetime
            });
        }

        private void ApplyPendingTarget()
        {
            var now = Time.unscaledTime;
            for (var i = PendingTargets.Count - 1; i >= 0; i--)
            {
                var pending = PendingTargets[i];
                if (pending.ExpiresAt <= now || pending.Owner == null)
                {
                    PendingTargets.RemoveAt(i);
                    continue;
                }
                if (pending.Owner != _ownerCar || pending.InstanceId != _networkInstanceId)
                    continue;
                PendingTargets.RemoveAt(i);
                ApplyNetworkTarget(pending.Target);
            }
        }

        private void ApplyNetworkTarget(DrivableCar target)
        {
            if (_detonated || !IsTargetUsable(target) || target == _target)
                return;
            LockTarget(target);
            _followingSpline = TryAcquireSplineRoute();
        }

        internal static bool TryGetSpawnPose(DrivableCar car, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var source = car != null ? car.VisualEffectRoot : null;
            if (source == null && car != null)
                source = car.VisualPivot != null ? car.VisualPivot : car.transform;
            if (source == null || car == null)
                return false;

            var canonical = car.transform;
            var up = canonical.up.sqrMagnitude > 0.001f ? canonical.up.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(canonical.forward, up);
            if (forward.sqrMagnitude < 0.001f && car.Rigidbody != null)
                forward = Vector3.ProjectOnPlane(car.Rigidbody.velocity, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();
            var visualForward = Vector3.ProjectOnPlane(car.VisualEffectRoot.forward, up);
            if (visualForward.sqrMagnitude > 0.001f)
                forward = visualForward.normalized;

            var heightOffset = GetKartHeight(car);
            var groundedSpawnPoint = source.position + (forward * 1.7f);
            float groundHeight;
            var spawnPoint = TryGetSpawnGroundHeight(groundedSpawnPoint, out groundHeight)
                ? new Vector3(groundedSpawnPoint.x, groundHeight + heightOffset, groundedSpawnPoint.z)
                : groundedSpawnPoint + (up * (0.5f + heightOffset));
            if (groundedSpawnPoint.y > spawnPoint.y)
                spawnPoint.y = groundedSpawnPoint.y;
            position = spawnPoint;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        internal static void SpawnAtPose(DrivableCar car, Vector3 spawnPoint, Quaternion rotation, ushort networkOwnerPlayerId = 0, uint networkInstanceId = 0)
        {
            RevlineItemAssets.ResolveVanillaDebugItemAssets();
            var missilePrefab = RevlineItemAssets.MissilePrefab;
            if (missilePrefab == null)
            {
                Debug.LogWarning("[Revline] Missile assets are missing!!");
                return;
            }
            if (car == null)
                return;

            var forward = rotation * Vector3.forward;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();

            var item = new GameObject("Revline Missile");
            item.transform.position = spawnPoint;
            var levelForward = new Vector3(forward.x, 0f, forward.z);
            if (levelForward.sqrMagnitude < 0.001f)
                levelForward = Vector3.forward;
            item.transform.rotation = Quaternion.LookRotation(levelForward.normalized, Vector3.up);

            var visual = Instantiate(missilePrefab);
            visual.name = "Visual";
            var authoredScale = visual.transform.localScale;
            visual.transform.SetParent(item.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = authoredScale * 2f;

            var visualBodies = visual.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < visualBodies.Length; i++)
                Destroy(visualBodies[i]);

            var visualColliders = visual.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < visualColliders.Length; i++)
                Destroy(visualColliders[i]);

            if (item.GetComponentsInChildren<Renderer>(true).Length == 0)
            {
                Destroy(item);
                Debug.LogWarning("[Revline] Missile contains no renderable mesh!!");
                return;
            }

            ItemVisualUtility.PlaceRenderedCenterAt(visual, spawnPoint);

            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var collider = item.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = 0.64f;

            var hazard = item.AddComponent<ItemMissile>();
            hazard._networkOwnerPlayerId = networkOwnerPlayerId;
            hazard._networkInstanceId = networkInstanceId;
            hazard.Initialize(car, body, collider, visual, forward);
            if (networkInstanceId == 0)
                return;
            ActiveMissiles.Add(hazard);
            hazard.ApplyPendingTarget();
        }
        private static bool TryGetSpawnGroundHeight(Vector3 position, out float groundHeight)
        {
            groundHeight = 0f;
            var origin = position + (Vector3.up * GroundProbeAboveCurrent);
            RaycastHit hit;
            if (!Physics.Raycast(origin, Vector3.down, out hit, GroundProbeAboveCurrent + DeepGroundProbeDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.collider == null || hit.collider.GetComponentInParent<DrivableCar>() != null || hit.collider.GetComponentInParent<ItemMissile>() != null)
                return false;

            groundHeight = hit.point.y;
            return true;
        }

        private sealed class RouteData
        {
            public Vector3[] Samples;
            public bool Closed;
        }

        private const float DirectLockDistance = 55f;
        private const float TargetSearchDistance = 140f;
        private const float TargetScanInterval = 0.18f;
        private const float SplineStuckCheckDuration = 1.5f;
        private const float SplineStuckProgressEpsilon = 1.5f;
        private const float OwnerCollisionMinimumDelay = 0.15f;
        private const float OwnerCollisionMaximumDelay = 1.0f;
        private const float OwnerCollisionClearanceDistance = 2.25f;
        private const float HomingTurnSpeed = 594f;
        private const float SplineTurnSpeed = 468f;
        private const float MinimumTurnSpeedFactor = 0.3f;
        private const float MissileSpeedOverUsf = 1.2f;
        private const float LaunchSpeedBoostDuration = 0.75f;
        private const float LaunchSpeedInheritanceAtZero = 0.45f;
        private const float LaunchSpeedInheritanceAtUltra = 0.32f;
        private const float MaximumLaunchSpeedBoostRatio = 0.5f;
        private const float MaximumLifetime = 23f;
        private const float MinimumSplineHeight = 0.95f;
        private const float MaximumSplineHeight = 1.3f;
        private const float SplineAdvanceDistance = 2.5f;
        private const float SplineLookAheadDistance = 10f;
        private const float GroundProbeAboveCurrent = 3f;
        private const float TrackProbeBelowDistance = 6f;
        private const float DeepGroundProbeDistance = 30f;
        private const float GroundFollowSlope = 1.25f;
        private const float SplineMergeLookAheadScale = 3f;
        private const float SplineMergeMaxLookAhead = 45f;
        private const float MinimumGroundUpDot = 0.7f;
        private const float MissileAudioMinDistance = 8f;
        private const float WorldAudioMaxDistance = 55f;
        private const float MissileAudioMaxDistance = 160f;
        private const float MissileFireScale = 0.45f;
        private const float MissileFireRearPadding = 0.04f;
        private const float LockIconMinAlpha = 0f;
        private const float LockIconMaxAlpha = 0.8f;
        private const float LockIconHeightOffset = 0.65f;
        private const float LockIconWorldSize = 1.1f;
        private const float LockIconMinScale = 0.9f;
        private const float LockFlashDistanceFar = 120f;
        private const float LockFlashDistanceNear = 6f;
        private const float LockFlashPeriodFar = 0.6f;
        private const float LockFlashPeriodNear = 0.08f;
        private const float LockWarningDistance = 120f;
        private const float VisualSurfaceAlignSpeed = 14f;
        private const float VisualRollSpeed = 360f;
        private const int TrailCapacity = 64;
        private const float TrailSpacing = 6f;
        private const float TrailReachRadius = 3f;
        private const float TrailJoinRadius = 8f;
        private const float TrailPassDistance = 18f;
        private const float TrailTeleportDistance = 30f;
        private const float TrailDirectHomingDistance = 10f;
        private const float PortalRetriggerCooldown = 0.15f;

        private static bool _lockIconResolved;
        private static Sprite _lockIconSprite;
        private static Material _lockIconOverlayMaterial;

        private static readonly List<RouteData> CachedRoutes = new List<RouteData>();
        private static int _cachedSceneHandle = int.MinValue;
        private static bool _audioResolved;
        private static AudioClip[] _launchClips;
        private static AudioClip[] _hitClips;
        private static AudioClip _loopClip;

        private DrivableCar _ownerCar;
        private DrivableCar _target;
        private DrivableCar _lockedTarget;
        private bool _targetLocked;
        private readonly Vector3[] _trail = new Vector3[TrailCapacity];
        private int _trailHead;
        private int _trailCount;
        private Vector3 _lastTrailPoint;
        private bool _hasTrailPoint;
        private bool _targetInDirectRange;
        private float _directRangeCheckTimer;
        private DrivableCar[] _candidateCars;
        private ushort _networkOwnerPlayerId;
        private uint _networkInstanceId;
        private Collider[] _ownerColliders;
        private Rigidbody _body;
        private SphereCollider _collider;
        private GameObject _visual;
        private Transform _visualOrientationRoot;
        private GameObject _missileFireAnchor;
        private GameObject _missileFire;
        private Material _missileFireMaterial;
        private AudioSource _oneShotSource;
        private AudioSource _loopSource;
        private readonly RaycastHit[] _sweepHits = new RaycastHit[32];
        private readonly RaycastHit[] _roadHits = new RaycastHit[16];
        private readonly Collider[] _overlapHits = new Collider[16];
        private RouteData _route;
        private int _routeIndex;
        private Vector3 _launchForward;
        private float _splineFollowStuckTimer;
        private float _splineBestDistanceToTargetSquared;
        private float _steerHeight;
        private bool _hasSteerHeight;
        private bool _inGap;
        private float _gapHeightOffset;
        private float _speed;
        private float _launchSpeedBoost;
        private float _launchSpeedBoostElapsed;
        private float _splineHeightOffset;
        private float _lifetime;
        private float _targetScanTimer;
        private bool _initialDecisionMade;
        private bool _followingSpline;
        private bool _ownerCollisionIgnored;
        private bool _detonated;
        private GameObject _lockIconObject;
        private SpriteRenderer _lockIconRenderer;
        private float _lockIconBaseScale = 1f;
        private AudioSource _lockWarningSource;
        private float _lockFlashTimer;
        private bool _dangerSfxPlayed;
        private bool _wasLockedOnLocalPlayer;
        private Vector3 _visualSurfaceNormal = Vector3.up;
        private Quaternion _visualBaseLocalRotation = Quaternion.identity;
        private float _visualRollDegrees;
        private float _portalRetriggerUntil;

        internal void Initialize(DrivableCar ownerCar, Rigidbody body, SphereCollider collider, GameObject visual, Vector3 forward)
        {
            _ownerCar = ownerCar;
            _body = body;
            _collider = collider;
            _visual = visual;
            if (_visual != null)
            {
                var orientationObject = new GameObject("Revline Missile Visual Orientation");
                orientationObject.layer = gameObject.layer;
                _visualOrientationRoot = orientationObject.transform;
                _visualOrientationRoot.SetParent(transform, false);
                _visual.transform.SetParent(_visualOrientationRoot, true);
                _visualBaseLocalRotation = _visual.transform.localRotation;
            }
            _launchForward = forward.sqrMagnitude > 0.001f ? forward.normalized : transform.forward;
            _speed = GetTravelSpeed(ownerCar);
            DrivableCar.OnPortalWarped += HandleTargetPortalWarped;
            if (ownerCar != null && ownerCar.Rigidbody != null)
            {
                var ownerSpeed = new Vector3(ownerCar.Rigidbody.velocity.x, 0f, ownerCar.Rigidbody.velocity.z).magnitude;
                var ultraSpeed = Mathf.Max(0.001f, ownerCar.UltraSacredMaximumSpeed);
                var speedProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ownerSpeed / ultraSpeed));
                var inheritance = Mathf.Lerp(LaunchSpeedInheritanceAtZero, LaunchSpeedInheritanceAtUltra, speedProgress);
                _launchSpeedBoost = Mathf.Min(ownerSpeed * inheritance, _speed * MaximumLaunchSpeedBoostRatio);
            }
            _splineHeightOffset = GetKartHeight(ownerCar);
            _candidateCars = FindObjectsOfType<DrivableCar>();
            CreateMissileFire();
            SetOwnerCollisionIgnored(true);
            ResolveAudio();
            CreateAudioSources();
            PlayLaunchAudio();
        }

        internal static float GetTravelSpeed(DrivableCar ownerCar)
        {
            return Mathf.Max(1f, ownerCar != null ? ownerCar.UltraSacredMaximumSpeed * MissileSpeedOverUsf : 43.2f);
        }

        private void CreateMissileFire()
        {
            if (_visual == null)
                return;

            var anchorObject = new GameObject("Revline Missile Fire Anchor");
            _missileFireAnchor = anchorObject;
            anchorObject.layer = gameObject.layer;
            var fireAnchor = anchorObject.transform;
            fireAnchor.SetParent(_visualOrientationRoot != null ? _visualOrientationRoot : transform, false);
            fireAnchor.localPosition = GetMissileFirePosition();
            fireAnchor.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            fireAnchor.localScale = Vector3.one;

            _missileFire = CarExhaustEffects.CreateT1FireEffect(fireAnchor, gameObject.layer, MissileFireScale, out _missileFireMaterial);
            if (_missileFire == null)
            {
                Destroy(anchorObject);
                _missileFireAnchor = null;
            }
        }

        private Vector3 GetMissileFirePosition()
        {
            var meshFilters = _visual.GetComponentsInChildren<MeshFilter>(true);
            for (var i = 0; i < meshFilters.Length; i++)
            {
                var filter = meshFilters[i];
                if (filter == null || filter.sharedMesh == null)
                    continue;

                var bounds = filter.sharedMesh.bounds;
                var meshRearCenter = new Vector3(bounds.center.x, bounds.center.y, bounds.min.z);
                var worldRearCenter = filter.transform.TransformPoint(meshRearCenter);
                var localRearCenter = transform.InverseTransformPoint(worldRearCenter);
                localRearCenter.z -= MissileFireRearPadding;
                return localRearCenter;
            }

            return new Vector3(0f, 0f, -0.75f - MissileFireRearPadding);
        }

        private static void ResolveAudio()
        {
            if (_audioResolved)
                return;

            _audioResolved = true;
            _launchClips = new[]
            {
                RevlineSfx.Get("missilelaunch1"),
                RevlineSfx.Get("missilelaunch2"),
                RevlineSfx.Get("missilelaunch3")
            };
            _hitClips = new[]
            {
                RevlineSfx.Get("missilehit1"),
                RevlineSfx.Get("missilehit2"),
                RevlineSfx.Get("missilehit3")
            };
            _loopClip = RevlineSfx.Get("missileloop");
        }

        internal static void PrewarmLockWarningResources()
        {
            ResolveLockIcon();
        }

        private void CreateAudioSources()
        {
            _oneShotSource = gameObject.AddComponent<AudioSource>();
            _oneShotSource.playOnAwake = false;
            _oneShotSource.loop = false;
            ConfigureWorldAudioSource(_oneShotSource);
            _oneShotSource.maxDistance = MissileAudioMaxDistance;

            _loopSource = gameObject.AddComponent<AudioSource>();
            _loopSource.playOnAwake = false;
            _loopSource.loop = true;
            ConfigureWorldAudioSource(_loopSource);
            _loopSource.maxDistance = MissileAudioMaxDistance;
        }

        internal static void ConfigureWorldAudioSource(AudioSource source)
        {
            if (source == null)
                return;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = MissileAudioMinDistance;
            source.maxDistance = WorldAudioMaxDistance;
            source.volume = 1f;
            if (Core.Instance != null && Core.Instance.AudioManager != null)
                source.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private void PlayLaunchAudio()
        {
            var launchClip = GetRandomClip(_launchClips);
            if (_oneShotSource != null && launchClip != null)
                _oneShotSource.PlayOneShot(launchClip, 2f);

            if (_loopSource != null && _loopClip != null)
            {
                _loopSource.clip = _loopClip;
                _loopSource.Play();
            }
        }

        private static AudioClip GetRandomClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
                return null;

            var start = UnityEngine.Random.Range(0, clips.Length);
            for (var i = 0; i < clips.Length; i++)
            {
                var clip = clips[(start + i) % clips.Length];
                if (clip != null)
                    return clip;
            }
            return null;
        }

        private void SetOwnerCollisionIgnored(bool ignored)
        {
            if (_ownerCar == null || _collider == null)
                return;

            if (_ownerColliders == null)
                _ownerColliders = _ownerCar.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < _ownerColliders.Length; i++)
            {
                if (_ownerColliders[i] != null)
                    Physics.IgnoreCollision(_collider, _ownerColliders[i], ignored);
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

        private void Update()
        {
            UpdateLockWarning();
        }

        private void LateUpdate()
        {
            UpdateVisualSurfaceAlignment();
            UpdateVisualRoll();
        }

        private void UpdateVisualRoll()
        {
            if (_visual == null)
                return;

            _visualRollDegrees = Mathf.Repeat(_visualRollDegrees + (VisualRollSpeed * Time.deltaTime), 360f);
            _visual.transform.localRotation = _visualBaseLocalRotation * Quaternion.AngleAxis(_visualRollDegrees, Vector3.forward);
        }

        private void UpdateVisualSurfaceAlignment()
        {
            if (_visualOrientationRoot == null)
                return;

            var surfaceUp = _visualSurfaceNormal.sqrMagnitude > 0.001f ? _visualSurfaceNormal.normalized : Vector3.up;
            var visualForward = Vector3.ProjectOnPlane(transform.forward, surfaceUp);
            if (visualForward.sqrMagnitude <= 0.001f)
                visualForward = Vector3.ProjectOnPlane(_launchForward, surfaceUp);
            if (visualForward.sqrMagnitude <= 0.001f)
                return;

            var targetRotation = Quaternion.LookRotation(visualForward.normalized, surfaceUp);
            var blend = 1f - Mathf.Exp(-VisualSurfaceAlignSpeed * Time.deltaTime);
            _visualOrientationRoot.rotation = Quaternion.Slerp(_visualOrientationRoot.rotation, targetRotation, blend);
        }

        private void UpdateLockWarning()
        {
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var hasLocalTarget = !_detonated && localCar != null && _target == localCar && IsTargetUsable(localCar);
            var distance = hasLocalTarget ? FlattenOffset(GetTargetPoint(localCar), transform.position).magnitude : float.MaxValue;
            var locked = hasLocalTarget && distance <= LockWarningDistance;

            if (!locked)
            {
                if (_wasLockedOnLocalPlayer)
                    HideLockWarning();
                _wasLockedOnLocalPlayer = false;
                _dangerSfxPlayed = false;
                return;
            }

            if (!_wasLockedOnLocalPlayer)
            {
                _lockFlashTimer = 0f;
                _dangerSfxPlayed = false;
            }
            _wasLockedOnLocalPlayer = true;

            if (!_dangerSfxPlayed)
            {
                _dangerSfxPlayed = true;
                PlayLockWarningClip("rva-danger", 1f);
            }

            var flashPeriod = GetLockFlashPeriod(distance);
            _lockFlashTimer += Time.deltaTime;
            if (flashPeriod > 0f && _lockFlashTimer >= flashPeriod)
            {
                _lockFlashTimer %= flashPeriod;
                PlayLockWarningClip("missiletargetloop", 1f);
            }

            ResolveLockIcon();
            if (_lockIconSprite == null)
                return;
            ShowLockIcon();

            var flashFraction = flashPeriod > 0f ? _lockFlashTimer / flashPeriod : 0f;
            var flashWave = Mathf.PingPong(flashFraction * 2f, 1f);
            var alpha = Mathf.Lerp(LockIconMaxAlpha, LockIconMinAlpha, flashWave);
            var iconScale = _lockIconBaseScale * Mathf.Lerp(1f, LockIconMinScale, flashWave);

            var carUp = localCar.transform.up.sqrMagnitude > 0.001f ? localCar.transform.up.normalized : Vector3.up;
            var iconCamera = GameplayCamera.instance != null ? GameplayCamera.instance.GetComponent<Camera>() : Camera.main;
            var iconPosition = localCar.transform.position + (carUp * LockIconHeightOffset);
            _lockIconObject.transform.position = iconPosition;
            _lockIconObject.transform.rotation = iconCamera != null ? iconCamera.transform.rotation : Quaternion.identity;
            _lockIconObject.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
            _lockIconRenderer.color = new Color(1f, 1f, 1f, alpha);
        }

        private static float GetLockFlashPeriod(float distance)
        {
            var t = Mathf.InverseLerp(LockFlashDistanceFar, LockFlashDistanceNear, distance);
            return Mathf.Lerp(LockFlashPeriodFar, LockFlashPeriodNear, t);
        }

        private static void ResolveLockIcon()
        {
            if (_lockIconResolved)
                return;
            _lockIconResolved = true;

            var texture = RevlineItemAssets.GetHudTexture("missilelock.png");
            if (texture == null)
                return;
            _lockIconSprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            ResolveLockIconMaterial();
        }

        private static void ResolveLockIconMaterial()
        {
            if (_lockIconOverlayMaterial != null || _lockIconSprite == null)
                return;

            var overlayShader = Shader.Find("UI/Default");
            if (overlayShader == null)
                return;

            _lockIconOverlayMaterial = new Material(overlayShader);
            _lockIconOverlayMaterial.name = "Revline Missile Lock Overlay";
            _lockIconOverlayMaterial.hideFlags = HideFlags.HideAndDontSave;
            _lockIconOverlayMaterial.renderQueue = 4000;
            _lockIconOverlayMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            _lockIconOverlayMaterial.mainTexture = _lockIconSprite.texture;
        }

        private void ShowLockIcon()
        {
            if (_lockIconObject != null)
            {
                if (_lockIconRenderer != null)
                    _lockIconRenderer.enabled = true;
                return;
            }
            if (_lockIconSprite == null)
                return;

            ResolveLockIconMaterial();
            _lockIconObject = new GameObject("Revline Missile Lock Icon");
            _lockIconObject.transform.SetParent(transform, true);
            _lockIconRenderer = _lockIconObject.AddComponent<SpriteRenderer>();
            _lockIconRenderer.sprite = _lockIconSprite;
            _lockIconRenderer.sortingOrder = 5000;
            if (_lockIconOverlayMaterial != null)
                _lockIconRenderer.sharedMaterial = _lockIconOverlayMaterial;
            _lockIconRenderer.color = new Color(1f, 1f, 1f, LockIconMaxAlpha);
            var spriteHeight = _lockIconSprite.bounds.size.y;
            _lockIconBaseScale = spriteHeight > 0f ? LockIconWorldSize / spriteHeight : 1f;
            _lockIconObject.transform.localScale = new Vector3(_lockIconBaseScale, _lockIconBaseScale, _lockIconBaseScale);
        }

        private void HideLockWarning()
        {
            if (_lockIconRenderer != null)
                _lockIconRenderer.enabled = false;
        }

        private void CreateLockWarningAudioSource()
        {
            if (_lockWarningSource != null)
                return;
            _lockWarningSource = gameObject.AddComponent<AudioSource>();
            _lockWarningSource.playOnAwake = false;
            _lockWarningSource.loop = false;
            _lockWarningSource.spatialBlend = 0f;
            _lockWarningSource.volume = 1f;
            if (Core.Instance != null && Core.Instance.AudioManager != null)
                _lockWarningSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private void PlayLockWarningClip(string clipName, float volumeScale)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip == null)
                return;
            CreateLockWarningAudioSource();
            _lockWarningSource.PlayOneShot(clip, volumeScale);
        }

        private void FixedUpdate()
        {
            if (_detonated || _body == null)
                return;

            _lifetime += Time.fixedDeltaTime;
            UpdateOwnerCollisionProtection();
            if (_lifetime >= MaximumLifetime)
            {
                Detonate(true, transform.position);
                return;
            }

            Collider damageTrigger;
            if (TryDamageTriggerOverlap(transform.position, out damageTrigger))
            {
                HandleCollision(damageTrigger, transform.position);
                return;
            }

            if (!_initialDecisionMade)
                MakeInitialTargetDecision();
            else if (!_targetLocked && !NetworkController.IsNonAuthoritativeItem(_ownerCar))
            {
                _targetScanTimer -= Time.fixedDeltaTime;
                if (_targetScanTimer <= 0f)
                {
                    _targetScanTimer = TargetScanInterval;
                    var found = FindBestTarget(transform.forward, TargetSearchDistance);
                    if (found != null)
                        LockTarget(found);
                }
            }

            var desiredDirection = transform.forward;
            var turnSpeed = 0f;
            var unrestrictedHoming = false;
            _hasSteerHeight = false;

            if (_target != null && IsTargetUsable(_target))
            {
                RecordTargetTrail();
                var toTarget = GetTargetPoint(_target) - transform.position;
                unrestrictedHoming = toTarget.sqrMagnitude <= TrailDirectHomingDistance * TrailDirectHomingDistance;
                if (_trailCount == 0 || unrestrictedHoming || IsTargetInDirectRange(toTarget))
                {
                    _followingSpline = false;
                    SetSteerHeight(transform.position.y + toTarget.y);
                    desiredDirection = toTarget;
                    turnSpeed = HomingTurnSpeed;
                }
                else if (_followingSpline)
                {
                    float nearestDistanceSquared;
                    if (TryJoinTrail(out nearestDistanceSquared))
                    {
                        _followingSpline = false;
                        desiredDirection = GetTrailDirection();
                        turnSpeed = HomingTurnSpeed;
                    }
                    else
                    {
                        desiredDirection = GetSplineDirection();
                        turnSpeed = SplineTurnSpeed;
                        UpdateSplineProgressWatchdog(nearestDistanceSquared);
                    }
                }
                else
                {
                    desiredDirection = GetTrailDirection();
                    turnSpeed = HomingTurnSpeed;
                }
            }
            else if (_followingSpline)
            {
                desiredDirection = GetSplineDirection();
                turnSpeed = SplineTurnSpeed;
            }

            var currentForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (currentForward.sqrMagnitude <= 0.001f)
                currentForward = Vector3.forward;
            currentForward.Normalize();

            var nextForward = currentForward;
            var flatDesired = new Vector3(desiredDirection.x, 0f, desiredDirection.z);
            var desiredDistance = flatDesired.magnitude;
            var turnAngle = 0f;
            if (turnSpeed > 0f && flatDesired.sqrMagnitude > 0.001f)
            {
                flatDesired.Normalize();
                if (unrestrictedHoming)
                {
                    nextForward = flatDesired;
                }
                else
                {
                    var currentYaw = Mathf.Atan2(currentForward.x, currentForward.z) * Mathf.Rad2Deg;
                    var desiredYaw = Mathf.Atan2(flatDesired.x, flatDesired.z) * Mathf.Rad2Deg;
                    var deltaYaw = Mathf.DeltaAngle(currentYaw, desiredYaw);
                    turnAngle = Mathf.Abs(deltaYaw);
                    var step = Mathf.Clamp(deltaYaw, -turnSpeed * Time.fixedDeltaTime, turnSpeed * Time.fixedDeltaTime);
                    var nextYaw = (currentYaw + step) * Mathf.Deg2Rad;
                    nextForward = new Vector3(Mathf.Sin(nextYaw), 0f, Mathf.Cos(nextYaw));
                }
            }

            var nextRotation = Quaternion.LookRotation(nextForward, Vector3.up);
            _body.MoveRotation(nextRotation);

            var launchSpeedBoost = 0f;
            if (_launchSpeedBoost > 0f && _launchSpeedBoostElapsed < LaunchSpeedBoostDuration)
            {
                var progress = Mathf.Clamp01(_launchSpeedBoostElapsed / LaunchSpeedBoostDuration);
                launchSpeedBoost = _launchSpeedBoost * (1f - Mathf.SmoothStep(0f, 1f, progress));
                _launchSpeedBoostElapsed = Mathf.Min(LaunchSpeedBoostDuration, _launchSpeedBoostElapsed + Time.fixedDeltaTime);
            }

            var horizontalSpeed = _speed + launchSpeedBoost;
            if (turnAngle > 0.5f)
            {
                var requiredRadius = desiredDistance / (2f * Mathf.Sin(Mathf.Min(turnAngle, 90f) * Mathf.Deg2Rad));
                var turnLimitedSpeed = requiredRadius * turnSpeed * Mathf.Deg2Rad;
                horizontalSpeed = Mathf.Max(Mathf.Min(horizontalSpeed, turnLimitedSpeed), _speed * MinimumTurnSpeedFactor);
            }
            var nextPosition = _body.position + (nextForward * (horizontalSpeed * Time.fixedDeltaTime));

            var currentY = _body.position.y;
            var verticalStep = Mathf.Max(horizontalSpeed, 1f) * GroundFollowSlope * Time.fixedDeltaTime;
            float groundHeight;
            Vector3 groundNormal;
            // yaw only + snap to ground or fall
            if (TryGetLocalGroundHeight(nextPosition, currentY, out groundHeight, out groundNormal))
            {
                _inGap = false;
                var trackHeight = groundHeight + _splineHeightOffset;
                nextPosition.y = trackHeight >= currentY ? trackHeight : Mathf.Max(trackHeight, currentY - verticalStep);
                if (groundNormal.sqrMagnitude > 0.001f)
                    _visualSurfaceNormal = groundNormal.normalized;
            }
            else
            {
                if (!_inGap)
                {
                    _inGap = true;
                    _gapHeightOffset = _hasSteerHeight ? currentY - _steerHeight : 0f;
                }
                _gapHeightOffset = Mathf.MoveTowards(_gapHeightOffset, 0f, verticalStep);
                var gapHeight = _hasSteerHeight ? _steerHeight + _gapHeightOffset : currentY;
                nextPosition.y = Mathf.MoveTowards(currentY, gapHeight, verticalStep);
                _visualSurfaceNormal = Vector3.up;
            }

            if (ItemBoomBox.TryExplodeAlongSegment(_body.position, nextPosition, _collider != null ? _collider.radius : 0.64f, 0.65f))
            {
                Detonate(false, transform.position);
                return;
            }

            Collider sweepCollider;
            Vector3 sweepPoint;
            if (TrySweepCollision(_body.position, nextPosition, out sweepCollider, out sweepPoint))
            {
                HandleCollision(sweepCollider, sweepPoint);
                return;
            }

            Collider overlapCollider;
            if (TryOverlapCollision(nextPosition, out overlapCollider))
            {
                HandleCollision(overlapCollider, nextPosition);
                return;
            }

            _body.MovePosition(nextPosition);
        }


        private void SetSteerHeight(float height)
        {
            _steerHeight = height;
            _hasSteerHeight = true;
        }

        private static Vector3 FlattenOffset(Vector3 to, Vector3 from)
        {
            return new Vector3(to.x - from.x, 0f, to.z - from.z);
        }

        private bool TryGetLocalGroundHeight(Vector3 xzReference, float currentY, out float groundHeight, out Vector3 groundNormal)
        {
            var origin = new Vector3(xzReference.x, currentY + GroundProbeAboveCurrent, xzReference.z);
            return TryFindGroundAlongRay(origin, GroundProbeAboveCurrent + TrackProbeBelowDistance, out groundHeight, out groundNormal);
        }

        private bool TryFindGroundAlongRay(Vector3 origin, float maxDistance, out float groundHeight, out Vector3 groundNormal)
        {
            groundHeight = 0f;
            groundNormal = Vector3.up;
            var groundMask = _ownerCar != null && _ownerCar.GroundMask.value != 0 ? _ownerCar.GroundMask.value : Physics.DefaultRaycastLayers;
            var hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _roadHits, maxDistance, groundMask, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            var found = false;

            for (var i = 0; i < hitCount; i++)
            {
                var hit = _roadHits[i];
                _roadHits[i] = new RaycastHit();
                var candidate = hit.collider;
                if (candidate == null || candidate == _collider)
                    continue;
                if (candidate.GetComponentInParent<ItemMissile>() != null)
                    continue;
                if (candidate.GetComponentInParent<DrivableCar>() != null)
                    continue;
                if (candidate.GetComponentInParent<ItemProximityMine>() != null)
                    continue;
                if (ItemHazardInteraction.IsDeathPlaneTrigger(candidate))
                    continue;
                if (hit.normal.y < MinimumGroundUpDot)
                    continue;
                if (hit.distance >= bestDistance)
                    continue;

                bestDistance = hit.distance;
                groundHeight = hit.point.y;
                groundNormal = hit.normal;
                found = true;
            }

            return found;
        }

        private static float GetKartHeight(DrivableCar car)
        {
            if (car == null)
                return MinimumSplineHeight;

            var root = car.VisualEffectRoot != null ? car.VisualEffectRoot : (car.VisualPivot != null ? car.VisualPivot : car.transform);
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var hasBounds = false;
            var bounds = new Bounds();
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null || !renderer.enabled || (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)))
                    continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return hasBounds ? Mathf.Clamp(bounds.extents.y, MinimumSplineHeight, MaximumSplineHeight) : MinimumSplineHeight;
        }

        private void MakeInitialTargetDecision()
        {
            _initialDecisionMade = true;
            var found = NetworkController.IsNonAuthoritativeItem(_ownerCar) ? null : FindBestTarget(_launchForward, TargetSearchDistance);
            if (found == null)
            {
                _followingSpline = TryAcquireSplineRoute();
                return;
            }

            LockTarget(found);
            _followingSpline = TryAcquireSplineRoute();
        }

        private void LockTarget(DrivableCar target)
        {
            _target = target;
            _lockedTarget = target;
            _targetLocked = true;
            _trailHead = 0;
            _trailCount = 0;
            _hasTrailPoint = false;
            RecordTargetTrail();
            if (_networkInstanceId == 0 || NetworkController.IsNonAuthoritativeItem(_ownerCar))
                return;
            var raceManager = OnlineRaceManager.Instance;
            var network = NetworkController.Instance;
            if (raceManager != null && raceManager.RaceActive && network != null)
                raceManager.BroadcastMissileTarget(_networkInstanceId, network.GetPlayerIdForCar(target));
        }

        private void HandleTargetPortalWarped(DrivableCar car, Vector3 entryPosition, Vector3 exitPosition)
        {
            if (_detonated || car == null || car != _target)
                return;

            PushTrailPoint(entryPosition);
            PushTrailPoint(exitPosition);
            _followingSpline = false;
        }

        private void RecordTargetTrail()
        {
            var point = GetTargetPoint(_target);
            if (!_hasTrailPoint)
            {
                PushTrailPoint(point);
                return;
            }

            var distanceSquared = FlattenOffset(point, _lastTrailPoint).sqrMagnitude;
            if (distanceSquared > TrailTeleportDistance * TrailTeleportDistance)
            {
                _trailHead = 0;
                _trailCount = 0;
                PushTrailPoint(point);
                _followingSpline = TryAcquireSplineRoute();
                return;
            }

            if (distanceSquared >= TrailSpacing * TrailSpacing)
                PushTrailPoint(point);
        }

        private void PushTrailPoint(Vector3 point)
        {
            if (_trailCount == TrailCapacity)
            {
                _trailHead = (_trailHead + 1) % TrailCapacity;
                _trailCount--;
            }

            _trail[(_trailHead + _trailCount) % TrailCapacity] = point;
            _trailCount++;
            _lastTrailPoint = point;
            _hasTrailPoint = true;
        }

        private void PopTrailPoint()
        {
            _trailHead = (_trailHead + 1) % TrailCapacity;
            _trailCount--;
        }

        private bool IsTargetInDirectRange(Vector3 toTarget)
        {
            if (toTarget.sqrMagnitude > DirectLockDistance * DirectLockDistance)
            {
                _targetInDirectRange = false;
                _directRangeCheckTimer = 0f;
                return false;
            }

            _directRangeCheckTimer -= Time.fixedDeltaTime;
            if (_directRangeCheckTimer <= 0f)
            {
                _directRangeCheckTimer = TargetScanInterval;
                _targetInDirectRange = HasClearLineToTarget(toTarget);
            }
            return _targetInDirectRange;
        }

        private bool HasClearLineToTarget(Vector3 toTarget)
        {
            var distance = toTarget.magnitude;
            if (distance <= 0.0001f)
                return true;

            var hitCount = Physics.RaycastNonAlloc(transform.position, toTarget / distance, _roadHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var clear = true;
            for (var i = 0; i < hitCount; i++)
            {
                var candidate = _roadHits[i].collider;
                _roadHits[i] = new RaycastHit();
                if (!clear || candidate == null || candidate == _collider)
                    continue;
                if (candidate.GetComponentInParent<DrivableCar>() != null)
                    continue;
                if (candidate.GetComponentInParent<ItemMissile>() != null)
                    continue;
                clear = false;
            }
            return clear;
        }

        private bool TryJoinTrail(out float nearestDistanceSquared)
        {
            nearestDistanceSquared = float.MaxValue;
            var position = transform.position;
            for (var i = _trailCount - 1; i >= 0; i--)
            {
                var distanceSquared = FlattenOffset(_trail[(_trailHead + i) % TrailCapacity], position).sqrMagnitude;
                if (distanceSquared <= TrailJoinRadius * TrailJoinRadius)
                {
                    _trailHead = (_trailHead + i) % TrailCapacity;
                    _trailCount -= i;
                    return true;
                }
                if (distanceSquared < nearestDistanceSquared)
                    nearestDistanceSquared = distanceSquared;
            }
            return false;
        }

        private Vector3 GetTrailDirection()
        {
            var position = transform.position;
            while (_trailCount > 0)
            {
                var point = _trail[_trailHead];
                var toPoint = FlattenOffset(point, position);
                var distanceSquared = toPoint.sqrMagnitude;
                if (distanceSquared <= TrailReachRadius * TrailReachRadius)
                {
                    PopTrailPoint();
                    continue;
                }

                if (_trailCount > 1 && distanceSquared <= TrailPassDistance * TrailPassDistance)
                {
                    var segment = FlattenOffset(_trail[(_trailHead + 1) % TrailCapacity], point);
                    if (Vector3.Dot(segment, toPoint) < 0f)
                    {
                        PopTrailPoint();
                        continue;
                    }
                }

                SetSteerHeight(point.y);
                return toPoint;
            }

            var targetPoint = GetTargetPoint(_target);
            SetSteerHeight(targetPoint.y);
            return FlattenOffset(targetPoint, position);
        }

        private DrivableCar FindBestTarget(Vector3 forward, float maximumDistance)
        {
            if (_candidateCars == null || _candidateCars.Length == 0)
                return null;

            var best = (DrivableCar)null;
            var bestDistanceSquared = maximumDistance * maximumDistance;
            var flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude <= 0.001f)
                flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
            var normalizedForward = flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : Vector3.forward;
            for (var i = 0; i < _candidateCars.Length; i++)
            {
                var candidate = _candidateCars[i];
                if (!IsTargetUsable(candidate))
                    continue;

                var toTarget = FlattenOffset(GetTargetPoint(candidate), transform.position);
                var distanceSquared = toTarget.sqrMagnitude;
                if (distanceSquared <= 0.0001f || distanceSquared >= bestDistanceSquared)
                    continue;
                if (Vector3.Dot(normalizedForward, toTarget.normalized) <= 0.08f)
                    continue;

                best = candidate;
                bestDistanceSquared = distanceSquared;
            }
            return best;
        }

        private bool IsTargetUsable(DrivableCar candidate)
        {
            return candidate != null
                && candidate != _ownerCar
                && candidate.gameObject != null
                && candidate.gameObject.activeInHierarchy
                && candidate.Rigidbody != null;
        }

        private static Vector3 GetTargetPoint(DrivableCar car)
        {
            if (car == null)
                return Vector3.zero;
            var source = car.VisualEffectRoot != null ? car.VisualEffectRoot : car.transform;
            return source.position;
        }

        private bool TryAcquireSplineRoute()
        {
            CacheRoutes();
            if (CachedRoutes.Count == 0)
                return false;

            RouteData bestRoute = null;
            var bestIndex = -1;
            var bestScore = float.MaxValue;
            var flatForward = _target != null && IsTargetUsable(_target)
                ? FlattenOffset(GetTargetPoint(_target), transform.position)
                : new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (flatForward.sqrMagnitude <= 0.001f)
                flatForward = new Vector3(_launchForward.x, 0f, _launchForward.z);
            if (flatForward.sqrMagnitude > 0.001f)
                flatForward.Normalize();

            for (var routeIndex = 0; routeIndex < CachedRoutes.Count; routeIndex++)
            {
                var route = CachedRoutes[routeIndex];
                if (route == null || route.Samples == null || route.Samples.Length < 2)
                    continue;

                var segmentCount = route.Closed ? route.Samples.Length : route.Samples.Length - 1;
                for (var sampleIndex = 0; sampleIndex < segmentCount; sampleIndex++)
                {
                    var nextIndex = sampleIndex + 1;
                    if (nextIndex >= route.Samples.Length)
                        nextIndex = 0;

                    var from = route.Samples[sampleIndex];
                    var to = route.Samples[nextIndex];
                    var segment = new Vector2(to.x - from.x, to.z - from.z);
                    var lengthSquared = segment.sqrMagnitude;
                    if (lengthSquared <= 0.0001f)
                        continue;

                    var point = new Vector2(transform.position.x - from.x, transform.position.z - from.z);
                    var t = Mathf.Clamp01(Vector2.Dot(point, segment) / lengthSquared);
                    var closestX = from.x + ((to.x - from.x) * t);
                    var closestZ = from.z + ((to.z - from.z) * t);
                    var dx = transform.position.x - closestX;
                    var dz = transform.position.z - closestZ;
                    var score = (dx * dx) + (dz * dz);

                    if (flatForward.sqrMagnitude > 0.001f)
                    {
                        var tangent = new Vector3(segment.x, 0f, segment.y).normalized;
                        var alignment = Vector3.Dot(flatForward, tangent);
                        if (alignment < 0f)
                            score += (-alignment) * 16f;
                    }

                    if (score >= bestScore)
                        continue;
                    bestScore = score;
                    bestRoute = route;
                    bestIndex = nextIndex;
                }
            }

            if (bestRoute == null || bestIndex < 0)
                return false;

            _route = bestRoute;
            _routeIndex = bestIndex;
            _splineFollowStuckTimer = 0f;
            _splineBestDistanceToTargetSquared = float.MaxValue;
            return true;
        }

        private void UpdateSplineProgressWatchdog(float distanceToTargetSquared)
        {
            if (distanceToTargetSquared < _splineBestDistanceToTargetSquared - (SplineStuckProgressEpsilon * SplineStuckProgressEpsilon))
            {
                _splineBestDistanceToTargetSquared = distanceToTargetSquared;
                _splineFollowStuckTimer = 0f;
                return;
            }

            _splineFollowStuckTimer += Time.fixedDeltaTime;
            if (_splineFollowStuckTimer < SplineStuckCheckDuration)
                return;

            _followingSpline = false;
            _splineFollowStuckTimer = 0f;
        }

        private Vector3 GetSplineDirection()
        {
            if (_route == null || _route.Samples == null || _route.Samples.Length < 2)
            {
                _followingSpline = false;
                return transform.forward;
            }

            var toCurrent = FlattenOffset(_route.Samples[_routeIndex], transform.position);
            var lookAheadDistance = Mathf.Clamp(toCurrent.magnitude * SplineMergeLookAheadScale, SplineLookAheadDistance, SplineMergeMaxLookAhead);
            var targetPoint = GetLookAheadPoint(_routeIndex, lookAheadDistance);
            SetSteerHeight(targetPoint.y);
            var toTarget = FlattenOffset(targetPoint, transform.position);
            var horizontalForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (toCurrent.sqrMagnitude <= SplineAdvanceDistance * SplineAdvanceDistance
                || (horizontalForward.sqrMagnitude > 0.001f && Vector3.Dot(horizontalForward.normalized, toCurrent) < -0.25f))
            {
                if (!AdvanceSplineIndex())
                {
                    _followingSpline = false;
                    return transform.forward;
                }
            }

            return toTarget.sqrMagnitude > 0.001f ? toTarget : transform.forward;
        }

        private Vector3 GetLookAheadPoint(int startIndex, float lookAheadDistance)
        {
            if (_route == null || _route.Samples == null || _route.Samples.Length == 0)
                return transform.position;

            var currentIndex = Mathf.Clamp(startIndex, 0, _route.Samples.Length - 1);
            var currentPoint = _route.Samples[currentIndex];
            var remaining = lookAheadDistance;
            var safety = _route.Samples.Length;

            while (remaining > 0f && safety-- > 0)
            {
                var nextIndex = GetNextSplineIndex(currentIndex);
                if (nextIndex == currentIndex)
                    break;

                var nextPoint = _route.Samples[nextIndex];
                var segmentLength = Vector3.Distance(currentPoint, nextPoint);
                if (segmentLength <= 0.0001f)
                {
                    currentIndex = nextIndex;
                    currentPoint = nextPoint;
                    continue;
                }

                if (segmentLength >= remaining)
                    return Vector3.Lerp(currentPoint, nextPoint, remaining / segmentLength);

                remaining -= segmentLength;
                currentIndex = nextIndex;
                currentPoint = nextPoint;
            }

            return currentPoint;
        }

        private bool AdvanceSplineIndex()
        {
            if (_route == null || _route.Samples == null || _route.Samples.Length < 2)
                return false;

            var next = _routeIndex + 1;
            if (next >= _route.Samples.Length)
            {
                if (!_route.Closed)
                    return false;
                next = 0;
            }
            _routeIndex = next;
            return true;
        }

        private int GetNextSplineIndex(int index)
        {
            if (_route == null || _route.Samples == null || _route.Samples.Length == 0)
                return index;

            var next = index + 1;
            if (next < _route.Samples.Length)
                return next;
            return _route.Closed ? 0 : _route.Samples.Length - 1;
        }

        private void CacheRoutes()
        {
            var sceneHandle = _ownerCar != null ? _ownerCar.gameObject.scene.handle : gameObject.scene.handle;
            if (_cachedSceneHandle == sceneHandle)
                return;

            _cachedSceneHandle = sceneHandle;
            CachedRoutes.Clear();

            Transform root = null;
            var transforms = Resources.FindObjectsOfTypeAll<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                var candidate = transforms[i];
                if (candidate == null || candidate.gameObject == null || !candidate.gameObject.scene.IsValid() || !candidate.gameObject.scene.isLoaded)
                    continue;
                if (!string.Equals(candidate.name, "RevlineRaceSplineBake", StringComparison.Ordinal))
                    continue;
                root = candidate;
                break;
            }

            if (root == null)
                return;

            for (var routeIndex = 0; routeIndex < root.childCount; routeIndex++)
            {
                var routeTransform = root.GetChild(routeIndex);
                Transform samplesRoot = null;
                var closed = false;
                for (var childIndex = 0; childIndex < routeTransform.childCount; childIndex++)
                {
                    var child = routeTransform.GetChild(childIndex);
                    if (string.Equals(child.name, "Samples", StringComparison.Ordinal))
                        samplesRoot = child;
                    else if (string.Equals(child.name, "Closed", StringComparison.Ordinal))
                        closed = true;
                }

                if (samplesRoot == null || samplesRoot.childCount < 2)
                    continue;

                var samples = new Vector3[samplesRoot.childCount];
                for (var sampleIndex = 0; sampleIndex < samples.Length; sampleIndex++)
                    samples[sampleIndex] = samplesRoot.GetChild(sampleIndex).position;
                CachedRoutes.Add(new RouteData { Samples = samples, Closed = closed });
            }
        }

        private bool TrySweepCollision(Vector3 from, Vector3 to, out Collider hitCollider, out Vector3 hitPoint)
        {
            hitCollider = null;
            hitPoint = to;
            if (_collider == null)
                return false;

            var movement = to - from;
            var distance = movement.magnitude;
            if (distance <= 0.0001f)
                return false;

            var hitCount = Physics.SphereCastNonAlloc(from, _collider.radius, movement / distance, _sweepHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            for (var i = 0; i < hitCount; i++)
            {
                var candidate = _sweepHits[i].collider;
                if (!IsCollisionCandidate(candidate) || _sweepHits[i].distance >= bestDistance)
                    continue;

                hitCollider = candidate;
                hitPoint = _sweepHits[i].point;
                bestDistance = _sweepHits[i].distance;
            }

            return hitCollider != null;
        }

        private bool TryDamageTriggerOverlap(Vector3 position, out Collider hitCollider)
        {
            hitCollider = null;
            if (_collider == null)
                return false;

            var hitCount = Physics.OverlapSphereNonAlloc(position, _collider.radius, _overlapHits, ~0, QueryTriggerInteraction.Collide);
            for (var i = 0; i < hitCount; i++)
            {
                var candidate = _overlapHits[i];
                _overlapHits[i] = null;
                if (candidate == null || candidate == _collider)
                    continue;
                if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                    continue;
                if (DrivableCar.TryBreakItemBoxFromProjectile(candidate, _ownerCar, false))
                    continue;
                if (!ItemHazardInteraction.IsDamageTrigger(candidate))
                    continue;

                hitCollider = candidate;
                return true;
            }

            return false;
        }

        private bool TryOverlapCollision(Vector3 position, out Collider hitCollider)
        {
            hitCollider = null;
            if (_collider == null)
                return false;

            var hitCount = Physics.OverlapSphereNonAlloc(position, _collider.radius, _overlapHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < hitCount; i++)
            {
                if (!IsCollisionCandidate(_overlapHits[i]))
                    continue;
                hitCollider = _overlapHits[i];
                return true;
            }

            return false;
        }

        private bool IsCollisionCandidate(Collider other)
        {
            if (other == null || other == _collider)
                return false;
            if (other.GetComponentInParent<ItemMissile>() != null)
                return false;

            var mine = other.GetComponentInParent<ItemProximityMine>();
            if (mine != null)
                return true;

            var hitCar = other.GetComponentInParent<DrivableCar>();
            if (hitCar != null && _targetLocked && hitCar != _lockedTarget)
                return false;
            if (other.isTrigger && hitCar == null && !ItemHazardInteraction.IsDamageTrigger(other))
                return false;
            if (hitCar == _ownerCar && _ownerCollisionIgnored)
                return false;
            return true;
        }

        private void CleanupMissileFire()
        {
            if (_missileFireAnchor != null)
            {
                Destroy(_missileFireAnchor);
                _missileFireAnchor = null;
            }
            else if (_missileFire != null)
            {
                Destroy(_missileFire);
            }

            _missileFire = null;

            if (_missileFireMaterial != null)
            {
                Destroy(_missileFireMaterial);
                _missileFireMaterial = null;
            }
        }

        private void OnDestroy()
        {
            DrivableCar.OnPortalWarped -= HandleTargetPortalWarped;
            CleanupMissileFire();
            HideLockWarning();
        }

        private void OnTriggerEnter(Collider other)
        {
            TryHandleTriggerCollision(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryHandleTriggerCollision(other);
        }

        private void TryHandleTriggerCollision(Collider other)
        {
            if (_detonated)
                return;

            if (DrivableCar.TryBreakItemBoxFromProjectile(other, _ownerCar, false))
                return;

            if (Time.unscaledTime >= _portalRetriggerUntil)
            {
                Transform portalStart;
                Transform portalEnd;
                if (DrivableCar.TryResolvePortalStart(other, out portalStart, out portalEnd))
                {
                    var position = _body != null ? _body.position : transform.position;
                    var rotation = _body != null ? _body.rotation : transform.rotation;
                    var velocity = _body != null ? _body.velocity : transform.forward * _speed;
                    var angularVelocity = _body != null ? _body.angularVelocity : Vector3.zero;
                    DrivableCar.ApplyPortalTransform(portalStart, portalEnd, ref position, ref rotation, ref velocity, ref angularVelocity);
                    if (_body != null)
                    {
                        _body.position = position;
                        _body.rotation = rotation;
                        _body.velocity = velocity;
                        _body.angularVelocity = angularVelocity;
                    }
                    transform.SetPositionAndRotation(position, rotation);
                    _portalRetriggerUntil = Time.unscaledTime + PortalRetriggerCooldown;
                    return;
                }
            }

            if (ItemHazardInteraction.IsDeathPlaneTrigger(other))
            {
                Detonate(false, transform.position);
                return;
            }

            if (!IsCollisionCandidate(other))
                return;
            HandleCollision(other, transform.position);
        }

        private void HandleCollision(Collider other, Vector3 hitPoint)
        {
            if (_detonated || other == null)
                return;

            var hitCar = other.GetComponentInParent<DrivableCar>();
            if (hitCar != null && ItemBoomBox.TryHandleAttachedIncomingHit(hitCar, _collider))
                return;

            var mine = other.GetComponentInParent<ItemProximityMine>();
            if (mine != null)
            {
                if (mine.CanBeHitByHazard)
                    mine.DetonateFromHazard();
                Detonate(false, hitPoint);
                return;
            }

            if (hitCar != null && !NetworkController.IsNonAuthoritativeItem(_ownerCar))
            {
                var applied = hitCar.TryApplyMissileHit();
                NetworkController.Instance?.ReportProjectileItemHit(_ownerCar, hitCar, hitPoint, NetworkController.ProjectileDamageTumble, applied, (byte)RevlineItemType.Missile);
            }

            RevlineItemTargetNotifier.NotifyDirectHit(other, RevlineItemType.Missile, hitPoint, _ownerCar);
            Detonate(true, hitPoint);
        }

        internal void ConsumeFromBoomBoxCollision()
        {
            Detonate(false, transform.position);
        }

        private void Detonate(bool playHitSound, Vector3 explosionPosition)
        {
            if (_detonated)
                return;

            _detonated = true;
            ActiveMissiles.Remove(this);
            if (playHitSound && _networkInstanceId != 0 && !NetworkController.IsNonAuthoritativeItem(_ownerCar) && OnlineRaceManager.Instance != null && OnlineRaceManager.Instance.RaceActive)
                ItemRouletteHud.BroadcastMissileImpact(_networkInstanceId, explosionPosition, transform.rotation);
            if (_collider != null)
                _collider.enabled = false;
            if (_loopSource != null)
                _loopSource.Stop();
            HideLockWarning();
            if (_body != null)
            {
                _body.detectCollisions = false;
                _body.isKinematic = true;
            }

            if (_visual != null)
            {
                var renderers = _visual.GetComponentsInChildren<Renderer>(true);
                for (var i = 0; i < renderers.Length; i++)
                    renderers[i].enabled = false;
            }

            CleanupMissileFire();

            if (playHitSound)
                ItemProximityMine.SpawnExplosion(explosionPosition, transform.rotation);

            var cleanupDelay = 0.05f;
            if (playHitSound && _oneShotSource != null)
            {
                var hitClip = GetRandomClip(_hitClips);
                if (hitClip != null)
                {
                    _oneShotSource.Stop();
                    _oneShotSource.PlayOneShot(hitClip, 2f);
                    cleanupDelay = Mathf.Max(cleanupDelay, hitClip.length + 0.05f);
                }
            }

            Destroy(gameObject, cleanupDelay);
        }


    }

}