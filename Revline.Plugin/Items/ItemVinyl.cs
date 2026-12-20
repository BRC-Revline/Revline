using Reptile;
using Revline.AllCityNetwork;
using Revline.TrackToolbox;
using Revline.Common;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class ItemVinyl
    {
        internal const int DefaultCount = 3;
        private const int MaximumCount = 8;
        private const float VisualScale = 0.8f;
        internal const float PausedAudioVolume = 0.25f;
        internal const float AudioVolumeChangeSpeed = 6f;
        private const uint NetworkSequenceMask = 0x00FFFFFFu;
        private const int NetworkActionShift = 24;
        private const int NetworkCountShift = 28;
        private static uint _nextNetworkSequence;
        private static int _lastLocalThrowFrame = -1;

        private enum NetworkAction : byte
        {
            Equip = 1,
            ThrowForward = 2,
            ThrowBackward = 3,
            Clear = 4
        }

        internal static void Fire()
        {
            var controller = CarController.Instance;
            Fire(controller != null ? controller.CurrentCar : null);
        }

        internal static void Fire(DrivableCar car)
        {
            if (car == null)
                return;

            if (!HasOrbiting(car))
            {
                Equip(car, DefaultCount);
                return;
            }

            NetworkItemPlacement placement;
            Throw(car, false, out placement);
        }

        internal static uint Equip(DrivableCar car, int count)
        {
            if (car == null)
                return 0;

            count = Mathf.Clamp(count, 1, MaximumCount);
            var controller = GetOrCreateController(car);
            if (controller == null || !controller.SetCount(count, true))
                return 0;

            return PackNetworkState(NetworkAction.Equip, controller.Count);
        }

        internal static uint Throw(DrivableCar car, bool backward, out NetworkItemPlacement placement)
        {
            placement = NetworkItemPlacement.None;
            if (car == null)
                return 0;

            var controller = car.GetComponent<ItemVinylOrbitController>();
            if (controller == null || controller.Count <= 0)
                return 0;

            Vector3 position;
            Quaternion rotation;
            if (!controller.TryTake(backward, out position, out rotation))
                return 0;

            placement = NetworkItemPlacement.FromPose(position, rotation);
            if (car.DriverSeat != null)
                car.DriverSeat.PlayDJThrowAnimation(backward);
            SpawnProjectile(car, position, rotation);
            _lastLocalThrowFrame = Time.frameCount;
            return PackNetworkState(backward ? NetworkAction.ThrowBackward : NetworkAction.ThrowForward, controller.Count);
        }

        internal static bool LocalThrowConsumedThisFrame
        {
            get { return _lastLocalThrowFrame == Time.frameCount; }
        }

        internal static uint Clear(DrivableCar car)
        {
            if (car == null)
                return 0;

            var controller = car.GetComponent<ItemVinylOrbitController>();
            if (controller == null || controller.Count <= 0)
                return 0;

            controller.ClearOrbiting();
            return PackNetworkState(NetworkAction.Clear, 0);
        }

        internal static bool HasOrbiting(DrivableCar car)
        {
            var controller = car != null ? car.GetComponent<ItemVinylOrbitController>() : null;
            return controller != null && controller.Count > 0;
        }

        internal static void ApplyNetworkState(DrivableCar car, uint state, NetworkItemPlacement placement)
        {
            if (car == null)
                return;

            if (state == 0)
            {
                Fire(car);
                return;
            }

            NetworkAction action;
            int remainingCount;
            uint sequence;
            if (!TryUnpackNetworkState(state, out action, out remainingCount, out sequence))
                return;

            var controller = GetOrCreateController(car);
            if (controller == null || !controller.TryAcceptNetworkSequence(sequence))
                return;

            if (action == NetworkAction.Equip)
            {
                controller.SetCount(remainingCount, true);
                return;
            }

            if (action == NetworkAction.Clear)
            {
                controller.ClearOrbiting();
                return;
            }

            var backward = action == NetworkAction.ThrowBackward;
            if (controller.Count < remainingCount + 1)
                controller.SetCount(remainingCount + 1);

            Vector3 localPosition;
            Quaternion localRotation;
            controller.TryTake(backward, out localPosition, out localRotation);
            controller.SetCount(remainingCount);

            var position = placement.HasValue ? placement.Position : localPosition;
            var rotation = placement.HasValue ? placement.Rotation : localRotation;
            if (car.DriverSeat != null)
                car.DriverSeat.PlayDJThrowAnimation(backward);
            SpawnProjectile(car, position, rotation);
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

        internal static bool IsForwardThrowInputHeld()
        {
            try
            {
                var controller = CarController.Instance;
                var car = controller != null ? controller.CurrentCar : null;
                return car != null && car.ForwardDirectionHeld;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsGamePaused()
        {
            var core = Core.Instance;
            return core != null && (core.IsCorePaused || (core.BaseModule != null && core.BaseModule.IsInGamePaused));
        }

        internal static float GetAudioVolumeTarget()
        {
            return IsGamePaused() ? PausedAudioVolume : 1f;
        }

        internal static void RemoveAll()
        {
            var controllers = Object.FindObjectsOfType<ItemVinylOrbitController>();
            for (var i = 0; i < controllers.Length; i++)
            {
                if (controllers[i] != null)
                    Object.Destroy(controllers[i]);
            }

            var projectiles = Object.FindObjectsOfType<ItemVinylProjectile>();
            for (var i = 0; i < projectiles.Length; i++)
            {
                if (projectiles[i] != null)
                    Object.Destroy(projectiles[i].gameObject);
            }
        }

        internal static bool TryCreateVisual(Transform parent, out Transform spinRoot)
        {
            spinRoot = null;
            if (parent == null)
                return false;

            var spinObject = new GameObject("Vinyl Spin");
            spinRoot = spinObject.transform;
            spinRoot.SetParent(parent, false);
            spinRoot.localScale = Vector3.one * VisualScale;

            GameObject visual = null;
            var authoredPrefab = RevlineItemAssets.VinylPrefab;
            if (authoredPrefab != null)
            {
                visual = Object.Instantiate(authoredPrefab, spinRoot, false);
                visual.name = "VinylPROP";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = authoredPrefab.transform.localScale;
                visual.SetActive(true);

                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                var djPropsMaterial = RevlineItemAssets.DJPropsMaterial;
                for (var i = 0; i < renderers.Length; i++)
                {
                    var renderer = renderers[i];
                    if (renderer == null)
                        continue;
                    renderer.enabled = true;
                    if (djPropsMaterial == null)
                        continue;

                    var sourceMaterials = renderer.sharedMaterials;
                    var materialCount = sourceMaterials != null && sourceMaterials.Length > 0 ? sourceMaterials.Length : 1;
                    var materials = new Material[materialCount];
                    for (var materialIndex = 0; materialIndex < materialCount; materialIndex++)
                        materials[materialIndex] = djPropsMaterial;
                    renderer.sharedMaterials = materials;
                }

                var animators = visual.GetComponentsInChildren<Animator>(true);
                for (var i = 0; i < animators.Length; i++)
                    animators[i].enabled = true;

                var colliders = visual.GetComponentsInChildren<Collider>(true);
                for (var i = 0; i < colliders.Length; i++)
                    colliders[i].enabled = false;

                var rigidbodies = visual.GetComponentsInChildren<Rigidbody>(true);
                for (var i = 0; i < rigidbodies.Length; i++)
                {
                    rigidbodies[i].isKinematic = true;
                    rigidbodies[i].detectCollisions = false;
                }

                if (renderers.Length > 0)
                {
                    spinRoot = null;
                    return true;
                }
            }

            if (visual != null)
                Object.Destroy(visual);

            var sourceModel = RevlineItemAssets.VinylProjectileModel;
            if (sourceModel == null)
            {
                RevlineItemAssets.ResolveVanillaDebugItemAssets();
                sourceModel = RevlineItemAssets.VanillaVinylProjectileModel;
            }
            if (sourceModel != null)
            {
                visual = new GameObject("Visual");
                visual.transform.SetParent(spinRoot, false);
                var materialCleanup = visual.AddComponent<ItemRuntimeMaterialCleanup>();
                ItemVisualUtility.CopyRenderHierarchy(sourceModel.transform, visual.transform, RevlineItemAssets.DjTexture, materialCleanup, true);
            }

            if (visual == null || visual.GetComponentsInChildren<Renderer>(true).Length == 0)
            {
                Debug.LogWarning("[Revline] DJVinyl could not create VinylPROP or a fallback vinyl visual.");
                Object.Destroy(spinObject);
                spinRoot = null;
                return false;
            }

            ItemVisualUtility.PlaceRenderedCenterAt(visual, spinRoot.position);
            return true;
        }

        internal static bool TryGetThrowPose(DrivableCar car, bool backward, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (car == null)
                return false;

            var source = GetAnchor(car);
            if (source == null)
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

            var direction = backward ? -forward : forward;
            position = source.position + direction * 1.5f + up * 0.55f;
            rotation = Quaternion.LookRotation(direction, up);
            return true;
        }

        internal static Transform GetAnchor(DrivableCar car)
        {
            if (car == null)
                return null;
            if (car.VisualEffectRoot != null)
                return car.VisualEffectRoot;
            if (car.VisualPivot != null)
                return car.VisualPivot;
            return car.transform;
        }

        internal static void SpawnProjectile(DrivableCar ownerCar, Vector3 position, Quaternion rotation)
        {
            if (ownerCar == null)
                return;

            var item = new GameObject("SpinoutTrigger");
            item.transform.position = position;
            item.transform.rotation = rotation;

            var orientationObject = new GameObject("Revline DJVinyl Visual Orientation");
            orientationObject.layer = item.layer;
            var visualOrientationRoot = orientationObject.transform;
            visualOrientationRoot.SetParent(item.transform, false);

            Transform spinRoot;
            if (!TryCreateVisual(visualOrientationRoot, out spinRoot))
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

            var damageCollider = item.AddComponent<SphereCollider>();
            damageCollider.radius = 0.3f;
            damageCollider.isTrigger = true;

            var projectile = item.AddComponent<ItemVinylProjectile>();
            projectile.Initialize(ownerCar, body, damageCollider, visualOrientationRoot, spinRoot, rotation * Vector3.forward, rotation * Vector3.up);
        }

        private static ItemVinylOrbitController GetOrCreateController(DrivableCar car)
        {
            if (car == null)
                return null;
            var controller = car.GetComponent<ItemVinylOrbitController>();
            if (controller == null)
            {
                controller = car.gameObject.AddComponent<ItemVinylOrbitController>();
                controller.Initialize(car);
            }
            return controller;
        }

        private static uint PackNetworkState(NetworkAction action, int count)
        {
            _nextNetworkSequence = (_nextNetworkSequence + 1u) & NetworkSequenceMask;
            if (_nextNetworkSequence == 0)
                _nextNetworkSequence = 1;

            var clampedCount = (uint)Mathf.Clamp(count, 0, 15);
            return _nextNetworkSequence
                | ((uint)action << NetworkActionShift)
                | (clampedCount << NetworkCountShift);
        }

        private static bool TryUnpackNetworkState(uint state, out NetworkAction action, out int count, out uint sequence)
        {
            sequence = state & NetworkSequenceMask;
            action = (NetworkAction)((state >> NetworkActionShift) & 0x0Fu);
            count = (int)((state >> NetworkCountShift) & 0x0Fu);
            return sequence != 0 && action >= NetworkAction.Equip && action <= NetworkAction.Clear;
        }
    }

    [DefaultExecutionOrder(10000)]
    internal sealed class ItemVinylOrbitController : MonoBehaviour
    {
        private const float OrbitRadius = 1.45f;
        private const float OrbitHeight = 0.55f;
        private const float OrbitSpeed = 231f;
        private const float SpinSpeed = 720f;
        private const float IntroDuration = 0.26f;
        private const float IntroStartRadiusScale = 0.08f;
        private const float IntroStartVisualScale = 0.65f;

        private sealed class OrbitingVinyl
        {
            internal GameObject Root;
            internal Transform SpinRoot;
        }

        private readonly List<OrbitingVinyl> _orbiting = new List<OrbitingVinyl>();
        private DrivableCar _ownerCar;
        private AudioSource _heldLoopSource;
        private float _readyLoopDelay;
        private float _orbitDegrees;
        private float _spinDegrees;
        private float _introTime = IntroDuration;
        private uint _lastNetworkSequence;

        internal int Count => _orbiting.Count;

        internal void Initialize(DrivableCar ownerCar)
        {
            _ownerCar = ownerCar;
            DrivableCar.OnDeathPlaneTriggered += HandleDeathPlaneTriggered;
        }

        private void HandleDeathPlaneTriggered(DrivableCar car)
        {
            if (car != _ownerCar)
                return;

            ClearOrbiting();
        }

        internal bool SetCount(int count, bool playReadyAudio = false)
        {
            var previousCount = _orbiting.Count;
            count = Mathf.Max(0, count);
            while (_orbiting.Count > count)
            {
                var last = _orbiting.Count - 1;
                var entry = _orbiting[last];
                _orbiting.RemoveAt(last);
                if (entry != null && entry.Root != null)
                    Destroy(entry.Root);
            }

            while (_orbiting.Count < count)
            {
                var root = new GameObject("Revline DJVinyl Orbit");
                var canonicalTransform = _ownerCar != null ? _ownerCar.transform : transform;
                root.transform.position = canonicalTransform.position + Vector3.up * OrbitHeight;
                root.transform.localScale = Vector3.one * (previousCount == 0 ? IntroStartVisualScale : 1f);

                Transform spinRoot;
                if (!ItemVinyl.TryCreateVisual(root.transform, out spinRoot))
                {
                    Destroy(root);
                    break;
                }

                _orbiting.Add(new OrbitingVinyl
                {
                    Root = root,
                    SpinRoot = spinRoot
                });
            }

            if (previousCount == 0 && _orbiting.Count > 0)
            {
                _introTime = 0f;
                _readyLoopDelay = IntroDuration;
            }
            if (playReadyAudio && previousCount == 0 && _orbiting.Count > 0)
                PlayReadyAudio();
            else
                UpdateHeldLoopAudio();
            return _orbiting.Count == count;
        }

        internal void ClearOrbiting()
        {
            SetCount(0);
        }

        internal bool TryTake(bool backward, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (_ownerCar == null || _orbiting.Count == 0)
                return false;

            Vector3 up;
            Vector3 forward;
            Vector3 right;
            Vector3 center;
            if (!TryGetFrame(out center, out up, out forward, out right))
                return ItemVinyl.TryGetThrowPose(_ownerCar, backward, out position, out rotation);

            var visualForward = Vector3.ProjectOnPlane(_ownerCar.VisualEffectRoot.forward, up);
            if (visualForward.sqrMagnitude > 0.001f)
                forward = visualForward.normalized;
            var desiredDirection = backward ? -forward : forward;
            var selectedIndex = 0;
            var bestScore = float.NegativeInfinity;
            for (var i = 0; i < _orbiting.Count; i++)
            {
                var entry = _orbiting[i];
                if (entry == null || entry.Root == null)
                    continue;
                var radial = Vector3.ProjectOnPlane(entry.Root.transform.position - center, up);
                var score = radial.sqrMagnitude > 0.0001f ? Vector3.Dot(radial.normalized, desiredDirection) : 0f;
                if (score > bestScore)
                {
                    bestScore = score;
                    selectedIndex = i;
                }
            }

            var selected = _orbiting[selectedIndex];
            _orbiting.RemoveAt(selectedIndex);
            if (selected != null && selected.Root != null)
                Destroy(selected.Root);
            UpdateHeldLoopAudio();

            position = center + desiredDirection * 1.5f + up * 0.55f;
            rotation = Quaternion.LookRotation(desiredDirection, up);
            return true;
        }

        internal bool TryAcceptNetworkSequence(uint sequence)
        {
            if (sequence == 0 || sequence <= _lastNetworkSequence)
                return false;
            _lastNetworkSequence = sequence;
            return true;
        }

        private void LateUpdate()
        {
            UpdateHeldLoopVolume();
            UpdateReadyLoopDelay();
            if (_ownerCar == null)
            {
                Destroy(this);
                return;
            }
            if (_orbiting.Count == 0)
                return;

            var center = _ownerCar.transform.position;
            var up = (_ownerCar.VisualEffectRoot != null ? _ownerCar.VisualEffectRoot : _ownerCar.transform).up;
            var tiltRotation = Quaternion.FromToRotation(Vector3.up, up);
            var cameraYawRotation = GetCameraYawRotation(up, tiltRotation);
            _orbitDegrees = Mathf.Repeat(_orbitDegrees + OrbitSpeed * Time.deltaTime, 360f);
            _spinDegrees = Mathf.Repeat(_spinDegrees + SpinSpeed * Time.deltaTime, 360f);
            _introTime = Mathf.Min(_introTime + Time.deltaTime, IntroDuration);
            var intro01 = IntroDuration > 0f ? Mathf.Clamp01(_introTime / IntroDuration) : 1f;
            var introEase = 1f - Mathf.Pow(1f - intro01, 3f);
            var radiusScale = Mathf.Lerp(IntroStartRadiusScale, 1f, introEase);
            var visualScale = Mathf.Lerp(IntroStartVisualScale, 1f, introEase);
            var spacing = 360f / _orbiting.Count;

            for (var i = 0; i < _orbiting.Count; i++)
            {
                var entry = _orbiting[i];
                if (entry == null || entry.Root == null)
                    continue;

                var spinRotation = Quaternion.AngleAxis(_orbitDegrees + spacing * i, Vector3.up);
                var radial = (cameraYawRotation * spinRotation) * Vector3.forward;
                entry.Root.transform.position = center + radial * (OrbitRadius * radiusScale) + up * OrbitHeight;
                entry.Root.transform.rotation = tiltRotation;
                entry.Root.transform.localScale = Vector3.one * visualScale;
                if (entry.SpinRoot != null)
                    entry.SpinRoot.localRotation = Quaternion.AngleAxis(_spinDegrees, Vector3.forward);
            }
        }

        private Quaternion GetCameraYawRotation(Vector3 up, Quaternion tiltRotation)
        {
            var gameplayCamera = GameplayCamera.instance;
            var camera = gameplayCamera != null ? gameplayCamera.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                return tiltRotation;

            var forward = Vector3.ProjectOnPlane(camera.transform.forward, up);
            if (forward.sqrMagnitude < 0.001f)
                return tiltRotation;

            return Quaternion.LookRotation(forward.normalized, up);
        }

        private void PlayReadyAudio()
        {
            CreateHeldAudioSource();
            if (_heldLoopSource == null)
                return;

            _heldLoopSource.Stop();
            _heldLoopSource.clip = null;
            var clip = RevlineSfx.Get("vinylready");
            if (clip != null)
                _heldLoopSource.PlayOneShot(clip);
        }

        private void UpdateReadyLoopDelay()
        {
            if (_readyLoopDelay <= 0f)
                return;

            _readyLoopDelay = Mathf.Max(0f, _readyLoopDelay - Time.deltaTime);
            if (_readyLoopDelay <= 0f)
                UpdateHeldLoopAudio();
        }

        private void CreateHeldAudioSource()
        {
            if (_heldLoopSource != null)
                return;

            _heldLoopSource = gameObject.AddComponent<AudioSource>();
            _heldLoopSource.playOnAwake = false;
            _heldLoopSource.loop = true;
            ItemMissile.ConfigureWorldAudioSource(_heldLoopSource);
            _heldLoopSource.volume = ItemVinyl.GetAudioVolumeTarget();
        }

        private void UpdateHeldLoopAudio()
        {
            if (_orbiting.Count <= 0)
            {
                _readyLoopDelay = 0f;
                if (_heldLoopSource != null)
                {
                    _heldLoopSource.Stop();
                    _heldLoopSource.clip = null;
                }
                return;
            }

            if (_readyLoopDelay > 0f)
                return;

            CreateHeldAudioSource();
            if (_heldLoopSource == null)
                return;

            var clip = RevlineSfx.Get("vinylloop");
            if (_heldLoopSource.clip == clip && _heldLoopSource.isPlaying)
                return;

            if (_heldLoopSource.clip != null && _heldLoopSource.clip != clip)
                _heldLoopSource.Stop();
            _heldLoopSource.clip = clip;
            if (clip != null)
                _heldLoopSource.Play();
        }

        private void UpdateHeldLoopVolume()
        {
            if (_heldLoopSource == null)
                return;
            _heldLoopSource.volume = Mathf.MoveTowards(
                _heldLoopSource.volume,
                ItemVinyl.GetAudioVolumeTarget(),
                ItemVinyl.AudioVolumeChangeSpeed * Time.unscaledDeltaTime);
        }

        private bool TryGetFrame(out Vector3 center, out Vector3 up, out Vector3 forward, out Vector3 right)
        {
            center = Vector3.zero;
            up = Vector3.up;
            forward = Vector3.forward;
            right = Vector3.right;
            if (_ownerCar == null)
                return false;

            var canonical = _ownerCar.transform;
            center = canonical.position;
            up = canonical.up.sqrMagnitude > 0.001f ? canonical.up.normalized : Vector3.up;
            forward = Vector3.ProjectOnPlane(canonical.forward, up);
            if (forward.sqrMagnitude < 0.001f && _ownerCar.Rigidbody != null)
                forward = Vector3.ProjectOnPlane(_ownerCar.Rigidbody.velocity, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();
            right = Vector3.Cross(up, forward).normalized;
            return right.sqrMagnitude > 0.001f;
        }

        private void OnDestroy()
        {
            DrivableCar.OnDeathPlaneTriggered -= HandleDeathPlaneTriggered;
            ClearOrbiting();
            if (_heldLoopSource != null)
                Destroy(_heldLoopSource);
        }
    }

    internal sealed class ItemVinylProjectile : MonoBehaviour
    {
        private const float SpinSpeed = 900f;
        private const float Lifetime = 14f;
        private const float WallHitLifetimeFailsafe = 7f;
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
        private const float WallNormalUpThreshold = MinimumClimbableSurfaceUpDot;
        private const float WallSweepRadius = 0.22f;
        private const float WallBounceSkin = 0.03f;
        private const float SurfaceWallIgnoreDot = MinimumSurfaceContinuityDot;
        private const float VinylAudioMaxDistance = 160f;
        private const float VinylThrowLoopAudioMaxDistance = 100f;
        private const float VinylThrowLoopVolumeMultiplier = 0.65f;
        private const float VisualSurfaceAlignSpeed = 14f;
        private const float BaseSpeedMultiplier = 1.2f;
        private const float LaunchSpeedBoostDuration = 1.5f;
        private const float LaunchSpeedInheritanceAtZero = 0.55f;
        private const float LaunchSpeedInheritanceAtUltra = 0.34f;
        private const float MaximumLaunchSpeedBoostRatio = 0.75f;
        private const int MinimumWallHits = 3;
        private const int MaximumWallHits = 5;

        private static readonly Collider[] HazardOverlapHits = new Collider[24];
        private readonly RaycastHit[] _roadHits = new RaycastHit[16];
        private readonly RaycastHit[] _sweepHits = new RaycastHit[16];
        private DrivableCar _ownerCar;
        private Rigidbody _body;
        private SphereCollider _damageCollider;
        internal DrivableCar OwnerCar => _ownerCar;
        private Transform _visualOrientationRoot;
        private Transform _spinRoot;
        private AudioSource _oneShotSource;
        private AudioSource _loopSource;
        private Collider[] _ownerColliders;
        private bool _ownerCollisionIgnored;
        private bool _consumed;
        private bool _carCollisionPending;
        private float _lifetime;
        private float _spinDegrees;
        private bool _isAirborne;
        private float _flightHeight = DefaultFlightHeight;
        private Vector3 _travelForward;
        private Vector3 _airVelocity;
        private Vector3 _visualSurfaceNormal = Vector3.up;
        private float _speed;
        private float _launchSpeedBoost;
        private float _launchSpeedBoostElapsed;
        private int _wallHitCount;
        private int _maximumWallHits;

        internal void Initialize(DrivableCar ownerCar, Rigidbody body, SphereCollider damageCollider, Transform visualOrientationRoot, Transform spinRoot, Vector3 direction, Vector3 up)
        {
            _ownerCar = ownerCar;
            _body = body;
            _damageCollider = damageCollider;
            _speed = Mathf.Max(1f, ownerCar != null ? ownerCar.SacredMaximumSpeed * BaseSpeedMultiplier : 47.5008f);
            if (ownerCar != null && ownerCar.Rigidbody != null)
            {
                var launchUp = up.sqrMagnitude > 0.001f ? up.normalized : Vector3.up;
                var ownerSpeed = Vector3.ProjectOnPlane(ownerCar.Rigidbody.velocity, launchUp).magnitude;
                var ultraSpeed = Mathf.Max(0.001f, ownerCar.UltraSacredMaximumSpeed);
                var speedProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ownerSpeed / ultraSpeed));
                var inheritance = Mathf.Lerp(LaunchSpeedInheritanceAtZero, LaunchSpeedInheritanceAtUltra, speedProgress);
                _launchSpeedBoost = Mathf.Min(ownerSpeed * inheritance, _speed * MaximumLaunchSpeedBoostRatio);
            }
            _maximumWallHits = Random.Range(MinimumWallHits, MaximumWallHits + 1);
            _visualOrientationRoot = visualOrientationRoot;
            _spinRoot = spinRoot;
            CreateAudioSources();
            PlayLaunchAudio();

            if (up.sqrMagnitude < 0.001f)
                up = Vector3.up;
            else
                up.Normalize();
            _visualSurfaceNormal = up;

            var surfaceDirection = Vector3.ProjectOnPlane(direction, up);
            if (surfaceDirection.sqrMagnitude < 0.001f)
                surfaceDirection = Vector3.ProjectOnPlane(transform.forward, up);
            if (surfaceDirection.sqrMagnitude < 0.001f)
                surfaceDirection = Vector3.ProjectOnPlane(Vector3.forward, up);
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
        }

        private void FixedUpdate()
        {
            if (_consumed || _body == null)
                return;

            if (_carCollisionPending)
                return;

            if (TryConsumeFromDamageTrigger())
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

            Vector3 carHitPoint;
            var hitCar = TrySweepCar(currentPosition, nextPosition, out carHitPoint);
            if (hitCar != null && !_carCollisionPending)
            {
                _body.MovePosition(carHitPoint);
                NetworkController.Instance?.ReportProjectileItemHit(_ownerCar, hitCar, carHitPoint, NetworkController.ProjectileDamageSpinout, false);
                _carCollisionPending = true;
                _airVelocity = Vector3.zero;
                _launchSpeedBoost = 0f;
                Invoke(nameof(ConsumeAfterCarCollision), 0.06f);
                return;
            }

            RaycastHit wallHit;
            if (TrySweepWall(currentPosition, nextPosition, out wallHit))
            {
                var itemTarget = wallHit.collider.GetComponentInParent<RevlineItemTarget>();
                var breaksOnTarget = itemTarget != null && itemTarget.isActiveAndEnabled && itemTarget.AcceptDirectHits;
                RevlineItemTargetNotifier.NotifyDirectHit(wallHit.collider, RevlineItemType.Vinyl, wallHit.point, _ownerCar);
                if (breaksOnTarget)
                {
                    _body.MovePosition(wallHit.point);
                    Consume(true);
                    return;
                }
                BounceOffWall(currentPosition, nextPosition, wallHit, out nextPosition);
            }

            if (!_consumed && ItemBoomBox.TryExplodeAlongSegment(currentPosition, nextPosition, _damageCollider != null ? _damageCollider.radius : WallSweepRadius, 0.08f))
            {
                Consume(false);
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
            UpdateAudioVolume();
            if (_consumed)
                return;

            _lifetime += Time.deltaTime;
            if (_lifetime >= Lifetime)
            {
                Consume();
                return;
            }

            UpdateOwnerCollisionProtection();
        }

        private void LateUpdate()
        {
            if (_consumed)
                return;

            UpdateVisualSurfaceAlignment();
            _spinDegrees = Mathf.Repeat(_spinDegrees + SpinSpeed * Time.deltaTime, 360f);
            if (_spinRoot != null)
                _spinRoot.localRotation = Quaternion.AngleAxis(_spinDegrees, Vector3.forward);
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
            if (candidate.GetComponentInParent<ItemProximityMine>() != null)
                return false;
            if (candidate.GetComponentInParent<ItemMissile>() != null)
                return false;
            return !ItemHazardInteraction.IsDeathPlaneTrigger(candidate);
        }

        private const float CarSweepOverlapPenetration = 0.05f;

        private DrivableCar TrySweepCar(Vector3 from, Vector3 to, out Vector3 hitPoint)
        {
            hitPoint = to;
            var movement = to - from;
            var distance = movement.magnitude;
            if (distance <= 0.0001f)
                return null;

            var direction = movement / distance;
            var radius = _damageCollider != null ? _damageCollider.radius : WallSweepRadius;
            var hitCount = Physics.SphereCastNonAlloc(from, radius, direction, _sweepHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            DrivableCar bestCar = null;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = _sweepHits[i];
                _sweepHits[i] = new RaycastHit();
                var candidate = hit.collider;
                if (candidate == null)
                    continue;
                var car = candidate.GetComponentInParent<DrivableCar>();
                if (car == null || car == _ownerCar)
                    continue;
                if (hit.distance >= bestDistance)
                    continue;

                bestDistance = hit.distance;
                bestCar = car;
                hitPoint = from + (direction * Mathf.Min(distance, hit.distance + CarSweepOverlapPenetration));
            }
            return bestCar;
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

            return Vector3.Dot(normalizedSurface, _visualSurfaceNormal.normalized) >= SurfaceWallIgnoreDot;
        }

        private void BounceOffWall(Vector3 from, Vector3 to, RaycastHit wallHit, out Vector3 bouncedPosition)
        {
            var movement = to - from;
            var direction = movement.sqrMagnitude > 0.001f ? movement.normalized : _travelForward;
            var distance = Mathf.Max(0f, wallHit.distance - WallBounceSkin);
            var wallNormal = wallHit.normal.normalized;
            bouncedPosition = from + (direction * distance) + (wallNormal * WallBounceSkin);
            if (_lifetime >= WallHitLifetimeFailsafe)
            {
                Consume(true);
                return;
            }

            _wallHitCount++;
            if (_wallHitCount >= _maximumWallHits)
            {
                Consume(true);
                return;
            }

            if (_isAirborne)
            {
                var verticalSpeed = _airVelocity.y;
                var horizontalVelocity = Vector3.ProjectOnPlane(_airVelocity, Vector3.up);
                var horizontalWallNormal = Vector3.ProjectOnPlane(wallNormal, Vector3.up);
                if (horizontalVelocity.sqrMagnitude > 0.001f && horizontalWallNormal.sqrMagnitude > 0.001f)
                    horizontalVelocity = Vector3.Reflect(horizontalVelocity, horizontalWallNormal.normalized);
                _airVelocity = horizontalVelocity + (Vector3.up * verticalSpeed);
                if (horizontalVelocity.sqrMagnitude > 0.001f)
                    _travelForward = horizontalVelocity.normalized;
                return;
            }

            var surfaceWallNormal = Vector3.ProjectOnPlane(wallNormal, _visualSurfaceNormal);
            if (surfaceWallNormal.sqrMagnitude <= 0.001f)
                return;

            var reflected = Vector3.Reflect(_travelForward, surfaceWallNormal.normalized);
            reflected = Vector3.ProjectOnPlane(reflected, _visualSurfaceNormal);
            if (reflected.sqrMagnitude > 0.001f)
                _travelForward = reflected.normalized;
        }

        private bool TryConsumeFromDamageTrigger()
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
                if (!ItemHazardInteraction.IsDamageTrigger(other))
                    continue;

                Consume(true);
                return true;
            }

            return false;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryConsumeFromTrigger(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryConsumeFromTrigger(other);
        }

        private void TryConsumeFromTrigger(Collider other)
        {
            if (_consumed || other == null || other == _damageCollider || other.transform == transform || other.transform.IsChildOf(transform))
                return;

            if (DrivableCar.TryBreakItemBoxFromProjectile(other, _ownerCar, true))
                return;

            if (DrivableCar.IsPortalTrigger(other))
            {
                Consume();
                return;
            }

            if (ItemHazardInteraction.IsDeathPlaneTrigger(other))
            {
                Consume();
                return;
            }

            if (other.GetComponentInParent<DrivableCar>() != null)
            {
                if (!_carCollisionPending)
                {
                    _carCollisionPending = true;
                    _airVelocity = Vector3.zero;
                    _launchSpeedBoost = 0f;
                    Invoke(nameof(ConsumeAfterCarCollision), 0.06f);
                }
                return;
            }

            if (ItemHazardInteraction.IsDamageTrigger(other))
                Consume(true);
        }

        private void OnRevlineKartDamageTrigger(DrivableCar car)
        {
            if (_consumed || car == null)
                return;

            NetworkController.Instance?.ReportProjectileItemHit(_ownerCar, car, transform.position, NetworkController.ProjectileDamageSpinout);
            Consume(true);
        }

        private void ConsumeAfterCarCollision()
        {
            if (!_consumed)
                Consume(true);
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

        private void CreateAudioSources()
        {
            _oneShotSource = gameObject.AddComponent<AudioSource>();
            _oneShotSource.playOnAwake = false;
            _oneShotSource.loop = false;
            ItemMissile.ConfigureWorldAudioSource(_oneShotSource);
            _oneShotSource.maxDistance = VinylAudioMaxDistance;
            _oneShotSource.volume = ItemVinyl.GetAudioVolumeTarget();

            _loopSource = gameObject.AddComponent<AudioSource>();
            _loopSource.playOnAwake = false;
            _loopSource.loop = true;
            ItemMissile.ConfigureWorldAudioSource(_loopSource);
            _loopSource.maxDistance = VinylThrowLoopAudioMaxDistance;
            _loopSource.volume = ItemVinyl.GetAudioVolumeTarget() * VinylThrowLoopVolumeMultiplier;
        }

        private void UpdateAudioVolume()
        {
            var targetVolume = ItemVinyl.GetAudioVolumeTarget();
            var step = ItemVinyl.AudioVolumeChangeSpeed * Time.unscaledDeltaTime;
            if (_oneShotSource != null)
                _oneShotSource.volume = Mathf.MoveTowards(_oneShotSource.volume, targetVolume, step);
            if (_loopSource != null)
                _loopSource.volume = Mathf.MoveTowards(_loopSource.volume, targetVolume * VinylThrowLoopVolumeMultiplier, step);
        }

        private void PlayLaunchAudio()
        {
            var tossClip = RevlineSfx.Get("vinyltoss");
            if (_oneShotSource != null && tossClip != null)
                _oneShotSource.PlayOneShot(tossClip);

            StartThrowLoop();
        }

        private void StartThrowLoop()
        {
            if (_consumed || _loopSource == null)
                return;

            var clip = RevlineSfx.Get("vinylloopthrow");
            if (clip == null)
                return;

            _loopSource.clip = clip;
            _loopSource.Play();
        }

        internal void ConsumeFromBoomBoxCollision()
        {
            Consume(false);
        }

        private void Consume(bool playBreakSound = false)
        {
            if (_consumed)
                return;
            _consumed = true;
            CancelInvoke(nameof(ConsumeAfterCarCollision));
            CancelInvoke(nameof(StartThrowLoop));
            if (_damageCollider != null)
                _damageCollider.enabled = false;
            if (_body != null)
            {
                _body.detectCollisions = false;
                _body.isKinematic = true;
            }
            if (_loopSource != null)
                _loopSource.Stop();

            var renderers = GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
                renderers[i].enabled = false;

            var cleanupDelay = 0.05f;
            if (playBreakSound && _oneShotSource != null)
            {
                var breakClip = RevlineSfx.Get("vinylbreak");
                if (breakClip != null)
                {
                    _oneShotSource.Stop();
                    _oneShotSource.PlayOneShot(breakClip);
                    cleanupDelay = Mathf.Max(cleanupDelay, breakClip.length + 0.05f);
                }
            }

            Destroy(gameObject, cleanupDelay);
        }

        private void OnDestroy()
        {
            if (_ownerCollisionIgnored)
                SetOwnerCollisionIgnored(false);
        }

    }

}
