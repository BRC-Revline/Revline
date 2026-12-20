using Reptile;
using Revline.Common;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    internal sealed partial class RacerPortraitHud : MonoBehaviour
    {
        private const int BoostCounterTextureSize = 160;
        private const float BoostCounterIconSize = 128f;
        private const float BoostCounterLeft = 44f;
        private const float BoostCounterTop = -66f;
        private const float BoostCounterModelSpinSpeed = 120f;
        private const float BoostCounterAnimationVerticalPadding = 1.75f;
        private const float BigBoostCountStepDelay = 0.25f;
        private const float BoostPickupFlyDuration = 0.42f;
        private const float BoostPickupFlyStartSize = 216f;
        private const float BoostPickupFlyEndSize = 84f;

        private Canvas _pickupAnimationCanvas;
        private GameObject _boostCounterRoot;
        private RawImage _boostCounterImage;
        private RawImage _boostCounterImageShadow;
        private TextMeshProUGUI _boostCounterText;
        private Camera _boostCounterCamera;
        private RenderTexture _boostCounterTexture;
        private GameObject _boostCounterModel;
        private GameObject _boostCounterRegularModel;
        private GameObject _boostCounterBigModel;
        private Pickup.PickUpType _boostCounterModelType;
        private int _boostCounterValue;
        private Coroutine _bigBoostCountupCoroutine;
        private AudioClip _maxChargeSfxClip;
        private AudioSource _boostCounterSfxSource;

        private void CreateBoostCounter()
        {
            if (_boostCounterRoot != null)
                return;

            _boostCounterTexture = new RenderTexture(BoostCounterTextureSize, BoostCounterTextureSize, 16, RenderTextureFormat.ARGB32)
            {
                name = "Revline Boost Counter RT"
            };
            _boostCounterTexture.Create();

            var cameraObject = new GameObject("Revline Boost Counter Camera");
            cameraObject.transform.SetParent(transform, false);
            _boostCounterCamera = cameraObject.AddComponent<Camera>();
            _boostCounterCamera.targetTexture = _boostCounterTexture;
            _boostCounterCamera.fieldOfView = 28f;
            _boostCounterCamera.nearClipPlane = 0.02f;
            _boostCounterCamera.farClipPlane = 5f;
            _boostCounterCamera.clearFlags = CameraClearFlags.SolidColor;
            _boostCounterCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _boostCounterCamera.cullingMask = 1 << StagingLayer;
            _boostCounterCamera.enabled = false;

            _boostCounterRoot = new GameObject("Revline Boost Counter", typeof(RectTransform));
            _boostCounterRoot.transform.SetParent(_canvas.transform, false);
            var rootRect = _boostCounterRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(0f, 1f);
            rootRect.pivot = new Vector2(0f, 1f);
            rootRect.anchoredPosition = new Vector2(BoostCounterLeft, BoostCounterTop);
            rootRect.sizeDelta = new Vector2(250f, BoostCounterIconSize);

            var iconShadowObject = new GameObject("Boost Charge Icon Shadow", typeof(RectTransform), typeof(RawImage));
            iconShadowObject.transform.SetParent(_boostCounterRoot.transform, false);
            var iconShadowRect = iconShadowObject.GetComponent<RectTransform>();
            iconShadowRect.anchorMin = new Vector2(0f, 1f);
            iconShadowRect.anchorMax = new Vector2(0f, 1f);
            iconShadowRect.pivot = new Vector2(0f, 1f);
            iconShadowRect.anchoredPosition = PortraitShadowOffset;
            iconShadowRect.sizeDelta = new Vector2(BoostCounterIconSize, BoostCounterIconSize);
            _boostCounterImageShadow = iconShadowObject.GetComponent<RawImage>();
            _boostCounterImageShadow.texture = _boostCounterTexture;
            _boostCounterImageShadow.color = Color.black;
            _boostCounterImageShadow.raycastTarget = false;

            var iconObject = new GameObject("Boost Charge Icon", typeof(RectTransform), typeof(RawImage));
            iconObject.transform.SetParent(_boostCounterRoot.transform, false);
            var iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 1f);
            iconRect.anchorMax = new Vector2(0f, 1f);
            iconRect.pivot = new Vector2(0f, 1f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(BoostCounterIconSize, BoostCounterIconSize);
            _boostCounterImage = iconObject.GetComponent<RawImage>();
            _boostCounterImage.texture = _boostCounterTexture;
            _boostCounterImage.raycastTarget = false;

            var textPosition = new Vector2(BoostCounterIconSize - 6f, -(BoostCounterIconSize * 0.5f));
            var textSize = new Vector2(120f, 72f);
            var font = TimeTrialManager.GetPlasticFont();
            _boostCounterText = CreateBoostCounterText("Boost Charge Count", font, textPosition, textSize);
            UpdateBoostCounterText();

            CreateBoostCounterModels();
            SelectBoostCounterModel();
            if (_boostCounterModel != null)
                FrameBoostCounterModel(_boostCounterModel, GetBoostCounterStagingPosition(_boostCounterModelType));
        }

        private TextMeshProUGUI CreateBoostCounterText(string name, TMP_FontAsset font, Vector2 position, Vector2 dimensions)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RevlineOutlinedText));
            textObject.transform.SetParent(_boostCounterRoot.transform, false);
            var text = textObject.GetComponent<RevlineOutlinedText>();
            if (font != null)
                text.font = font;
            text.fontSize = 38f;
            text.characterSpacing = 2f;
            text.alignment = TextAlignmentOptions.Left;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.color = Color.white;
            text.enableVertexGradient = false;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            text.SetOutline(3f, new Vector2(3f, -4f));
            return text;
        }

        private void UpdateBoostCounter()
        {
            var previousValue = _boostCounterValue;
            if (DrivableCar.RevlineContributorDebugOptions)
            {
                if (Input.GetKeyDown(KeyCode.PageUp))
                    _boostCounterValue = Mathf.Min(10, _boostCounterValue + 1);
                if (Input.GetKeyDown(KeyCode.PageDown))
                    _boostCounterValue = Mathf.Max(0, _boostCounterValue - 1);
            }

            if (previousValue != _boostCounterValue)
            {
                CarController.OnlineRaceBoostChargeCount = _boostCounterValue;
                PlayMaxChargeSfxIfReached(previousValue, _boostCounterValue);
                UpdateBoostCounterText();
                SelectBoostCounterModel();
                if (_boostCounterModel != null)
                    FrameBoostCounterModel(_boostCounterModel, GetBoostCounterStagingPosition(_boostCounterModelType));
            }

            if (_boostCounterModel == null)
            {
                CreateBoostCounterModels();
                SelectBoostCounterModel();
                if (_boostCounterModel != null)
                    FrameBoostCounterModel(_boostCounterModel, GetBoostCounterStagingPosition(_boostCounterModelType));
            }

            if (_boostCounterModel == null)
            {
                SetBoostCounterVisible(false);
                return;
            }

            SetBoostCounterVisible(true);
            if (_boostCounterRegularModel != null)
                _boostCounterRegularModel.transform.Rotate(Vector3.up, BoostCounterModelSpinSpeed * Time.unscaledDeltaTime, Space.World);
            if (_boostCounterBigModel != null)
                _boostCounterBigModel.transform.Rotate(Vector3.up, BoostCounterModelSpinSpeed * Time.unscaledDeltaTime, Space.World);
            if (_boostCounterCamera != null)
                _boostCounterCamera.Render();
        }


        internal static void PlayBoostChargePickupAnimation(Vector3 worldPosition, bool bigBoost)
        {
            if (_instance == null || !CarController.OnlineRaceActive)
                return;
            _instance.CreateUiShell();
            _instance.CreateBoostCounter();
            _instance.CreatePickupAnimationCanvas();
            _instance.StartCoroutine(_instance.BoostChargePickupAnimation(worldPosition, bigBoost));
        }

        private void CreatePickupAnimationCanvas()
        {
            if (_pickupAnimationCanvas != null)
                return;

            var canvasObject = new GameObject("Revline Boost Pickup Animation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _pickupAnimationCanvas = canvasObject.GetComponent<Canvas>();
            _pickupAnimationCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _pickupAnimationCanvas.sortingOrder = 449;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        private static bool IsBoostAnimationPaused()
        {
            try
            {
                var core = Core.Instance;
                if (core == null)
                    return false;
                if (core.IsCorePaused || (core.BaseModule != null && core.BaseModule.IsInGamePaused))
                    return true;
                var uiManager = core.UIManager;
                if (uiManager == null || uiManager.pauseMenu == null)
                    return false;
                if (uiManager.pauseMenu.gameObject.activeInHierarchy)
                    return true;
                var navigation = uiManager.menuNavigationController;
                return navigation != null && navigation.IsMenuPartOfMenuStack(uiManager.pauseMenu);
            }
            catch
            {
                return false;
            }
        }

        private void DestroyBoostAnimationResources(GameObject cameraObject, RenderTexture flyTexture, params GameObject[] visualObjects)
        {
            if (visualObjects != null)
            {
                for (var index = 0; index < visualObjects.Length; index++)
                {
                    if (visualObjects[index] != null)
                        Destroy(visualObjects[index]);
                }
            }
            if (cameraObject != null)
                Destroy(cameraObject);
            if (flyTexture != null)
            {
                flyTexture.Release();
                Destroy(flyTexture);
            }
        }

        private System.Collections.IEnumerator BoostChargePickupAnimation(Vector3 worldPosition, bool bigBoost)
        {
            if (_pickupAnimationCanvas == null || _boostCounterImage == null || IsBoostAnimationPaused())
                yield break;

            var camera = GameplayCamera.instance != null ? GameplayCamera.instance.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                yield break;

            var screenStart = camera.WorldToScreenPoint(worldPosition);
            if (screenStart.z <= 0f)
                yield break;

            var canvasRect = _pickupAnimationCanvas.transform as RectTransform;
            if (canvasRect == null)
                yield break;

            Vector2 start;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenStart, null, out start))
                yield break;

            var targetScreen = RectTransformUtility.WorldToScreenPoint(null, _boostCounterImage.rectTransform.TransformPoint(_boostCounterImage.rectTransform.rect.center));
            Vector2 target;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, targetScreen, null, out target))
                yield break;

            CreateBoostCounterModels();
            var flyModel = bigBoost ? _boostCounterBigModel : _boostCounterRegularModel;
            if (flyModel == null)
                yield break;

            var flyTexture = new RenderTexture(BoostCounterTextureSize, BoostCounterTextureSize, 16, RenderTextureFormat.ARGB32)
            {
                name = "Revline Boost Pickup Fly RT"
            };
            flyTexture.Create();

            var stagingPosition = GetBoostCounterStagingPosition(bigBoost ? Pickup.PickUpType.BOOST_BIG_CHARGE : Pickup.PickUpType.BOOST_CHARGE);
            var cameraObject = new GameObject("Revline Boost Pickup Fly Camera");
            cameraObject.transform.SetParent(transform, false);
            var flyCamera = cameraObject.AddComponent<Camera>();
            flyCamera.targetTexture = flyTexture;
            flyCamera.fieldOfView = 28f;
            flyCamera.clearFlags = CameraClearFlags.SolidColor;
            flyCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            flyCamera.cullingMask = 1 << StagingLayer;
            flyCamera.enabled = false;
            FrameBoostPickupModel(flyCamera, flyModel, stagingPosition);
            flyCamera.Render();

            var pickupObject = new GameObject("Revline Boost Pickup Fly", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            pickupObject.transform.SetParent(_pickupAnimationCanvas.transform, false);
            pickupObject.transform.SetAsFirstSibling();
            var image = pickupObject.GetComponent<RawImage>();
            image.texture = flyTexture;
            image.raycastTarget = false;
            var rect = pickupObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = start;
            rect.sizeDelta = new Vector2(BoostPickupFlyStartSize, BoostPickupFlyStartSize);

            var elapsed = 0f;
            while (elapsed < BoostPickupFlyDuration)
            {
                if (IsBoostAnimationPaused())
                {
                    DestroyBoostAnimationResources(cameraObject, flyTexture, pickupObject);
                    yield break;
                }
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / BoostPickupFlyDuration);
                var eased = 1f - Mathf.Pow(1f - t, 3f);
                rect.anchoredPosition = Vector2.LerpUnclamped(start, target, eased);
                var size = Mathf.Lerp(BoostPickupFlyStartSize, BoostPickupFlyEndSize, eased);
                rect.sizeDelta = new Vector2(size, size);
                flyCamera.Render();
                image.color = new Color(1f, 1f, 1f, t < 0.88f ? 1f : Mathf.InverseLerp(1f, 0.88f, t));
                yield return null;
            }

            DestroyBoostAnimationResources(cameraObject, flyTexture, pickupObject);
        }

        internal static void AddBoostCharges(int amount)
        {
            if (_instance == null || amount == 0)
                return;
            if (amount > 0)
                RevlineChallenges.RecordBoostChargeCollected();

            var newValue = Mathf.Clamp(_instance._boostCounterValue + amount, 0, 10);
            if (newValue == _instance._boostCounterValue)
                return;

            var previousValue = _instance._boostCounterValue;
            _instance._boostCounterValue = newValue;
            CarController.OnlineRaceBoostChargeCount = newValue;
            if (previousValue < 10 && newValue >= 10)
                RevlineChallenges.Complete(RevlineChallenges.MaximumVelocity);
            _instance.PlayMaxChargeSfxIfReached(previousValue, newValue);
            _instance.UpdateBoostCounterText();
            _instance.SelectBoostCounterModel();
            if (_instance._boostCounterModel != null)
                _instance.FrameBoostCounterModel(_instance._boostCounterModel, GetBoostCounterStagingPosition(_instance._boostCounterModelType));
        }

        private void CreateBoostCounterSfx()
        {
            if (_boostCounterSfxSource != null)
                return;
            _boostCounterSfxSource = gameObject.AddComponent<AudioSource>();
            _boostCounterSfxSource.playOnAwake = false;
            _boostCounterSfxSource.loop = false;
            _boostCounterSfxSource.spatialBlend = 0f;
            _boostCounterSfxSource.volume = 1f;
            _boostCounterSfxSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private void PlayMaxChargeSfxIfReached(int previousValue, int newValue)
        {
            if (previousValue >= 10 || newValue < 10 || _maxChargeSfxClip == null)
                return;
            CreateBoostCounterSfx();
            _boostCounterSfxSource.PlayOneShot(_maxChargeSfxClip);
        }

        internal static void AddBigBoostCharges(DrivableCar car)
        {
            if (_instance == null)
                return;

            AddBoostCharges(1);
            if (_instance._boostCounterValue >= 10)
                return;

            if (_instance._bigBoostCountupCoroutine != null)
                _instance.StopCoroutine(_instance._bigBoostCountupCoroutine);
            _instance._bigBoostCountupCoroutine = _instance.StartCoroutine(_instance.AddBigBoostChargesSequence(car));
        }

        private System.Collections.IEnumerator AddBigBoostChargesSequence(DrivableCar car)
        {
            for (var step = 1; step < 3; step++)
            {
                yield return new WaitForSeconds(BigBoostCountStepDelay);
                if (_boostCounterValue >= 10)
                {
                    _bigBoostCountupCoroutine = null;
                    yield break;
                }

                if (car != null)
                    car.PlayPickupSfx(SfxCollectionID.MenuSfx, AudioClipID.pickupCharge);
                AddBoostCharges(1);
            }
            _bigBoostCountupCoroutine = null;
        }

        private void ResetBoostCounter()
        {
            if (_bigBoostCountupCoroutine != null)
            {
                StopCoroutine(_bigBoostCountupCoroutine);
                _bigBoostCountupCoroutine = null;
            }
            if (_boostCounterValue == 0)
            {
                CarController.OnlineRaceBoostChargeCount = 0;
                return;
            }
            _boostCounterValue = 0;
            CarController.OnlineRaceBoostChargeCount = 0;
            UpdateBoostCounterText();
            SelectBoostCounterModel();
            if (_boostCounterModel != null)
                FrameBoostCounterModel(_boostCounterModel, GetBoostCounterStagingPosition(_boostCounterModelType));
        }

        private void OnPlayerEnteredCar()
        {
            ResetBoostCounter();
        }

        private void OnCountdownStarted()
        {
            ResetBoostCounter();
        }


        private void OnRaceStarted()
        {
            if (!CarController.OnlineRaceActive || !CarController.OnlineRaceItemsEnabled)
                return;
            RegenerateMapBoostCharges();
        }

        private void RegenerateMapBoostCharges()
        {
            var pickups = Resources.FindObjectsOfTypeAll<Pickup>();
            for (var index = 0; index < pickups.Length; index++)
            {
                var pickup = pickups[index];
                if (pickup == null || (pickup.pickupType != Pickup.PickUpType.BOOST_CHARGE && pickup.pickupType != Pickup.PickUpType.BOOST_BIG_CHARGE))
                    continue;
                var scene = pickup.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded || pickup.gameObject.layer == StagingLayer || pickup.transform.IsChildOf(transform))
                    continue;
                pickup.respawnTime = 5f;
                BoostChargeVisibilityManager.SetPickupActive(pickup, true);
            }
        }

        private void UpdateBoostCounterText()
        {
            var digits = _boostCounterValue.ToString();
            var builder = new System.Text.StringBuilder(32 + (digits.Length * 24));
            builder.Append("<mspace=0.78em><size=82%>x</size></mspace><space=0.12em>");
            for (var index = 0; index < digits.Length; index++)
            {
                if (index > 0)
                    builder.Append("<space=0.06em>");
                builder.Append("<mspace=0.78em>").Append(digits[index]).Append("</mspace>");
            }
            var counterText = builder.ToString();
            if (_boostCounterText != null)
                _boostCounterText.text = counterText;
        }

        private Pickup.PickUpType GetBoostCounterPickupType()
        {
            return _boostCounterValue >= 10 ? Pickup.PickUpType.BOOST_BIG_CHARGE : Pickup.PickUpType.BOOST_CHARGE;
        }

        private static Vector3 GetBoostCounterStagingPosition(Pickup.PickUpType pickupType)
        {
            return StagingOrigin + new Vector3(pickupType == Pickup.PickUpType.BOOST_BIG_CHARGE ? 36f : 30f, 0f, 0f);
        }

        private void CreateBoostCounterModels()
        {
            if (_boostCounterRegularModel == null)
                _boostCounterRegularModel = CreateBoostCounterModel(Pickup.PickUpType.BOOST_CHARGE);
            if (_boostCounterBigModel == null)
                _boostCounterBigModel = CreateBoostCounterModel(Pickup.PickUpType.BOOST_BIG_CHARGE);
        }

        private GameObject CreateBoostCounterModel(Pickup.PickUpType pickupType)
        {
            var stagingPosition = GetBoostCounterStagingPosition(pickupType);
            RevlineItemAssets.ResolveVanillaBoostChargeAssets();

            var sourceModel = RevlineItemAssets.VanillaBoostChargeModel;
            var vanillaMaterial = pickupType == Pickup.PickUpType.BOOST_BIG_CHARGE
                ? RevlineItemAssets.VanillaBoostBigChargeMaterial
                : RevlineItemAssets.VanillaBoostChargeMaterial;

            if (sourceModel != null && vanillaMaterial != null)
            {
                var stagingRoot = new GameObject("Revline Boost Counter Staging Root");
                stagingRoot.transform.position = stagingPosition;
                stagingRoot.transform.rotation = Quaternion.identity;
                var materialCleanup = stagingRoot.AddComponent<RuntimeMaterialCleanup>();

                var model = new GameObject("Revline Vanilla Boost Render Model");
                model.transform.SetParent(stagingRoot.transform, false);

                CopyBoostRenderHierarchy(sourceModel.transform, model.transform, vanillaMaterial, materialCleanup);
                ApplyBoostCounterFixedLighting(model);

                if (model.GetComponentsInChildren<Renderer>(true).Length > 0)
                {
                    SetLayerRecursively(stagingRoot, StagingLayer);
                    CenterBoostCounterModel(model, stagingPosition);
                    SelectBoostCounterModel();
                    if (_boostCounterModel == stagingRoot)
                        FrameBoostCounterModel(stagingRoot, stagingPosition);
                    return stagingRoot;
                }

                Destroy(stagingRoot);
            }

            var bundledModel = RevlineItemAssets.BoostChargeModel;
            if (bundledModel == null)
                return null;

            var fallbackRoot = new GameObject("Revline Boost Counter Staging Root");
            fallbackRoot.transform.position = stagingPosition;
            fallbackRoot.transform.rotation = Quaternion.identity;

            var fallbackModel = Instantiate(bundledModel, stagingPosition, Quaternion.identity);
            fallbackModel.transform.SetParent(fallbackRoot.transform, true);
            fallbackModel.SetActive(true);

            var texture = pickupType == Pickup.PickUpType.BOOST_BIG_CHARGE
                ? RevlineItemAssets.BoostBigChargeTexture
                : RevlineItemAssets.BoostChargeTexture;

            var fallbackRenderers = fallbackModel.GetComponentsInChildren<Renderer>(true);
            for (var rendererIndex = 0; rendererIndex < fallbackRenderers.Length; rendererIndex++)
            {
                var renderer = fallbackRenderers[rendererIndex];
                if (renderer == null || renderer is TrailRenderer || renderer is ParticleSystemRenderer || texture == null)
                    continue;

                var materials = renderer.materials;
                for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    var material = materials[materialIndex];
                    if (material != null && material.HasProperty("_MainTex"))
                        material.mainTexture = texture;
                }
            }

            if (!ApplyBoostCounterRampShader(fallbackModel, texture))
            {
                ApplyPortraitLightingShader(fallbackModel);
                ApplyBoostCounterGameplayRampTint(fallbackModel);
            }
            ApplyBoostCounterFixedLighting(fallbackModel);

            SetLayerRecursively(fallbackRoot, StagingLayer);
            CenterBoostCounterModel(fallbackModel, stagingPosition);
            SelectBoostCounterModel();
            if (_boostCounterModel == fallbackRoot)
                FrameBoostCounterModel(fallbackRoot, stagingPosition);
            return fallbackRoot;
        }

        private static void CopyBoostRenderHierarchy(Transform source, Transform targetParent, Material vanillaMaterial, RuntimeMaterialCleanup materialCleanup)
        {
            if (source == null || targetParent == null || vanillaMaterial == null)
                return;

            for (var childIndex = 0; childIndex < source.childCount; childIndex++)
            {
                var sourceChild = source.GetChild(childIndex);
                if (sourceChild == null)
                    continue;

                var targetObject = new GameObject(sourceChild.name);
                var targetTransform = targetObject.transform;
                targetTransform.SetParent(targetParent, false);
                targetTransform.localPosition = sourceChild.localPosition;
                targetTransform.localRotation = sourceChild.localRotation;
                targetTransform.localScale = sourceChild.localScale;

                var sourceFilter = sourceChild.GetComponent<MeshFilter>();
                var sourceRenderer = sourceChild.GetComponent<MeshRenderer>();

                if (sourceFilter != null && sourceFilter.sharedMesh != null && sourceRenderer != null)
                {
                    var targetFilter = targetObject.AddComponent<MeshFilter>();
                    targetFilter.sharedMesh = sourceFilter.sharedMesh;

                    var targetRenderer = targetObject.AddComponent<MeshRenderer>();
                    targetRenderer.enabled = true;
                    targetRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
                    targetRenderer.receiveShadows = sourceRenderer.receiveShadows;
                    targetRenderer.lightProbeUsage = sourceRenderer.lightProbeUsage;
                    targetRenderer.reflectionProbeUsage = sourceRenderer.reflectionProbeUsage;
                    targetRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
                    targetRenderer.sortingOrder = sourceRenderer.sortingOrder;

                    var materialCount = sourceRenderer.sharedMaterials.Length;
                    if (materialCount <= 0)
                        materialCount = 1;

                    var materials = new Material[materialCount];
                    for (var materialIndex = 0; materialIndex < materialCount; materialIndex++)
                    {
                        materials[materialIndex] = new Material(vanillaMaterial);
                        materialCleanup.Track(materials[materialIndex]);
                    }

                    targetRenderer.materials = materials;
                }

                CopyBoostRenderHierarchy(sourceChild, targetTransform, vanillaMaterial, materialCleanup);
            }
        }

        private static bool ApplyBoostCounterRampShader(GameObject model, Texture mainTexture)
        {
            if (model == null || mainTexture == null || RevlineItemAssets.GameplayRampTexture == null)
                return false;
            var materialCleanup = model.GetComponent<RuntimeMaterialCleanup>();
            if (materialCleanup == null)
                materialCleanup = model.AddComponent<RuntimeMaterialCleanup>();
            var shader = Shader.Find("Reptile/celShaderWithOutlineGPUInstancing");
            if (shader == null || !shader.isSupported)
                return false;
            var rampTexture = RevlineItemAssets.GameplayRampTexture;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                var renderer = renderers[rendererIndex];
                if (renderer == null || renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var sourceMaterials = renderer.sharedMaterials;
                var materials = new Material[sourceMaterials.Length];
                for (var materialIndex = 0; materialIndex < sourceMaterials.Length; materialIndex++)
                {
                    var material = new Material(shader);
                    if (material.HasProperty(MainTexPropertyId))
                    {
                        material.SetTexture(MainTexPropertyId, mainTexture);
                        material.SetTextureScale(MainTexPropertyId, Vector2.one);
                        material.SetTextureOffset(MainTexPropertyId, Vector2.zero);
                    }
                    if (material.HasProperty("_RampTex"))
                    {
                        material.SetTexture("_RampTex", rampTexture);
                        material.SetTextureScale("_RampTex", Vector2.one);
                        material.SetTextureOffset("_RampTex", Vector2.zero);
                    }
                    if (material.HasProperty(ColorPropertyId))
                        material.SetColor(ColorPropertyId, Color.white);
                    material.enableInstancing = true;
                    material.renderQueue = 2000;
                    materials[materialIndex] = material;
                    materialCleanup.Track(material);
                }
                renderer.materials = materials;
                var propertyBlock = new MaterialPropertyBlock();
                var fixedDirection = StagingLightDirection.normalized;
                propertyBlock.SetVector(WorldSpaceLightPosPropertyId, new Vector4(fixedDirection.x, fixedDirection.y, fixedDirection.z, 0f));
                renderer.SetPropertyBlock(propertyBlock);
            }
            return true;
        }

        private static void ApplyBoostCounterFixedLighting(GameObject model)
        {
            if (model == null)
                return;
            var fixedDirection = StagingLightDirection.normalized;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                var renderer = renderers[rendererIndex];
                if (renderer == null || renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var materials = renderer.sharedMaterials;
                for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    var material = materials[materialIndex];
                    if (material == null)
                        continue;
                    if (material.HasProperty(ShadeEnvLightPropertyId))
                        material.SetFloat(ShadeEnvLightPropertyId, 0f);
                    if (material.HasProperty(ShadeEnvShadowPropertyId))
                        material.SetFloat(ShadeEnvShadowPropertyId, 0f);
                    if (material.HasProperty(ShadeLightTintPropertyId))
                        material.SetColor(ShadeLightTintPropertyId, PortraitLightColor);
                    if (material.HasProperty(ShadeShadowTintPropertyId))
                        material.SetColor(ShadeShadowTintPropertyId, PortraitShadowColor);
                    if (material.HasProperty(ShadeSunLightPropertyId))
                        material.SetFloat(ShadeSunLightPropertyId, 0f);
                }
                var propertyBlock = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetVector(WorldSpaceLightPosPropertyId, new Vector4(fixedDirection.x, fixedDirection.y, fixedDirection.z, 0f));
                renderer.SetPropertyBlock(propertyBlock);
            }
        }

        private static void ApplyBoostCounterGameplayRampTint(GameObject model)
        {
            if (model == null)
                return;
            var shadowTint = new Color(115f / 255f, 128f / 255f, 169f / 255f, 1f);
            var lightTint = Color.white;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            for (var rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                var renderer = renderers[rendererIndex];
                if (renderer == null || renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                var materials = renderer.materials;
                for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    var material = materials[materialIndex];
                    if (material == null)
                        continue;
                    if (material.HasProperty(ShadeLightTintPropertyId))
                        material.SetColor(ShadeLightTintPropertyId, lightTint);
                    if (material.HasProperty(ShadeShadowTintPropertyId))
                        material.SetColor(ShadeShadowTintPropertyId, shadowTint);
                }
            }
        }

        private void UpdateBoostCounterSpin()
        {
            var spinDegrees = 144f * Time.unscaledDeltaTime;
            if (_boostCounterRegularModel != null)
                _boostCounterRegularModel.transform.Rotate(0f, spinDegrees, 0f, Space.World);
            if (_boostCounterBigModel != null)
                _boostCounterBigModel.transform.Rotate(0f, spinDegrees, 0f, Space.World);
        }

        private void SelectBoostCounterModel()
        {
            var desiredType = GetBoostCounterPickupType();
            _boostCounterModelType = desiredType;
            _boostCounterModel = desiredType == Pickup.PickUpType.BOOST_BIG_CHARGE ? _boostCounterBigModel : _boostCounterRegularModel;
        }

        private static void CenterBoostCounterModel(GameObject model, Vector3 stagingPosition)
        {
            if (model == null || !TryGetBoostCounterBounds(model, out var bounds))
                return;
            model.transform.position += stagingPosition - bounds.center;
        }

        private static void FrameBoostPickupModel(Camera camera, GameObject model, Vector3 stagingPosition)
        {
            if (camera == null || model == null || !TryGetBoostCounterBounds(model, out var bounds))
                return;

            var radius = Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y * BoostCounterAnimationVerticalPadding, bounds.extents.z));
            var baseDistance = radius / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var distance = Mathf.Max(radius * 2.75f, baseDistance * 1.05f);
            var cameraPosition = stagingPosition + Vector3.forward * distance;
            camera.transform.position = cameraPosition;
            camera.transform.rotation = Quaternion.LookRotation(stagingPosition - cameraPosition, Vector3.up);
            camera.nearClipPlane = Mathf.Max(0.001f, (distance - radius) * 0.1f);
            camera.farClipPlane = distance + (radius * 2f) + 0.5f;
        }

        private void FrameBoostCounterModel(GameObject model, Vector3 stagingPosition)
        {
            if (model == null || _boostCounterCamera == null)
                return;

            if (!TryGetBoostCounterBounds(model, out var bounds))
                return;

            var center = stagingPosition;
            var radius = Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y * BoostCounterAnimationVerticalPadding, bounds.extents.z));
            var baseDistance = radius / Mathf.Tan(_boostCounterCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var distance = Mathf.Max(radius * 2.75f, baseDistance * 1.05f);
            var cameraPosition = center + Vector3.forward * distance;
            _boostCounterCamera.transform.position = cameraPosition;
            _boostCounterCamera.transform.rotation = Quaternion.LookRotation(center - cameraPosition, Vector3.up);
            _boostCounterCamera.nearClipPlane = Mathf.Max(0.001f, (distance - radius) * 0.1f);
            _boostCounterCamera.farClipPlane = distance + (radius * 2f) + 0.5f;
        }

        private static bool TryGetBoostCounterBounds(GameObject model, out Bounds bounds)
        {
            bounds = new Bounds();
            if (model == null)
                return false;

            var renderers = model.GetComponentsInChildren<Renderer>(true);
            var foundRenderer = false;
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                if (renderer == null || !renderer.enabled || renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                if (!foundRenderer)
                {
                    bounds = renderer.bounds;
                    foundRenderer = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return foundRenderer;
        }

        private void SetBoostCounterVisible(bool visible)
        {
            if (_boostCounterRoot != null && _boostCounterRoot.activeSelf != visible)
                _boostCounterRoot.SetActive(visible);
        }

        private void CleanupBoostHud()
        {
            if (_boostCounterTexture == null)
                return;
            _boostCounterTexture.Release();
            Destroy(_boostCounterTexture);
            _boostCounterTexture = null;
        }

    }
}