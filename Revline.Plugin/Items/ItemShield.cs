using Revline.Common;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;


namespace Revline.Plugin
{
    internal class ItemShield : MonoBehaviour
    {
        private const float ShieldGrowFrameRate = 30f;
        private const float PausedLoopVolume = 0.25f;
        private const float ShieldVolume = 0.75f;
        private const float LoopVolumeChangeSpeed = 6f;
        private const float ShieldPulseFrameRate = 15f;
        private const float ShieldPulseBaseScale = 1792f;
        private const float ShieldBubbleSpring = 180f;
        private const float ShieldBubbleDamping = 10f;
        private const float ShieldBubbleRipple = 0.012f;
        private static readonly Vector3 ShieldLocalPosition = new Vector3(0f, 0.52f, -0.10f);
        private static readonly Vector3 ShieldFullScale = new Vector3(2.2f, 2.2f, 2.2f);
        private static readonly Quaternion ShieldCameraRotationOffset = Quaternion.Euler(0f, 90f, 0f);
        private static readonly Vector2[] ShieldGrowScale =
        {
            new Vector2(977f, 1835f),
            new Vector2(1792f, 2936f),
            new Vector2(2205f, 2095f),
            new Vector2(2335f, 1254f),
            new Vector2(1884f, 1612f),
            new Vector2(1433f, 1971f),
            new Vector2(1612f, 1881f),
            new Vector2(1792f, 1792f)
        };
        private static readonly Vector2[] ShieldPulseScale =
        {
            new Vector2(1845f, 1756f),
            new Vector2(1899f, 1720f),
            new Vector2(1971f, 1684f),
            new Vector2(1899f, 1720f),
            new Vector2(1845f, 1756f),
            new Vector2(1792f, 1792f)
        };

        private DrivableCar _car;
        private GameObject _visual;
        private AudioSource _audioSource;
        private Coroutine _animation;
        private AudioClip _spawnClip;
        private AudioClip _loopClip;
        private AudioClip _deactivateClip;
        private AudioClip[] _burstClips;
        private Camera _depthCamera;
        private DepthTextureMode _depthTextureMode;
        private float _wobbleTime;
        private Vector3 _bubbleScale;
        private Vector3 _bubbleScaleVelocity;

        internal static void Activate(DrivableCar car)
        {
            if (car == null || car.DJMaskInvincibilityActive)
                return;
            if (RevlineItemAssets.ShieldMaterial == null)
            {
                Debug.LogWarning("[Revline] Shield assets are missing!!");
                return;
            }

            var effect = car.GetComponent<ItemShield>();
            if (effect == null)
                effect = car.gameObject.AddComponent<ItemShield>();
            effect.Initialize(car);
            effect.ActivateShield();
        }

        private void Initialize(DrivableCar car)
        {
            if (_car == car)
                return;

            if (_car != null)
                _car.OnShieldConsumed -= HandleShieldConsumed;

            _car = car;
            _car.OnShieldConsumed += HandleShieldConsumed;
            _spawnClip = RevlineSfx.Get("shieldspawn");
            _loopClip = RevlineSfx.Get("shieldloop");
            _deactivateClip = RevlineSfx.Get("shielddeactivate");
            _burstClips = new[]
            {
                RevlineSfx.Get("shieldburst1"),
                RevlineSfx.Get("shieldburst2"),
                RevlineSfx.Get("shieldburst3")
            };
            CreateAudioSource();
        }

        private void CreateAudioSource()
        {
            if (_audioSource != null)
                return;

            var audioObject = new GameObject("Revline Shield Audio");
            audioObject.transform.SetParent(transform, false);
            _audioSource = audioObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            ItemMissile.ConfigureWorldAudioSource(_audioSource);
        }

        private void ActivateShield()
        {
            if (_animation != null)
            {
                StopCoroutine(_animation);
                _animation = null;
            }

            DestroyVisual();
            CreateAudioSource();
            _audioSource.Stop();
            _audioSource.loop = false;
            _audioSource.clip = null;
            _audioSource.volume = ShieldVolume;

            _visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _visual.name = "Revline Shield";
            EnableDepthTexture();
            UpdateVisualPosition();
            _visual.transform.localScale = Vector3.zero;
            _wobbleTime = 0f;
            _bubbleScale = ShieldFullScale;
            _bubbleScaleVelocity = Vector3.zero;
            _visual.SetActive(true);

            var colliders = _visual.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < colliders.Length; i++)
            {
                colliders[i].enabled = false;
                Destroy(colliders[i]);
            }

            var rigidbodies = _visual.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < rigidbodies.Length; i++)
            {
                rigidbodies[i].isKinematic = true;
                rigidbodies[i].detectCollisions = false;
                Destroy(rigidbodies[i]);
            }

            var renderers = _visual.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                renderers[i].sharedMaterial = RevlineItemAssets.ShieldMaterial;
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
                renderers[i].enabled = true;
            }

            _car.ActivateShield();
            if (_spawnClip != null)
                _audioSource.PlayOneShot(_spawnClip, 1f);
            _animation = StartCoroutine(GrowShield());
        }

        private void LateUpdate()
        {
            EnableDepthTexture();
            UpdateVisualPosition();
            UpdateShieldWobble();
            UpdateLoopVolume();
        }


        private void UpdateShieldWobble()
        {
            if (_visual == null || _car == null || !_car.ShieldActive || _animation != null)
                return;

            _wobbleTime += Time.unscaledDeltaTime * ShieldPulseFrameRate;
            var wholeFrame = Mathf.FloorToInt(_wobbleTime);
            var frame = wholeFrame % ShieldPulseScale.Length;
            var blend = _wobbleTime - wholeFrame;
            var previous = ShieldPulseScale[(frame + ShieldPulseScale.Length - 1) % ShieldPulseScale.Length];
            var current = ShieldPulseScale[frame];
            var next = ShieldPulseScale[(frame + 1) % ShieldPulseScale.Length];
            var following = ShieldPulseScale[(frame + 2) % ShieldPulseScale.Length];
            var blend2 = blend * blend;
            var blend3 = blend2 * blend;
            var pulse = 0.5f * ((2f * current) +
                (-previous + next) * blend +
                (2f * previous - 5f * current + 4f * next - following) * blend2 +
                (-previous + 3f * current - 3f * next + following) * blend3);
            var elastic = Mathf.Sin(blend * Mathf.PI) * 0.08f;
            pulse += (pulse - Vector2.one * ShieldPulseBaseScale) * elastic;
            var width = pulse.x / ShieldPulseBaseScale;
            var height = pulse.y / ShieldPulseBaseScale;
            var phase = (_wobbleTime / ShieldPulseScale.Length) * Mathf.PI * 2f;
            var ripple = Mathf.Sin(phase + 0.85f) * ShieldBubbleRipple;
            var targetScale = new Vector3(
                ShieldFullScale.x * width * (1f + ripple),
                ShieldFullScale.y * height * (1f - ripple * 0.35f),
                ShieldFullScale.z * width * (1f - ripple * 0.75f));
            var deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _bubbleScaleVelocity += (targetScale - _bubbleScale) * (ShieldBubbleSpring * deltaTime);
            _bubbleScaleVelocity *= Mathf.Exp(-ShieldBubbleDamping * deltaTime);
            _bubbleScale += _bubbleScaleVelocity * deltaTime;
            _visual.transform.localScale = _bubbleScale;
        }

        private void UpdateLoopVolume()
        {
            if (_audioSource == null || !_audioSource.loop || _audioSource.clip != _loopClip)
                return;
            var core = Core.Instance;
            var paused = core != null && (core.IsCorePaused || (core.BaseModule != null && core.BaseModule.IsInGamePaused));
            var targetVolume = (paused ? PausedLoopVolume : 1f) * ShieldVolume;
            _audioSource.volume = Mathf.MoveTowards(_audioSource.volume, targetVolume, LoopVolumeChangeSpeed * Time.unscaledDeltaTime);
        }

        private void UpdateVisualPosition()
        {
            if (_visual == null || _car == null)
                return;
            _visual.transform.position = transform.position + (transform.rotation * ShieldLocalPosition);
            if (_depthCamera != null)
                _visual.transform.rotation = _depthCamera.transform.rotation * ShieldCameraRotationOffset;
        }

        private void EnableDepthTexture()
        {
            var gameplayCamera = GameplayCamera.instance;
            var camera = gameplayCamera != null ? gameplayCamera.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                return;

            if (_depthCamera != camera)
            {
                RestoreDepthTexture();
                _depthCamera = camera;
                _depthTextureMode = camera.depthTextureMode;
            }

            camera.depthTextureMode |= DepthTextureMode.Depth;
        }

        private void RestoreDepthTexture()
        {
            if (_depthCamera != null)
                _depthCamera.depthTextureMode = _depthTextureMode;
            _depthCamera = null;
        }

        private IEnumerator GrowShield()
        {
            var growTime = 0f;
            var growLength = ShieldGrowScale.Length - 1;
            while (growTime < growLength && _visual != null)
            {
                growTime += Time.unscaledDeltaTime * ShieldGrowFrameRate;
                var clampedTime = Mathf.Min(growTime, growLength);
                var frame = Mathf.Min(Mathf.FloorToInt(clampedTime), growLength - 1);
                var blend = clampedTime - frame;
                var previous = ShieldGrowScale[Mathf.Max(frame - 1, 0)];
                var current = ShieldGrowScale[frame];
                var next = ShieldGrowScale[Mathf.Min(frame + 1, growLength)];
                var following = ShieldGrowScale[Mathf.Min(frame + 2, growLength)];
                var blend2 = blend * blend;
                var blend3 = blend2 * blend;
                var scale = 0.5f * ((2f * current) +
                    (-previous + next) * blend +
                    (2f * previous - 5f * current + 4f * next - following) * blend2 +
                    (-previous + 3f * current - 3f * next + following) * blend3);
                var width = scale.x / ShieldPulseBaseScale;
                var height = scale.y / ShieldPulseBaseScale;
                _visual.transform.localScale = new Vector3(
                    ShieldFullScale.x * width,
                    ShieldFullScale.y * height,
                    ShieldFullScale.z * width);
                yield return null;
            }

            if (_visual != null)
                _visual.transform.localScale = ShieldFullScale;
            _bubbleScale = ShieldFullScale;
            _bubbleScaleVelocity = Vector3.zero;

            _animation = null;
            if (_car == null || !_car.ShieldActive || _loopClip == null || _audioSource == null)
                yield break;

            _audioSource.loop = true;
            _audioSource.clip = _loopClip;
            _audioSource.Play();
        }

        private void HandleShieldConsumed(DrivableCar car)
        {
            if (car != _car)
                return;

            var controller = CarController.Instance;
            if (controller != null && controller.CurrentCar == _car)
                ItemRouletteHud.BroadcastShieldDeactivation();

            if (_animation != null)
            {
                StopCoroutine(_animation);
                _animation = null;
            }

            CreateAudioSource();
            _audioSource.Stop();
            _audioSource.loop = false;
            _audioSource.clip = null;
            _audioSource.volume = ShieldVolume;
            if (_deactivateClip != null)
                _audioSource.PlayOneShot(_deactivateClip, 1f);

            var burstClip = GetRandomBurstClip();
            if (burstClip != null)
                _audioSource.PlayOneShot(burstClip, 1f);

            _animation = StartCoroutine(ShrinkShield());
        }

        private AudioClip GetRandomBurstClip()
        {
            if (_burstClips == null || _burstClips.Length == 0)
                return null;

            var start = UnityEngine.Random.Range(0, _burstClips.Length);
            for (var i = 0; i < _burstClips.Length; i++)
            {
                var clip = _burstClips[(start + i) % _burstClips.Length];
                if (clip != null)
                    return clip;
            }
            return null;
        }

        private IEnumerator ShrinkShield()
        {
            if (_visual == null)
            {
                _animation = null;
                yield break;
            }

            var startScale = _visual.transform.localScale;
            var elapsed = 0f;
            while (elapsed < DrivableCar.ShieldBreakDuration && _visual != null)
            {
                elapsed += Time.unscaledDeltaTime;
                var progress = Mathf.Clamp01(elapsed / DrivableCar.ShieldBreakDuration);
                var eased = progress * progress;
                _visual.transform.localScale = Vector3.LerpUnclamped(startScale, Vector3.zero, eased);
                yield return null;
            }

            DestroyVisual();
            _animation = null;
        }

        private void DestroyVisual()
        {
            RestoreDepthTexture();
            if (_visual == null)
                return;
            _visual.SetActive(false);
            Destroy(_visual);
            _visual = null;
        }

        internal void Remove()
        {
            if (_animation != null)
            {
                StopCoroutine(_animation);
                _animation = null;
            }
            if (_car != null)
            {
                _car.OnShieldConsumed -= HandleShieldConsumed;
                _car.ClearShield();
            }
            if (_audioSource != null)
                _audioSource.Stop();
            DestroyVisual();
            Destroy(this);
        }

        private void OnDestroy()
        {
            DestroyVisual();
            if (_car != null)
            {
                _car.OnShieldConsumed -= HandleShieldConsumed;
                _car.ClearShield();
            }
        }
    }


}
