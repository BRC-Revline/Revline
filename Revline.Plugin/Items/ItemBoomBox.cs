using Reptile;
using Revline.AllCityNetwork;
using Revline.TrackToolbox;
using Revline.Common;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class ItemBoomBox : MonoBehaviour
    {
        private const float DropDuration = 0.16f;
        private const float DropHeight = 0.16f;
        private const float DropRearOffset = 0.75f;
        private const float DropVerticalOffset = 0.24f;
        private const float FallSpeed = 10f;
        private const float ForwardThrowSpeed = 36f;
        private const float ForwardThrowUpSpeed = 7.2f;
        private const float ForwardThrowGravity = 20f;
        private const float ForwardThrowTimeScale = 1.4f;
        private const float ForwardThrowFrontOffset = 1.5f;
        private const float ForwardThrowVerticalOffset = 0.55f;
        private const float ForwardThrowCastRadius = 0.45f;
        private const float ForwardThrowMinGroundNormalY = 0.1f;
        private const float ForwardThrowHitboxDelay = 0.24f;
        private const float ForwardThrowLaunchSpeedBoostDuration = 1.5f;
        private const float ForwardThrowLaunchSpeedInheritanceAtZero = 0.55f;
        private const float ForwardThrowLaunchSpeedInheritanceAtUltra = 0.34f;
        private const float ForwardThrowUltraSpeedBonusInheritance = 0.18f;
        private const float ForwardThrowMaximumLaunchSpeedBoostRatio = 0.9f;
        private const float SlowThrowSpeedThreshold = 4f;
        private const float SlowThrowForwardScale = 0.75f;
        private const float MinimumActivationDelay = 0.15f;
        private const float MaximumActivationDelay = 1.25f;
        private const float OwnerClearanceDistance = 1.75f;
        private const float AttachDuration = 0.28f;
        private const float AttachArcHeight = 0.5f;
        private const float KartTopPadding = 0.12f;
        private const float CountdownDuration = 3f;
        private const float ThrowOffUpSpeed = 6f;
        private const float ThrowOffGravity = 36f;
        private const float ExplosionRadius = 3.25f;
        private const float ExplosionAudioMaxDistance = 160f;

        // game/231/RB_TNT.c
        // RB_TNT_ThTick_SitOnHead
        // 0x5A = 90 frames = 3 sec
        // warnings at 0/20/40/60/70/80
        private static readonly int[] TNTWarning = { 0, 20, 40, 60, 70, 80 };
        private const float VisualScaleMultiplier = 2f;
        private const float CTRFPS = 30f;
        private static readonly float[] WarningPulseIntensity = { 0.6f, 0.75f, 0.9f, 1.05f, 1.15f, 1.25f };
        private const float PulseAnticipateEnd = 0.05f;
        private const float PulsePeakTime = 0.11f;
        private const float PulseCutTime = 0.14f;
        private const float PulseRecoilEnd = 0.2f;
        private const float PulseSecondaryEnd = 0.26f;
        private const float PulseSettleEnd = 0.32f;
        private const float FinalSwellXZ = 1.3f;
        private const float FinalSwellY = 1.45f;
        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];
        private static readonly RaycastHit[] ForwardThrowHits = new RaycastHit[16];
        private static readonly Collider[] ExplosionHits = new Collider[32];
        private static readonly Collider[] HazardOverlapHits = new Collider[32];
        private static readonly DrivableCar[] ExplosionCars = new DrivableCar[16];
        private static readonly List<ItemBoomBox> ActiveBoomBoxes = new List<ItemBoomBox>();

        private SphereCollider _trigger;
        private GameObject _visual;
        private Renderer[] _visualRenderers;
        private Vector3 _baseVisualScale;
        private DrivableCar _ownerCar;
        private ushort _networkOwnerPlayerId;
        private uint _networkInstanceId;
        private Vector3 _dropStart;
        private Vector3 _dropEnd;
        private Vector3 _fallForward;
        private Vector3 _dropUp;
        private float _deploymentTimer;
        private bool _deployed;
        private bool _falling;
        private bool _armed;
        private float _activationTimer;
        private bool _forwardThrown;
        private float _forwardThrowAge;
        private Vector3 _forwardThrowVelocity;
        private float _forwardThrowLaunchSpeedBoost;
        private float _forwardThrowLaunchSpeedBoostElapsed;
        private DrivableCar _targetCar;
        private Transform _targetRoot;
        private Transform _targetHead;
        private Vector3 _targetLocalAnchor;
        private Vector3 _attachStartPosition;
        private Quaternion _attachStartRotation;
        private float _attachElapsed;
        private bool _attaching;
        private bool _attached;
        private float _countdownElapsed;
        private bool _countdownActive;
        private int _hopsRemaining;
        private bool _lastJumpActive;
        private bool _thrownOff;
        private Vector3 _throwOffVelocity;
        private bool _exploded;
        private AudioSource _audioSource;
        private int _warningIndex;
        private long _spawnSequence;

        internal static bool IsForwardThrowInputHeld()
        {
            try
            {
                var controller = CarController.Instance;
                var car = controller != null ? controller.CurrentCar : null;
                return car != null && car.IsForwardDirectionInputHeld();
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryGetDropPose(DrivableCar car, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var source = car != null ? car.VisualEffectRoot : null;
            if (source == null && car != null)
                source = car.VisualPivot != null ? car.VisualPivot : car.transform;
            if (source == null)
                return false;

            var up = car.transform.up.sqrMagnitude > 0.001f ? car.transform.up.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(car.transform.forward, up);
            if (forward.sqrMagnitude < 0.001f && car != null && car.Rigidbody != null)
                forward = Vector3.ProjectOnPlane(car.Rigidbody.velocity, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();

            position = source.position - forward * DropRearOffset + up * DropVerticalOffset;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        internal static bool TryGetForwardThrowPose(DrivableCar car, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var source = car != null ? car.VisualEffectRoot : null;
            if (source == null && car != null)
                source = car.VisualPivot != null ? car.VisualPivot : car.transform;
            if (source == null || car == null)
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

            position = source.position + forward * ForwardThrowFrontOffset + up * ForwardThrowVerticalOffset;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        internal static void Spawn(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId, bool forwardThrow)
        {
            Vector3 position;
            Quaternion rotation;
            var hasPose = forwardThrow
                ? TryGetForwardThrowPose(car, out position, out rotation)
                : TryGetDropPose(car, out position, out rotation);
            if (!hasPose)
                return;
            SpawnAtPose(car, networkOwnerPlayerId, networkInstanceId, position, rotation, forwardThrow);
        }

        internal static void SpawnAtPose(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId, Vector3 position, Quaternion rotation, bool forwardThrow = false)
        {
            var prefab = RevlineItemAssets.BoomBoxPrefab;
            if (car == null || prefab == null)
                return;

            var item = new GameObject("Revline BoomBox");
            item.transform.position = position;
            item.transform.rotation = rotation;

            var visual = Object.Instantiate(prefab, item.transform, false);
            visual.name = "BoomboxPROP";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            visual.transform.localScale = prefab.transform.localScale * VisualScaleMultiplier;
            visual.SetActive(true);
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
                renderers[i].enabled = true;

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

            var audioSources = visual.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < audioSources.Length; i++)
            {
                audioSources[i].Stop();
                audioSources[i].playOnAwake = false;
            }

            if (renderers.Length == 0)
            {
                Object.Destroy(item);
                return;
            }

            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var trigger = item.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.enabled = false;
            var bounds = GetRenderBounds(visual);
            trigger.center = item.transform.InverseTransformPoint(bounds.center);
            trigger.radius = Mathf.Max(0.9f, Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.75f);

            var up = rotation * Vector3.up;
            if (up.sqrMagnitude < 0.001f)
                up = Vector3.up;
            else
                up.Normalize();
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();

            var component = item.AddComponent<ItemBoomBox>();
            component.Initialize(trigger, visual, car, position, position - up * DropHeight, forward, up, networkOwnerPlayerId, networkInstanceId, forwardThrow);
            ActiveBoomBoxes.Add(component);
        }


        internal static void RemoveAll()
        {
            for (var i = ActiveBoomBoxes.Count - 1; i >= 0; i--)
            {
                if (ActiveBoomBoxes[i] != null)
                    Object.Destroy(ActiveBoomBoxes[i].gameObject);
            }
            ActiveBoomBoxes.Clear();
        }

        internal static bool TryHandleAttachedIncomingHit(DrivableCar car, Collider incoming)
        {
            if (car == null || incoming == null)
                return false;
            for (var i = ActiveBoomBoxes.Count - 1; i >= 0; i--)
            {
                var boomBox = ActiveBoomBoxes[i];
                if (boomBox == null)
                {
                    ActiveBoomBoxes.RemoveAt(i);
                    continue;
                }
                if (boomBox._targetCar != car || (!boomBox._attached && !boomBox._attaching) || boomBox._exploded)
                    continue;
                return boomBox.HandleAttachedIncomingHit(car, incoming);
            }
            return false;
        }

        private void Initialize(SphereCollider trigger, GameObject visual, DrivableCar ownerCar, Vector3 dropStart, Vector3 dropEnd, Vector3 forward, Vector3 up, ushort networkOwnerPlayerId, uint networkInstanceId, bool forwardThrow)
        {
            _trigger = trigger;
            _visual = visual;
            _baseVisualScale = visual.transform.localScale;
            _ownerCar = ownerCar;
            _dropStart = dropStart;
            _dropEnd = dropEnd;
            _fallForward = forward;
            _dropUp = up;
            _networkOwnerPlayerId = networkOwnerPlayerId;
            _networkInstanceId = networkInstanceId;
            if (_networkInstanceId != 0 && NetworkController.Instance != null && NetworkController.Instance.ConsumePendingBoomBoxStackRemoval(_networkOwnerPlayerId, _networkInstanceId))
            {
                Destroy(gameObject);
                return;
            }
            CreateAudioSource();
            PlayWorldOneShot("itemthrow");
            DrivableCar.OnDeathPlaneTriggered += HandleDeathPlaneTriggered;
            NetworkController.BoomBoxAttached += HandleNetworkAttach;
            NetworkController.BoomBoxDetached += HandleNetworkDetach;
            _spawnSequence = ItemHazardInteraction.Register(this);
            if (_networkInstanceId != 0)
                NetworkController.HazardStackRemoved += OnNetworkHazardStackRemoved;
            _forwardThrown = forwardThrow;
            if (_forwardThrown)
            {
                _deployed = true;
                _forwardThrowVelocity = forward * ForwardThrowSpeed + up * ForwardThrowUpSpeed;
                if (ownerCar != null && ownerCar.Rigidbody != null)
                {
                    var ownerSpeed = Vector3.ProjectOnPlane(ownerCar.Rigidbody.velocity, up).magnitude;
                    var sacredSpeed = Mathf.Max(0.001f, ownerCar.SacredMaximumSpeed);
                    var ultraSpeed = Mathf.Max(sacredSpeed + 0.001f, ownerCar.UltraSacredMaximumSpeed);
                    var speedProgress = Mathf.Clamp01(ownerSpeed / ultraSpeed);
                    var inheritance = Mathf.Lerp(ForwardThrowLaunchSpeedInheritanceAtZero, ForwardThrowLaunchSpeedInheritanceAtUltra, speedProgress);
                    var ultraProgress = Mathf.Clamp01((ownerSpeed - sacredSpeed) / (ultraSpeed - sacredSpeed));
                    inheritance += ForwardThrowUltraSpeedBonusInheritance * Mathf.SmoothStep(0f, 1f, ultraProgress);
                    _forwardThrowLaunchSpeedBoost = Mathf.Min(ownerSpeed * inheritance, ForwardThrowSpeed * ForwardThrowMaximumLaunchSpeedBoostRatio);
                    if (ownerSpeed < SlowThrowSpeedThreshold)
                    {
                        _forwardThrowVelocity = forward * (ForwardThrowSpeed * SlowThrowForwardScale) + up * ForwardThrowUpSpeed;
                        _forwardThrowLaunchSpeedBoost *= SlowThrowForwardScale;
                    }
                }
            }
            TryApplyPendingNetworkAttach();
        }

        private void Update()
        {
            if (_exploded)
                return;

            if (!_attaching && !_attached)
                TryApplyPendingNetworkAttach();

            if (_countdownActive && !_attaching)
            {
                UpdateCountdown();
                if (_exploded)
                    return;
            }

            if (_attaching)
            {
                UpdateAttaching();
                return;
            }

            if (_attached)
            {
                UpdateAttached();
                return;
            }

            if (_thrownOff)
            {
                UpdateThrownOff();
                return;
            }

            if (_countdownActive)
                return;

            if (_forwardThrown)
            {
                UpdateForwardThrow();
                return;
            }

            if (!_deployed)
            {
                UpdateDeployment();
                return;
            }

            if (_falling)
            {
                UpdateFalling();
                return;
            }

            if (!_armed)
            {
                _activationTimer += Time.deltaTime;
                var ownerClear = _ownerCar == null || Vector3.Distance(_ownerCar.transform.position, transform.position) >= OwnerClearanceDistance;
                if ((_activationTimer >= MinimumActivationDelay && ownerClear) || _activationTimer >= MaximumActivationDelay)
                {
                    _armed = true;
                    if (_trigger != null)
                        _trigger.enabled = true;
                }
            }
        }

        private void UpdateDeployment()
        {
            _deploymentTimer += Time.deltaTime;
            var t = Mathf.Clamp01(_deploymentTimer / DropDuration);
            var eased = 1f - (1f - t) * (1f - t);
            transform.position = Vector3.Lerp(_dropStart, _dropEnd, eased);
            if (t >= 1f)
                FinishDeployment();
        }

        private void FinishDeployment()
        {
            _deployed = true;
            _activationTimer = 0f;
            RaycastHit hit;
            if (TryFindGround(transform.position + Vector3.up * 3f, Vector3.down, 12f, out hit)
                || TryFindGround(transform.position + _dropUp * 2.5f, -_dropUp, 10f, out hit))
            {
                LandOnGround(hit, _fallForward);
                return;
            }
            _falling = true;
        }

        private void UpdateFalling()
        {
            var step = FallSpeed * Time.deltaTime;
            RaycastHit hit;
            if (TryFindGround(transform.position + Vector3.up * 0.1f, Vector3.down, step + 0.2f, out hit))
            {
                LandOnGround(hit, _fallForward);
                return;
            }
            transform.position += Vector3.down * step;
        }

        private void UpdateForwardThrow()
        {
            var deltaTime = Time.deltaTime * ForwardThrowTimeScale;
            if (deltaTime <= 0f)
                return;

            _forwardThrowAge += deltaTime;
            if (_forwardThrowAge >= ForwardThrowHitboxDelay && _trigger != null)
                _trigger.enabled = true;

            var boost = GetForwardThrowLaunchSpeedBoost();
            _forwardThrowLaunchSpeedBoostElapsed = Mathf.Min(ForwardThrowLaunchSpeedBoostDuration, _forwardThrowLaunchSpeedBoostElapsed + deltaTime);
            var displacement = (_forwardThrowVelocity + _fallForward * boost) * deltaTime;
            var distance = displacement.magnitude;
            if (distance > 0.0001f)
            {
                var direction = displacement / distance;
                var count = Physics.SphereCastNonAlloc(transform.position, ForwardThrowCastRadius, direction, ForwardThrowHits, distance + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var nearest = float.PositiveInfinity;
                var found = false;
                var bestHit = new RaycastHit();
                for (var i = 0; i < count; i++)
                {
                    var hit = ForwardThrowHits[i];
                    ForwardThrowHits[i] = new RaycastHit();
                    if (hit.collider == null || ItemHazardInteraction.IsSplinePointCollider(hit.collider) || hit.collider.GetComponentInParent<DrivableCar>() != null || hit.distance >= nearest)
                        continue;
                    nearest = hit.distance;
                    bestHit = hit;
                    found = true;
                }

                if (found)
                {
                    if (bestHit.normal.y >= ForwardThrowMinGroundNormalY)
                    {
                        if (Vector3.Dot(_forwardThrowVelocity, bestHit.normal) < 0f)
                        {
                            LandOnGround(bestHit, _fallForward);
                            return;
                        }
                    }
                    else
                    {
                        RevlineItemTargetNotifier.NotifyDirectHit(bestHit.collider, RevlineItemType.BoomBox, bestHit.point, _ownerCar);
                        Explode();
                        return;
                    }
                }
            }

            transform.position += displacement;
            _forwardThrowVelocity += Vector3.down * (ForwardThrowGravity * deltaTime);
        }

        private float GetForwardThrowLaunchSpeedBoost()
        {
            if (_forwardThrowLaunchSpeedBoost <= 0f || _forwardThrowLaunchSpeedBoostElapsed >= ForwardThrowLaunchSpeedBoostDuration)
                return 0f;
            var progress = Mathf.Clamp01(_forwardThrowLaunchSpeedBoostElapsed / ForwardThrowLaunchSpeedBoostDuration);
            return _forwardThrowLaunchSpeedBoost * (1f - Mathf.SmoothStep(0f, 1f, progress));
        }

        private void LandOnGround(RaycastHit hit, Vector3 forward)
        {
            var groundNormal = hit.normal.sqrMagnitude > 0.001f ? hit.normal.normalized : Vector3.up;
            var roadForward = Vector3.ProjectOnPlane(forward, groundNormal);
            if (roadForward.sqrMagnitude < 0.001f)
                roadForward = Vector3.ProjectOnPlane(transform.forward, groundNormal);
            if (roadForward.sqrMagnitude < 0.001f)
                roadForward = Vector3.forward;
            roadForward.Normalize();

            transform.rotation = Quaternion.LookRotation(roadForward, groundNormal);
            var bottomOffset = GetVisualRootOffsetFromBottom(groundNormal);
            transform.position = hit.point + bottomOffset;
            _fallForward = roadForward;
            _dropUp = groundNormal;
            _falling = false;
            _forwardThrown = false;
            _thrownOff = false;
            _activationTimer = 0f;
            _armed = false;
            if (_trigger != null)
                _trigger.enabled = false;
            PlayWorldOneShot("boomboxland");
            ItemHazardInteraction.ResolveStacking(this);
        }

        private void FixedUpdate()
        {
            if (_exploded || _attaching || _attached || _thrownOff || (!_armed && !_forwardThrown) || _trigger == null || !_trigger.enabled)
                return;

            var hitCount = ItemHazardInteraction.FindOverlappingDamageTriggers(_trigger, HazardOverlapHits);
            for (var i = 0; i < hitCount; i++)
            {
                var other = HazardOverlapHits[i];
                HazardOverlapHits[i] = null;
                if (other == null || other == _trigger || other.transform == transform || other.transform.IsChildOf(transform))
                    continue;
                if (other.GetComponentInParent<ItemBoomBox>() != null)
                    continue;
                var bowlingBomb = other.GetComponentInParent<ItemBowlingBombProjectile>();
                if (bowlingBomb != null)
                {
                    bowlingBomb.ConsumeFromBoomBoxCollision();
                    ExplodeFromHazard();
                    return;
                }
                if (!ItemHazardInteraction.IsDamageTrigger(other))
                    continue;

                ExplodeFromHazard();
                return;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            HandleTrigger(other);
        }

        private void OnTriggerStay(Collider other)
        {
            HandleTrigger(other);
        }

        private void HandleTrigger(Collider other)
        {
            if (_exploded || _attaching || _attached || _thrownOff || other == null)
                return;

            var car = other.GetComponentInParent<DrivableCar>();
            if (car != null)
            {
                if (!_armed && !_forwardThrown)
                    return;
                var attachedBoomBox = FindAttachedBoomBox(car, this);
                if (attachedBoomBox != null)
                {
                    DestroyWithoutExplosion();
                    attachedBoomBox.Explode();
                    return;
                }
                if (_forwardThrown && car == _ownerCar && _forwardThrowAge < ForwardThrowHitboxDelay)
                    return;
                if (TryInterceptProtectedCar(car))
                    return;
                if (car.DamageInvincibilityActive)
                {
                    Explode(car, false);
                    return;
                }
                BeginAttach(car, true);
                return;
            }

            if (_armed || _forwardThrown)
            {
                var bowlingBomb = other.GetComponentInParent<ItemBowlingBombProjectile>();
                if (bowlingBomb != null)
                {
                    bowlingBomb.ConsumeFromBoomBoxCollision();
                    Explode();
                    return;
                }
                if (ItemHazardInteraction.IsDamageTrigger(other))
                    Explode();
            }
        }

        private void HandleDeathPlaneTriggered(DrivableCar car)
        {
            if (car != _targetCar || (!_attaching && !_attached))
                return;
            DestroyWithoutExplosion();
        }

        private bool TryInterceptProtectedCar(DrivableCar car)
        {
            if (car == null)
                return false;
            if (car.ShieldActive)
            {
                if (car.TryDeactivateDefensiveItem())
                    NetworkController.Instance?.ReportLocalItemHit(_ownerCar, car);
                Explode(car);
                return true;
            }
            if (car.DJMaskInvincibilityActive)
            {
                Explode(car, false);
                return true;
            }
            return false;
        }

        private static bool IsCarDriven(DrivableCar car)
        {
            var controller = CarController.Instance;
            if (controller != null && car == controller.CurrentCar)
                return car.InCar;
            return true;
        }

        private void BeginAttach(DrivableCar car, bool broadcast)
        {
            if (car == null || car.Respawning || !IsCarDriven(car))
                return;
            if (TryInterceptProtectedCar(car))
                return;

            _targetCar = car;
            _targetRoot = car.VisualEffectRoot != null ? car.VisualEffectRoot : (car.VisualPivot != null ? car.VisualPivot : car.transform);
            if (_targetRoot == null)
                return;
            if (broadcast && _networkOwnerPlayerId != 0 && _networkInstanceId != 0 && NetworkController.Instance != null)
                NetworkController.Instance.BroadcastBoomBoxAttach(_networkOwnerPlayerId, _networkInstanceId, car);
            _targetCar.OnIncomingDamageTrigger += HandleAttachedIncomingHit;
            _targetHead = FindDriverHead(car);
            PlayWorldOneShot("boomboxattach");

            if (_trigger != null)
                _trigger.enabled = false;
            _armed = false;
            _forwardThrown = false;
            _falling = false;
            _attaching = true;
            _attachElapsed = 0f;
            _attachStartPosition = transform.position;
            _attachStartRotation = transform.rotation;
            var targetPoint = GetAttachPoint(car, _targetRoot, _targetHead);
            _targetLocalAnchor = _targetRoot.InverseTransformPoint(targetPoint);
            transform.SetParent(null, true);
        }

        private void HandleNetworkAttach(ushort ownerPlayerId, uint instanceId, ushort targetPlayerId)
        {
            if (_exploded || _networkOwnerPlayerId != ownerPlayerId || _networkInstanceId != instanceId)
                return;
            ApplyNetworkAttach(targetPlayerId);
        }

        private void HandleNetworkDetach(ushort ownerPlayerId, uint instanceId, Vector3 velocity)
        {
            if (_exploded || _networkOwnerPlayerId != ownerPlayerId || _networkInstanceId != instanceId || (!_attaching && !_attached))
                return;
            PlayWorldOneShot("boomboxdetach");
            ApplyThrowOff(velocity);
        }

        private void TryApplyPendingNetworkAttach()
        {
            if (_exploded || _networkInstanceId == 0)
                return;
            var network = NetworkController.Instance;
            if (network == null)
                return;
            if (!network.TryGetPendingBoomBoxAttachTarget(_networkOwnerPlayerId, _networkInstanceId, out var targetPlayerId))
                return;
            ApplyNetworkAttach(targetPlayerId);
        }

        private void ApplyNetworkAttach(ushort targetPlayerId)
        {
            var network = NetworkController.Instance;
            if (network == null)
                return;
            var car = network.GetPlayersCar(targetPlayerId);
            if (car == null)
                return;
            network.ConsumePendingBoomBoxAttach(_networkOwnerPlayerId, _networkInstanceId);
            if ((_attaching || _attached) && _targetCar == car)
                return;
            if (_targetCar != null)
                _targetCar.OnIncomingDamageTrigger -= HandleAttachedIncomingHit;
            _targetCar = null;
            _targetRoot = null;
            _targetHead = null;
            _attaching = false;
            _attached = false;
            _thrownOff = false;
            _countdownActive = false;
            BeginAttach(car, false);
        }

        private void UpdateAttaching()
        {
            if (_targetCar == null || _targetRoot == null || _targetCar.Respawning || !IsCarDriven(_targetCar))
            {
                Explode();
                return;
            }

            _attachElapsed += Time.deltaTime;
            var t = Mathf.Clamp01(_attachElapsed / AttachDuration);
            var smooth = Mathf.SmoothStep(0f, 1f, t);
            var up = _targetRoot.up.sqrMagnitude > 0.001f ? _targetRoot.up.normalized : Vector3.up;
            var targetPoint = GetAttachPoint(_targetCar, _targetRoot, _targetHead);
            var targetPosition = targetPoint + GetVisualRootOffsetFromBottom(up);
            var position = Vector3.Lerp(_attachStartPosition, targetPosition, smooth) + up * (Mathf.Sin(t * Mathf.PI) * AttachArcHeight);
            var forward = Vector3.ProjectOnPlane(_targetRoot.forward, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            var targetRotation = Quaternion.LookRotation(forward.normalized, up);
            transform.position = position;
            transform.rotation = Quaternion.Slerp(_attachStartRotation, targetRotation, smooth);

            if (t < 1f)
                return;

            transform.SetParent(null, true);
            transform.position = targetPosition;
            transform.rotation = targetRotation;
            _attaching = false;
            _attached = true;
            _countdownElapsed = 0f;
            _countdownActive = true;
            _warningIndex = 0;
            _hopsRemaining = GetRequiredHopCount();
            _lastJumpActive = _targetCar.JumpAnimationActive;
        }

        private void UpdateAttached()
        {
            if (_targetCar == null || _targetRoot == null || _targetCar.Respawning || !IsCarDriven(_targetCar))
            {
                ThrowOff();
                return;
            }

            var controller = CarController.Instance;
            if (controller == null || _targetCar != controller.CurrentCar)
                return;

            var jumpActive = _targetCar.JumpAnimationActive;
            if (jumpActive && !_lastJumpActive)
            {
                _hopsRemaining--;
                if (_hopsRemaining <= 0)
                {
                    RevlineChallenges.Complete(_targetCar, RevlineChallenges.ShakeItOff);
                    PlayWorldOneShot("boomboxdetach");
                    ThrowOff();
                    return;
                }
            }
            _lastJumpActive = jumpActive;
        }


        private void LateUpdate()
        {
            if (!_attached || _exploded || _targetCar == null || _targetRoot == null)
                return;

            var up = _targetRoot.up.sqrMagnitude > 0.001f ? _targetRoot.up.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(_targetRoot.forward, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            var targetPoint = GetAttachPoint(_targetCar, _targetRoot, _targetHead);
            transform.rotation = Quaternion.LookRotation(forward.normalized, up);
            transform.position = targetPoint;
            transform.position = targetPoint + GetVisualRootOffsetFromBottom(up);
        }

        private void UpdateCountdown()
        {
            _countdownElapsed += Time.deltaTime;
            while (_warningIndex < TNTWarning.Length && _countdownElapsed >= TNTWarning[_warningIndex] / CTRFPS)
            {
                PlayWorldOneShot("boomboxwarning");
                _warningIndex++;
            }
            ApplyCountdownScale();
            if (_countdownElapsed >= CountdownDuration)
                Explode();
        }

        private void ApplyCountdownScale()
        {
            if (_visual == null)
                return;

            var pulseIndex = _warningIndex - 1;
            if (pulseIndex < 0)
            {
                _visual.transform.localScale = _baseVisualScale;
                return;
            }

            var pulseTime = _countdownElapsed - TNTWarning[pulseIndex] / CTRFPS;
            var intensity = WarningPulseIntensity[Mathf.Min(pulseIndex, WarningPulseIntensity.Length - 1)];
            var finalPulse = pulseIndex == TNTWarning.Length - 1;
            var pulse = GetWarningPulseScale(pulseTime, intensity, finalPulse);
            _visual.transform.localScale = Vector3.Scale(_baseVisualScale, new Vector3(pulse.x, pulse.y, pulse.x));
        }

        private static Vector2 GetWarningPulseScale(float time, float intensity, bool finalPulse)
        {
            var anticipate = new Vector2(1f + 0.05f * intensity, 1f - 0.08f * intensity);
            var peak = new Vector2(1f + 0.14f * intensity, 1f + 0.3f * intensity);
            var recoil = new Vector2(1f + 0.11f * intensity, 1f - 0.13f * intensity);
            var secondary = new Vector2(1f - 0.025f * intensity, 1f + 0.05f * intensity);

            if (time < PulseAnticipateEnd)
                return Vector2.Lerp(Vector2.one, anticipate, Mathf.SmoothStep(0f, 1f, time / PulseAnticipateEnd));
            if (time < PulsePeakTime)
                return Vector2.Lerp(anticipate, peak, Mathf.SmoothStep(0f, 1f, (time - PulseAnticipateEnd) / (PulsePeakTime - PulseAnticipateEnd)));
            if (time < PulseCutTime)
                return peak;
            if (time < PulseRecoilEnd)
                return Vector2.Lerp(peak, recoil, Mathf.SmoothStep(0f, 1f, (time - PulseCutTime) / (PulseRecoilEnd - PulseCutTime)));
            if (finalPulse)
            {
                var swellDuration = Mathf.Max(0.01f, CountdownDuration - TNTWarning[TNTWarning.Length - 1] / CTRFPS - PulseRecoilEnd);
                var swell = Mathf.Clamp01((time - PulseRecoilEnd) / swellDuration);
                return Vector2.Lerp(recoil, new Vector2(FinalSwellXZ, FinalSwellY), swell * swell);
            }
            if (time < PulseSecondaryEnd)
                return Vector2.Lerp(recoil, secondary, Mathf.SmoothStep(0f, 1f, (time - PulseRecoilEnd) / (PulseSecondaryEnd - PulseRecoilEnd)));
            if (time < PulseSettleEnd)
                return Vector2.Lerp(secondary, Vector2.one, Mathf.SmoothStep(0f, 1f, (time - PulseSecondaryEnd) / (PulseSettleEnd - PulseSecondaryEnd)));
            return Vector2.one;
        }

        private void ThrowOff()
        {
            if (_exploded || _targetCar == null)
                return;

            var root = _targetRoot != null ? _targetRoot : _targetCar.transform;
            var up = root.up.sqrMagnitude > 0.001f ? root.up.normalized : Vector3.up;
            var inherited = _targetCar.Rigidbody != null ? _targetCar.Rigidbody.velocity : Vector3.zero;
            var velocity = inherited + up * ThrowOffUpSpeed;

            var controller = CarController.Instance;
            if (controller != null && _targetCar == controller.CurrentCar && _networkOwnerPlayerId != 0 && _networkInstanceId != 0 && NetworkController.Instance != null)
                NetworkController.Instance.BroadcastBoomBoxDetach(_networkOwnerPlayerId, _networkInstanceId, velocity);

            ApplyThrowOff(velocity);
        }

        private void ApplyThrowOff(Vector3 velocity)
        {
            if (_exploded || _targetCar == null)
                return;

            transform.SetParent(null, true);
            _throwOffVelocity = velocity;
            _attached = false;
            _attaching = false;
            _thrownOff = true;
            _targetCar.OnIncomingDamageTrigger -= HandleAttachedIncomingHit;
            _targetCar = null;
            _targetRoot = null;
            _targetHead = null;
        }

        private void UpdateThrownOff()
        {
            var deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            var displacement = _throwOffVelocity * deltaTime;
            var distance = displacement.magnitude;
            if (distance > 0.0001f && _throwOffVelocity.y <= 0f)
            {
                RaycastHit hit;
                if (TryFindGround(transform.position + Vector3.up * 0.05f, Vector3.down, Mathf.Max(0.2f, -displacement.y + 0.2f), out hit))
                {
                    LandAfterThrowOff(hit);
                    return;
                }
            }

            transform.position += displacement;
            _throwOffVelocity += Vector3.down * (ThrowOffGravity * deltaTime);
        }

        private void LandAfterThrowOff(RaycastHit hit)
        {
            var normal = hit.normal.sqrMagnitude > 0.001f ? hit.normal.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(transform.forward, normal);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            transform.rotation = Quaternion.LookRotation(forward.normalized, normal);
            var bottomOffset = GetVisualRootOffsetFromBottom(normal);
            transform.position = hit.point + bottomOffset;
            _thrownOff = false;
            PlayWorldOneShot("boomboxland");
            ItemHazardInteraction.ResolveStacking(this);

        }

        internal long SpawnSequence => _spawnSequence;
        internal bool IsStackCandidate => _deployed && !_falling && !_forwardThrown && !_attaching && !_attached && !_thrownOff && !_exploded;

        internal bool TryGetStackBounds(out Bounds bounds)
        {
            bounds = default;
            if (_visual == null)
                return false;

            var renderers = _visual.GetComponentsInChildren<Renderer>(true);
            var hasBounds = false;
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null)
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
            return hasBounds;
        }

        internal void RemoveForStacking(bool broadcast = true)
        {
            if (_exploded)
                return;
            _exploded = true;
            if (broadcast && _networkOwnerPlayerId != 0 && _networkInstanceId != 0 && NetworkController.Instance != null && _networkOwnerPlayerId == NetworkController.Instance.LocalPlayerId)
                NetworkController.Instance.BroadcastHazardStackRemoved(2, _networkOwnerPlayerId, _networkInstanceId);
            if (_trigger != null)
                _trigger.enabled = false;
            Destroy(gameObject);
        }

        private void OnNetworkHazardStackRemoved(byte hazardType, ushort ownerPlayerId, uint instanceId)
        {
            if (hazardType != 2 || _networkInstanceId == 0 || ownerPlayerId != _networkOwnerPlayerId || instanceId != _networkInstanceId)
                return;
            NetworkController.Instance?.ConsumePendingBoomBoxStackRemoval(ownerPlayerId, instanceId);
            RemoveForStacking(false);
        }

        private static ItemBoomBox FindAttachedBoomBox(DrivableCar car, ItemBoomBox exclude)
        {
            for (var i = ActiveBoomBoxes.Count - 1; i >= 0; i--)
            {
                var boomBox = ActiveBoomBoxes[i];
                if (boomBox == null)
                {
                    ActiveBoomBoxes.RemoveAt(i);
                    continue;
                }
                if (boomBox != exclude && boomBox._targetCar == car && (boomBox._attached || boomBox._attaching) && !boomBox._exploded)
                    return boomBox;
            }
            return null;
        }

        private bool HandleAttachedIncomingHit(DrivableCar car, Collider incoming)
        {
            if (_exploded || car == null || car != _targetCar || (!_attached && !_attaching) || incoming == null)
                return false;

            var oil = incoming.GetComponentInParent<ItemOilSpill>();
            if (oil != null)
                oil.ConsumeFromBoomBoxCollision();
            else
            {
                var missile = incoming.GetComponentInParent<ItemMissile>();
                if (missile != null)
                    missile.ConsumeFromBoomBoxCollision();
                else
                {
                    var vinyl = incoming.GetComponentInParent<ItemVinylProjectile>();
                    if (vinyl != null)
                        vinyl.ConsumeFromBoomBoxCollision();
                    else
                    {
                        var bowlingBomb = incoming.GetComponentInParent<ItemBowlingBombProjectile>();
                        if (bowlingBomb != null)
                            bowlingBomb.ConsumeFromBoomBoxCollision();
                        else
                        {
                            var mine = incoming.GetComponentInParent<ItemProximityMine>();
                            if (mine != null)
                                mine.ConsumeFromBoomBoxCollision();
                            else
                            {
                                var sourceCar = incoming.GetComponentInParent<DrivableCar>();
                                if (sourceCar == null || sourceCar == car || !sourceCar.DJMaskInvincibilityActive || !sourceCar.ForceConsumeDJMaskFromHazard())
                                    return false;
                            }
                        }
                    }
                }
            }

            Explode();
            return true;

        }

        internal bool CanBeHitByHazard => !_exploded;

        internal static bool TryExplodeAlongSegment(Vector3 from, Vector3 to, float projectileRadius, float extraRadius)
        {
            for (var i = ActiveBoomBoxes.Count - 1; i >= 0; i--)
            {
                var boomBox = ActiveBoomBoxes[i];
                if (boomBox == null)
                {
                    ActiveBoomBoxes.RemoveAt(i);
                    continue;
                }
                if (boomBox._exploded || boomBox._trigger == null || boomBox._visual == null || !boomBox._visual.activeInHierarchy)
                    continue;

                var center = boomBox.transform.TransformPoint(boomBox._trigger.center);
                var scale = boomBox.transform.lossyScale;
                var triggerScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                var radius = boomBox._trigger.radius * triggerScale + Mathf.Max(0f, projectileRadius) + Mathf.Max(0f, extraRadius);
                if (SqrDistanceToSegment(center, from, to) > radius * radius)
                    continue;

                boomBox.ExplodeFromHazard();
                return true;
            }
            return false;
        }

        private static float SqrDistanceToSegment(Vector3 point, Vector3 from, Vector3 to)
        {
            var segment = to - from;
            var lengthSquared = segment.sqrMagnitude;
            if (lengthSquared <= 0.000001f)
                return (point - from).sqrMagnitude;
            var t = Mathf.Clamp01(Vector3.Dot(point - from, segment) / lengthSquared);
            return (point - (from + segment * t)).sqrMagnitude;
        }

        internal void ExplodeFromHazard()
        {
            Explode();
        }

        internal void ConsumeFromBowlingBomb()
        {
            DestroyWithoutExplosion();
        }

        private int GetRequiredHopCount()
        {
            return 5;
        }

        private void Explode(DrivableCar ignoredCar = null, bool applyDamage = true)
        {
            if (_exploded)
                return;
            _exploded = true;
            if (_targetCar != null)
                _targetCar.OnIncomingDamageTrigger -= HandleAttachedIncomingHit;
            if (_trigger != null)
                _trigger.enabled = false;
            if (_visual != null)
                _visual.SetActive(false);

            var position = transform.position;
            ItemProximityMine.SpawnExplosion(position, transform.rotation);
            RevlineItemTargetNotifier.NotifyExplosion(position, ExplosionRadius, RevlineItemType.BoomBox, _ownerCar);
            PlayExplosionSound(position);
            if (applyDamage)
                ApplyExplosionDamage(position, ignoredCar);
            Object.Destroy(gameObject);
        }

        private void DestroyWithoutExplosion()
        {
            if (_exploded)
                return;
            _exploded = true;
            if (_targetCar != null)
                _targetCar.OnIncomingDamageTrigger -= HandleAttachedIncomingHit;
            if (_trigger != null)
                _trigger.enabled = false;
            if (_visual != null)
                _visual.SetActive(false);
            Object.Destroy(gameObject);
        }

        private void PlayExplosionSound(Vector3 position)
        {
            var hash = _networkInstanceId * 1664525u + _networkOwnerPlayerId * 1013904223u;
            var variant = (int)((hash >> 16) % 3u) + 1;
            var clip = RevlineSfx.Get("boomboxexplode" + variant);
            if (clip == null)
                return;
            var host = new GameObject("Revline BoomBox Explosion Audio");
            host.transform.position = position;
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            ItemMissile.ConfigureWorldAudioSource(source);
            source.maxDistance = ExplosionAudioMaxDistance;
            source.PlayOneShot(clip, 1f);
            Object.Destroy(host, Mathf.Max(1f, clip.length + 0.1f));
        }

        private void CreateAudioSource()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.loop = false;
            ItemMissile.ConfigureWorldAudioSource(_audioSource);
            _audioSource.maxDistance = ExplosionAudioMaxDistance;
        }

        private void PlayWorldOneShot(string clipName)
        {
            if (_audioSource == null)
                return;
            var clip = RevlineSfx.Get(clipName);
            if (clip != null)
                _audioSource.PlayOneShot(clip, 1f);
        }

        private void ApplyExplosionDamage(Vector3 position, DrivableCar ignoredCar)
        {
            var count = Physics.OverlapSphereNonAlloc(position, ExplosionRadius, ExplosionHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var carCount = 0;
            for (var i = 0; i < count; i++)
            {
                var collider = ExplosionHits[i];
                ExplosionHits[i] = null;
                if (collider == null)
                    continue;
                var car = collider.GetComponentInParent<DrivableCar>();
                if (car == null || car == ignoredCar)
                    continue;
                var duplicate = false;
                for (var j = 0; j < carCount; j++)
                {
                    if (ExplosionCars[j] == car)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate || carCount >= ExplosionCars.Length)
                    continue;
                ExplosionCars[carCount++] = car;
            }

            for (var i = 0; i < carCount; i++)
            {
                var car = ExplosionCars[i];
                ExplosionCars[i] = null;
                if (car != null && car.TryApplyMissileHit())
                    NetworkController.Instance?.ReportLocalItemHit(_ownerCar, car);
            }
        }

        private Vector3 GetVisualRootOffsetFromBottom(Vector3 up)
        {
            if (_visual == null)
                return Vector3.zero;
            if (up.sqrMagnitude < 0.001f)
                up = Vector3.up;
            else
                up.Normalize();
            if (_visualRenderers == null)
                _visualRenderers = _visual.GetComponentsInChildren<Renderer>(true);

            var hasBounds = false;
            var bounds = new Bounds();
            var lowest = 0f;
            for (var i = 0; i < _visualRenderers.Length; i++)
            {
                var renderer = _visualRenderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;
                var local = renderer.localBounds;
                var center = local.center;
                var extents = local.extents;
                var rendererTransform = renderer.transform;
                for (var corner = 0; corner < 8; corner++)
                {
                    var point = rendererTransform.TransformPoint(new Vector3(
                        center.x + ((corner & 1) == 0 ? -extents.x : extents.x),
                        center.y + ((corner & 2) == 0 ? -extents.y : extents.y),
                        center.z + ((corner & 4) == 0 ? -extents.z : extents.z)));
                    var height = Vector3.Dot(point, up);
                    if (!hasBounds)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        lowest = height;
                        hasBounds = true;
                        continue;
                    }
                    bounds.Encapsulate(point);
                    if (height < lowest)
                        lowest = height;
                }
            }
            if (!hasBounds)
                return Vector3.zero;
            var bottom = bounds.center + up * (lowest - Vector3.Dot(bounds.center, up));
            return transform.position - bottom;
        }

        private static Vector3 GetAttachPoint(DrivableCar car, Transform root, Transform head)
        {
            if (head != null)
                return head.position;
            return GetKartTopPoint(car, root);
        }

        private static Transform FindDriverHead(DrivableCar car)
        {
            if (car == null || car.DriverSeat == null)
                return null;

            var seat = car.DriverSeat.transform;
            var animator = seat.GetComponentInChildren<Animator>(true);
            var head = GetHumanoidBone(animator, HumanBodyBones.Head);
            if (head == null)
                head = FindBoneByName(seat, "head");
            return head;
        }

        private static Transform GetHumanoidBone(Animator animator, HumanBodyBones bone)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
                return null;
            return animator.GetBoneTransform(bone);
        }

        private static Transform FindBoneByName(Transform root, string keyword)
        {
            if (root == null)
                return null;
            var transforms = root.GetComponentsInChildren<Transform>(true);
            Transform bestMatch = null;
            for (var index = 0; index < transforms.Length; index++)
            {
                var candidate = transforms[index];
                if (candidate.name.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (bestMatch == null || candidate.position.y > bestMatch.position.y)
                    bestMatch = candidate;
            }
            return bestMatch;
        }

        private static Vector3 GetKartTopPoint(DrivableCar car, Transform root)
        {
            var up = root != null && root.up.sqrMagnitude > 0.001f ? root.up.normalized : Vector3.up;
            var seat = car != null && car.DriverSeat != null ? car.DriverSeat.transform : null;
            var center = seat != null ? seat.position : (root != null ? root.position : car.transform.position);
            var renderers = car != null ? car.GetComponentsInChildren<Renderer>(true) : null;
            var hasBounds = false;
            var bounds = new Bounds();
            if (renderers != null)
            {
                for (var i = 0; i < renderers.Length; i++)
                {
                    var renderer = renderers[i];
                    if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer)
                        continue;
                    if (seat != null && (renderer.transform == seat || renderer.transform.IsChildOf(seat)))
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
            }
            if (!hasBounds)
                return center + up * 0.8f;
            var projectedExtent = Mathf.Abs(up.x) * bounds.extents.x + Mathf.Abs(up.y) * bounds.extents.y + Mathf.Abs(up.z) * bounds.extents.z;
            var top = Vector3.Dot(bounds.center, up) + projectedExtent + KartTopPadding;
            return center + up * (top - Vector3.Dot(center, up));
        }

        private static Bounds GetRenderBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var hasBounds = false;
            var bounds = new Bounds(root.transform.position, Vector3.one);
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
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
            return bounds;
        }

        private bool TryFindGround(Vector3 origin, Vector3 direction, float distance, out RaycastHit result)
        {
            result = new RaycastHit();
            var count = Physics.RaycastNonAlloc(origin, direction, GroundHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            var found = false;
            for (var i = 0; i < count; i++)
            {
                var hit = GroundHits[i];
                GroundHits[i] = new RaycastHit();
                if (hit.collider == null || ItemHazardInteraction.IsSplinePointCollider(hit.collider) || hit.collider.GetComponentInParent<DrivableCar>() != null || hit.collider.transform.IsChildOf(transform))
                    continue;
                if (hit.distance >= nearest)
                    continue;
                nearest = hit.distance;
                result = hit;
                found = true;
            }
            return found;
        }

        private void OnDestroy()
        {
            ItemHazardInteraction.Unregister(this);
            DrivableCar.OnDeathPlaneTriggered -= HandleDeathPlaneTriggered;
            NetworkController.BoomBoxAttached -= HandleNetworkAttach;
            NetworkController.BoomBoxDetached -= HandleNetworkDetach;
            if (_networkInstanceId != 0)
                NetworkController.HazardStackRemoved -= OnNetworkHazardStackRemoved;
            if (_targetCar != null)
                _targetCar.OnIncomingDamageTrigger -= HandleAttachedIncomingHit;
            ActiveBoomBoxes.Remove(this);
        }


    }
}
