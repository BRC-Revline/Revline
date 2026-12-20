using Revline.Common;
using Reptile;
using UnityEngine;

namespace Revline.Plugin
{
    [DefaultExecutionOrder(10000)]
    internal sealed class RespawnDJMaskEffect : MonoBehaviour
    {
        private const float BobAmplitude = 0.34f;
        private const float BobFrequency = 2.25f;
        private const float BobRampDuration = 0.25f;
        private const float MaskVisualScale = 1.44f;
        private const float MaskGrowDuration = 0.3f;
        private const float MaskShrinkDuration = 0.3f;
        private const float TrailEmissionDuration = 0.23f;
        private const float PausedAudioVolume = 0.25f;
        private const float AudioVolumeChangeSpeed = 6f;
        private static readonly Vector3 LocalPosition = new Vector3(0f, 0.75f, -0.05f);

        private static readonly string[] DJMaskRespawnVoice =
        {
            "djmaskrespawnva",
            "djmaskrespawnva2",
            "djmaskrespawnva3",
            "djmaskrespawnva4",
            "djmaskrespawnva5"
        };
        private static readonly AudioClip[] DJMaskRespawnVoiceClips = new AudioClip[DJMaskRespawnVoice.Length];
        private static bool _initialized;

        private DrivableCar _car;
        private Transform _holder;
        private Transform _followRoot;
        private GameObject _visual;
        private Transform _maskBobTransform;
        private Vector3 _maskBobBasePosition;
        private Vector3 _maskFullScale;
        private Vector3 _maskShrinkStartScale;
        private Transform _trailSimulationSpace;
        private ParticleSystem[] _trailParticles1;
        private ParticleSystem[] _trailParticles2;
        private AudioSource _voiceSource;
        private float _bobTime;
        private float _scaleTime;
        private bool _shrinking;
        private bool _trailEmissionStopped;
        private bool _maskHidden;

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            for (var i = 0; i < DJMaskRespawnVoice.Length; i++)
                DJMaskRespawnVoiceClips[i] = RevlineSfx.Get(DJMaskRespawnVoice[i]);
            DrivableCar.OnDeathRespawnVisualStarted += StartEffect;
            DrivableCar.OnDeathRespawnLanded += BeginRemoveEffect;
            DrivableCar.OnRemoteDeathRespawnMaskStarted += StartEffect;
            DrivableCar.OnRemoteDeathRespawnMaskEnded += BeginRemoveEffect;
        }

        private static void StartEffect(DrivableCar car)
        {
            if (car == null || RevlineItemAssets.MaskPrefab == null)
                return;

            var effect = car.GetComponent<RespawnDJMaskEffect>();
            if (effect == null)
                effect = car.gameObject.AddComponent<RespawnDJMaskEffect>();
            effect.Activate(car);
        }

        private static void BeginRemoveEffect(DrivableCar car)
        {
            if (car == null)
                return;

            var effect = car.GetComponent<RespawnDJMaskEffect>();
            if (effect != null)
                effect.BeginRemove();
        }

        internal static void CancelForRaceStart(DrivableCar car)
        {
            var effects = FindObjectsOfType<RespawnDJMaskEffect>();
            for (var i = 0; i < effects.Length; i++)
            {
                var effect = effects[i];
                if (effect == null)
                    continue;
                if (effect._voiceSource != null)
                    effect._voiceSource.Stop();
                effect.RemoveVisual();
                Destroy(effect);
            }

            var transforms = FindObjectsOfType<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                var current = transforms[i];
                if (current == null || (current.name != "Revline Respawn DJMask" && current.name != "Revline Respawn DJMask Trail Space"))
                    continue;
                Destroy(current.gameObject);
            }

        }

        private void Activate(DrivableCar car)
        {
            RemoveVisual();
            _car = car;
            _followRoot = car.VisualEffectRoot != null
                ? car.VisualEffectRoot
                : (car.VisualPivot != null ? car.VisualPivot : car.transform);

            var holderObject = new GameObject("Revline Respawn DJMask");
            _holder = holderObject.transform;
            _holder.position = _followRoot.TransformPoint(LocalPosition);
            UpdateHolderRotation();
            _holder.localScale = Vector3.one * 0.5f;

            _visual = Instantiate(RevlineItemAssets.MaskPrefab, _holder, false);
            _visual.name = "RespawnDJMask";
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
                animators[i].speed *= 1.75f;

            var animations = _visual.GetComponentsInChildren<Animation>(true);
            for (var i = 0; i < animations.Length; i++)
            {
                foreach (AnimationState state in animations[i])
                    state.speed *= 1.75f;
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
                var simulationSpaceObject = new GameObject("Revline Respawn DJMask Trail");
                _trailSimulationSpace = simulationSpaceObject.transform;
                SyncTrailSimulationSpace();
                _trailParticles1 = ConfigureTrailSystem(trail1);
                _trailParticles2 = ConfigureTrailSystem(trail2);
            }

            _bobTime = 0f;
            _scaleTime = 0f;
            _shrinking = false;
            _trailEmissionStopped = false;
            _maskHidden = false;
            PlayRespawnVoice();
        }

        private void PlayRespawnVoice()
        {
            var voiceIndex = Random.Range(0, DJMaskRespawnVoiceClips.Length);
            var clip = DJMaskRespawnVoiceClips[voiceIndex];
            if (clip == null && voiceIndex != 0)
                clip = DJMaskRespawnVoiceClips[0];
            if (clip == null)
                return;

            if (_voiceSource == null)
            {
                var sourceTransform = transform.Find("Revline Respawn DJMask Audio");
                if (sourceTransform == null)
                {
                    var sourceObject = new GameObject("Revline Respawn DJMask Audio");
                    sourceTransform = sourceObject.transform;
                    sourceTransform.SetParent(transform, false);
                }
                _voiceSource = sourceTransform.GetComponent<AudioSource>();
                if (_voiceSource == null)
                    _voiceSource = sourceTransform.gameObject.AddComponent<AudioSource>();
                _voiceSource.playOnAwake = false;
                _voiceSource.spatialBlend = 0f;
                _voiceSource.volume = 1f;
                if (Core.Instance != null && Core.Instance.AudioManager != null)
                    _voiceSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            }

            if (CarController.Instance != null && CarController.Instance.CurrentCar == _car)
                _voiceSource.spatialBlend = 0f;
            else
                ItemMissile.ConfigureWorldAudioSource(_voiceSource);

            _voiceSource.PlayOneShot(clip, 2f);
        }

        private void LateUpdate()
        {
            if (_car == null || _holder == null || _followRoot == null)
                return;

            _bobTime += Time.deltaTime;
            _holder.position = _followRoot.TransformPoint(LocalPosition);
            UpdateHolderRotation();

            if (_maskBobTransform != null)
            {
                var bobBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_bobTime / BobRampDuration));
                var position = _maskBobBasePosition;
                position.y += Mathf.Sin(_bobTime * BobFrequency * Mathf.PI * 2f) * BobAmplitude * bobBlend;
                _maskBobTransform.localPosition = position;

                _scaleTime += Time.unscaledDeltaTime;
                if (_shrinking)
                {
                    var shrink = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_scaleTime / MaskShrinkDuration));
                    _maskBobTransform.localScale = Vector3.LerpUnclamped(_maskShrinkStartScale, Vector3.zero, shrink);
                    if (!_trailEmissionStopped && _scaleTime >= TrailEmissionDuration)
                    {
                        StopTrailSystems(_trailParticles1);
                        StopTrailSystems(_trailParticles2);
                        _trailEmissionStopped = true;
                    }
                    if (shrink >= 1f)
                        _maskHidden = true;
                }
                else if (_scaleTime < MaskGrowDuration)
                {
                    var grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_scaleTime / MaskGrowDuration));
                    _maskBobTransform.localScale = Vector3.LerpUnclamped(Vector3.zero, _maskFullScale, grow);
                }
                else
                    _maskBobTransform.localScale = _maskFullScale;
            }

            SyncTrailSimulationSpace();

            if (_maskHidden && !TrailsAlive())
            {
                RemoveVisual();
                Destroy(this);
                return;
            }

            UpdateAudioVolume();

        }

        private void UpdateHolderRotation()
        {
            if (_holder == null)
                return;

            var gameplayCamera = GameplayCamera.instance;
            var camera = gameplayCamera != null ? gameplayCamera.GetComponent<Camera>() : Camera.main;
            if (camera == null)
            {
                _holder.rotation = Quaternion.identity;
                return;
            }

            _holder.rotation = Quaternion.Euler(0f, camera.transform.eulerAngles.y, 0f);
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
                main.customSimulationSpace = _trailSimulationSpace;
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

        private void SyncTrailSimulationSpace()
        {
            if (_trailSimulationSpace == null || _holder == null)
                return;

            _trailSimulationSpace.position = _holder.position;
            _trailSimulationSpace.rotation = _holder.rotation;
        }

        private void UpdateAudioVolume()
        {
            if (_voiceSource == null)
                return;

            var core = Core.Instance;
            var paused = core != null && (core.IsCorePaused || (core.BaseModule != null && core.BaseModule.IsInGamePaused));
            var targetVolume = paused ? PausedAudioVolume : 1f;
            _voiceSource.volume = Mathf.MoveTowards(_voiceSource.volume, targetVolume, AudioVolumeChangeSpeed * Time.unscaledDeltaTime);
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

        private void BeginRemove()
        {
            if (_shrinking)
                return;

            _maskShrinkStartScale = _maskBobTransform != null ? _maskBobTransform.localScale : Vector3.zero;
            _shrinking = true;
            _trailEmissionStopped = false;
            _scaleTime = 0f;
        }

        private void RemoveVisual()
        {
            if (_trailSimulationSpace != null)
            {
                Destroy(_trailSimulationSpace.gameObject);
                _trailSimulationSpace = null;
            }
            if (_holder != null)
            {
                Destroy(_holder.gameObject);
                _holder = null;
            }
            _followRoot = null;
            _maskBobTransform = null;
            _maskFullScale = Vector3.zero;
            _maskShrinkStartScale = Vector3.zero;
            _trailParticles1 = null;
            _trailParticles2 = null;
            _visual = null;
            _car = null;
        }

        private void OnDestroy()
        {
            RemoveVisual();
        }

    }
}
