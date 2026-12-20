using Revline.Common;
using Revline.AllCityNetwork;
using UnityEngine;

namespace Revline.Plugin
{
    internal class ItemOilSpill : MonoBehaviour
    {
        private const float MinimumActivationDelay = 0.15f;
        private const float MaximumActivationDelay = 1.25f;
        private const float OwnerClearanceDistance = 1.75f;
        private const float TriggerFootprintScale = 1.12f;
        private const float DropDuration = 0.16f;
        private const float GrowDuration = 0.14f;
        private const float HitShrinkDuration = 0.12f;
        private const float FinalScale = 0.8f;
        private const float DropScale = 0.78f;
        private const float DropHeight = 0.16f;
        private const float DropRearOffset = 0.75f;
        private const float DropVerticalOffset = -0.35f;
        private const float GroundEmbedDepth = 0.04f;
        private const float FallSpeed = 10f;
        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];
        private static AudioClip _spawnClip;
        private static AudioClip _landClip;
        private static AudioClip _hitClip;
        private static bool _sfxCached;
        private static readonly Collider[] HazardOverlapHits = new Collider[24];

        private Collider[] _triggers;
        private DrivableCar _ownerCar;
        private Transform _visual;
        private Transform _dropAnchor;
        private AudioSource _audioSource;
        private Rigidbody _body;
        private Vector3 _authoredScale;
        private Vector3 _dropStart;
        private Vector3 _dropEnd;
        private Vector3 _dropForward;
        private Vector3 _dropUp;
        private Vector3 _groundPoint;
        private Quaternion _groundRotation;
        private float _deploymentTimer;
        private float _activationTimer;
        private float _shrinkTimer;
        private bool _landed;
        private bool _falling;
        private bool _grown;
        private bool _armed;
        private bool _consumed;
        private ushort _networkOwnerPlayerId;
        private uint _networkInstanceId;
        private long _spawnSequence;

        internal static void Spawn()
        {
            var controller = CarController.Instance;
            Spawn(controller != null ? controller.CurrentCar : null);
        }

        internal static void Spawn(DrivableCar car)
        {
            Spawn(car, 0, 0);
        }

        internal static void Spawn(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId)
        {
            Vector3 position;
            Quaternion rotation;
            if (!TryGetDropPose(car, out position, out rotation))
                return;
            SpawnAtPose(car, networkOwnerPlayerId, networkInstanceId, position, rotation);
        }

        internal static bool TryGetDropPose(DrivableCar car, out Vector3 position, out Quaternion rotation)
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

            position = source.position - forward * DropRearOffset + up * DropVerticalOffset;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        internal static void SpawnAtPose(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId, Vector3 position, Quaternion rotation)
        {
            var prefab = RevlineItemAssets.GetRandomOilSpillPrefab();
            if (prefab == null)
            {
                Debug.LogWarning("[Revline] Oil Spill assets are missing!!");
                return;
            }
            if (car == null)
                return;

            var up = rotation * Vector3.up;
            if (up.sqrMagnitude < 0.001f)
                up = Vector3.up;
            else
                up.Normalize();
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();

            var dropStart = position;
            var dropEnd = dropStart - up * DropHeight;

            var item = new GameObject("OilSpillDrop");
            item.transform.position = dropStart;
            item.transform.rotation = Quaternion.LookRotation(forward, up);

            var visual = Instantiate(prefab);
            var authoredScale = visual.transform.localScale * FinalScale;
            visual.name = "Visual";
            visual.transform.SetParent(item.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = authoredScale * DropScale;

            var bodies = visual.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < bodies.Length; i++)
                Destroy(bodies[i]);

            var triggers = ExpandTriggerFootprints(visual);
            if (triggers.Length == 0)
            {
                Destroy(item);
                return;
            }

            for (var i = 0; i < triggers.Length; i++)
            {
                triggers[i].isTrigger = true;
                triggers[i].enabled = false;
            }

            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = false;

            CacheSfx();
            var audioSource = item.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            ItemMissile.ConfigureWorldAudioSource(audioSource);

            var oilSpill = item.AddComponent<ItemOilSpill>();
            oilSpill.Initialize(triggers, car, null, visual.transform, authoredScale, dropStart, dropEnd, forward, up, audioSource, body, networkOwnerPlayerId, networkInstanceId);
            if (_spawnClip != null)
                audioSource.PlayOneShot(_spawnClip, 1f);
        }

        private void Initialize(Collider[] triggers, DrivableCar ownerCar, Transform dropAnchor, Transform visual, Vector3 authoredScale, Vector3 dropStart, Vector3 dropEnd, Vector3 dropForward, Vector3 dropUp, AudioSource audioSource, Rigidbody body, ushort networkOwnerPlayerId, uint networkInstanceId)
        {
            _triggers = triggers;
            _ownerCar = ownerCar;
            _dropAnchor = dropAnchor;
            _audioSource = audioSource;
            _body = body;
            _visual = visual;
            _networkOwnerPlayerId = networkOwnerPlayerId;
            _networkInstanceId = networkInstanceId;
            _spawnSequence = ItemHazardInteraction.Register(this);
            if (_networkInstanceId != 0)
            {
                NetworkController.OilSpillConsumed += OnNetworkOilSpillConsumed;
                NetworkController.HazardStackRemoved += OnNetworkHazardStackRemoved;
            }
            _authoredScale = authoredScale;
            _dropStart = dropStart;
            _dropEnd = dropEnd;
            _dropForward = dropForward;
            _dropUp = dropUp;
            ItemHazardInteraction.ResolveStacking(this);
        }

        private void Update()
        {
            if (_consumed)
            {
                _shrinkTimer += Time.deltaTime;
                var t = Mathf.Clamp01(_shrinkTimer / HitShrinkDuration);
                if (_visual != null)
                    _visual.localScale = Vector3.Lerp(_authoredScale, Vector3.zero, t);
                if (t >= 1f)
                    Destroy(gameObject);
                return;
            }

            if (!_landed)
            {
                if (_falling)
                {
                    UpdateFalling();
                    return;
                }

                _deploymentTimer += Time.deltaTime;
                var t = Mathf.Clamp01(_deploymentTimer / DropDuration);
                var eased = 1f - (1f - t) * (1f - t);
                if (_dropAnchor != null)
                {
                    var up = _dropAnchor.up.sqrMagnitude > 0.001f ? _dropAnchor.up.normalized : _dropUp;
                    var forward = Vector3.ProjectOnPlane(_dropAnchor.forward, up);
                    if (forward.sqrMagnitude < 0.001f)
                        forward = _dropForward;
                    forward.Normalize();
                    _dropStart = _dropAnchor.position - forward * DropRearOffset + up * DropVerticalOffset;
                    _dropEnd = _dropStart - up * DropHeight;
                }
                transform.position = Vector3.Lerp(_dropStart, _dropEnd, eased);
                if (t >= 1f)
                    FinishDrop();
                return;
            }

            if (!_grown)
            {
                _deploymentTimer += Time.deltaTime;
                var t = Mathf.Clamp01(_deploymentTimer / GrowDuration);
                if (_visual != null)
                    _visual.localScale = Vector3.Lerp(_authoredScale * DropScale, _authoredScale, t);
                if (t >= 1f)
                {
                    if (_visual != null)
                        _visual.localScale = _authoredScale;
                    _grown = true;
                }
                return;
            }

            if (_armed)
                return;

            _activationTimer += Time.deltaTime;
            var ownerClear = _ownerCar == null || (_ownerCar.transform.position - transform.position).sqrMagnitude >= OwnerClearanceDistance * OwnerClearanceDistance;
            if ((_activationTimer < MinimumActivationDelay || !ownerClear) && _activationTimer < MaximumActivationDelay)
                return;

            _armed = true;
            gameObject.name = "SpinoutTrigger";
            if (_body != null)
                _body.detectCollisions = true;
            for (var i = 0; i < _triggers.Length; i++)
            {
                if (_triggers[i] != null)
                    _triggers[i].enabled = true;
            }
        }

        private void FinishDrop()
        {
            transform.SetParent(null, true);

            var up = _dropAnchor != null && _dropAnchor.up.sqrMagnitude > 0.001f ? _dropAnchor.up.normalized : _dropUp;
            var forward = _dropAnchor != null ? Vector3.ProjectOnPlane(_dropAnchor.forward, up) : _dropForward;
            if (forward.sqrMagnitude < 0.001f)
                forward = _dropForward.sqrMagnitude > 0.001f ? _dropForward : Vector3.forward;
            forward.Normalize();

            var desiredPoint = transform.position;
            RaycastHit hit;
            if (TryFindGround(desiredPoint + Vector3.up * 3f, Vector3.down, 12f, _ownerCar, out hit)
                || TryFindGround(desiredPoint + up * 2.5f, -up, 10f, _ownerCar, out hit))
            {
                LandOnGround(hit, forward);
                return;
            }

            _dropForward = forward;
            _dropUp = up;
            _falling = true;
            _deploymentTimer = 0f;
        }

        private void UpdateFalling()
        {
            var step = FallSpeed * Time.deltaTime;
            RaycastHit hit;
            if (TryFindGround(transform.position + Vector3.up * 0.1f, Vector3.down, step + 0.2f, _ownerCar, out hit))
            {
                LandOnGround(hit, _dropForward);
                return;
            }

            transform.position += Vector3.down * step;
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

            _groundPoint = hit.point - groundNormal * GroundEmbedDepth;
            _groundRotation = Quaternion.LookRotation(roadForward, groundNormal);
            transform.position = _groundPoint;
            transform.rotation = _groundRotation;
            transform.up = _groundRotation * Vector3.up;
            if (_audioSource != null && _landClip != null)
                _audioSource.PlayOneShot(_landClip, 1f);
            _falling = false;
            _landed = true;
            _deploymentTimer = 0f;
            _activationTimer = 0f;
            gameObject.name = "OilSpillDrop";
            if (_body != null)
                _body.detectCollisions = false;
            if (_triggers != null)
            {
                for (var i = 0; i < _triggers.Length; i++)
                {
                    if (_triggers[i] != null)
                        _triggers[i].enabled = false;
                }
            }
            ItemHazardInteraction.ResolveStacking(this);
        }

        private void FixedUpdate()
        {
            if (!_armed || _consumed || _triggers == null)
                return;

            for (var triggerIndex = 0; triggerIndex < _triggers.Length; triggerIndex++)
            {
                var source = _triggers[triggerIndex];
                if (source == null || !source.enabled)
                    continue;

                var hitCount = ItemHazardInteraction.FindOverlappingDamageTriggers(source, HazardOverlapHits);
                for (var i = 0; i < hitCount; i++)
                {
                    var other = HazardOverlapHits[i];
                    HazardOverlapHits[i] = null;
                    if (other == null || other == source || other.transform == transform || other.transform.IsChildOf(transform))
                        continue;
                    if (other.GetComponentInParent<ItemOilSpill>() != null)
                        continue;
                    if (!ItemHazardInteraction.IsDamageTrigger(other))
                        continue;

                    Consume();
                    return;
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            TryConsumeFromHazard(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryConsumeFromHazard(other);
        }

        private void TryConsumeFromHazard(Collider other)
        {
            if (_consumed || other == null || other.transform == transform || other.transform.IsChildOf(transform))
                return;

            if (DrivableCar.IsPortalTrigger(other))
            {
                RemoveForStacking();
                return;
            }

            if (!_armed || other.GetComponentInParent<ItemOilSpill>() != null)
                return;

            if (ItemHazardInteraction.IsDamageTrigger(other))
                Consume();
        }

        private void OnRevlineKartDamageTrigger(DrivableCar car)
        {
            if (!_armed || _consumed || car == null)
                return;

            NetworkController.Instance?.ReportLocalItemHit(_ownerCar, car);
            Consume();
        }

        private void Consume(bool broadcast = true)
        {
            if (_consumed)
                return;

            _consumed = true;
            if (broadcast && _networkOwnerPlayerId != 0 && _networkInstanceId != 0)
                NetworkController.Instance?.BroadcastOilSpillConsumed(_networkOwnerPlayerId, _networkInstanceId);
            _shrinkTimer = 0f;
            if (_audioSource != null && _hitClip != null)
                _audioSource.PlayOneShot(_hitClip, 1f);
            for (var i = 0; i < _triggers.Length; i++)
            {
                if (_triggers[i] != null)
                    _triggers[i].enabled = false;
            }
        }



        internal long SpawnSequence => _spawnSequence;
        internal bool IsStackCandidate => !_consumed;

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

        internal void ConsumeFromBoomBoxCollision()
        {
            if (_consumed)
                return;
            if (_networkOwnerPlayerId != 0 && _networkInstanceId != 0)
                NetworkController.Instance?.BroadcastOilSpillConsumed(_networkOwnerPlayerId, _networkInstanceId);
            RemoveForStacking(false);
        }

        internal void RemoveForStacking(bool broadcast = true)
        {
            if (_consumed)
                return;

            _consumed = true;
            if (broadcast && _networkOwnerPlayerId != 0 && _networkInstanceId != 0 && NetworkController.Instance != null && _networkOwnerPlayerId == NetworkController.Instance.LocalPlayerId)
                NetworkController.Instance.BroadcastHazardStackRemoved(0, _networkOwnerPlayerId, _networkInstanceId);
            if (_triggers != null)
            {
                for (var i = 0; i < _triggers.Length; i++)
                {
                    if (_triggers[i] != null)
                        _triggers[i].enabled = false;
                }
            }
            Destroy(gameObject);
        }

        private void OnNetworkOilSpillConsumed(ushort ownerPlayerId, uint instanceId)
        {
            if (_networkInstanceId == 0 || ownerPlayerId != _networkOwnerPlayerId || instanceId != _networkInstanceId)
                return;
            Consume(false);
        }

        private void OnNetworkHazardStackRemoved(byte hazardType, ushort ownerPlayerId, uint instanceId)
        {
            if (hazardType != 0 || _networkInstanceId == 0 || ownerPlayerId != _networkOwnerPlayerId || instanceId != _networkInstanceId)
                return;
            RemoveForStacking(false);
        }

        private void OnDestroy()
        {
            ItemHazardInteraction.Unregister(this);
            if (_networkInstanceId != 0)
            {
                NetworkController.OilSpillConsumed -= OnNetworkOilSpillConsumed;
                NetworkController.HazardStackRemoved -= OnNetworkHazardStackRemoved;
            }
        }

        private static Collider[] ExpandTriggerFootprints(GameObject visual)
        {
            var authored = visual.GetComponentsInChildren<Collider>(true);
            if (authored.Length == 0)
                return authored;

            var triggers = new System.Collections.Generic.List<Collider>(authored.Length * 2);
            for (var i = 0; i < authored.Length; i++)
            {
                var collider = authored[i];
                if (collider == null)
                    continue;

                var box = collider as BoxCollider;
                if (box != null)
                {
                    var size = box.size;
                    size.x *= TriggerFootprintScale;
                    size.z *= TriggerFootprintScale;
                    box.size = size;
                    triggers.Add(box);
                    continue;
                }

                var sphere = collider as SphereCollider;
                if (sphere != null)
                {
                    sphere.radius *= TriggerFootprintScale;
                    triggers.Add(sphere);
                    continue;
                }

                var capsule = collider as CapsuleCollider;
                if (capsule != null)
                {
                    capsule.radius *= TriggerFootprintScale;
                    triggers.Add(capsule);
                    continue;
                }

                var mesh = collider as MeshCollider;
                if (mesh != null && mesh.sharedMesh != null)
                {
                    triggers.Add(mesh);
                    continue;
                }

                triggers.Add(collider);
            }

            return triggers.ToArray();
        }

        private static void CacheSfx()
        {
            if (_sfxCached)
                return;

            _sfxCached = true;
            _spawnClip = RevlineSfx.Get("oilspillspawn");
            _landClip = RevlineSfx.Get("oilspillland");
            _hitClip = RevlineSfx.Get("oilspillhit");
        }

        private static bool TryFindGround(Vector3 origin, Vector3 direction, float distance, DrivableCar ownerCar, out RaycastHit result)
        {
            result = new RaycastHit();
            var count = Physics.RaycastNonAlloc(origin, direction, GroundHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            var found = false;

            for (var i = 0; i < count; i++)
            {
                var hit = GroundHits[i];
                GroundHits[i] = new RaycastHit();
                if (hit.collider == null || ItemHazardInteraction.IsSplinePointCollider(hit.collider))
                    continue;

                var hitCar = hit.collider.GetComponentInParent<DrivableCar>();
                if (ownerCar != null && hitCar == ownerCar)
                    continue;

                if (hit.distance >= nearest)
                    continue;

                nearest = hit.distance;
                result = hit;
                found = true;
            }

            return found;
        }
    }
}