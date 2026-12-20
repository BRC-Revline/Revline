using Reptile;
using Revline.AllCityNetwork;
using Revline.Common;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class ItemLightning : MonoBehaviour
    {
        internal static bool ShockYourself = false;

        private const byte NetworkItemType = 12;
        private const float LightningLoopDuration = 3.84f;
        private const int AnimationFrameCount = 20;
        private const float AnimationFramesPerSecond = 60f;
        private const float AnimationAnchorHeight = 0.18f;
        private const float AnimationTopScreenFraction = 1.14f;
        private const float ScreenDarkenAlpha = 0.72f;
        private const float ScreenDarkenFadeInDuration = 0.08f;
        private const float ScreenDarkenFadeOutDuration = 0.24f;
        private static ItemLightning _instance;
        private static readonly System.Collections.Generic.List<ushort> HostTargets = new System.Collections.Generic.List<ushort>();
        private static readonly Sprite[] AnimationFrames = new Sprite[AnimationFrameCount];
        private static Material _animationOverlayMaterial;
        private static Material _screenDarkenMaterial;
        private static Sprite _screenDarkenSprite;
        private sealed class HitParticleEffect
        {
            public GameObject Object;
            public ParticleSystem[] Particles;
            public DrivableCar Car;
            public float Timer;
        }

        private AudioSource _useSource;
        private AudioSource _hitLoopSource;
        private float _hitLoopTimer;
        private readonly System.Collections.Generic.List<HitParticleEffect> _hitParticleEffects = new System.Collections.Generic.List<HitParticleEffect>();
        private string _assetDirectory;
        private Coroutine _animationPrewarmRoutine;
        private GameObject _animationObject;
        private SpriteRenderer _animationRenderer;
        private DrivableCar _animationCar;
        private float _animationTimer;
        private bool _animationActive;
        private GameObject _screenDarkenObject;
        private SpriteRenderer _screenDarkenRenderer;
        private Camera _screenDarkenCamera;
        private float _screenDarkenTimer;
        private float _screenDarkenFadeStartAlpha;
        private bool _screenDarkenActive;
        private bool _screenDarkenFadingOut;
        private float _screenDarkenAutoFadeTimer = -1f;

        internal static void Prewarm(string assetDirectory)
        {
            var instance = GetOrCreateInstance();
            if (instance == null)
                return;

            instance._assetDirectory = assetDirectory;
            if (instance._animationPrewarmRoutine == null)
                instance._animationPrewarmRoutine = instance.StartCoroutine(instance.PrewarmAnimationFrames());
        }

        internal static void Activate(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var instance = GetOrCreateInstance();
            if (instance == null)
                return;

            var controller = CarController.Instance;
            var localCar = controller != null ? controller.CurrentCar : null;
            if (localCar == null)
                return;

            if (sourceCar != null && sourceCar.DriverSeat != null)
                sourceCar.DriverSeat.PlayDJThrowAnimation(false);

            var sourceIsLocal = IsLocalSource(sourceCar, sourcePlayerId, localCar);
            var raceManager = OnlineRaceManager.Instance;
            if (raceManager != null && raceManager.InLobby && raceManager.RaceActive)
            {
                if (sourceIsLocal && !ShockYourself)
                {
                    instance.PlayUseSound();
                    instance.PlayScreenDarkenFeedback();
                }
                if (raceManager.IsHost)
                    ResolveHostTargets(raceManager, sourceCar, sourcePlayerId);
                return;
            }
            instance.PlayRemoteHitParticles(sourceCar, sourcePlayerId);
            if (sourceIsLocal && !ShockYourself)
            {
                if (HasValidPlayerAhead(sourceCar, sourcePlayerId))
                    TimeTrialManager.NotifyLocalLightningHitEveryone();
                instance.PlayUseSound();
                instance.PlayScreenDarkenFeedback();
                return;
            }

            if (!ShouldHitLocalPlayer(sourceCar, sourcePlayerId))
                return;

            instance.ApplyLocalHit(sourceCar, localCar);
        }

        private static void ResolveHostTargets(OnlineRaceManager raceManager, DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            var localPlayerId = network != null ? network.LocalPlayerId : (ushort)0;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var resolvedSourcePlayerId = IsLocalSource(sourceCar, sourcePlayerId, localCar) ? localPlayerId : sourcePlayerId;
            if (resolvedSourcePlayerId == 0)
                return;
            HostTargets.Clear();
            var racers = raceManager.GetRaceStandings();
            for (var i = 0; i < racers.Count; i++)
            {
                if (ShouldHitPlayer(racers[i], sourceCar, sourcePlayerId))
                    HostTargets.Add(racers[i]);
            }
            raceManager.BroadcastItemTargets(resolvedSourcePlayerId, NetworkItemType, HostTargets);
        }

        private void Awake()
        {
            OnlineRaceManager.ItemTargetsResolved += OnItemTargetsResolved;
        }

        private void OnDestroy()
        {
            OnlineRaceManager.ItemTargetsResolved -= OnItemTargetsResolved;
            if (_instance == this)
                _instance = null;
        }

        private void OnItemTargetsResolved(ushort sourcePlayerId, byte itemType, System.Collections.Generic.List<ushort> targets)
        {
            if (itemType != NetworkItemType)
                return;
            var network = NetworkController.Instance;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (network == null || localCar == null)
                return;
            var localPlayerId = network.LocalPlayerId;
            var sourceIsLocal = sourcePlayerId == localPlayerId;
            var sourceCar = sourceIsLocal ? localCar : network.GetPlayersCar(sourcePlayerId);
            var hitOther = false;
            for (var i = 0; i < targets.Count; i++)
            {
                var targetPlayerId = targets[i];
                if (targetPlayerId == localPlayerId)
                {
                    if (!sourceIsLocal || ShockYourself)
                        ApplyLocalHit(sourceCar, localCar);
                    continue;
                }
                var car = network.GetPlayersCar(targetPlayerId);
                if (car == null || car.DJMaskInvincibilityActive)
                    continue;
                hitOther = true;
                if (!car.ShieldActive)
                    PlayHitParticles(car);
            }
            if (sourceIsLocal && !ShockYourself && hitOther)
                TimeTrialManager.NotifyLocalLightningHitEveryone();
        }

        private void ApplyLocalHit(DrivableCar sourceCar, DrivableCar localCar)
        {
            var hitResult = localCar.TryApplyOrRestartLightningSquashHit();
            if (hitResult == DrivableCar.LightningHitResult.None)
                return;
            if (hitResult != DrivableCar.LightningHitResult.BlockedByMask && sourceCar != null)
                NetworkController.Instance?.ReportLocalItemHit(sourceCar, localCar, false);

            PlayUseSound();
            if (hitResult == DrivableCar.LightningHitResult.Squash)
            {
                PlayHitLoop();
                PlayHitParticles(localCar);
            }
            else
                StopHitLoop();
            PlayHitAnimation(localCar);
        }

        private static bool HasValidPlayerAhead(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            if (network == null || network.PlayerCars == null)
                return false;

            for (var i = 0; i < network.PlayerCars.Count; i++)
            {
                var playerCar = network.PlayerCars[i];
                if (playerCar == null || playerCar.PlayerID == 0 || playerCar.Car == null)
                    continue;
                if (!ShouldHitPlayer(playerCar.PlayerID, sourceCar, sourcePlayerId))
                    continue;
                if (playerCar.Car.DJMaskInvincibilityActive)
                    continue;
                return true;
            }

            return false;
        }

        private static ItemLightning GetOrCreateInstance()
        {
            if (_instance != null)
                return _instance;

            var gameObject = new GameObject("Revline Lightning Item");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<ItemLightning>();
            return _instance;
        }

        private static bool IsLocalSource(DrivableCar sourceCar, ushort sourcePlayerId, DrivableCar localCar)
        {
            var network = NetworkController.Instance;
            var localPlayerId = network != null ? network.LocalPlayerId : (ushort)0;
            return sourceCar == localCar || (sourcePlayerId != 0 && sourcePlayerId == localPlayerId);
        }

        private static bool ShouldHitLocalPlayer(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var controller = CarController.Instance;
            var localCar = controller != null ? controller.CurrentCar : null;
            if (localCar == null)
                return false;

            var sourceIsLocal = IsLocalSource(sourceCar, sourcePlayerId, localCar);
            if (sourceIsLocal && ShockYourself)
                return true;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive)
                return false;

            var localPosition = raceManager.CurrentRacePosition;
            var sourcePosition = sourceIsLocal ? localPosition : raceManager.GetRacePosition(sourcePlayerId);
            if (localPosition <= 0 || sourcePosition <= 0)
                return false;

            return localPosition < sourcePosition;
        }

        private void Update()
        {
            UpdateHitLoop();
            UpdateHitParticles();
            UpdateHitAnimation();
            UpdateScreenDarken();
        }

        private void UpdateHitLoop()
        {
            if (_hitLoopTimer <= 0f)
                return;

            _hitLoopTimer = Mathf.Max(0f, _hitLoopTimer - Time.deltaTime);
            if (_hitLoopTimer > 0f)
                return;

            if (_hitLoopSource != null)
            {
                _hitLoopSource.Stop();
                _hitLoopSource.clip = null;
            }
        }

        private void PlayRemoteHitParticles(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            var raceManager = OnlineRaceManager.Instance;
            if (network == null || raceManager == null || !raceManager.RaceActive || network.PlayerCars == null)
                return;

            var localPlayerId = network.LocalPlayerId;
            for (var i = 0; i < network.PlayerCars.Count; i++)
            {
                var playerCar = network.PlayerCars[i];
                if (playerCar == null || playerCar.PlayerID == 0 || playerCar.PlayerID == localPlayerId || playerCar.Car == null)
                    continue;
                if (!ShouldHitPlayer(playerCar.PlayerID, sourceCar, sourcePlayerId))
                    continue;
                if (playerCar.Car.DJMaskInvincibilityActive || playerCar.Car.ShieldActive)
                    continue;
                PlayHitParticles(playerCar.Car);
            }
        }

        private static bool ShouldHitPlayer(ushort targetPlayerId, DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            var raceManager = OnlineRaceManager.Instance;
            if (network == null || raceManager == null || !raceManager.RaceActive || targetPlayerId == 0 || (raceManager.InLobby && !raceManager.IsMember(targetPlayerId)))
                return false;

            var localPlayerId = network.LocalPlayerId;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var sourceIsLocal = sourceCar == localCar || (sourcePlayerId != 0 && sourcePlayerId == localPlayerId);
            var resolvedSourcePlayerId = sourceIsLocal ? localPlayerId : sourcePlayerId;
            if (resolvedSourcePlayerId == 0)
                return false;
            if (targetPlayerId == resolvedSourcePlayerId && ShockYourself)
                return true;

            var targetPosition = targetPlayerId == localPlayerId ? raceManager.CurrentRacePosition : raceManager.GetRacePosition(targetPlayerId);
            var sourcePosition = resolvedSourcePlayerId == localPlayerId ? raceManager.CurrentRacePosition : raceManager.GetRacePosition(resolvedSourcePlayerId);
            if (targetPosition <= 0 || sourcePosition <= 0)
                return false;

            return targetPosition < sourcePosition;
        }

        private void PlayHitParticles(DrivableCar car)
        {
            if (car == null || RevlineItemAssets.LightningStruckPrefab == null)
                return;

            HitParticleEffect effect = null;
            for (var i = 0; i < _hitParticleEffects.Count; i++)
            {
                if (_hitParticleEffects[i].Car == car)
                {
                    effect = _hitParticleEffects[i];
                    break;
                }
            }

            if (effect == null)
            {
                var effectObject = Instantiate(RevlineItemAssets.LightningStruckPrefab);
                effectObject.name = "Revline Lightning Struck Particles";
                effect = new HitParticleEffect
                {
                    Object = effectObject,
                    Particles = effectObject.GetComponentsInChildren<ParticleSystem>(true),
                    Car = car
                };
                _hitParticleEffects.Add(effect);
            }

            if (effect.Object == null || effect.Particles == null || effect.Particles.Length == 0)
                return;

            effect.Car = car;
            effect.Timer = LightningLoopDuration;
            var particleTransform = effect.Object.transform;
            particleTransform.SetParent(car.transform, false);
            particleTransform.localPosition = Vector3.zero;
            effect.Object.SetActive(true);

            for (var i = 0; i < effect.Particles.Length; i++)
            {
                var particle = effect.Particles[i];
                if (particle == null)
                    continue;
                particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                particle.Play(true);
            }
        }

        private void UpdateHitParticles()
        {
            if (_hitParticleEffects.Count == 0)
                return;

            for (var i = _hitParticleEffects.Count - 1; i >= 0; i--)
            {
                var effect = _hitParticleEffects[i];
                if (effect.Car == null || effect.Car.Respawning)
                {
                    StopHitParticles(effect);
                    _hitParticleEffects.RemoveAt(i);
                    continue;
                }

                effect.Timer = Mathf.Max(0f, effect.Timer - Time.deltaTime);
                if (effect.Timer > 0f)
                    continue;

                StopHitParticles(effect);
                _hitParticleEffects.RemoveAt(i);
            }
        }

        private void StopHitParticles(HitParticleEffect effect)
        {
            if (effect == null)
                return;
            if (effect.Particles != null)
            {
                for (var i = 0; i < effect.Particles.Length; i++)
                {
                    var particle = effect.Particles[i];
                    if (particle != null)
                        particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            if (effect.Object != null)
                Destroy(effect.Object);
            effect.Car = null;
            effect.Object = null;
            effect.Particles = null;
            effect.Timer = 0f;
        }

        private IEnumerator PrewarmAnimationFrames()
        {
            for (var i = 0; i < AnimationFrameCount; i++)
            {
                if (AnimationFrames[i] == null)
                    LoadAnimationFrame(i);
                yield return null;
            }

            _animationPrewarmRoutine = null;
        }

        private void PlayHitAnimation(DrivableCar car)
        {
            if (car == null)
                return;

            LoadAnimationFrames();
            if (AnimationFrames[0] == null)
                return;

            CreateAnimationRenderer();
            if (_animationRenderer == null)
                return;

            _animationCar = car;
            _animationTimer = 0f;
            _animationActive = true;
            _animationRenderer.enabled = true;
            SetAnimationFrame(0);
            UpdateAnimationTransform();
            StartScreenDarken();
        }

        private void UpdateHitAnimation()
        {
            if (!_animationActive)
                return;

            if (_animationCar == null)
            {
                StopHitAnimation();
                return;
            }

            _animationTimer += Time.deltaTime;
            var frameIndex = Mathf.FloorToInt(_animationTimer * AnimationFramesPerSecond);
            if (frameIndex >= AnimationFrameCount)
            {
                StopHitAnimation();
                return;
            }

            SetAnimationFrame(frameIndex);
            UpdateAnimationTransform();
        }

        private void StopHitAnimation()
        {
            _animationActive = false;
            _animationCar = null;
            if (_animationRenderer != null)
                _animationRenderer.enabled = false;
            BeginScreenDarkenFadeOut();
        }

        private void SetAnimationFrame(int frameIndex)
        {
            if (_animationRenderer == null || frameIndex < 0 || frameIndex >= AnimationFrames.Length)
                return;

            var sprite = AnimationFrames[frameIndex];
            if (sprite == null)
                return;

            if (_animationRenderer.sprite != sprite)
            {
                _animationRenderer.sprite = sprite;
                if (_animationOverlayMaterial != null)
                    _animationOverlayMaterial.mainTexture = sprite.texture;
            }
        }

        private void UpdateAnimationTransform()
        {
            if (_animationRenderer == null || _animationRenderer.sprite == null || _animationCar == null)
                return;

            var camera = GameplayCamera.instance != null ? GameplayCamera.instance.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                return;

            var carUp = _animationCar.transform.up.sqrMagnitude > 0.001f ? _animationCar.transform.up.normalized : Vector3.up;
            var anchor = _animationCar.transform.position + (carUp * AnimationAnchorHeight);
            var screenAnchor = camera.WorldToScreenPoint(anchor);
            if (screenAnchor.z <= 0.01f)
            {
                _animationRenderer.enabled = false;
                return;
            }

            _animationRenderer.enabled = true;
            _animationObject.transform.position = anchor;
            _animationObject.transform.rotation = camera.transform.rotation;

            var spriteHeight = _animationRenderer.sprite.bounds.size.y;
            if (spriteHeight <= 0.0001f)
                return;

            float desiredWorldHeight;
            if (camera.orthographic)
            {
                var worldHeight = camera.orthographicSize * 2f;
                var targetPixels = Mathf.Max(1f, (Screen.height * AnimationTopScreenFraction) - screenAnchor.y);
                desiredWorldHeight = worldHeight * (targetPixels / Mathf.Max(1f, Screen.height));
            }
            else
            {
                var depth = Vector3.Dot(anchor - camera.transform.position, camera.transform.forward);
                depth = Mathf.Max(0.01f, depth);
                var worldHeightAtDepth = 2f * depth * (1f / camera.projectionMatrix.m11);
                var targetPixels = Mathf.Max(1f, (Screen.height * AnimationTopScreenFraction) - screenAnchor.y);
                desiredWorldHeight = worldHeightAtDepth * (targetPixels / Mathf.Max(1f, Screen.height));
            }

            var scale = Mathf.Max(0.01f, desiredWorldHeight / spriteHeight);
            _animationObject.transform.localScale = new Vector3(scale, scale, scale);
        }


        private void StartScreenDarken()
        {
            AttachScreenDarkenRenderer();
            if (_screenDarkenRenderer == null)
                return;

            _screenDarkenTimer = 0f;
            _screenDarkenFadeStartAlpha = _screenDarkenRenderer.color.a;
            _screenDarkenActive = true;
            _screenDarkenFadingOut = false;
            _screenDarkenAutoFadeTimer = -1f;
            _screenDarkenRenderer.enabled = true;
            UpdateScreenDarkenTransform();
        }

        private void PlayScreenDarkenFeedback()
        {
            StartScreenDarken();
            if (_screenDarkenActive)
                _screenDarkenAutoFadeTimer = AnimationFrameCount / AnimationFramesPerSecond;
        }

        private void BeginScreenDarkenFadeOut()
        {
            if (!_screenDarkenActive || _screenDarkenRenderer == null)
                return;

            _screenDarkenTimer = 0f;
            _screenDarkenFadeStartAlpha = _screenDarkenRenderer.color.a;
            _screenDarkenFadingOut = true;
        }

        private void UpdateScreenDarken()
        {
            if (!_screenDarkenActive || _screenDarkenRenderer == null)
                return;

            UpdateScreenDarkenTransform();
            _screenDarkenTimer += Time.deltaTime;
            if (!_screenDarkenFadingOut && _screenDarkenAutoFadeTimer >= 0f)
            {
                _screenDarkenAutoFadeTimer -= Time.deltaTime;
                if (_screenDarkenAutoFadeTimer <= 0f)
                {
                    _screenDarkenAutoFadeTimer = -1f;
                    BeginScreenDarkenFadeOut();
                }
            }

            float alpha;
            if (_screenDarkenFadingOut)
            {
                var progress = Mathf.Clamp01(_screenDarkenTimer / ScreenDarkenFadeOutDuration);
                alpha = Mathf.Lerp(_screenDarkenFadeStartAlpha, 0f, Mathf.SmoothStep(0f, 1f, progress));
                if (progress >= 1f)
                {
                    _screenDarkenActive = false;
                    _screenDarkenFadingOut = false;
                    _screenDarkenRenderer.enabled = false;
                    alpha = 0f;
                }
            }
            else
            {
                var progress = Mathf.Clamp01(_screenDarkenTimer / ScreenDarkenFadeInDuration);
                alpha = Mathf.Lerp(_screenDarkenFadeStartAlpha, ScreenDarkenAlpha, Mathf.SmoothStep(0f, 1f, progress));
            }

            _screenDarkenRenderer.color = new Color(0f, 0f, 0f, alpha);
        }

        private void AttachScreenDarkenRenderer()
        {
            ResolveScreenDarkenMaterial();
            if (_screenDarkenMaterial == null || _screenDarkenSprite == null)
                return;

            var camera = GameplayCamera.instance != null ? GameplayCamera.instance.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                return;

            if (_screenDarkenObject == null)
            {
                _screenDarkenObject = new GameObject("Revline Lightning Screen Darken");
                _screenDarkenRenderer = _screenDarkenObject.AddComponent<SpriteRenderer>();
                _screenDarkenRenderer.sprite = _screenDarkenSprite;
                _screenDarkenRenderer.sharedMaterial = _screenDarkenMaterial;
                _screenDarkenRenderer.sortingOrder = 5000;
                _screenDarkenRenderer.color = new Color(0f, 0f, 0f, 0f);
                _screenDarkenRenderer.enabled = false;
            }

            if (_screenDarkenCamera != camera || _screenDarkenObject.transform.parent != camera.transform)
            {
                _screenDarkenCamera = camera;
                _screenDarkenObject.transform.SetParent(camera.transform, false);
            }
        }

        private void UpdateScreenDarkenTransform()
        {
            AttachScreenDarkenRenderer();
            if (_screenDarkenRenderer == null || _screenDarkenCamera == null)
                return;

            var camera = _screenDarkenCamera;
            var depth = Mathf.Max(camera.nearClipPlane + 0.05f, 0.1f);
            float worldHeight;
            if (camera.orthographic)
                worldHeight = camera.orthographicSize * 2f;
            else
                worldHeight = 2f * depth * (1f / camera.projectionMatrix.m11);

            var worldWidth = worldHeight * camera.aspect;
            var spriteSize = _screenDarkenSprite.bounds.size;
            _screenDarkenObject.transform.localPosition = new Vector3(0f, 0f, depth);
            _screenDarkenObject.transform.localRotation = Quaternion.identity;
            _screenDarkenObject.transform.localScale = new Vector3(
                spriteSize.x > 0.0001f ? worldWidth / spriteSize.x : 1f,
                spriteSize.y > 0.0001f ? worldHeight / spriteSize.y : 1f,
                1f);
        }

        private static void ResolveScreenDarkenMaterial()
        {
            if (_screenDarkenMaterial != null && _screenDarkenSprite != null)
                return;

            var overlayShader = Shader.Find("UI/Default");
            if (overlayShader == null)
                return;

            if (_screenDarkenMaterial == null)
            {
                _screenDarkenMaterial = new Material(overlayShader);
                _screenDarkenMaterial.name = "Revline Lightning Screen Darken";
                _screenDarkenMaterial.hideFlags = HideFlags.HideAndDontSave;
                _screenDarkenMaterial.renderQueue = 3990;
                _screenDarkenMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            }

            if (_screenDarkenSprite == null)
                _screenDarkenSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f), 1f);
        }

        private void CreateAnimationRenderer()
        {
            if (_animationObject != null && _animationRenderer != null)
                return;

            ResolveAnimationOverlayMaterial();
            _animationObject = new GameObject("Revline Lightning Hit Animation");
            _animationObject.transform.SetParent(transform, false);
            _animationRenderer = _animationObject.AddComponent<SpriteRenderer>();
            _animationRenderer.sortingOrder = 5001;
            _animationRenderer.flipY = true;
            _animationRenderer.enabled = false;
            if (_animationOverlayMaterial != null)
                _animationRenderer.sharedMaterial = _animationOverlayMaterial;
        }

        private static void ResolveAnimationOverlayMaterial()
        {
            if (_animationOverlayMaterial != null)
                return;

            var overlayShader = Shader.Find("UI/Default");
            if (overlayShader == null)
                return;

            _animationOverlayMaterial = new Material(overlayShader);
            _animationOverlayMaterial.name = "Revline Lightning Animation Overlay";
            _animationOverlayMaterial.hideFlags = HideFlags.HideAndDontSave;
            _animationOverlayMaterial.renderQueue = 4000;
            _animationOverlayMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        }

        private void LoadAnimationFrames()
        {
            for (var i = 0; i < AnimationFrameCount; i++)
            {
                if (AnimationFrames[i] == null)
                    LoadAnimationFrame(i);
            }
        }

        private void LoadAnimationFrame(int frameIndex)
        {
            if (frameIndex < 0 || frameIndex >= AnimationFrameCount || AnimationFrames[frameIndex] != null || string.IsNullOrEmpty(_assetDirectory))
                return;

            var texture = RevlineItemAssets.GetHudTexture("lightning_animation/Lightening_" + (frameIndex + 1).ToString("00") + ".png");
            if (texture == null)
                return;

            AnimationFrames[frameIndex] = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 1f), 100f);
        }

        private void PlayUseSound()
        {
            var clip = RevlineSfx.Get("lightninguse");
            if (clip == null)
                return;

            CreateAudioSources();
            _useSource.PlayOneShot(clip);
        }

        private void StopHitLoop()
        {
            _hitLoopTimer = 0f;
            if (_hitLoopSource == null)
                return;

            _hitLoopSource.Stop();
            _hitLoopSource.clip = null;
        }

        private void PlayHitLoop()
        {
            var clip = RevlineSfx.Get("lightningloop");
            if (clip == null)
                return;

            CreateAudioSources();
            _hitLoopSource.Stop();
            _hitLoopSource.clip = clip;
            _hitLoopSource.loop = true;
            _hitLoopSource.Play();
            _hitLoopTimer = LightningLoopDuration;
        }

        private void CreateAudioSources()
        {
            if (_useSource == null)
                _useSource = CreateAudioSource("Revline Lightning Use", false);
            if (_hitLoopSource == null)
                _hitLoopSource = CreateAudioSource("Revline Lightning Hit Loop", true);
        }

        private AudioSource CreateAudioSource(string name, bool loop)
        {
            var sourceObject = new GameObject(name);
            sourceObject.transform.SetParent(transform, false);
            var source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 1f;
            if (Core.Instance != null && Core.Instance.AudioManager != null)
                source.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            return source;
        }

    }
}
