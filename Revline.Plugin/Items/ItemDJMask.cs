using Revline.Common;
using Revline.AllCityNetwork;
using Reptile;
using UnityEngine;

namespace Revline.Plugin
{
    [DefaultExecutionOrder(10000)]
    internal sealed class ItemDJMask : MonoBehaviour
    {
        private const float BobAmplitude = 0.34f;
        private const float BobFrequency = 2.25f;
        private const float BobRampDuration = 0.25f;
        private const float MaskVisualScale = 1.44f;
        private const float MaskGrowDuration = 0.6f;
        private const float MaskShrinkDuration = 0.6f;
        private const float TrailEmissionDuration = 0.45f;
        private const float TrailCleanupSafetyDuration = 2f;
        private const float PausedAudioVolume = 0.25f;
        private const float AudioVolumeChangeSpeed = 6f;
        private const float SpinoutTriggerRadius = 1.25f;
        private const float ClaimRetriggerDuration = 0.5f;
        private const float RandomItemDuration = 7.5f;
        private static readonly Vector3 LocalPosition = new Vector3(0f, 0.75f, -0.05f);
        private static readonly Vector3 SpinoutTriggerLocalPosition = new Vector3(0f, 0.45f, 0f);

        private DrivableCar _car;
        private Transform _holder;
        private Transform _followRoot;
        private GameObject _visual;
        private Transform _maskBobTransform;
        private Transform _spinTransform;
        private Quaternion _spinBaseRotation;
        private float _spinAngle;
        private Vector3 _maskBobBasePosition;
        private Vector3 _maskFullScale;
        private Vector3 _maskShrinkStartScale;
        private Transform _ghostSimulationSpace;
        private Transform _spinoutTriggerTransform;
        private SphereCollider _spinoutTriggerCollider;
        private ParticleSystem[] _trailParticles1;
        private ParticleSystem[] _trailParticles2;
        private AudioSource _oneShotSource;
        private AudioSource _loopSource;
        private AudioClip _inVoiceClip;
        private AudioClip _inClip;
        private AudioClip _loopClip;
        private AudioClip _hitVoiceClip;
        private AudioClip _outVoiceClip;
        private AudioClip _outClip;
        private AudioClip _dieClip;
        private float _bobTime;
        private float _scaleTime;
        private float _activeTime;
        private bool _randomItemMode;
        private bool _shrinking;
        private bool _trailEmissionStopped;
        private float _hitVoiceBlockedUntil;
        private DrivableCar _lastClaimCar;
        private float _lastClaimTime;

        internal DrivableCar Car => _car;

        internal static void Activate(DrivableCar car)
        {
            if (car == null || car.ShieldActive)
                return;
            if (RevlineItemAssets.MaskPrefab == null)
            {
                Debug.LogWarning("[Revline] DJMask asset is missing!!");
                return;
            }

            var effect = car.GetComponent<ItemDJMask>();
            if (effect == null)
                effect = car.gameObject.AddComponent<ItemDJMask>();
            effect.Initialize(car);
            effect.ActivateMask(Plugin.UseRandomItems);
        }

        private void Initialize(DrivableCar car)
        {
            if (_car == car)
                return;

            if (_car != null)
            {
                _car.OnDJMaskConsumed -= HandleDJMaskConsumed;
                _car.OnDJMaskHitBlocked -= HandleDJMaskHitBlocked;
                _car.ClearDJMaskInvincibility();
            }

            _car = car;
            _car.OnDJMaskConsumed += HandleDJMaskConsumed;
            _car.OnDJMaskHitBlocked += HandleDJMaskHitBlocked;
            _inVoiceClip = RevlineSfx.Get("djmaskinva");
            _inClip = RevlineSfx.Get("djmaskin");
            _loopClip = RevlineSfx.Get("djmaskloop");
            _hitVoiceClip = RevlineSfx.Get("djmaskhitva");
            _outVoiceClip = RevlineSfx.Get("djmaskoutva");
            _outClip = RevlineSfx.Get("djmaskout");
            _dieClip = RevlineSfx.Get("djmaskdie");
            CreateAudioSources();
        }

        private void CreateAudioSources()
        {
            if (_oneShotSource == null)
            {
                var oneShotTransform = transform.Find("Revline DJMask OneShot Audio");
                if (oneShotTransform == null)
                {
                    var oneShotObject = new GameObject("Revline DJMask OneShot Audio");
                    oneShotTransform = oneShotObject.transform;
                    oneShotTransform.SetParent(transform, false);
                }
                _oneShotSource = oneShotTransform.GetComponent<AudioSource>();
                if (_oneShotSource == null)
                    _oneShotSource = oneShotTransform.gameObject.AddComponent<AudioSource>();
                ConfigureAudioSource(_oneShotSource);
            }

            if (_loopSource == null)
            {
                var loopTransform = transform.Find("Revline DJMask Loop Audio");
                if (loopTransform == null)
                {
                    var loopObject = new GameObject("Revline DJMask Loop Audio");
                    loopTransform = loopObject.transform;
                    loopTransform.SetParent(transform, false);
                }
                _loopSource = loopTransform.GetComponent<AudioSource>();
                if (_loopSource == null)
                    _loopSource = loopTransform.gameObject.AddComponent<AudioSource>();
                ConfigureAudioSource(_loopSource);
            }
        }

        private static void ConfigureAudioSource(AudioSource source)
        {
            source.playOnAwake = false;
            ItemMissile.ConfigureWorldAudioSource(source);
        }

        private void ActivateMask(bool randomItemMode)
        {
            DestroyVisual();
            _randomItemMode = randomItemMode;
            _activeTime = 0f;

            _followRoot = _car.VisualEffectRoot != null
                ? _car.VisualEffectRoot
                : (_car.VisualPivot != null ? _car.VisualPivot : _car.transform);

            var holderObject = new GameObject("Revline DJMask");
            _holder = holderObject.transform;
            _holder.position = _followRoot.TransformPoint(LocalPosition);
            UpdateHolderRotation();
            _holder.localScale = Vector3.one * 0.5f;

            _visual = Instantiate(RevlineItemAssets.MaskPrefab, _holder, false);
            _visual.name = "DJMask";
            _visual.transform.localPosition = Vector3.zero;
            _visual.transform.localRotation = Quaternion.identity;
            _visual.transform.localScale = Vector3.one * 1.25f;
            _visual.SetActive(true);

            _maskBobTransform = FindChildRecursive(_visual.transform, "mask-mesh");
            if (_maskBobTransform != null)
            {
                var trailRoot = FindChildRecursive(_maskBobTransform, "trail-prefab");
                if (trailRoot != null && _maskBobTransform.parent != null)
                    trailRoot.SetParent(_maskBobTransform.parent, true);
                _maskBobBasePosition = _maskBobTransform.localPosition;
                _maskFullScale = _maskBobTransform.localScale * MaskVisualScale;
                _maskBobTransform.localScale = Vector3.zero;
            }

            var animators = _visual.GetComponentsInChildren<Animator>(true);
            for (var i = 0; i < animators.Length; i++)
                animators[i].speed *= 1.5f;

            var animations = _visual.GetComponentsInChildren<Animation>(true);
            for (var i = 0; i < animations.Length; i++)
            {
                foreach (AnimationState state in animations[i])
                    state.speed *= 1.5f;
            }

            _spinTransform = FindChildRecursive(_visual.transform, "maskSpin");
            if (_spinTransform != null)
            {
                _spinBaseRotation = _spinTransform.localRotation;
                _spinAngle = 0f;
                var spinAnimator = _spinTransform.GetComponent<Animator>();
                if (spinAnimator != null)
                    spinAnimator.enabled = false;
            }

            var colliders = _visual.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < colliders.Length; i++)
                colliders[i].enabled = false;

            var rigidbodies = _visual.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < rigidbodies.Length; i++)
            {
                rigidbodies[i].isKinematic = true;
                rigidbodies[i].detectCollisions = false;
            }

            var trail1 = FindChildRecursive(_visual.transform, "vinyltrail (1)");
            var trail2 = FindChildRecursive(_visual.transform, "vinyltrail (2)");
            if (trail1 != null || trail2 != null)
            {
                var simulationSpaceObject = new GameObject("Revline DJMask Trail Space");
                _ghostSimulationSpace = simulationSpaceObject.transform;
                SyncGhostSimulationSpace();

                _trailParticles1 = ConfigureTrailSystem(trail1);
                _trailParticles2 = ConfigureTrailSystem(trail2);
            }

            _bobTime = 0f;
            _scaleTime = 0f;
            _shrinking = false;
            _trailEmissionStopped = false;
            _car.ActivateDJMaskInvincibility(_randomItemMode);
            CreateSpinoutTrigger();
            var controller = CarController.Instance;
            if (controller != null && controller.CurrentCar == _car)
                RevlineRaceEvents.RaiseDJMaskMusicOverrideChanged(true);

            CreateAudioSources();
            _loopSource.Stop();
            _loopSource.loop = false;
            _loopSource.clip = null;
            if (_inVoiceClip != null)
                _oneShotSource.PlayOneShot(_inVoiceClip, 2f);
            if (_inClip != null)
                _oneShotSource.PlayOneShot(_inClip, 1f);
            if (_loopClip != null)
            {
                _loopSource.loop = true;
                _loopSource.clip = _loopClip;
                _loopSource.Play();
            }
        }


        private void CreateSpinoutTrigger()
        {
            if (_spinoutTriggerTransform != null)
                Destroy(_spinoutTriggerTransform.gameObject);

            var triggerObject = new GameObject("SpinoutTrigger");
            triggerObject.layer = _car.gameObject.layer;
            _spinoutTriggerTransform = triggerObject.transform;
            _spinoutTriggerTransform.SetParent(_car.transform, false);
            _spinoutTriggerTransform.localPosition = SpinoutTriggerLocalPosition;
            _spinoutTriggerTransform.localRotation = Quaternion.identity;
            _spinoutTriggerTransform.localScale = Vector3.one;
            _spinoutTriggerCollider = triggerObject.AddComponent<SphereCollider>();
            _spinoutTriggerCollider.isTrigger = true;
            _spinoutTriggerCollider.radius = SpinoutTriggerRadius;
            triggerObject.AddComponent<DJMaskSpinoutTrigger>().Initialize(this);
        }

        private void DisableSpinoutTrigger()
        {
            if (_spinoutTriggerCollider != null)
                _spinoutTriggerCollider.enabled = false;
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            if (root == null)
                return null;

            for (var i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (string.Equals(child.name, name, System.StringComparison.OrdinalIgnoreCase))
                    return child;

                var found = FindChildRecursive(child, name);
                if (found != null)
                    return found;
            }

            return null;
        }

        private void LateUpdate()
        {
            if (_car == null)
            {
                DestroyVisual();
                Destroy(this);
                return;
            }

            if (_holder == null)
            {
                _car.ClearDJMaskInvincibility();
                DestroyVisual();
                Destroy(this);
                return;
            }

            var deltaTime = Time.deltaTime;
            if (_randomItemMode && !_shrinking)
            {
                _activeTime += deltaTime;
                if (_activeTime >= RandomItemDuration)
                {
                    _car.ExpireDJMask();
                    return;
                }
            }

            _bobTime += deltaTime;
            _scaleTime += Time.unscaledDeltaTime;
            _holder.position = _followRoot.TransformPoint(LocalPosition);
            UpdateHolderRotation();
            UpdateSpinRotation(deltaTime);

            if (_maskBobTransform != null)
            {
                var bobBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_bobTime / BobRampDuration));
                var position = _maskBobBasePosition;
                position.y += Mathf.Sin(_bobTime * BobFrequency * Mathf.PI * 2f) * BobAmplitude * bobBlend;
                _maskBobTransform.localPosition = position;

                if (_shrinking)
                {
                    var shrink = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_scaleTime / MaskShrinkDuration));
                    _maskBobTransform.localScale = Vector3.LerpUnclamped(_maskShrinkStartScale, Vector3.zero, shrink);
                }
                else if (_scaleTime < MaskGrowDuration)
                {
                    var grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_scaleTime / MaskGrowDuration));
                    _maskBobTransform.localScale = Vector3.LerpUnclamped(Vector3.zero, _maskFullScale, grow);
                }
                else
                    _maskBobTransform.localScale = _maskFullScale;
            }

            if (_shrinking)
            {
                if (!_trailEmissionStopped && _scaleTime >= TrailEmissionDuration)
                {
                    StopTrailSystems(_trailParticles1);
                    StopTrailSystems(_trailParticles2);
                    _trailEmissionStopped = true;
                }

                if (_scaleTime >= MaskShrinkDuration &&
                    (!TrailsAlive() || _scaleTime >= TrailEmissionDuration + TrailCleanupSafetyDuration))
                {
                    DestroyVisual();
                    Destroy(this);
                    return;
                }
            }

            SyncGhostSimulationSpace();
            UpdateAudioVolume();
        }

        private void UpdateAudioVolume()
        {
            var core = Core.Instance;
            var paused = core != null && (core.IsCorePaused || (core.BaseModule != null && core.BaseModule.IsInGamePaused));
            var targetVolume = paused ? PausedAudioVolume : 1f;
            var step = AudioVolumeChangeSpeed * Time.unscaledDeltaTime;

            if (_loopSource != null)
                _loopSource.volume = Mathf.MoveTowards(_loopSource.volume, targetVolume, step);
            if (_oneShotSource != null)
                _oneShotSource.volume = Mathf.MoveTowards(_oneShotSource.volume, targetVolume, step);
        }

        private void UpdateSpinRotation(float deltaTime)
        {
            if (_spinTransform == null)
                return;

            _spinAngle = Mathf.Repeat(_spinAngle + 540f * deltaTime, 360f);
            _spinTransform.localRotation = _spinBaseRotation * Quaternion.Euler(0f, 0f, _spinAngle);
        }

        private void UpdateHolderRotation()
        {
            if (_holder == null)
                return;

            var up = _followRoot.up;
            var gameplayCamera = GameplayCamera.instance;
            var camera = gameplayCamera != null ? gameplayCamera.GetComponent<Camera>() : Camera.main;
            var forward = Vector3.ProjectOnPlane(camera != null ? camera.transform.forward : _followRoot.forward, up);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.ProjectOnPlane(_followRoot.forward, up);
            _holder.rotation = Quaternion.LookRotation(forward, up);
        }

        private ParticleSystem[] ConfigureTrailSystem(Transform trailRoot)
        {
            if (trailRoot == null)
                return null;

            trailRoot.gameObject.SetActive(true);
            var particles = trailRoot.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < particles.Length; i++)
            {
                particles[i].gameObject.SetActive(true);
                var main = particles[i].main;
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace = _ghostSimulationSpace;
                var trails = particles[i].trails;
                if (trails.enabled)
                    trails.worldSpace = false;
                particles[i].Clear(true);
                particles[i].Play(true);
            }
            return particles;
        }

        private static void StopTrailSystems(ParticleSystem[] particles)
        {
            if (particles == null)
                return;

            for (var i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null)
                    particles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static bool TrailSystemsAlive(ParticleSystem[] particles)
        {
            if (particles == null)
                return false;

            for (var i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null && particles[i].IsAlive(true))
                    return true;
            }
            return false;
        }

        private bool TrailsAlive()
        {
            return TrailSystemsAlive(_trailParticles1) || TrailSystemsAlive(_trailParticles2);
        }

        private void SyncGhostSimulationSpace()
        {
            if (_ghostSimulationSpace == null || _holder == null)
                return;

            _ghostSimulationSpace.position = _holder.position;
            _ghostSimulationSpace.rotation = _holder.rotation;
        }

        private void HandleDJMaskHitBlocked(DrivableCar car)
        {
            if (car != _car || _shrinking)
                return;

            PlayHitVoice();
        }

        internal void HandleCarOverlap(Collider other)
        {
            if (_shrinking || _car == null || other == null || CarController.Instance == null || CarController.Instance.CurrentCar != _car)
                return;
            var car = other.GetComponentInParent<DrivableCar>();
            if (car == null || car == _car || car.Rigidbody == null || (car == _lastClaimCar && Time.unscaledTime < _lastClaimTime + ClaimRetriggerDuration))
                return;
            var network = NetworkController.Instance;
            if (network == null || OnlineRaceManager.Instance == null || !OnlineRaceManager.Instance.RaceActive)
                return;
            _lastClaimCar = car;
            _lastClaimTime = Time.unscaledTime;
            network.ReportProjectileItemHit(_car, car, car.Rigidbody.worldCenterOfMass, NetworkController.ProjectileDamageSpinout, false, (byte)Revline.TrackToolbox.RevlineItemType.DJMask);
            PlayHitVoice();
        }

        internal void HandleSpinoutTriggerHit(DrivableCar car)
        {
            if (car == null || car == _car || _shrinking)
                return;

            NetworkController.Instance?.ReportLocalItemHit(_car, car, true, (byte)Revline.TrackToolbox.RevlineItemType.DJMask);
            PlayHitVoice();
        }

        internal void PlayHitVoice()
        {
            CreateAudioSources();
            if (_hitVoiceClip == null || Time.unscaledTime < _hitVoiceBlockedUntil)
                return;

            _oneShotSource.PlayOneShot(_hitVoiceClip, 2f);
            _hitVoiceBlockedUntil = Time.unscaledTime + _hitVoiceClip.length / Mathf.Max(0.01f, Mathf.Abs(_oneShotSource.pitch));
        }

        private void HandleDJMaskConsumed(DrivableCar car, DrivableCar.DJMaskConsumeReason reason)
        {
            if (car != _car || _shrinking)
                return;

            DisableSpinoutTrigger();
            var localController = CarController.Instance;
            if (localController != null && localController.CurrentCar == _car)
                RevlineRaceEvents.RaiseDJMaskMusicOverrideChanged(false);
            CreateAudioSources();
            _loopSource.Stop();
            _loopSource.loop = false;
            _loopSource.clip = null;

            if (reason == DrivableCar.DJMaskConsumeReason.Hit)
            {
                var controller = CarController.Instance;
                if (controller != null && controller.CurrentCar == _car)
                    ItemRouletteHud.BroadcastDJMaskDeactivation();
                PlayHitVoice();
                if (_outClip != null)
                    _oneShotSource.PlayOneShot(_outClip, 1f);
            }
            else if (reason == DrivableCar.DJMaskConsumeReason.DeathPlane)
            {
                if (_dieClip != null)
                    _oneShotSource.PlayOneShot(_dieClip, 2f);
                if (_outClip != null)
                    _oneShotSource.PlayOneShot(_outClip, 1f);
            }
            else
            {
                if (reason == DrivableCar.DJMaskConsumeReason.Expired)
                {
                    var controller = CarController.Instance;
                    if (controller != null && controller.CurrentCar == _car)
                        ItemRouletteHud.BroadcastDJMaskDeactivation();
                }
                if (_outVoiceClip != null)
                    _oneShotSource.PlayOneShot(_outVoiceClip, 2f);
                if (_outClip != null)
                    _oneShotSource.PlayOneShot(_outClip, 1f);
            }

            _maskShrinkStartScale = _maskBobTransform != null ? _maskBobTransform.localScale : Vector3.zero;
            _shrinking = true;
            _trailEmissionStopped = false;
            _scaleTime = 0f;
        }

        private void DestroyVisual()
        {
            var controller = CarController.Instance;
            if (_car != null && controller != null && controller.CurrentCar == _car && !_shrinking)
                RevlineRaceEvents.RaiseDJMaskMusicOverrideChanged(false);
            if (_spinoutTriggerTransform != null)
            {
                Destroy(_spinoutTriggerTransform.gameObject);
                _spinoutTriggerTransform = null;
                _spinoutTriggerCollider = null;
            }
            if (_ghostSimulationSpace != null)
            {
                Destroy(_ghostSimulationSpace.gameObject);
                _ghostSimulationSpace = null;
            }
            if (_holder != null)
            {
                Destroy(_holder.gameObject);
                _holder = null;
            }
            _followRoot = null;
            _maskBobTransform = null;
            _spinTransform = null;
            _spinBaseRotation = Quaternion.identity;
            _spinAngle = 0f;
            _maskFullScale = Vector3.zero;
            _maskShrinkStartScale = Vector3.zero;
            _trailEmissionStopped = false;
            _activeTime = 0f;
            _randomItemMode = false;
            _trailParticles1 = null;
            _trailParticles2 = null;
            _visual = null;
        }

        internal void Remove()
        {
            if (_car != null)
            {
                _car.OnDJMaskConsumed -= HandleDJMaskConsumed;
                _car.OnDJMaskHitBlocked -= HandleDJMaskHitBlocked;
                _car.ClearDJMaskInvincibility();
            }
            DestroyVisual();
            Destroy(this);
        }

        private void OnDestroy()
        {
            if (_car != null)
            {
                _car.OnDJMaskConsumed -= HandleDJMaskConsumed;
                _car.OnDJMaskHitBlocked -= HandleDJMaskHitBlocked;
                _car.ClearDJMaskInvincibility();
            }
            if (_loopSource != null)
            {
                _loopSource.Stop();
                _loopSource.loop = false;
                _loopSource.clip = null;
            }
            DestroyVisual();
        }
    }

    internal sealed class DJMaskSpinoutTrigger : MonoBehaviour
    {
        private ItemDJMask _owner;

        internal void Initialize(ItemDJMask owner)
        {
            _owner = owner;
        }

        private void OnRevlineKartDamageTrigger(DrivableCar car)
        {
            if (_owner != null)
                _owner.HandleSpinoutTriggerHit(car);
        }

        internal DrivableCar OwnerCar => _owner != null ? _owner.Car : null;

        private void OnTriggerEnter(Collider other)
        {
            if (_owner == null)
                return;
            RevlineItemTargetNotifier.NotifyDirectHit(other, Revline.TrackToolbox.RevlineItemType.DJMask, transform.position, _owner.Car);
            _owner.HandleCarOverlap(other);
        }
    }
}