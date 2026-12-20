using Revline.Common;
using Revline.AllCityNetwork;
using Revline.TrackToolbox;
using Reptile;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Revline.Plugin
{
    internal class ItemProximityMine : MonoBehaviour
    {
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
            Spawn(car, networkOwnerPlayerId, networkInstanceId, false);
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
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.ProjectOnPlane(car != null && car.Rigidbody != null ? car.Rigidbody.velocity : Vector3.forward, up);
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

        internal static void SpawnAtPose(DrivableCar car, ushort networkOwnerPlayerId, uint networkInstanceId, Vector3 position, Quaternion rotation, bool forwardThrow = false)
        {
            RevlineItemAssets.ResolveVanillaDebugItemAssets();

            var sourceModel = RevlineItemAssets.LandMineModel != null
                ? RevlineItemAssets.LandMineModel
                : RevlineItemAssets.VanillaLandMineModel;
            if (sourceModel == null)
            {
                Debug.LogWarning("[Revline] DJLandMine asset is mising!!");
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

            var item = new GameObject("TumbleTrigger");
            item.transform.position = dropStart;
            item.transform.rotation = Quaternion.LookRotation(forward, up);

            var visual = new GameObject("Visual");
            visual.transform.SetParent(item.transform, false);
            var materialCleanup = visual.AddComponent<ItemRuntimeMaterialCleanup>();
            ItemVisualUtility.CopyRenderHierarchy(sourceModel.transform, visual.transform, null, materialCleanup, true);
            visual.transform.localScale = Vector3.one * 1.5f;

            if (item.GetComponentsInChildren<Renderer>(true).Length == 0)
            {
                Destroy(item);
                Debug.LogWarning("[Revline] DJLandMine contains no renderable mesh.");
                return;
            }

            var mineVfx = AttachProximityMineVfx(item.transform);

            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;

            var collider = item.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.enabled = false;
            collider.radius = 0.975f;
            collider.center = item.transform.InverseTransformPoint(ItemVisualUtility.GetRenderedCenter(visual));

            var hazard = item.AddComponent<ItemProximityMine>();
            hazard.Initialize(collider, visual, mineVfx, car, null, dropStart, dropEnd, forward, up, networkOwnerPlayerId, networkInstanceId, forwardThrow);
            PlayMinePlacementSfx(item, forwardThrow);
        }

        private static void PlayMinePlacementSfx(GameObject mine, bool forwardThrow)
        {
            if (mine == null)
                return;

            var stickyBombClip = RevlineSfx.Get("stickybomb");
            var stickyBombSetClip = RevlineSfx.Get("stickybombset");
            var itemThrowClip = forwardThrow ? RevlineSfx.Get("itemthrow") : null;
            if (stickyBombClip == null && stickyBombSetClip == null && itemThrowClip == null)
                return;

            var source = mine.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            ItemMissile.ConfigureWorldAudioSource(source);

            //if (stickyBombClip != null)
                //source.PlayOneShot(stickyBombClip, 2f);
            if (!forwardThrow && stickyBombSetClip != null)
                source.PlayOneShot(stickyBombSetClip, 1f);
            if (itemThrowClip != null)
                source.PlayOneShot(itemThrowClip, 1f);
        }

        private static GameObject AttachProximityMineVfx(Transform parent)
        {
            var sourcePrefab = RevlineItemAssets.VanillaProximityMinePrefab;
            if (parent == null || sourcePrefab == null)
                return null;

            var vfx = Instantiate(sourcePrefab, parent.position, parent.rotation);
            vfx.name = "DJ Cyber Proximity Mine VFX";
            vfx.transform.SetParent(parent, true);

            var rigidbodies = vfx.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < rigidbodies.Length; i++)
            {
                var body = rigidbodies[i];
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.useGravity = false;
                body.isKinematic = true;
                body.detectCollisions = false;
            }

            var colliders = vfx.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < colliders.Length; i++)
                colliders[i].enabled = false;

            var behaviours = vfx.GetComponentsInChildren<MonoBehaviour>(true);
            for (var i = 0; i < behaviours.Length; i++)
                behaviours[i].enabled = false;

            var mineComponent = FindComponentByTypeName(vfx, "ProximityMine");
            var explosionParticle = GetFieldValue<ParticleSystem>(mineComponent, "explosionParticleSystem");
            var proximityRenderer = GetFieldValue<Renderer>(mineComponent, "proximityRenderer");

            var meshRenderers = vfx.GetComponentsInChildren<MeshRenderer>(true);
            for (var i = 0; i < meshRenderers.Length; i++)
            {
                if (meshRenderers[i] != proximityRenderer)
                    meshRenderers[i].enabled = false;
            }

            var skinnedRenderers = vfx.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (var i = 0; i < skinnedRenderers.Length; i++)
            {
                if (skinnedRenderers[i] != proximityRenderer)
                    skinnedRenderers[i].enabled = false;
            }

            DisableMineLightShadows(vfx);

            var particleSystems = vfx.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < particleSystems.Length; i++)
            {
                var particle = particleSystems[i];
                particle.gameObject.SetActive(true);
                particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (particle != explosionParticle)
                    particle.Play(true);
            }

            DisableMineLightShadows(vfx);
            return vfx;
        }

        internal static void SpawnExplosion(Vector3 position, Quaternion rotation)
        {
            if (!HasExplosionEffectCapacity())
                return;

            RevlineItemAssets.ResolveVanillaDebugItemAssets();
            if (RevlineItemAssets.VanillaProximityMinePrefab == null)
                return;

            var host = new GameObject("Revline Missile Explosion Host");
            host.transform.position = position;
            host.transform.rotation = rotation;
            var vfx = AttachProximityMineVfx(host.transform);
            if (vfx == null)
            {
                Destroy(host);
                return;
            }

            vfx.transform.SetParent(null, true);
            Destroy(host);

            var audioSources = vfx.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < audioSources.Length; i++)
            {
                audioSources[i].Stop();
                audioSources[i].playOnAwake = false;
            }

            var mineComponent = FindComponentByTypeName(vfx, "ProximityMine");
            var explosionParticle = GetFieldValue<ParticleSystem>(mineComponent, "explosionParticleSystem");
            var proximityRenderer = GetFieldValue<Renderer>(mineComponent, "proximityRenderer");
            if (proximityRenderer != null)
                proximityRenderer.enabled = false;

            var particles = vfx.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < particles.Length; i++)
                particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (TryReserveExplosionEffect(explosionParticle))
            {
                explosionParticle.gameObject.SetActive(true);
                explosionParticle.Play(true);
            }

            Destroy(vfx, 2.25f);
        }

        private static bool HasExplosionEffectCapacity()
        {
            CleanupExplosionEffects();
            return ActiveExplosionEffects.Count < MaximumConcurrentExplosionEffects;
        }

        private static bool TryReserveExplosionEffect(ParticleSystem particle)
        {
            if (particle == null)
                return false;

            CleanupExplosionEffects();
            if (ActiveExplosionEffects.Contains(particle))
                return true;
            if (ActiveExplosionEffects.Count >= MaximumConcurrentExplosionEffects)
                return false;

            ActiveExplosionEffects.Add(particle);
            return true;
        }

        private static void CleanupExplosionEffects()
        {
            for (var i = ActiveExplosionEffects.Count - 1; i >= 0; i--)
            {
                var particle = ActiveExplosionEffects[i];
                if (particle == null || !particle.IsAlive(true))
                    ActiveExplosionEffects.RemoveAt(i);
            }
        }

        internal static void DisableMineLightShadows(GameObject root)
        {
            if (root == null)
                return;

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer != null)
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        internal static Component FindComponentByTypeName(GameObject root, string typeName)
        {
            if (root == null || string.IsNullOrEmpty(typeName))
                return null;

            var components = root.GetComponentsInChildren<Component>(true);
            for (var i = 0; i < components.Length; i++)
            {
                var component = components[i];
                if (component != null && string.Equals(component.GetType().Name, typeName, StringComparison.Ordinal))
                    return component;
            }

            return null;
        }

        internal static T GetFieldValue<T>(Component component, string fieldName) where T : class
        {
            if (component == null || string.IsNullOrEmpty(fieldName))
                return null;

            var field = component.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field != null ? field.GetValue(component) as T : null;
        }

        private static readonly RaycastHit[] MineGroundHits = new RaycastHit[16];

        private DrivableCar FindOverlappingCar(Vector3 position)
        {
            var count = Physics.OverlapSphereNonAlloc(position, MineOverlapRadius, HazardOverlapHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var collider = HazardOverlapHits[i];
                HazardOverlapHits[i] = null;
                if (collider == null)
                    continue;
                var car = collider.GetComponentInParent<DrivableCar>();
                if (car == null || car == _ownerCar)
                    continue;
                return car;
            }
            return null;
        }

        private static bool TryFindMineGround(Vector3 origin, Vector3 direction, float distance, DrivableCar ownerCar, out RaycastHit result, out DrivableCar hitCar)
        {
            result = new RaycastHit();
            hitCar = null;
            var count = Physics.RaycastNonAlloc(origin, direction, MineGroundHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            var found = false;

            for (var i = 0; i < count; i++)
            {
                var hit = MineGroundHits[i];
                MineGroundHits[i] = new RaycastHit();
                if (hit.collider == null || ItemHazardInteraction.IsSplinePointCollider(hit.collider))
                    continue;

                var car = hit.collider.GetComponentInParent<DrivableCar>();
                if (ownerCar != null && car == ownerCar)
                    continue;

                if (hit.distance >= nearest)
                    continue;

                nearest = hit.distance;
                result = hit;
                hitCar = car;
                found = true;
            }

            return found;
        }

        private const float MinimumActivationDelay = 0.15f;
        private const float MineOverlapRadius = 0.975f;
        private const float MaximumActivationDelay = 1.25f;
        private const float OwnerClearanceDistance = 1.75f;
        private const float FlashInterval = 0.32f;
        private const float ExplosionCleanupDelay = 2.25f;
        private const int MaximumConcurrentExplosionEffects = 8;
        private const float BeepMaxDistance = 80f;
        private const float FallSpeed = 10f;
        private const float DropDuration = 0.16f;
        private const float DropHeight = 0.16f;
        private const float DropRearOffset = 0.75f;
        private const float DropVerticalOffset = 0.24f;
        private const float ForwardThrowSpeed = 36f;
        private const float ForwardThrowUpSpeed = 7.2f;
        private const float ForwardThrowGravity = 20f;
        private const float ForwardThrowTimeScale = 1.4f;
        private const float ForwardThrowFrontOffset = 1.5f;
        private const float ForwardThrowVerticalOffset = 0.55f;
        private const float ForwardThrowCastRadius = 0.45f;
        private const float ForwardThrowMinGroundNormalY = 0.1f;
        private const float ForwardThrowHitboxDelay = 0.24f;
        private const float ExplosionDamageRadius = 1.5f;
        private const float ForwardThrowLaunchSpeedBoostDuration = 1.5f;
        private const float ForwardThrowLaunchSpeedInheritanceAtZero = 0.55f;
        private const float ForwardThrowLaunchSpeedInheritanceAtUltra = 0.34f;
        private const float ForwardThrowUltraSpeedBonusInheritance = 0.18f;
        private const float ForwardThrowMaximumLaunchSpeedBoostRatio = 0.9f;
        private const float SlowThrowSpeedThreshold = 4f;
        private const float SlowThrowForwardScale = 0.75f;

        private SphereCollider _trigger;
        private GameObject _visual;
        private GameObject _vfx;
        private Component _proximityMine;
        private ParticleSystem _explosionParticle;
        private Renderer _proximityRenderer;
        private Renderer[] _headOffRenderers;
        private Renderer[] _headOnRenderers;
        private float _activationTimer;
        private float _flashTimer;
        private bool _armed;
        private bool _detonated;
        private bool _detonationQueued;
        private bool _flashVisible = true;
        private DrivableCar _ownerCar;
        private AudioSource _audioSource;
        private Transform _dropAnchor;
        private Vector3 _dropStart;
        private Vector3 _dropEnd;
        private Vector3 _fallForward;
        private Vector3 _dropUp;
        private float _deploymentTimer;
        private bool _deployed;
        private bool _falling;
        private bool _forwardThrown;
        private float _forwardThrowAge;
        private Vector3 _forwardThrowVelocity;
        private float _forwardThrowLaunchSpeedBoost;
        private float _forwardThrowLaunchSpeedBoostElapsed;
        private ushort _networkOwnerPlayerId;
        private uint _networkInstanceId;
        private long _spawnSequence;
        private static readonly Collider[] HazardOverlapHits = new Collider[24];
        private static readonly Collider[] ExplosionDamageHits = new Collider[24];
        private static readonly DrivableCar[] ExplosionDamageCars = new DrivableCar[16];
        private static readonly RaycastHit[] ForwardThrowHits = new RaycastHit[16];
        private static readonly List<ParticleSystem> ActiveExplosionEffects = new List<ParticleSystem>(MaximumConcurrentExplosionEffects);

        internal void Initialize(SphereCollider trigger, GameObject visual, GameObject vfx, DrivableCar ownerCar, Transform dropAnchor, Vector3 dropStart, Vector3 dropEnd, Vector3 fallForward, Vector3 dropUp, ushort networkOwnerPlayerId, uint networkInstanceId, bool forwardThrow)
        {
            _trigger = trigger;
            _visual = visual;
            _vfx = vfx;
            _ownerCar = ownerCar;
            _dropAnchor = dropAnchor;
            _dropStart = dropStart;
            _dropEnd = dropEnd;
            _fallForward = fallForward;
            _dropUp = dropUp;
            _forwardThrown = forwardThrow;
            if (_forwardThrown)
            {
                _deployed = true;
                _forwardThrowVelocity = fallForward * ForwardThrowSpeed + dropUp * ForwardThrowUpSpeed;
                if (ownerCar != null && ownerCar.Rigidbody != null)
                {
                    var launchUp = dropUp.sqrMagnitude > 0.001f ? dropUp.normalized : Vector3.up;
                    var ownerSpeed = Vector3.ProjectOnPlane(ownerCar.Rigidbody.velocity, launchUp).magnitude;
                    var sacredSpeed = Mathf.Max(0.001f, ownerCar.SacredMaximumSpeed);
                    var ultraSpeed = Mathf.Max(sacredSpeed + 0.001f, ownerCar.UltraSacredMaximumSpeed);
                    var speedProgress = Mathf.Clamp01(ownerSpeed / ultraSpeed);
                    var inheritance = Mathf.Lerp(ForwardThrowLaunchSpeedInheritanceAtZero, ForwardThrowLaunchSpeedInheritanceAtUltra, speedProgress);
                    var ultraProgress = Mathf.Clamp01((ownerSpeed - sacredSpeed) / (ultraSpeed - sacredSpeed));
                    ultraProgress = Mathf.SmoothStep(0f, 1f, ultraProgress);
                    inheritance += ForwardThrowUltraSpeedBonusInheritance * ultraProgress;
                    _forwardThrowLaunchSpeedBoost = Mathf.Min(ownerSpeed * inheritance, ForwardThrowSpeed * ForwardThrowMaximumLaunchSpeedBoostRatio);
                    if (ownerSpeed < SlowThrowSpeedThreshold)
                    {
                        _forwardThrowVelocity = fallForward * (ForwardThrowSpeed * SlowThrowForwardScale) + dropUp * ForwardThrowUpSpeed;
                        _forwardThrowLaunchSpeedBoost *= SlowThrowForwardScale;
                    }
                }
            }
            _networkOwnerPlayerId = networkOwnerPlayerId;
            _networkInstanceId = networkInstanceId;
            _spawnSequence = ItemHazardInteraction.Register(this);
            if (_networkInstanceId != 0)
            {
                NetworkController.ProximityMineConsumed += OnNetworkProximityMineConsumed;
                NetworkController.HazardStackRemoved += OnNetworkHazardStackRemoved;
            }
            _audioSource = vfx != null ? vfx.GetComponentInChildren<AudioSource>(true) : null;
            if (_audioSource == null)
                _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.loop = false;
            ItemMissile.ConfigureWorldAudioSource(_audioSource);
            if (vfx != null)
            {
                var audioSources = vfx.GetComponentsInChildren<AudioSource>(true);
                for (var i = 0; i < audioSources.Length; i++)
                {
                    if (audioSources[i] == null)
                        continue;
                    audioSources[i].playOnAwake = false;
                    ItemMissile.ConfigureWorldAudioSource(audioSources[i]);
                }
            }
            _proximityMine = FindComponentByTypeName(vfx, "ProximityMine");
            _explosionParticle = GetFieldValue<ParticleSystem>(_proximityMine, "explosionParticleSystem");
            _proximityRenderer = GetFieldValue<Renderer>(_proximityMine, "proximityRenderer");
            if (_proximityRenderer != null)
                _proximityRenderer.transform.localScale *= 1.5f;

            CacheHeadBlinkRenderers();
            ApplyHeadBlink(_flashVisible);

            if (_trigger != null)
                _trigger.enabled = false;

            if (_explosionParticle != null)
                _explosionParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (_proximityRenderer != null)
            {
                _proximityRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _proximityRenderer.enabled = true;
            }

            ItemHazardInteraction.ResolveStacking(this);
        }

        private void Update()
        {
            if (_detonated)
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
                    PlayMineSound(AudioClipID.MineBeep);
                }
                return;
            }

            _flashTimer += Time.deltaTime;
            if (_flashTimer < FlashInterval)
                return;

            _flashTimer -= FlashInterval;
            _flashVisible = !_flashVisible;

            if (_proximityRenderer != null)
            {
                _proximityRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _proximityRenderer.enabled = _flashVisible;
            }

            ApplyHeadBlink(_flashVisible);

            if (_flashVisible)
                PlayMineSound(AudioClipID.MineBeep);
        }

        private void CacheHeadBlinkRenderers()
        {
            _headOffRenderers = GetChildRenderers("ExplosiveHeadOff");
            _headOnRenderers = GetChildRenderers("ExplosiveHeadOn");
        }

        private Renderer[] GetChildRenderers(string childName)
        {
            if (_visual == null)
                return Array.Empty<Renderer>();

            var child = FindChildRecursive(_visual.transform, childName);
            if (child == null)
                return Array.Empty<Renderer>();

            return child.GetComponentsInChildren<Renderer>(true);
        }

        private Transform FindChildRecursive(Transform root, string childName)
        {
            if (root == null)
                return null;

            if (root.name == childName)
                return root;

            for (var i = 0; i < root.childCount; i++)
            {
                var result = FindChildRecursive(root.GetChild(i), childName);
                if (result != null)
                    return result;
            }

            return null;
        }

        private void ApplyHeadBlink(bool visible)
        {
            SetRenderersEnabled(_headOffRenderers, !visible);
            SetRenderersEnabled(_headOnRenderers, visible);
        }

        private void SetRenderersEnabled(Renderer[] renderers, bool enabled)
        {
            if (renderers == null)
                return;

            for (var i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    renderers[i].enabled = enabled;
            }
        }

        private void UpdateForwardThrow()
        {
            var deltaTime = Time.deltaTime * ForwardThrowTimeScale;
            if (deltaTime <= 0f)
                return;

            _forwardThrowAge += deltaTime;
            if (_forwardThrowAge >= ForwardThrowHitboxDelay && _trigger != null)
                _trigger.enabled = true;

            var launchSpeedBoost = GetForwardThrowLaunchSpeedBoost();
            _forwardThrowLaunchSpeedBoostElapsed = Mathf.Min(ForwardThrowLaunchSpeedBoostDuration, _forwardThrowLaunchSpeedBoostElapsed + deltaTime);
            var displacement = (_forwardThrowVelocity + _fallForward * launchSpeedBoost) * deltaTime;
            var distance = displacement.magnitude;
            if (distance > 0.0001f)
            {
                var direction = displacement / distance;
                var count = Physics.SphereCastNonAlloc(transform.position, ForwardThrowCastRadius, direction, ForwardThrowHits, distance + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var nearest = float.PositiveInfinity;
                var found = false;
                var bestHit = new RaycastHit();
                DrivableCar bestHitCar = null;
                for (var i = 0; i < count; i++)
                {
                    var hit = ForwardThrowHits[i];
                    ForwardThrowHits[i] = new RaycastHit();
                    if (hit.collider == null || ItemHazardInteraction.IsSplinePointCollider(hit.collider))
                        continue;
                    var hitCar = hit.collider.GetComponentInParent<DrivableCar>();
                    if (hitCar == _ownerCar)
                        continue;
                    if (hit.distance >= nearest)
                        continue;
                    nearest = hit.distance;
                    bestHit = hit;
                    bestHitCar = hitCar;
                    found = true;
                }

                if (found)
                {
                    if (bestHitCar != null)
                    {
                        transform.position = bestHit.point;
                        _detonationQueued = true;
                        Detonate();
                        return;
                    }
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
                        RevlineItemTargetNotifier.NotifyDirectHit(bestHit.collider, RevlineItemType.ProximityMine, bestHit.point, _ownerCar);
                        _detonationQueued = true;
                        Detonate();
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

        private void UpdateDeployment()
        {
            _deploymentTimer += Time.deltaTime;
            var t = Mathf.Clamp01(_deploymentTimer / DropDuration);
            var eased = 1f - (1f - t) * (1f - t);

            if (_dropAnchor != null)
            {
                var up = _dropAnchor.up.sqrMagnitude > 0.001f ? _dropAnchor.up.normalized : _dropUp;
                var forward = Vector3.ProjectOnPlane(_dropAnchor.forward, up);
                if (forward.sqrMagnitude < 0.001f)
                    forward = _fallForward;
                if (forward.sqrMagnitude < 0.001f)
                    forward = Vector3.forward;
                forward.Normalize();
                _dropStart = _dropAnchor.position - forward * DropRearOffset + up * DropVerticalOffset;
                _dropEnd = _dropStart - up * DropHeight;
                _fallForward = forward;
                _dropUp = up;
            }

            transform.position = Vector3.Lerp(_dropStart, _dropEnd, eased);

            var overlappingCar = FindOverlappingCar(transform.position);
            if (overlappingCar != null)
            {
                _detonationQueued = true;
                Detonate();
                return;
            }

            if (t >= 1f)
                FinishDeployment();
        }

        private void FinishDeployment()
        {
            transform.SetParent(null, true);
            _deployed = true;
            _activationTimer = 0f;

            var up = _dropAnchor != null && _dropAnchor.up.sqrMagnitude > 0.001f ? _dropAnchor.up.normalized : _dropUp;
            var forward = _fallForward.sqrMagnitude > 0.001f ? _fallForward : Vector3.forward;
            RaycastHit hit;
            DrivableCar hitCar;
            if (TryFindMineGround(transform.position + Vector3.up * 3f, Vector3.down, 12f, _ownerCar, out hit, out hitCar)
                || TryFindMineGround(transform.position + up * 2.5f, -up, 10f, _ownerCar, out hit, out hitCar))
            {
                if (hitCar != null)
                {
                    transform.position = hit.point;
                    _detonationQueued = true;
                    Detonate();
                    return;
                }
                LandOnGround(hit, forward);
                return;
            }

            _falling = true;
        }

        private void LandOnGround(RaycastHit hit, Vector3 forward)
        {
            var wasForwardThrown = _forwardThrown;
            var groundNormal = hit.normal.sqrMagnitude > 0.001f ? hit.normal.normalized : Vector3.up;
            var roadForward = Vector3.ProjectOnPlane(forward, groundNormal);
            if (roadForward.sqrMagnitude < 0.001f)
                roadForward = Vector3.ProjectOnPlane(transform.forward, groundNormal);
            if (roadForward.sqrMagnitude < 0.001f)
                roadForward = Vector3.forward;
            roadForward.Normalize();

            transform.position = hit.point;
            transform.rotation = Quaternion.LookRotation(roadForward, groundNormal);
            transform.up = groundNormal;
            _fallForward = roadForward;
            _falling = false;
            _forwardThrown = false;
            _activationTimer = 0f;
            if (_trigger != null)
                _trigger.enabled = false;
            if (wasForwardThrown)
                PlayForwardThrowLandingSfx();
            ItemHazardInteraction.ResolveStacking(this);
        }

        private void UpdateFalling()
        {
            var overlappingCar = FindOverlappingCar(transform.position);
            if (overlappingCar != null)
            {
                _detonationQueued = true;
                Detonate();
                return;
            }

            var step = FallSpeed * Time.deltaTime;
            RaycastHit hit;
            DrivableCar hitCar;
            if (TryFindMineGround(transform.position + Vector3.up * 0.1f, Vector3.down, step + 0.2f, _ownerCar, out hit, out hitCar))
            {
                if (hitCar != null)
                {
                    transform.position = hit.point;
                    _detonationQueued = true;
                    Detonate();
                    return;
                }
                LandOnGround(hit, _fallForward);
                return;
            }

            transform.position += Vector3.down * step;
        }

        internal bool CanBeHitByHazard => (_armed || _forwardThrown) && !_detonated && !_detonationQueued;

        internal void DetonateFromHazard()
        {
            if (!CanBeHitByHazard)
                return;

            _detonationQueued = true;
            Detonate();
        }

        private void FixedUpdate()
        {
            if (!CanBeHitByHazard || _trigger == null || !_trigger.enabled)
                return;

            var hitCount = ItemHazardInteraction.FindOverlappingDamageTriggers(_trigger, HazardOverlapHits);
            for (var i = 0; i < hitCount; i++)
            {
                var other = HazardOverlapHits[i];
                HazardOverlapHits[i] = null;
                if (other == null || other == _trigger || other.transform == transform || other.transform.IsChildOf(transform))
                    continue;
                if (other.GetComponentInParent<ItemProximityMine>() != null)
                    continue;
                if (!ItemHazardInteraction.IsDamageTrigger(other))
                    continue;

                DetonateFromHazard();
                return;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            TryDetonateFromHazard(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryDetonateFromHazard(other);
        }

        private void TryDetonateFromHazard(Collider other)
        {
            if (_detonated || _detonationQueued || other == null || other.transform == transform || other.transform.IsChildOf(transform))
                return;

            if (DrivableCar.IsPortalTrigger(other))
            {
                RemoveForStacking();
                return;
            }

            if (!CanBeHitByHazard || other.GetComponentInParent<ItemProximityMine>() != null)
                return;

            var hitCar = other.GetComponentInParent<DrivableCar>();
            if (hitCar != null)
            {
                if (_forwardThrown && hitCar == _ownerCar)
                    return;
                _detonationQueued = true;
                Detonate();
                return;
            }

            if (ItemHazardInteraction.IsDamageTrigger(other))
                DetonateFromHazard();
        }

        private void OnRevlineKartDamageTrigger(DrivableCar car)
        {
            if ((!_armed && !_forwardThrown) || _detonated || _detonationQueued || car == null)
                return;
            if (_forwardThrown && car == _ownerCar)
                return;

            NetworkController.Instance?.ReportLocalItemHit(_ownerCar, car);
            _detonationQueued = true;
            Detonate();
        }

        private void Detonate(bool broadcast = true)
        {
            if (_detonated)
                return;

            _detonated = true;
            ApplyExplosionDamage(transform.position);
            RevlineItemTargetNotifier.NotifyExplosion(transform.position, ExplosionDamageRadius, RevlineItemType.ProximityMine, _ownerCar);
            if (broadcast && _networkInstanceId != 0)
                NetworkController.Instance?.BroadcastProximityMineConsumed(_networkOwnerPlayerId, _networkInstanceId);
            if (_trigger != null)
                _trigger.enabled = false;

            DetachVfx();

            var playExplosionEffect = TryReserveExplosionEffect(_explosionParticle);
            if (playExplosionEffect && _proximityMine != null)
            {
                try
                {
                    var explode = _proximityMine.GetType().GetMethod(
                        "Explode",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null,
                        Type.EmptyTypes,
                        null);

                    if (explode != null)
                    {
                        explode.Invoke(_proximityMine, null);
                    }
                }
                catch
                {
                }
            }

            if (playExplosionEffect)
                ForceExplosionParticle();

            PlayMineSound(AudioClipID.MineExplosion);

            RemoveMineKeepExplosion();
        }

        private void ApplyExplosionDamage(Vector3 position)
        {
            var count = Physics.OverlapSphereNonAlloc(position, ExplosionDamageRadius, ExplosionDamageHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var carCount = 0;
            for (var i = 0; i < count; i++)
            {
                var collider = ExplosionDamageHits[i];
                ExplosionDamageHits[i] = null;
                if (collider == null)
                    continue;

                var car = collider.GetComponentInParent<DrivableCar>();
                if (car == null || (_forwardThrown && car == _ownerCar))
                    continue;

                var duplicate = false;
                for (var j = 0; j < carCount; j++)
                {
                    if (ExplosionDamageCars[j] == car)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate || carCount >= ExplosionDamageCars.Length)
                    continue;

                ExplosionDamageCars[carCount++] = car;
            }

            for (var i = 0; i < carCount; i++)
            {
                var car = ExplosionDamageCars[i];
                ExplosionDamageCars[i] = null;
                if (car != null && car.TryApplyMissileHit())
                    NetworkController.Instance?.ReportLocalItemHit(_ownerCar, car);
            }
        }

        private void DetachVfx()
        {
            if (_vfx == null)
                return;

            _vfx.transform.SetParent(null, true);
            _vfx.SetActive(true);
        }

        private void ForceExplosionParticle()
        {
            if (_explosionParticle == null)
                return;

            _explosionParticle.gameObject.SetActive(true);
            _explosionParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _explosionParticle.Play(true);
        }

        private void RemoveMineKeepExplosion()
        {
            if (_proximityRenderer != null)
                _proximityRenderer.enabled = false;

            if (_visual != null)
            {
                var renderers = _visual.GetComponentsInChildren<Renderer>(true);
                for (var i = 0; i < renderers.Length; i++)
                    renderers[i].enabled = false;
            }

            if (_vfx != null)
                Destroy(_vfx, ExplosionCleanupDelay);

            Destroy(gameObject);
        }



        internal long SpawnSequence => _spawnSequence;
        internal bool IsStackCandidate => !_detonated && !_detonationQueued;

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
            if (_detonated || _detonationQueued)
                return;
            RemoveForStacking();
        }

        internal void RemoveForStacking(bool broadcast = true)
        {
            if (_detonated || _detonationQueued)
                return;

            _detonated = true;
            if (broadcast && _networkOwnerPlayerId != 0 && _networkInstanceId != 0 && NetworkController.Instance != null && _networkOwnerPlayerId == NetworkController.Instance.LocalPlayerId)
                NetworkController.Instance.BroadcastHazardStackRemoved(1, _networkOwnerPlayerId, _networkInstanceId);
            _detonationQueued = true;
            if (_trigger != null)
                _trigger.enabled = false;
            if (_vfx != null)
                Destroy(_vfx);
            Destroy(gameObject);
        }

        private void OnNetworkProximityMineConsumed(ushort ownerPlayerId, uint instanceId)
        {
            if (_networkInstanceId == 0 || ownerPlayerId != _networkOwnerPlayerId || instanceId != _networkInstanceId)
                return;
            Detonate(false);
        }

        private void OnNetworkHazardStackRemoved(byte hazardType, ushort ownerPlayerId, uint instanceId)
        {
            if (hazardType != 1 || _networkInstanceId == 0 || ownerPlayerId != _networkOwnerPlayerId || instanceId != _networkInstanceId)
                return;
            RemoveForStacking(false);
        }

        private void OnDestroy()
        {
            ItemHazardInteraction.Unregister(this);
            if (_networkInstanceId != 0)
            {
                NetworkController.ProximityMineConsumed -= OnNetworkProximityMineConsumed;
                NetworkController.HazardStackRemoved -= OnNetworkHazardStackRemoved;
            }
        }

        private void PlayForwardThrowLandingSfx()
        {
            var clip = RevlineSfx.Get("stickybombset");
            if (clip == null)
                return;

            if (_audioSource == null)
            {
                var host = _vfx != null ? _vfx : gameObject;
                _audioSource = host.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                ItemMissile.ConfigureWorldAudioSource(_audioSource);
            }

            _audioSource.PlayOneShot(clip, 1f);
        }

        private void PlayMineSound(AudioClipID clip)
        {
            try
            {
                var audioClip = clip == AudioClipID.MineBeep
                    ? RevlineItemAssets.VanillaMineBeepClip
                    : RevlineItemAssets.VanillaMineExplosionClip;

                if (audioClip == null)
                    return;

                if (_audioSource == null)
                {
                    var host = _vfx != null ? _vfx : gameObject;
                    _audioSource = host.AddComponent<AudioSource>();
                    _audioSource.playOnAwake = false;
                }

                _audioSource.enabled = true;
                ItemMissile.ConfigureWorldAudioSource(_audioSource);
                if (clip == AudioClipID.MineBeep)
                    _audioSource.maxDistance = BeepMaxDistance;
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(audioClip, 1f);
            }
            catch
            {
            }
        }
        }

}