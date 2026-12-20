using Reptile;
using Revline.AllCityNetwork;
using Revline.Common;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    internal sealed class ItemSprayPaint : MonoBehaviour
    {
        internal static bool SprayYourself = false;

        private const float FadeDuration = 0.5f;
        private const float AutoFadeDelay = 7f;
        private const float SplatDuration = 0.28f;
        private const int BlobCount = 3;
        private const int MaximumSprayTextureIndex = 32;
        private const byte NetworkItemType = 8;
        private const float BaseBlobSize = 640f;
        internal const float MaxVerticalStretch = 1.35f;
        private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
        private static ItemSprayPaint _instance;
        private static AudioClip _useClip;
        private static readonly AudioClip[] HitClips = new AudioClip[3];
        private static bool _audioResolved;
        private static readonly List<ushort> HostTargets = new List<ushort>();

        private sealed class CoatedRenderer
        {
            public Renderer Renderer;
            public Material[] OriginalMaterials;
        }

        private sealed class RemoteCoating
        {
            public DrivableCar Car;
            public Material Material;
            public readonly List<CoatedRenderer> Renderers = new List<CoatedRenderer>();
            public float ActiveTimer;
            public float FadeTimer;
            public bool Fading;
        }

        private Canvas _canvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _sprayRoot;
        private RawImage _combinedImage;
        private Material _combinedMaterial;
        private readonly Texture2D[] _sprayTextures = new Texture2D[MaximumSprayTextureIndex];
        private readonly int[] _selectedTextures = new int[BlobCount];
        private readonly Vector2[] _blobCenters = new Vector2[BlobCount];
        private string _assetDirectory;
        private Coroutine _prewarmRoutine;
        private readonly List<CoatedRenderer> _coatedRenderers = new List<CoatedRenderer>();
        private readonly List<RemoteCoating> _remoteCoatings = new List<RemoteCoating>();
        private Material _coatingMaterial;
        private DrivableCar _coatedCar;
        private bool _active;
        private bool _fading;
        private float _fadeTimer;
        private float _activeTimer;
        private float _splatTimer;

        internal static void Prewarm(string assetDirectory)
        {
            var instance = GetOrCreateInstance();
            if (instance == null)
                return;
            instance._assetDirectory = assetDirectory;
            ResolveAudio();
            instance.CreateUi();
            instance.StartTexturePrewarm();
        }

        internal static void Activate(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var instance = GetOrCreateInstance();
            if (instance == null)
                return;
            instance.PlayUseSound(sourceCar);
            var raceManager = OnlineRaceManager.Instance;
            if (raceManager != null && raceManager.InLobby && raceManager.RaceActive)
            {
                if (raceManager.IsHost)
                    ResolveHostTargets(raceManager, sourceCar, sourcePlayerId);
                return;
            }
            if (ShouldHitLocalPlayer(sourceCar, sourcePlayerId) && instance.Apply())
            {
                var controller = CarController.Instance;
                var localCar = controller != null ? controller.CurrentCar : null;
                if (localCar != null)
                    NetworkController.Instance?.ReportLocalItemHit(sourceCar, localCar, false);
            }
            instance.ApplyRemoteCoatings(sourceCar, sourcePlayerId);
            NotifyLocalSourceHits(sourceCar, sourcePlayerId);
        }

        private static void ResolveHostTargets(OnlineRaceManager raceManager, DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            var localPlayerId = network != null ? network.LocalPlayerId : (ushort)0;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var resolvedSourcePlayerId = sourceCar == localCar || (sourcePlayerId != 0 && sourcePlayerId == localPlayerId) ? localPlayerId : sourcePlayerId;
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

        private void OnItemTargetsResolved(ushort sourcePlayerId, byte itemType, List<ushort> targets)
        {
            if (itemType != NetworkItemType)
                return;
            var network = NetworkController.Instance;
            var raceManager = OnlineRaceManager.Instance;
            if (network == null || raceManager == null || !raceManager.RaceActive)
                return;
            var localPlayerId = network.LocalPlayerId;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var sourceIsLocal = sourcePlayerId == localPlayerId;
            var sourceCar = sourceIsLocal ? localCar : network.GetPlayersCar(sourcePlayerId);
            var sourcePosition = sourceIsLocal ? raceManager.CurrentRacePosition : raceManager.GetRacePosition(sourcePlayerId);
            ushort aheadPlayerId = 0;
            ushort behindPlayerId = 0;
            for (var i = 0; i < targets.Count; i++)
            {
                var targetPlayerId = targets[i];
                if (targetPlayerId == localPlayerId)
                {
                    if (localCar != null && Apply() && sourceCar != null)
                        network.ReportLocalItemHit(sourceCar, localCar, false);
                    continue;
                }
                var car = network.GetPlayersCar(targetPlayerId);
                if (car == null || car.DJMaskInvincibilityActive || car.ShieldActive)
                    continue;
                ApplyRemoteCoating(car);
                if (!sourceIsLocal)
                    continue;
                if (raceManager.GetRacePosition(targetPlayerId) < sourcePosition)
                    aheadPlayerId = targetPlayerId;
                else
                    behindPlayerId = targetPlayerId;
            }
            if (aheadPlayerId != 0 || behindPlayerId != 0)
                TimeTrialManager.NotifyLocalSprayPaintHits(aheadPlayerId, behindPlayerId);
        }

        internal static void CleanseLocal()
        {
            if (_instance != null)
                _instance.BeginFade();
        }

        internal static void Cleanse(DrivableCar car)
        {
            if (_instance == null || car == null)
                return;
            if (IsLocalCar(car))
                _instance.BeginFade();
            else
                _instance.BeginRemoteFade(car);
        }


        private static void ResolveAudio()
        {
            if (_audioResolved)
                return;

            _audioResolved = true;
            _useClip = RevlineSfx.Get("spraypaintuse");
            HitClips[0] = RevlineSfx.Get("spraypainthit1");
            HitClips[1] = RevlineSfx.Get("spraypainthit2");
            HitClips[2] = RevlineSfx.Get("spraypainthit3");
        }

        private void PlayUseSound(DrivableCar car)
        {
            ResolveAudio();
            PlayWorldOneShot(car, _useClip);
        }

        private void PlayHitSound(DrivableCar car)
        {
            ResolveAudio();
            var clip = HitClips[UnityEngine.Random.Range(0, HitClips.Length)];
            PlayWorldOneShot(car, clip);
        }

        private static void PlayWorldOneShot(DrivableCar car, AudioClip clip)
        {
            if (car == null || clip == null)
                return;

            var parent = car.Chassis != null ? car.Chassis.transform : car.transform;
            var sourceTransform = parent.Find("Revline Spray Paint Audio");
            if (sourceTransform == null)
            {
                var sourceObject = new GameObject("Revline Spray Paint Audio");
                sourceTransform = sourceObject.transform;
                sourceTransform.SetParent(parent, false);
            }

            var source = sourceTransform.GetComponent<AudioSource>();
            if (source == null)
            {
                source = sourceTransform.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                ItemMissile.ConfigureWorldAudioSource(source);
            }

            source.PlayOneShot(clip, 1f);
        }

        private static ItemSprayPaint GetOrCreateInstance()
        {
            if (_instance != null)
                return _instance;

            var gameObject = new GameObject("Revline Spray Paint Effect");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<ItemSprayPaint>();
            return _instance;
        }

        private static bool ShouldHitLocalPlayer(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var controller = CarController.Instance;
            var localCar = controller != null ? controller.CurrentCar : null;
            if (localCar == null || localCar.DJMaskInvincibilityActive)
                return false;

            var network = NetworkController.Instance;
            var localPlayerId = network != null ? network.LocalPlayerId : (ushort)0;
            var sourceIsLocal = sourceCar == localCar || (sourcePlayerId != 0 && sourcePlayerId == localPlayerId);
            if (sourceIsLocal && SprayYourself)
                return true;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive)
                return false;

            var localPosition = raceManager.CurrentRacePosition;
            var sourcePosition = sourceIsLocal ? localPosition : raceManager.GetRacePosition(sourcePlayerId);
            if (localPosition <= 0 || sourcePosition <= 0)
                return false;

            return localPosition == sourcePosition - 1 || localPosition == sourcePosition + 1;
        }

        private void Awake()
        {
            DrivableCar.OnPerfectPowerSlideBoost += OnPerfectPowerSlideBoost;
            DrivableCar.OnBoostPadTriggered += OnBoostPadTriggered;
            OnlineRaceManager.LocalRaceEnded += OnRaceEnded;
            OnlineRaceManager.LocalRaceGridWaiting += OnRaceGridWaiting;
            OnlineRaceManager.ItemTargetsResolved += OnItemTargetsResolved;
        }

        private void OnDestroy()
        {
            DrivableCar.OnPerfectPowerSlideBoost -= OnPerfectPowerSlideBoost;
            DrivableCar.OnBoostPadTriggered -= OnBoostPadTriggered;
            OnlineRaceManager.LocalRaceEnded -= OnRaceEnded;
            OnlineRaceManager.LocalRaceGridWaiting -= OnRaceGridWaiting;
            OnlineRaceManager.ItemTargetsResolved -= OnItemTargetsResolved;
            RemoveCoating();
            ClearRemoteCoatings();
            if (_coatingMaterial != null)
                Destroy(_coatingMaterial);
            if (_combinedMaterial != null)
                Destroy(_combinedMaterial);
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            UpdateRemoteCoatings();
            if (_active)
            {
                var controller = CarController.Instance;
                var localCar = controller != null ? controller.CurrentCar : null;
                if (localCar == null || !localCar.Driving || localCar.Respawning)
                {
                    ClearImmediate();
                    return;
                }
            }

            var paused = IsPaused();
            if (_canvas != null)
                _canvas.gameObject.SetActive(_active && !paused);

            if (paused || !_active || _canvasGroup == null)
                return;

            if (!_fading)
            {
                _activeTimer += Time.unscaledDeltaTime;
                _splatTimer += Time.unscaledDeltaTime;
                UpdateSplatAnimation();
                UpdateBlobStretch();
                if (_activeTimer >= AutoFadeDelay)
                    BeginFade();
            }

            if (!_fading)
                return;

            _fadeTimer += Time.unscaledDeltaTime;
            var progress = Mathf.Clamp01(_fadeTimer / FadeDuration);
            _canvasGroup.alpha = 1f - progress;
            SetInkOpacity(1f - progress);
            SetCoatingOpacity(1f - progress);
            if (progress < 1f)
                return;

            _fading = false;
            _active = false;
            RemoveCoating();
            if (_sprayRoot != null)
                _sprayRoot.localScale = Vector3.one;
            _canvas.gameObject.SetActive(false);
        }

        private bool Apply()
        {
            CreateUi();
            if (_canvas == null || _canvasGroup == null || _combinedImage == null)
                return false;

            var controller = CarController.Instance;
            var localCar = controller != null ? controller.CurrentCar : null;
            var hitApplied = false;
            if (localCar != null)
            {
                if (localCar.DJMaskInvincibilityActive)
                    return false;
                if (localCar.ShieldActive)
                {
                    hitApplied = localCar.TryApplySpinoutHit();
                    PlayHitSound(localCar);
                    return hitApplied;
                }
                hitApplied = localCar.TryApplySpinoutHit();
                PlayHitSound(localCar);
            }

            if (!ApplyCombinedMaterial())
                return hitApplied;

            RandomizeBlobs();
            _active = true;
            _fading = false;
            _fadeTimer = 0f;
            _activeTimer = 0f;
            _splatTimer = 0f;
            _canvasGroup.alpha = 1f;
            SetInkOpacity(1f);
            ApplyCoating(localCar);
            SetCoatingOpacity(1f);
            if (_sprayRoot != null)
                _sprayRoot.localScale = new Vector3(0.35f, 0.35f, 1f);
            _canvas.gameObject.SetActive(true);
            return hitApplied;
        }

        private void BeginFade()
        {
            if (!_active || _fading)
                return;

            if (_activeTimer < AutoFadeDelay)
                RevlineChallenges.Complete(RevlineChallenges.PaintThinner);
            _fading = true;
            _fadeTimer = 0f;
        }

        private void ClearImmediate()
        {
            _active = false;
            _fading = false;
            _fadeTimer = 0f;
            _activeTimer = 0f;
            _splatTimer = 0f;
            SetInkOpacity(0f);
            RemoveCoating();
            if (_sprayRoot != null)
                _sprayRoot.localScale = Vector3.one;
            if (_canvasGroup != null)
                _canvasGroup.alpha = 0f;
            if (_canvas != null)
                _canvas.gameObject.SetActive(false);
        }

        private void OnPerfectPowerSlideBoost(DrivableCar car)
        {
            if (IsLocalCar(car))
                BeginFade();
            else
                BeginRemoteFade(car);
        }

        private void OnBoostPadTriggered(DrivableCar car)
        {
            if (IsLocalCar(car))
                BeginFade();
            else
                BeginRemoteFade(car);
        }

        private static bool IsLocalCar(DrivableCar car)
        {
            var controller = CarController.Instance;
            return controller != null && car != null && car == controller.CurrentCar;
        }

        private void OnRaceEnded()
        {
            ClearImmediate();
            ClearRemoteCoatings();
        }

        private void OnRaceGridWaiting(DrivableCar car, double countdownStartMonotonic)
        {
            ClearImmediate();
            ClearRemoteCoatings();
        }

        private void CreateUi()
        {
            if (_canvas != null)
                return;

            var canvasObject = new GameObject("Revline Spray Paint Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 470;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            _canvasGroup = canvasObject.GetComponent<CanvasGroup>();
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.alpha = 0f;

            var sprayObject = new GameObject("Spray Composite", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            sprayObject.transform.SetParent(_canvas.transform, false);
            _combinedImage = sprayObject.GetComponent<RawImage>();
            _combinedImage.raycastTarget = false;
            _combinedImage.color = Color.white;
            _combinedImage.texture = Texture2D.whiteTexture;
            _sprayRoot = _combinedImage.rectTransform;
            _sprayRoot.anchorMin = Vector2.zero;
            _sprayRoot.anchorMax = Vector2.one;
            _sprayRoot.offsetMin = Vector2.zero;
            _sprayRoot.offsetMax = Vector2.zero;
            _sprayRoot.pivot = new Vector2(0.5f, 0.5f);
            _sprayRoot.localRotation = Quaternion.identity;
            _sprayRoot.localScale = Vector3.one;

            ApplyCombinedMaterial();

            _canvas.gameObject.SetActive(false);
        }

        private void StartTexturePrewarm()
        {
            if (_prewarmRoutine != null)
                return;
            _prewarmRoutine = StartCoroutine(PrewarmTextures());
        }

        private IEnumerator PrewarmTextures()
        {
            var assetDirectory = ResolveAssetDirectory();
            if (string.IsNullOrEmpty(assetDirectory))
            {
                _prewarmRoutine = null;
                yield break;
            }

            for (var i = 0; i < MaximumSprayTextureIndex; i++)
            {
                if (_sprayTextures[i] == null)
                    LoadSprayTexture(assetDirectory, i);
                yield return null;
            }

            _prewarmRoutine = null;
        }

        private string ResolveAssetDirectory()
        {
            if (!string.IsNullOrEmpty(_assetDirectory))
                return _assetDirectory;

            var assemblyPath = Assembly.GetExecutingAssembly().Location;
            var pluginDirectory = Path.GetDirectoryName(assemblyPath);
            return string.IsNullOrEmpty(pluginDirectory) ? null : Path.Combine(pluginDirectory, "assets", "items");
        }

        private void LoadSprayTexture(string assetDirectory, int index)
        {
            _sprayTextures[index] = RevlineItemAssets.GetHudTexture("sprays/spray" + (index + 1) + ".png");
        }

        private void RandomizeBlobs()
        {
            var available = 0;
            for (var i = 0; i < _sprayTextures.Length; i++)
            {
                if (_sprayTextures[i] != null)
                    available++;
            }

            if (available < BlobCount || _combinedMaterial == null)
            {
                if (_combinedImage != null)
                    _combinedImage.enabled = false;
                return;
            }

            for (var slot = 0; slot < BlobCount; slot++)
            {
                var remaining = UnityEngine.Random.Range(0, available - slot);
                var candidate = -1;
                for (var textureIndex = 0; textureIndex < _sprayTextures.Length; textureIndex++)
                {
                    if (_sprayTextures[textureIndex] == null || IsSelected(_selectedTextures, slot, textureIndex))
                        continue;
                    if (remaining == 0)
                    {
                        candidate = textureIndex;
                        break;
                    }
                    remaining--;
                }
                _selectedTextures[slot] = candidate;
            }

            _blobCenters[0] = new Vector2(0f, 80f) + new Vector2(UnityEngine.Random.Range(-90f, 90f), UnityEngine.Random.Range(-60f, 60f));
            _blobCenters[1] = new Vector2(-160f, -60f) + new Vector2(UnityEngine.Random.Range(-110f, 110f), UnityEngine.Random.Range(-70f, 70f));
            _blobCenters[2] = new Vector2(160f, -60f) + new Vector2(UnityEngine.Random.Range(-110f, 110f), UnityEngine.Random.Range(-70f, 70f));

            // RevlineBoostPadShader ignores mask and alpha
            _combinedMaterial.SetTexture("_MaskTex0", _sprayTextures[_selectedTextures[0]]);
            _combinedMaterial.SetTexture("_MaskTex1", _sprayTextures[_selectedTextures[1]]);
            _combinedMaterial.SetTexture("_MaskTex2", _sprayTextures[_selectedTextures[2]]);
            UpdateMaskLayout(BaseBlobSize);
            _combinedImage.enabled = true;
        }

        private static bool IsSelected(int[] selected, int count, int value)
        {
            for (var i = 0; i < count; i++)
            {
                if (selected[i] == value)
                    return true;
            }
            return false;
        }



        private void ApplyRemoteCoatings(DrivableCar sourceCar, ushort sourcePlayerId)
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
                if (!ShouldHitPlayer(playerCar.PlayerID, sourceCar, sourcePlayerId) || playerCar.Car.DJMaskInvincibilityActive || playerCar.Car.ShieldActive)
                    continue;
                ApplyRemoteCoating(playerCar.Car);
            }
        }


        private static void NotifyLocalSourceHits(DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            var raceManager = OnlineRaceManager.Instance;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (network == null || raceManager == null || !raceManager.RaceActive || network.PlayerCars == null || localCar == null)
                return;

            var localPlayerId = network.LocalPlayerId;
            if (localPlayerId == 0 || (sourceCar != localCar && sourcePlayerId != localPlayerId))
                return;

            var sourcePosition = raceManager.CurrentRacePosition;
            if (sourcePosition <= 0)
                return;

            ushort aheadPlayerId = 0;
            ushort behindPlayerId = 0;
            for (var i = 0; i < network.PlayerCars.Count; i++)
            {
                var playerCar = network.PlayerCars[i];
                if (playerCar == null || playerCar.PlayerID == 0 || playerCar.PlayerID == localPlayerId || playerCar.Car == null || playerCar.Car.DJMaskInvincibilityActive || playerCar.Car.ShieldActive || !raceManager.IsMember(playerCar.PlayerID))
                    continue;

                var targetPosition = raceManager.GetRacePosition(playerCar.PlayerID);
                if (targetPosition == sourcePosition - 1)
                    aheadPlayerId = playerCar.PlayerID;
                else if (targetPosition == sourcePosition + 1)
                    behindPlayerId = playerCar.PlayerID;
            }

            if (aheadPlayerId != 0 || behindPlayerId != 0)
                TimeTrialManager.NotifyLocalSprayPaintHits(aheadPlayerId, behindPlayerId);
        }

        private static bool ShouldHitPlayer(ushort targetPlayerId, DrivableCar sourceCar, ushort sourcePlayerId)
        {
            var network = NetworkController.Instance;
            var raceManager = OnlineRaceManager.Instance;
            if (network == null || raceManager == null || !raceManager.RaceActive || targetPlayerId == 0 || (raceManager.InLobby && !raceManager.IsMember(targetPlayerId)))
                return false;

            var localPlayerId = network.LocalPlayerId;
            var sourceIsLocal = sourceCar == (CarController.Instance != null ? CarController.Instance.CurrentCar : null) || (sourcePlayerId != 0 && sourcePlayerId == localPlayerId);
            var resolvedSourcePlayerId = sourceIsLocal ? localPlayerId : sourcePlayerId;
            if (resolvedSourcePlayerId == 0)
                return false;
            if (targetPlayerId == resolvedSourcePlayerId && SprayYourself)
                return true;

            var targetPosition = targetPlayerId == localPlayerId ? raceManager.CurrentRacePosition : raceManager.GetRacePosition(targetPlayerId);
            var sourcePosition = resolvedSourcePlayerId == localPlayerId ? raceManager.CurrentRacePosition : raceManager.GetRacePosition(resolvedSourcePlayerId);
            if (targetPosition <= 0 || sourcePosition <= 0)
                return false;

            return targetPosition == sourcePosition - 1 || targetPosition == sourcePosition + 1;
        }

        private void ApplyRemoteCoating(DrivableCar car)
        {
            if (car == null || RevlineItemAssets.InkMaterial == null)
                return;

            for (var i = 0; i < _remoteCoatings.Count; i++)
            {
                var existing = _remoteCoatings[i];
                if (existing.Car != car)
                    continue;
                existing.ActiveTimer = 0f;
                existing.FadeTimer = 0f;
                existing.Fading = false;
                SetRemoteCoatingOpacity(existing, 1f);
                return;
            }

            var coating = new RemoteCoating
            {
                Car = car,
                Material = new Material(RevlineItemAssets.InkMaterial)
            };
            coating.Material.name = "Revline Icky Spraypaint";
            coating.Material.hideFlags = HideFlags.HideAndDontSave;
            if (coating.Material.renderQueue < 3000)
                coating.Material.renderQueue = 3000;
            if (coating.Material.HasProperty("_Opacity"))
                coating.Material.SetFloat("_Opacity", 1f);

            var renderers = car.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null || !renderer.enabled || (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)))
                    continue;

                var originalMaterials = renderer.sharedMaterials;
                if (originalMaterials == null || originalMaterials.Length == 0)
                    continue;

                var materials = new Material[originalMaterials.Length + 1];
                for (var materialIndex = 0; materialIndex < originalMaterials.Length; materialIndex++)
                    materials[materialIndex] = originalMaterials[materialIndex];
                materials[materials.Length - 1] = coating.Material;
                coating.Renderers.Add(new CoatedRenderer
                {
                    Renderer = renderer,
                    OriginalMaterials = originalMaterials
                });
                renderer.sharedMaterials = materials;
            }

            if (coating.Renderers.Count == 0)
            {
                Destroy(coating.Material);
                return;
            }
            _remoteCoatings.Add(coating);
        }

        private void UpdateRemoteCoatings()
        {
            if (_remoteCoatings.Count == 0)
                return;

            var delta = Time.unscaledDeltaTime;
            for (var i = _remoteCoatings.Count - 1; i >= 0; i--)
            {
                var coating = _remoteCoatings[i];
                if (coating.Car == null || coating.Car.Respawning)
                {
                    RemoveRemoteCoatingAt(i);
                    continue;
                }

                if (!coating.Fading)
                {
                    coating.ActiveTimer += delta;
                    if (coating.ActiveTimer >= AutoFadeDelay)
                    {
                        coating.Fading = true;
                        coating.FadeTimer = 0f;
                    }
                }

                if (!coating.Fading)
                    continue;

                coating.FadeTimer += delta;
                var progress = Mathf.Clamp01(coating.FadeTimer / FadeDuration);
                SetRemoteCoatingOpacity(coating, 1f - progress);
                if (progress >= 1f)
                    RemoveRemoteCoatingAt(i);
            }
        }

        private void BeginRemoteFade(DrivableCar car)
        {
            if (car == null)
                return;
            for (var i = 0; i < _remoteCoatings.Count; i++)
            {
                var coating = _remoteCoatings[i];
                if (coating.Car != car || coating.Fading)
                    continue;
                coating.Fading = true;
                coating.FadeTimer = 0f;
                return;
            }
        }

        private static void SetRemoteCoatingOpacity(RemoteCoating coating, float opacity)
        {
            if (coating != null && coating.Material != null && coating.Material.HasProperty("_Opacity"))
                coating.Material.SetFloat("_Opacity", opacity);
        }

        private void RemoveRemoteCoatingAt(int index)
        {
            var coating = _remoteCoatings[index];
            for (var i = 0; i < coating.Renderers.Count; i++)
            {
                var coated = coating.Renderers[i];
                if (coated.Renderer != null && coated.OriginalMaterials != null)
                    coated.Renderer.sharedMaterials = coated.OriginalMaterials;
            }
            if (coating.Material != null)
                Destroy(coating.Material);
            _remoteCoatings.RemoveAt(index);
        }

        private void ClearRemoteCoatings()
        {
            for (var i = _remoteCoatings.Count - 1; i >= 0; i--)
                RemoveRemoteCoatingAt(i);
        }

        private void ApplyCoating(DrivableCar car)
        {
            if (car == null || !CreateCoatingMaterial())
                return;

            if (_coatedCar != car)
                RemoveCoating();
            else if (_coatedRenderers.Count > 0)
                return;

            _coatedCar = car;
            var renderers = car.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null || !renderer.enabled || (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)))
                    continue;

                var originalMaterials = renderer.sharedMaterials;
                if (originalMaterials == null || originalMaterials.Length == 0)
                    continue;

                var materials = new Material[originalMaterials.Length + 1];
                for (var materialIndex = 0; materialIndex < originalMaterials.Length; materialIndex++)
                    materials[materialIndex] = originalMaterials[materialIndex];
                materials[materials.Length - 1] = _coatingMaterial;

                _coatedRenderers.Add(new CoatedRenderer
                {
                    Renderer = renderer,
                    OriginalMaterials = originalMaterials
                });
                renderer.sharedMaterials = materials;
            }
        }

        private bool CreateCoatingMaterial()
        {
            if (_coatingMaterial != null)
                return true;

            var source = RevlineItemAssets.InkMaterial;
            if (source == null)
                return false;

            _coatingMaterial = new Material(source);
            _coatingMaterial.name = "Revline Icky Spray Paint for Kart";
            _coatingMaterial.hideFlags = HideFlags.HideAndDontSave;
            if (_coatingMaterial.renderQueue < 3000)
                _coatingMaterial.renderQueue = 3000;
            if (_coatingMaterial.HasProperty("_Opacity"))
                _coatingMaterial.SetFloat("_Opacity", 1f);
            return true;
        }

        private void SetCoatingOpacity(float opacity)
        {
            if (_coatingMaterial != null && _coatingMaterial.HasProperty("_Opacity"))
                _coatingMaterial.SetFloat("_Opacity", opacity);
        }

        private void RemoveCoating()
        {
            for (var i = 0; i < _coatedRenderers.Count; i++)
            {
                var coated = _coatedRenderers[i];
                if (coated.Renderer != null && coated.OriginalMaterials != null)
                    coated.Renderer.sharedMaterials = coated.OriginalMaterials;
            }
            _coatedRenderers.Clear();
            _coatedCar = null;
        }

        private void SetInkOpacity(float opacity)
        {
            if (_combinedMaterial != null && _combinedMaterial.HasProperty("_Opacity"))
                _combinedMaterial.SetFloat("_Opacity", opacity);
        }

        private bool ApplyCombinedMaterial()
        {
            if (_combinedMaterial != null)
                return true;

            _combinedMaterial = CreateCombinedMaterial();
            if (_combinedMaterial == null)
                return false;

            if (_combinedImage != null)
                _combinedImage.material = _combinedMaterial;
            return true;
        }

        private Material CreateCombinedMaterial()
        {
            var source = RevlineItemAssets.InkMaterial;
            var shader = RevlineItemAssets.InkUiShader;
            if (source == null || shader == null)
                return null;

            var material = new Material(shader);
            material.name = "Revline Icky Spray Paint Ink Composite";
            material.hideFlags = HideFlags.HideAndDontSave;

            if (source.HasProperty("_SwirlPalette") && material.HasProperty("_SwirlPalette"))
                material.SetTexture("_SwirlPalette", source.GetTexture("_SwirlPalette"));
            if (source.HasProperty("_InkAtlas") && material.HasProperty("_InkAtlas"))
                material.SetTexture("_InkAtlas", source.GetTexture("_InkAtlas"));
            if (source.HasProperty("_SwirlStrength") && material.HasProperty("_SwirlStrength"))
                material.SetFloat("_SwirlStrength", source.GetFloat("_SwirlStrength"));
            if (source.HasProperty("_SwirlTiling") && material.HasProperty("_SwirlTiling"))
                material.SetVector("_SwirlTiling", source.GetVector("_SwirlTiling"));
            if (source.HasProperty("_SwirlSpeed") && material.HasProperty("_SwirlSpeed"))
                material.SetFloat("_SwirlSpeed", source.GetFloat("_SwirlSpeed"));
            if (source.HasProperty("_SwirlEmit") && material.HasProperty("_SwirlEmit"))
                material.SetFloat("_SwirlEmit", source.GetFloat("_SwirlEmit"));
            if (material.HasProperty("_ReferenceResolution"))
                material.SetVector("_ReferenceResolution", new Vector4(ReferenceResolution.x, ReferenceResolution.y, 0f, 0f));
            if (material.HasProperty("_Opacity"))
                material.SetFloat("_Opacity", 1f);

            return material;
        }

        private void UpdateMaskLayout(float height)
        {
            if (_combinedMaterial == null)
                return;

            var downwardOffset = (height - BaseBlobSize) * 0.5f;
            _combinedMaterial.SetVector("_MaskCenterSize0", new Vector4(_blobCenters[0].x, _blobCenters[0].y - downwardOffset, BaseBlobSize, height));
            _combinedMaterial.SetVector("_MaskCenterSize1", new Vector4(_blobCenters[1].x, _blobCenters[1].y - downwardOffset, BaseBlobSize, height));
            _combinedMaterial.SetVector("_MaskCenterSize2", new Vector4(_blobCenters[2].x, _blobCenters[2].y - downwardOffset, BaseBlobSize, height));
        }

        private void UpdateBlobStretch()
        {
            var progress = Mathf.Clamp01(_activeTimer / AutoFadeDelay);
            var stretch = Mathf.SmoothStep(1f, MaxVerticalStretch, progress);
            UpdateMaskLayout(BaseBlobSize * stretch);
        }

        private void UpdateSplatAnimation()
        {
            if (_sprayRoot == null)
                return;

            var scale = GetSplatScale(_splatTimer);
            _sprayRoot.localScale = new Vector3(scale.x, scale.y, 1f);
        }

        internal static Vector2 GetSplatScale(float timer)
        {
            var progress = Mathf.Clamp01(timer / SplatDuration);
            Vector2 scale;
            if (progress < 0.45f)
            {
                var t = Mathf.SmoothStep(0f, 1f, progress / 0.45f);
                scale = Vector2.Lerp(new Vector2(0.35f, 0.35f), new Vector2(1.16f, 0.86f), t);
            }
            else if (progress < 0.72f)
            {
                var t = Mathf.SmoothStep(0f, 1f, (progress - 0.45f) / 0.27f);
                scale = Vector2.Lerp(new Vector2(1.16f, 0.86f), new Vector2(0.94f, 1.08f), t);
            }
            else
            {
                var t = Mathf.SmoothStep(0f, 1f, (progress - 0.72f) / 0.28f);
                scale = Vector2.Lerp(new Vector2(0.94f, 1.08f), Vector2.one, t);
            }

            return scale;
        }

        internal static bool IsPaused()
        {
            try
            {
                var core = Core.Instance;
                if (core == null)
                    return false;
                if (core.IsCorePaused || (core.BaseModule != null && core.BaseModule.IsInGamePaused))
                    return true;
                var uiManager = core.UIManager;
                if (uiManager == null)
                    return false;
                var pauseMenu = uiManager.pauseMenu;
                if (pauseMenu == null)
                    return false;
                if (pauseMenu.gameObject.activeInHierarchy)
                    return true;
                var navigation = uiManager.menuNavigationController;
                return navigation != null && navigation.IsMenuPartOfMenuStack(pauseMenu);
            }
            catch
            {
                return false;
            }

        }

    }
}
