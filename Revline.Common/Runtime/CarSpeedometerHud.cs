#if PLUGIN
using BepInEx;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Revline.Common
{
    public sealed class CarSpeedometerHud : MonoBehaviour
    {
        public static CarSpeedometerHud Instance { get; private set; }
        public float GaugeSize = 300f;
        public float GaugeRenderedHeight { get; private set; }
        public Vector2 ScreenOffset = new Vector2(-24f, 24f);
        public float MinimumNeedleAngle = 126f;
        public float MaximumNeedleAngle = 40f;
        public float SacredFireNeedleAngle = 4f;
        public float MaximumSpeedMultiplier = 1.295f;
        public float NeedleSmoothTime = 0.08f;
        public float NeedleMaximumSpeed = 900f;
        public bool NotchDebug = false;
        public bool UIDebug = true;
        public bool SpeedometerSpin = true;
        public bool DebugTrackProgress = false;

        private const float JumpMeterSmallThreshold = 0.64f;
        private const float JumpMeterFastFallThreshold = JumpMeterSmallThreshold * 0.625f;
        private const float JumpMeterMediumThreshold = 0.96f;
        private const float JumpMeterLargeThreshold = 1.44f;
        private const float JumpMeterMaximumTime = 2.4f;
        private const float JumpMeterDisplayDuration = 1.44f;

        private const float SwirlBandHeight = 1f / 16f;
        private const float SwirlRed = 0.031f;
        private const float SwirlOrange = 0.094f;
        private const float SwirlYellow = 0.156f;
        private const float SwirlLime = 0.219f;
        private const float SwirlGreen = 0.281f;
        private const float SwirlTeal = 0.344f;
        private const float SwirlLightBlue = 0.406f;
        private const float SwirlBlue = 0.469f;
        private const float SwirlGray = 0.906f;
        private const float SwirlScrollSpeed = 0.35f;
        private const float SwirlTileSize = 48f;
        private const float MeterBackgroundExpand = 3f;
        private const string BoostShaderName = "Revline/RevlineBoostPadShader";
        private const string SwirlUiShaderName = "Revline/RevlineSwirlUI";
        private const string BoostShaderBundleFileName = "revline-shaders";

        // speedometer2-othermeter.png @ 779x779
        private const float PowerSlideXMin = 157f / 779f;
        private const float PowerSlideXMax = 649f / 779f;
        private const float PowerSlideYMin = 1f - (741f / 779f);
        private const float PowerSlideYMax = 1f - (705f / 779f);
        internal const float PowerSlideFrameTopFraction = 1f - (681f / 779f);

        private const float JumpXMin = 619f / 779f;
        private const float JumpXMax = 655f / 779f;
        private const float JumpYMin = 1f - (651f / 779f);
        private const float JumpYMax = 1f - (316f / 779f);

        private const float ReserveXMin = 707f / 779f;
        private const float ReserveXMax = 743f / 779f;
        private const float ReserveYMin = 1f - (736f / 779f);
        private const float ReserveYMax = 1f - (251f / 779f);
        internal const float OtherMeterRightEdgeFraction = ReserveXMax;

        // Boost counter
        private const float BoostCounterXMin = 0.50f;
        private const float BoostCounterXMax = JumpXMin - 0.05f;
        private const float BoostCounterYMin = PowerSlideYMax + 0.02f;
        private const float BoostCounterYMax = 0.24f;

        private DrivableCar _target;
        private GameObject _canvasObject;
        private GameObject _gaugeObject;
        private RectTransform _needleTransform;
        private GameObject _powerSlideMeterObject;
        private RectTransform _powerSlideMeterFill;
        private Image _powerSlideMeterFillImage;
        private GameObject _reserveMeterObject;
        private RectTransform _reserveMeterFill;
        private Image _reserveMeterFillImage;
        private GameObject _jumpMeterObject;
        private RectTransform _jumpMeterFill;
        private Image _jumpMeterFillImage;
        private TextMeshProUGUI _trackProgressText;
        private TextMeshProUGUI _debugItemText;
        private TextMeshProUGUI _debugStatusText;
        private string _debugStatus = string.Empty;
        private GameObject _boostCounterRoot;
        private TextMeshProUGUI _boostCounterText;
        private static TMP_FontAsset _hudFont;
        private static bool _hudFontLoadAttempted;
        private static TMP_FontAsset _debugTrackFont;
        private static bool _debugTrackFontLoadAttempted;
        private bool _debugItemMenuVisible;
        private string _debugItemName = string.Empty;
        private Texture2D _gaugeTexture;
        private Texture2D _backTexture;
        private Texture2D _barsTexture;
        private Texture2D _barsOnlyTexture;
        private Texture2D _needleTexture;
        private GameObject _backObject;
        private RawImage _barsImage;
        private GameObject _arcObject;
        private bool _layoutCycleReady;
        private Material _powerSlideSwirlMaterial;
        private Material _reserveSwirlMaterial;
        private Material _jumpSwirlMaterial;
        private Texture2D _powerSlideGreenPalette;
        private Texture2D _powerSlideRedPalette;
        private Texture2D _powerSlideGrayPalette;
        private Texture2D _reservePalette;
        private Texture2D _jumpRedPalette;
        private Texture2D _jumpOrangePalette;
        private Texture2D _jumpGreenPalette;
        private Texture2D _jumpLightBluePalette;
        private Texture2D _jumpBluePalette;
        private Texture2D _currentPowerSlidePalette;
        private Texture2D _currentReservePalette;
        private Texture2D _currentJumpPalette;
        private Sprite _meterFillSprite;
        private static AssetBundle _boostShaderBundle;
        private static Shader _boostShader;
        private static Shader _swirlUiShader;
        private static Material _plateShadowMaterial;
        private static bool _boostShaderLoadAttempted;
        private static readonly Dictionary<uint, Material> _colorSwirlMaterials = new Dictionary<uint, Material>();
        private static readonly Dictionary<uint, Texture2D> _colorSwirlPalettes = new Dictionary<uint, Texture2D>();
        private float _needleAngle;
        private float _needleVelocity;
        private float _jumpMeterDisplayedTime;
        private float _jumpMeterHoldTimer;
        private bool _jumpMeterWasActive;
        private bool _loadAttempted;
        private static bool _debugHudHidden;
        private static int _testMapStage = int.MinValue;
        private static bool _testMapActive;
        private bool _wasTestMap;
        public static bool RaceIntroHudHidden { get; set; }
        public static bool DebugHudHidden => _debugHudHidden || RaceIntroHudHidden;
        public static bool DebugHudToggleHidden => _debugHudHidden;
        public static SpeedometerLayout Layout { get; private set; }
        public static event Action LayoutChanged;

        private static int LayoutCycleInputId => PlayerData.GetControlInput(RevlineControl.SwapUI);

        private void UpdateLayoutCycle(bool hudVisible)
        {
            var cycleReady = _layoutCycleReady;
            _layoutCycleReady = hudVisible;
            if (!hudVisible || !cycleReady || CarController.RaceMenuInputLocked)
                return;
            var gameInput = Core.Instance.GameInput;
            if (gameInput == null || !gameInput.GetButtonNew(LayoutCycleInputId, 0))
                return;
            SetLayout(Layout == SpeedometerLayout.Default ? SpeedometerLayout.PowerSlideOnly : SpeedometerLayout.Default);
            if (PlayerData.Instance != null)
                PlayerData.Instance.SpeedometerLayout = Layout;
        }

        internal static void SetLayout(SpeedometerLayout layout)
        {
            if (Layout == layout)
                return;
            Layout = layout;
            if (Instance != null)
                Instance.ApplyLayout();
            LayoutChanged?.Invoke();
        }

        private void ApplyLayout()
        {
            if (_gaugeObject == null)
                return;
            var fullGauge = Layout == SpeedometerLayout.Default;
            _backObject.SetActive(fullGauge);
            _arcObject.SetActive(fullGauge);
            _needleTransform.gameObject.SetActive(fullGauge);
            _barsImage.texture = fullGauge || _barsOnlyTexture == null ? _barsTexture : _barsOnlyTexture;
        }

        private void Awake()
        {
            Instance = this;
        }

        public void Show(DrivableCar target)
        {
            _target = target;
            CreateUi();
            if (_gaugeObject != null)
                _gaugeObject.SetActive(target != null);
        }

        public void Hide()
        {
            _target = null;
            _needleVelocity = 0f;
            _jumpMeterDisplayedTime = 0f;
            _jumpMeterHoldTimer = 0f;
            _jumpMeterWasActive = false;
            if (_gaugeObject != null)
                _gaugeObject.SetActive(false);
        }

        private void LateUpdate()
        {
            var testMap = IsCurrentStageTestMap();
            if (testMap != _wasTestMap)
            {
                _wasTestMap = testMap;
                DebugTrackProgress = testMap;
            }
            var trackProgressAllowed = testMap || (DrivableCar.RevlineDebugOptions && !CarController.TimeTrialActive);
            if (trackProgressAllowed && Input.GetKeyDown(KeyCode.Alpha4))
                DebugTrackProgress = !DebugTrackProgress;
            else if (!trackProgressAllowed)
                DebugTrackProgress = false;

            var debugToggles = CarController.FreecamActive || (CarController.Config != null && CarController.Config.DeveloperModeEnabled);
            if (debugToggles && UIDebug && Input.GetKeyDown(KeyCode.Alpha1))
                _debugHudHidden = !_debugHudHidden;
            else if (!debugToggles || !UIDebug)
                _debugHudHidden = false;

            var shouldDisplay = _target != null && !DebugHudHidden && ShouldDisplay();
            if (_gaugeObject != null && _gaugeObject.activeSelf != shouldDisplay)
                _gaugeObject.SetActive(shouldDisplay);

            UpdateLayoutCycle(shouldDisplay);
            var fullGauge = Layout == SpeedometerLayout.Default;
            UpdatePowerSlideMeter(shouldDisplay);
            UpdateReserveMeter(shouldDisplay && fullGauge);
            UpdateJumpMeter(shouldDisplay && fullGauge);
            UpdateBoostCounter(shouldDisplay && fullGauge);
            UpdateTrackProgress();
            UpdateDebugItemMenu();
            UpdateDebugStatusText();

            if (!shouldDisplay || _target.Rigidbody == null || _needleTransform == null)
                return;

            var planarSpeed = Vector3.ProjectOnPlane(_target.DrivingVelocity, Vector3.up).magnitude;
            var deltaTime = Time.unscaledDeltaTime;
            if (deltaTime <= 0f)
                return;

            if (SpeedometerSpin && _target.UltraSacredFireActive)
            {
                _needleVelocity = 0f;
                _needleAngle = Mathf.Repeat(_needleAngle - (planarSpeed * 10f * deltaTime), 360f);
                _needleTransform.localEulerAngles = new Vector3(0f, 0f, _needleAngle);
                return;
            }

            var maximumSpeed = Mathf.Max(1f, _target.NormalMaximumSpeed * MaximumSpeedMultiplier);
            var normalizedSpeed = Mathf.Clamp01(planarSpeed / maximumSpeed);
            var angleCeiling = _target.ReserveFireActive ? SacredFireNeedleAngle : MaximumNeedleAngle;
            var targetAngle = Mathf.Lerp(MinimumNeedleAngle, angleCeiling, normalizedSpeed);
            _needleAngle = targetAngle + Mathf.DeltaAngle(targetAngle, _needleAngle);

            _needleAngle = Mathf.SmoothDamp(
                _needleAngle,
                targetAngle,
                ref _needleVelocity,
                NeedleSmoothTime,
                NeedleMaximumSpeed,
                deltaTime);
            _needleAngle = Mathf.Clamp(_needleAngle, SacredFireNeedleAngle, MinimumNeedleAngle);
            _needleTransform.localEulerAngles = new Vector3(0f, 0f, _needleAngle);
        }

        private void UpdatePowerSlideMeter(bool hudVisible)
        {
            if (_powerSlideMeterObject == null || _powerSlideMeterFill == null || _powerSlideMeterFillImage == null)
                return;

            var meterVisible = hudVisible && _target != null;
            if (_powerSlideMeterObject.activeSelf != meterVisible)
                _powerSlideMeterObject.SetActive(meterVisible);
            if (!meterVisible)
                return;

            var timeTrialRevActive = _target.TimeTrialRevMeterActive;
            var meterActive = timeTrialRevActive || _target.PowerSlideBoostMeterActive;
            var charge = timeTrialRevActive
                ? Mathf.Clamp01(_target.TimeTrialRevCharge)
                : meterActive
                    ? Mathf.Clamp01(_target.PowerSlideBoostCharge)
                    : 0f;
            _powerSlideMeterFillImage.fillAmount = charge;
            var powerSlideBand = timeTrialRevActive
                ? SwirlRed
                : !meterActive
                    ? SwirlGreen
                    : _target.PowerSlideBoostWindowExpired
                        ? SwirlGray
                        : _target.PowerSlideBoostReady
                            ? SwirlRed
                            : SwirlGreen;
            ApplySwirl(_powerSlideMeterFillImage, (GaugeSize * (PowerSlideXMax - PowerSlideXMin)) + (2f * MeterBackgroundExpand), powerSlideBand, false, charge);
        }

        private void UpdateReserveMeter(bool hudVisible)
        {
            if (_reserveMeterObject == null || _reserveMeterFill == null || _reserveMeterFillImage == null)
                return;

            var meterVisible = hudVisible && _target != null;
            if (_reserveMeterObject.activeSelf != meterVisible)
                _reserveMeterObject.SetActive(meterVisible);
            if (!meterVisible)
                return;

            var maximum = Mathf.Max(0.01f, _target.ReserveMaximumAmount);
            var normalizedReserves = Mathf.Clamp01(_target.ReserveAmount / maximum);
            _reserveMeterFillImage.fillAmount = normalizedReserves;
            ApplyReserveGradient(_reserveMeterFillImage, (GetGaugeHeight() * (ReserveYMax - ReserveYMin)) + (2f * MeterBackgroundExpand), normalizedReserves);
        }

        private void UpdateJumpMeter(bool hudVisible)
        {
            if (_jumpMeterObject == null || _jumpMeterFill == null || _jumpMeterFillImage == null)
                return;

            var meterVisible = hudVisible && _target != null;
            if (_jumpMeterObject.activeSelf != meterVisible)
                _jumpMeterObject.SetActive(meterVisible);
            if (!meterVisible)
                return;

            var meterActive = _target.JumpMeterActive;
            if (_target.JumpMeterCrashCleared)
            {
                _jumpMeterDisplayedTime = 0f;
                _jumpMeterHoldTimer = 0f;
            }
            else if (meterActive)
            {
                _jumpMeterDisplayedTime = Mathf.Clamp(_target.JumpMeterTime, 0f, JumpMeterMaximumTime);
                _jumpMeterHoldTimer = JumpMeterDisplayDuration;
            }
            else
            {
                if (_jumpMeterWasActive)
                    _jumpMeterHoldTimer = JumpMeterDisplayDuration;

                _jumpMeterHoldTimer = Mathf.Max(0f, _jumpMeterHoldTimer - Time.unscaledDeltaTime);
                if (_jumpMeterHoldTimer <= 0f)
                    _jumpMeterDisplayedTime = 0f;
            }

            _jumpMeterWasActive = meterActive;
            var normalizedTime = Mathf.Clamp01(_jumpMeterDisplayedTime / JumpMeterMaximumTime);
            _jumpMeterFillImage.fillAmount = normalizedTime;
            ApplySwirl(_jumpMeterFillImage, (GetGaugeHeight() * (JumpYMax - JumpYMin)) + (2f * MeterBackgroundExpand), GetJumpMeterSwirlBand(_jumpMeterDisplayedTime, meterActive && _target.FastFallAvailable), true, normalizedTime);
        }

        private static float GetJumpMeterSwirlBand(float time, bool fastFallAvailable)
        {
            if (time >= JumpMeterLargeThreshold)
                return SwirlBlue;
            if (time >= JumpMeterMediumThreshold)
                return SwirlLightBlue;
            if (time >= JumpMeterSmallThreshold)
                return SwirlGreen;
            if (fastFallAvailable || time >= JumpMeterFastFallThreshold)
                return SwirlOrange;
            return SwirlRed;
        }

        private float GetGaugeHeight()
        {
            return _gaugeTexture != null ? GaugeSize * (_gaugeTexture.height / (float)_gaugeTexture.width) : GaugeSize;
        }

        private void ApplyReserveGradient(Image image, float fullHeight, float t)
        {
            if (image == null)
                return;

            if (_reserveSwirlMaterial != null && _reservePalette != null)
            {
                SetPalette(_reserveSwirlMaterial, ref _currentReservePalette, _reservePalette);
                image.color = Color.white;
                return;
            }

            image.color = Color.Lerp(new Color32(232, 83, 5, 255), new Color32(255, 224, 72, 255), Mathf.Clamp01(t));
        }

        private void ApplySwirl(Image image, float fullSize, float band, bool vertical, float fillAmount)
        {
            if (image == null)
                return;

            var material = vertical ? _jumpSwirlMaterial : _powerSlideSwirlMaterial;
            if (material != null)
            {
                var palette = vertical ? GetJumpPalette(band) : GetPowerSlidePalette(band);
                if (palette != null)
                {
                    if (vertical)
                        SetPalette(material, ref _currentJumpPalette, palette);
                    else
                        SetPalette(material, ref _currentPowerSlidePalette, palette);
                    image.color = Color.white;
                    return;
                }
            }

            if (Mathf.Abs(band - SwirlGray) < 0.001f)
                image.color = new Color32(92, 96, 108, 255);
            else if (Mathf.Abs(band - SwirlBlue) < 0.001f)
                image.color = new Color32(31, 97, 239, 255);
            else if (Mathf.Abs(band - SwirlOrange) < 0.001f)
                image.color = new Color32(244, 92, 12, 255);
            else if (Mathf.Abs(band - SwirlLightBlue) < 0.001f)
                image.color = new Color32(19, 204, 232, 255);
            else if (Mathf.Abs(band - SwirlGreen) < 0.001f)
                image.color = new Color32(18, 205, 119, 255);
            else
                image.color = new Color32(235, 25, 20, 255);
        }

        private Texture2D GetPowerSlidePalette(float band)
        {
            if (Mathf.Abs(band - SwirlGray) < 0.001f)
                return _powerSlideGrayPalette;
            if (Mathf.Abs(band - SwirlRed) < 0.001f)
                return _powerSlideRedPalette;
            return _powerSlideGreenPalette;
        }

        private Texture2D GetJumpPalette(float band)
        {
            if (Mathf.Abs(band - SwirlBlue) < 0.001f)
                return _jumpBluePalette;
            if (Mathf.Abs(band - SwirlLightBlue) < 0.001f)
                return _jumpLightBluePalette;
            if (Mathf.Abs(band - SwirlGreen) < 0.001f)
                return _jumpGreenPalette;
            if (Mathf.Abs(band - SwirlOrange) < 0.001f)
                return _jumpOrangePalette;
            return _jumpRedPalette;
        }

        private static void SetPalette(Material material, ref Texture2D currentPalette, Texture2D palette)
        {
            if (material == null || palette == null || currentPalette == palette)
                return;
            currentPalette = palette;
            material.SetTexture("_SwirlPalette", palette);
        }

        internal static bool ShouldDisplay()
        {
            try
            {
                var core = Core.Instance;
                if (core == null)
                    return false;

                var baseModule = core.BaseModule;
                if (baseModule != null && baseModule.IsInGamePaused)
                    return false;

                if (core.IsCorePaused)
                    return false;

                var uiManager = core.UIManager;
                if (uiManager == null)
                    return false;

                var pauseMenu = uiManager.pauseMenu;
                var navigation = uiManager.menuNavigationController;
                if (pauseMenu != null)
                {
                    if (pauseMenu.gameObject.activeInHierarchy)
                        return false;
                    if (navigation != null && navigation.IsMenuPartOfMenuStack(pauseMenu))
                        return false;
                }

                if (uiManager.gameplay == null || uiManager.gameplay.gameplayScreen == null)
                    return false;

                return uiManager.gameplay.gameplayScreen.gameObject.activeInHierarchy;
            }
            catch
            {
                return false;
            }
        }

        private void CreateUi()
        {
            if (_canvasObject != null || _loadAttempted)
                return;

            _loadAttempted = true;
            var shaderBundlePath = ResolveAssetPath(BoostShaderBundleFileName, BoostShaderBundleFileName + ".bundle");
            _gaugeTexture = RevlineCommonAssets.GetTexture("speedometer2-meteronly.png");
            _barsTexture = RevlineCommonAssets.GetTexture("speedometer2-othermeter.png");
            _backTexture = RevlineCommonAssets.GetTexture("speedometer-back.png");
            _needleTexture = RevlineCommonAssets.GetTexture("tachometer-needle.png");
            if (_gaugeTexture == null || _barsTexture == null || _backTexture == null || _needleTexture == null)
            {
                Debug.LogWarning("[Revline] Speedometer textures were not found in the revline-common bundle.");
                return;
            }
            _barsOnlyTexture = RevlineCommonAssets.GetTexture("speedometer2-othermeter-only.png");

            InitializeSwirlShader(shaderBundlePath);
            _meterFillSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.125f, 0.125f), 100f);
            _meterFillSprite.name = "Revline Meter Fill Sprite";

            _canvasObject = new GameObject("Revline Speedometer Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _canvasObject.transform.SetParent(transform, false);
            var canvas = _canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 450;

            var scaler = _canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            var gaugeHeight = GaugeSize * (_gaugeTexture.height / (float)_gaugeTexture.width);
            GaugeRenderedHeight = gaugeHeight;

            _gaugeObject = new GameObject("Speedometer", typeof(RectTransform));
            _gaugeObject.transform.SetParent(_canvasObject.transform, false);
            var gaugeTransform = _gaugeObject.GetComponent<RectTransform>();
            gaugeTransform.anchorMin = new Vector2(1f, 0f);
            gaugeTransform.anchorMax = new Vector2(1f, 0f);
            gaugeTransform.pivot = new Vector2(1f, 0f);
            gaugeTransform.sizeDelta = new Vector2(GaugeSize, gaugeHeight);
            gaugeTransform.anchoredPosition = ScreenOffset;

            var backObject = new GameObject("Speedometer Back", typeof(RectTransform), typeof(RawImage));
            _backObject = backObject;
            backObject.transform.SetParent(_gaugeObject.transform, false);
            var backTransform = backObject.GetComponent<RectTransform>();
            backTransform.anchorMin = Vector2.zero;
            backTransform.anchorMax = Vector2.one;
            backTransform.offsetMin = Vector2.zero;
            backTransform.offsetMax = Vector2.zero;
            var backImage = backObject.GetComponent<RawImage>();
            backImage.texture = _backTexture;
            backImage.color = Color.white;
            backImage.raycastTarget = false;

            var barsObject = new GameObject("Speedometer Bars", typeof(RectTransform), typeof(RawImage));
            barsObject.transform.SetParent(_gaugeObject.transform, false);
            var barsTransform = barsObject.GetComponent<RectTransform>();
            barsTransform.anchorMin = Vector2.zero;
            barsTransform.anchorMax = Vector2.one;
            barsTransform.offsetMin = Vector2.zero;
            barsTransform.offsetMax = Vector2.zero;
            var barsImage = barsObject.GetComponent<RawImage>();
            _barsImage = barsImage;
            barsImage.texture = _barsTexture;
            barsImage.color = Color.white;
            barsImage.raycastTarget = false;

            var arcObject = new GameObject("Speedometer Arc", typeof(RectTransform), typeof(RawImage));
            _arcObject = arcObject;
            arcObject.transform.SetParent(_gaugeObject.transform, false);
            var arcTransform = arcObject.GetComponent<RectTransform>();
            arcTransform.anchorMin = Vector2.zero;
            arcTransform.anchorMax = Vector2.one;
            arcTransform.offsetMin = Vector2.zero;
            arcTransform.offsetMax = Vector2.zero;
            var arcImage = arcObject.GetComponent<RawImage>();
            arcImage.texture = _gaugeTexture;
            arcImage.color = Color.white;
            arcImage.raycastTarget = false;

            var needleObject = new GameObject("Speedometer Hand", typeof(RectTransform), typeof(RawImage));
            needleObject.transform.SetParent(_gaugeObject.transform, false);
            _needleTransform = needleObject.GetComponent<RectTransform>();
            _needleTransform.anchorMin = new Vector2(0.4868f, 0.4069f);
            _needleTransform.anchorMax = new Vector2(0.4868f, 0.4069f);
            _needleTransform.pivot = new Vector2(0.5f, 0.162f);
            var gaugeScale = GaugeSize / (float)_gaugeTexture.width;
            _needleTransform.sizeDelta = new Vector2(
                _needleTexture.width * gaugeScale,
                _needleTexture.height * gaugeScale);
            _needleTransform.anchoredPosition = Vector2.zero;

            var needleImage = needleObject.GetComponent<RawImage>();
            needleImage.texture = _needleTexture;
            needleImage.color = Color.white;
            needleImage.raycastTarget = false;

            CreatePowerSlideMeter();
            CreateReserveMeter();
            CreateJumpMeter();
            var barsIndex = barsObject.transform.GetSiblingIndex();
            _powerSlideMeterObject.transform.SetSiblingIndex(barsIndex);
            _reserveMeterObject.transform.SetSiblingIndex(barsIndex + 1);
            _jumpMeterObject.transform.SetSiblingIndex(barsIndex + 2);
            CreateBoostCounter();
            CreateTrackProgress();
            CreateDebugItemMenu();
            CreateDebugStatusText();

            _needleAngle = MinimumNeedleAngle;
            _needleTransform.localEulerAngles = new Vector3(0f, 0f, _needleAngle);
            ApplyLayout();
            _gaugeObject.SetActive(_target != null);

        }

        private void CreateBoostCounter()
        {
            _boostCounterRoot = new GameObject("Boost Counter", typeof(RectTransform));
            _boostCounterRoot.transform.SetParent(_gaugeObject.transform, false);
            var rootTransform = _boostCounterRoot.GetComponent<RectTransform>();
            rootTransform.anchorMin = new Vector2(BoostCounterXMin, BoostCounterYMin);
            rootTransform.anchorMax = new Vector2(BoostCounterXMax, BoostCounterYMax);
            rootTransform.offsetMin = Vector2.zero;
            rootTransform.offsetMax = Vector2.zero;

            var hudFont = GetHudFont();
            var textObject = new GameObject("Boost Counter Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(RevlineOutlinedText));
            textObject.transform.SetParent(_boostCounterRoot.transform, false);
            var textTransform = textObject.GetComponent<RectTransform>();
            textTransform.anchorMin = Vector2.zero;
            textTransform.anchorMax = Vector2.one;
            textTransform.offsetMin = new Vector2(-3f, 0f);
            textTransform.offsetMax = new Vector2(-3f, 0f);

            var outlinedText = textObject.GetComponent<RevlineOutlinedText>();
            _boostCounterText = outlinedText;
            if (hudFont != null)
                _boostCounterText.font = hudFont;
            _boostCounterText.fontSize = 20f;
            _boostCounterText.characterSpacing = 2f;
            _boostCounterText.alignment = TextAlignmentOptions.Right;
            _boostCounterText.color = Color.white;
            _boostCounterText.text = FormatBoostCounter(0);
            _boostCounterText.enableWordWrapping = false;
            _boostCounterText.raycastTarget = false;
            outlinedText.SetOutline(2.6f, new Vector2(3f, -4f));

            _boostCounterRoot.SetActive(_target != null);

        }

        private void UpdateBoostCounter(bool hudVisible)
        {
            if (_boostCounterText == null || _boostCounterRoot == null)
                return;

            var visible = hudVisible && _target != null;
            if (_boostCounterRoot.activeSelf != visible)
                _boostCounterRoot.SetActive(visible);
            if (!visible)
                return;

            var value = FormatBoostCounter(_target.TotalPowerSlideBoostCount);
            _boostCounterText.text = value;
        }

        private static string FormatBoostCounter(int boostCount)
        {
            var digits = boostCount.ToString();
            var builder = new System.Text.StringBuilder(32 + (digits.Length * 24));
            builder.Append("<mspace=0.78em><size=65%>x</size></mspace><space=0.1em>");
            for (var i = 0; i < digits.Length; i++)
            {
                if (i > 0)
                    builder.Append("<space=0.2em>");
                builder.Append("<mspace=0.78em>").Append(digits[i]).Append("</mspace>");
            }
            return builder.ToString();
        }

        private void CreateTrackProgress()
        {
            var textObject = new GameObject("Track Progress", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(_canvasObject.transform, false);
            var textTransform = textObject.GetComponent<RectTransform>();
            textTransform.anchorMin = new Vector2(0.5f, 1f);
            textTransform.anchorMax = new Vector2(0.5f, 1f);
            textTransform.pivot = new Vector2(0.5f, 1f);
            textTransform.sizeDelta = new Vector2(700f, 100f);
            textTransform.anchoredPosition = new Vector2(0f, -24f);

            _trackProgressText = textObject.GetComponent<TextMeshProUGUI>();
            var debugFont = GetDebugTrackFont();
            if (debugFont != null)
                _trackProgressText.font = debugFont;
            _trackProgressText.fontSize = 24f;
            _trackProgressText.alignment = TextAlignmentOptions.Top;
            _trackProgressText.color = Color.white;
            _trackProgressText.enableWordWrapping = false;
            _trackProgressText.raycastTarget = false;
            _trackProgressText.outlineColor = new Color32(0, 0, 0, 235);
            _trackProgressText.outlineWidth = 0.2f;
            _trackProgressText.gameObject.SetActive(false);

        }

        private static bool IsCurrentStageTestMap()
        {
            var core = Core.Instance;
            if (core == null || core.BaseModule == null)
                return false;
            var stage = (int)core.BaseModule.CurrentStage;
            if (stage == _testMapStage)
                return _testMapActive;
            _testMapStage = stage;
            _testMapActive = false;
            try
            {
                var databaseType = Type.GetType("MapStation.Plugin.MapDatabase, MapStation.Plugin");
                var database = databaseType?.GetField("Instance")?.GetValue(null);
                var maps = databaseType?.GetField("maps")?.GetValue(database) as System.Collections.IDictionary;
                var entry = maps != null && maps.Contains(core.BaseModule.CurrentStage) ? maps[core.BaseModule.CurrentStage] : null;
                var source = entry?.GetType().GetField("source")?.GetValue(entry);
                _testMapActive = source != null && source.ToString() == "TestMaps";
            }
            catch
            {
                _testMapActive = false;
            }
            return _testMapActive;
        }

        private void UpdateTrackProgress()
        {
            if (_trackProgressText == null)
                return;

            var visible = DebugTrackProgress && _target != null && ShouldDisplay();
            if (_trackProgressText.gameObject.activeSelf != visible)
                _trackProgressText.gameObject.SetActive(visible);
            if (!visible)
                return;

            // need to make it easier to debug splines, rn online solo races are the only way
            var splinePoint = CarController.TimeTrialActive || CarController.OnlineRaceActive ? _target.CurrentRaceSplinePoint : "In Free Roam";
            _trackProgressText.text = "Checkpoint: " + _target.CurrentCheckpointFlag + "\nSegment: " + _target.CurrentTrackSegment + "\nSpline: " + splinePoint;
        
        }

        private void CreateDebugItemMenu()
        {
            var textObject = new GameObject("Debug Item Menu", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(_canvasObject.transform, false);
            var textTransform = textObject.GetComponent<RectTransform>();
            textTransform.anchorMin = new Vector2(0.5f, 1f);
            textTransform.anchorMax = new Vector2(0.5f, 1f);
            textTransform.pivot = new Vector2(0.5f, 1f);
            textTransform.sizeDelta = new Vector2(700f, 36f);
            textTransform.anchoredPosition = new Vector2(0f, -112f);

            _debugItemText = textObject.GetComponent<TextMeshProUGUI>();
            var debugFont = GetDebugTrackFont();
            if (debugFont != null)
                _debugItemText.font = debugFont;
            _debugItemText.fontSize = 24f;
            _debugItemText.alignment = TextAlignmentOptions.Top;
            _debugItemText.color = Color.white;
            _debugItemText.enableWordWrapping = false;
            _debugItemText.raycastTarget = false;
            _debugItemText.outlineColor = new Color32(0, 0, 0, 235);
            _debugItemText.outlineWidth = 0.2f;
            _debugItemText.gameObject.SetActive(false);
        }

        private void UpdateDebugItemMenu()
        {
            if (_debugItemText == null)
                return;

            var visible = _debugItemMenuVisible && _target != null && ShouldDisplay();
            if (_debugItemText.gameObject.activeSelf != visible)
                _debugItemText.gameObject.SetActive(visible);
            if (!visible)
                return;

            _debugItemText.text = "Item: " + _debugItemName;
        }

        private void CreateDebugStatusText()
        {
            var textObject = new GameObject("Debug Status", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(_canvasObject.transform, false);
            var textTransform = textObject.GetComponent<RectTransform>();
            textTransform.anchorMin = new Vector2(0.5f, 1f);
            textTransform.anchorMax = new Vector2(0.5f, 1f);
            textTransform.pivot = new Vector2(0.5f, 1f);
            textTransform.sizeDelta = new Vector2(700f, 36f);
            textTransform.anchoredPosition = new Vector2(0f, -148f);

            _debugStatusText = textObject.GetComponent<TextMeshProUGUI>();
            var debugFont = GetDebugTrackFont();
            if (debugFont != null)
                _debugStatusText.font = debugFont;
            _debugStatusText.fontSize = 24f;
            _debugStatusText.alignment = TextAlignmentOptions.Top;
            _debugStatusText.color = Color.white;
            _debugStatusText.enableWordWrapping = false;
            _debugStatusText.raycastTarget = false;
            _debugStatusText.outlineColor = new Color32(0, 0, 0, 235);
            _debugStatusText.outlineWidth = 0.2f;
            _debugStatusText.gameObject.SetActive(false);
        }

        private void UpdateDebugStatusText()
        {
            if (_debugStatusText == null)
                return;

            var visible = !string.IsNullOrEmpty(_debugStatus) && _target != null && ShouldDisplay();
            if (_debugStatusText.gameObject.activeSelf != visible)
                _debugStatusText.gameObject.SetActive(visible);
            if (visible && _debugStatusText.text != _debugStatus)
                _debugStatusText.text = _debugStatus;
        }

        public static void SetDebugStatus(string status)
        {
            if (Instance == null)
                return;

            Instance._debugStatus = status ?? string.Empty;
            Instance.UpdateDebugStatusText();
        }

        public static bool DebugItemMenuVisible => Instance != null && Instance._debugItemMenuVisible;
        public static string DebugItemMenuName => Instance != null ? Instance._debugItemName : string.Empty;

        public static void SetDebugItemMenu(bool visible, string itemName)
        {
            if (Instance == null)
                return;

            Instance._debugItemMenuVisible = visible;
            Instance._debugItemName = itemName ?? string.Empty;
            Instance.UpdateDebugItemMenu();
        }

        private void CreatePowerSlideMeter()
        {
            _powerSlideMeterObject = new GameObject("Powerslide Boost Meter", typeof(RectTransform));
            _powerSlideMeterObject.transform.SetParent(_gaugeObject.transform, false);
            var meterTransform = _powerSlideMeterObject.GetComponent<RectTransform>();
            meterTransform.anchorMin = new Vector2(PowerSlideXMin, PowerSlideYMin);
            meterTransform.anchorMax = new Vector2(PowerSlideXMax, PowerSlideYMax);
            meterTransform.offsetMin = new Vector2(-MeterBackgroundExpand, -MeterBackgroundExpand);
            meterTransform.offsetMax = new Vector2(MeterBackgroundExpand, MeterBackgroundExpand);

            var backgroundObject = new GameObject("Meter Background", typeof(RectTransform), typeof(RawImage));
            backgroundObject.transform.SetParent(_powerSlideMeterObject.transform, false);
            var backgroundTransform = backgroundObject.GetComponent<RectTransform>();
            backgroundTransform.anchorMin = Vector2.zero;
            backgroundTransform.anchorMax = Vector2.one;
            backgroundTransform.offsetMin = Vector2.zero;
            backgroundTransform.offsetMax = Vector2.zero;
            var backgroundImage = backgroundObject.GetComponent<RawImage>();
            backgroundImage.texture = Texture2D.whiteTexture;
            backgroundImage.color = new Color(0.12f, 0.12f, 0.14f, 0.68f);
            backgroundImage.raycastTarget = false;

            var fillObject = new GameObject("Meter Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(_powerSlideMeterObject.transform, false);
            _powerSlideMeterFill = fillObject.GetComponent<RectTransform>();
            _powerSlideMeterFill.anchorMin = Vector2.zero;
            _powerSlideMeterFill.anchorMax = Vector2.one;
            _powerSlideMeterFill.offsetMin = Vector2.zero;
            _powerSlideMeterFill.offsetMax = Vector2.zero;
            _powerSlideMeterFillImage = fillObject.GetComponent<Image>();
            _powerSlideMeterFillImage.sprite = _meterFillSprite;
            _powerSlideMeterFillImage.type = Image.Type.Filled;
            _powerSlideMeterFillImage.fillMethod = Image.FillMethod.Horizontal;
            _powerSlideMeterFillImage.fillOrigin = (int)Image.OriginHorizontal.Right;
            _powerSlideMeterFillImage.fillAmount = 0f;
            _powerSlideMeterFillImage.material = _powerSlideSwirlMaterial;
            _powerSlideMeterFillImage.raycastTarget = false;

            if (NotchDebug)
            {
                var thresholdObject = new GameObject("Ready Threshold", typeof(RectTransform), typeof(RawImage));
                thresholdObject.transform.SetParent(_powerSlideMeterObject.transform, false);
                var thresholdTransform = thresholdObject.GetComponent<RectTransform>();
                thresholdTransform.anchorMin = new Vector2(0.5f, 0f);
                thresholdTransform.anchorMax = new Vector2(0.5f, 1f);
                thresholdTransform.pivot = new Vector2(0.125f, 0.125f);
                thresholdTransform.sizeDelta = new Vector2(2f, 0f);
                thresholdTransform.anchoredPosition = Vector2.zero;
                var thresholdImage = thresholdObject.GetComponent<RawImage>();
                thresholdImage.texture = Texture2D.whiteTexture;
                thresholdImage.color = new Color(0f, 0f, 0f, 0.72f);
                thresholdImage.raycastTarget = false;
            }

            _powerSlideMeterObject.SetActive(_target != null);

        }

        private void CreateReserveMeter()
        {
            _reserveMeterObject = new GameObject("Reserves Meter", typeof(RectTransform));
            _reserveMeterObject.transform.SetParent(_gaugeObject.transform, false);
            var meterTransform = _reserveMeterObject.GetComponent<RectTransform>();
            meterTransform.anchorMin = new Vector2(ReserveXMin, ReserveYMin);
            meterTransform.anchorMax = new Vector2(ReserveXMax, ReserveYMax);
            meterTransform.offsetMin = new Vector2(-MeterBackgroundExpand, -MeterBackgroundExpand);
            meterTransform.offsetMax = new Vector2(MeterBackgroundExpand, MeterBackgroundExpand);

            var backgroundObject = new GameObject("Reserves Background", typeof(RectTransform), typeof(RawImage));
            backgroundObject.transform.SetParent(_reserveMeterObject.transform, false);
            var backgroundTransform = backgroundObject.GetComponent<RectTransform>();
            backgroundTransform.anchorMin = Vector2.zero;
            backgroundTransform.anchorMax = Vector2.one;
            backgroundTransform.offsetMin = Vector2.zero;
            backgroundTransform.offsetMax = Vector2.zero;
            var backgroundImage = backgroundObject.GetComponent<RawImage>();
            backgroundImage.texture = Texture2D.whiteTexture;
            backgroundImage.color = new Color(0.12f, 0.12f, 0.14f, 0.68f);
            backgroundImage.raycastTarget = false;

            var fillObject = new GameObject("Reserves Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(_reserveMeterObject.transform, false);
            _reserveMeterFill = fillObject.GetComponent<RectTransform>();
            _reserveMeterFill.anchorMin = Vector2.zero;
            _reserveMeterFill.anchorMax = Vector2.one;
            _reserveMeterFill.offsetMin = Vector2.zero;
            _reserveMeterFill.offsetMax = Vector2.zero;
            _reserveMeterFillImage = fillObject.GetComponent<Image>();
            _reserveMeterFillImage.sprite = _meterFillSprite;
            _reserveMeterFillImage.type = Image.Type.Filled;
            _reserveMeterFillImage.fillMethod = Image.FillMethod.Vertical;
            _reserveMeterFillImage.fillOrigin = (int)Image.OriginVertical.Bottom;
            _reserveMeterFillImage.fillAmount = 0f;
            _reserveMeterFillImage.material = _reserveSwirlMaterial;
            _reserveMeterFillImage.raycastTarget = false;

            _reserveMeterObject.SetActive(_target != null);

        }


        private void CreateJumpMeter()
        {
            _jumpMeterObject = new GameObject("Jump Meter", typeof(RectTransform));
            _jumpMeterObject.transform.SetParent(_gaugeObject.transform, false);
            var meterTransform = _jumpMeterObject.GetComponent<RectTransform>();
            meterTransform.anchorMin = new Vector2(JumpXMin, JumpYMin);
            meterTransform.anchorMax = new Vector2(JumpXMax, JumpYMax);
            meterTransform.offsetMin = new Vector2(-MeterBackgroundExpand, -MeterBackgroundExpand);
            meterTransform.offsetMax = new Vector2(MeterBackgroundExpand, MeterBackgroundExpand);

            var backgroundObject = new GameObject("Jump Meter Background", typeof(RectTransform), typeof(RawImage));
            backgroundObject.transform.SetParent(_jumpMeterObject.transform, false);
            var backgroundTransform = backgroundObject.GetComponent<RectTransform>();
            backgroundTransform.anchorMin = Vector2.zero;
            backgroundTransform.anchorMax = Vector2.one;
            backgroundTransform.offsetMin = Vector2.zero;
            backgroundTransform.offsetMax = Vector2.zero;
            var backgroundImage = backgroundObject.GetComponent<RawImage>();
            backgroundImage.texture = Texture2D.whiteTexture;
            backgroundImage.color = new Color(0.12f, 0.12f, 0.14f, 0.68f);
            backgroundImage.raycastTarget = false;

            var fillObject = new GameObject("Jump Meter Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(_jumpMeterObject.transform, false);
            _jumpMeterFill = fillObject.GetComponent<RectTransform>();
            _jumpMeterFill.anchorMin = Vector2.zero;
            _jumpMeterFill.anchorMax = Vector2.one;
            _jumpMeterFill.offsetMin = Vector2.zero;
            _jumpMeterFill.offsetMax = Vector2.zero;
            _jumpMeterFillImage = fillObject.GetComponent<Image>();
            _jumpMeterFillImage.sprite = _meterFillSprite;
            _jumpMeterFillImage.type = Image.Type.Filled;
            _jumpMeterFillImage.fillMethod = Image.FillMethod.Vertical;
            _jumpMeterFillImage.fillOrigin = (int)Image.OriginVertical.Bottom;
            _jumpMeterFillImage.fillAmount = 0f;
            _jumpMeterFillImage.material = _jumpSwirlMaterial;
            _jumpMeterFillImage.raycastTarget = false;

            if (NotchDebug)
            {
                CreateJumpMeterThreshold(_jumpMeterObject.transform, JumpMeterSmallThreshold / JumpMeterMaximumTime);
                CreateJumpMeterThreshold(_jumpMeterObject.transform, JumpMeterMediumThreshold / JumpMeterMaximumTime);
                CreateJumpMeterThreshold(_jumpMeterObject.transform, JumpMeterLargeThreshold / JumpMeterMaximumTime);
            }

            _jumpMeterObject.SetActive(_target != null);

        }

        private static void CreateJumpMeterThreshold(Transform parent, float normalizedHeight)
        {
            var thresholdObject = new GameObject("Jump Meter Threshold", typeof(RectTransform), typeof(RawImage));
            thresholdObject.transform.SetParent(parent, false);
            var thresholdTransform = thresholdObject.GetComponent<RectTransform>();
            thresholdTransform.anchorMin = new Vector2(0f, normalizedHeight);
            thresholdTransform.anchorMax = new Vector2(1f, normalizedHeight);
            thresholdTransform.pivot = new Vector2(0.125f, 0.125f);
            thresholdTransform.sizeDelta = new Vector2(0f, 2f);
            thresholdTransform.anchoredPosition = Vector2.zero;
            var thresholdImage = thresholdObject.GetComponent<RawImage>();
            thresholdImage.texture = Texture2D.whiteTexture;
            thresholdImage.color = new Color(0f, 0f, 0f, 0.8f);
            thresholdImage.raycastTarget = false;
        }

        private void InitializeSwirlShader(string bundlePath)
        {
            LoadBoostShader(bundlePath);
            var shader = LoadSwirlUiShader();
            if (shader == null)
                return;

            _powerSlideGreenPalette = CreatePalette("Revline Powerslide Green Palette", new Color32(13, 82, 59, 255), new Color32(18, 194, 143, 255), new Color32(137, 226, 24, 255), new Color32(18, 194, 143, 255));
            _powerSlideRedPalette = CreatePalette("Revline Powerslide Red Palette", new Color32(121, 8, 8, 255), new Color32(244, 33, 22, 255), new Color32(255, 154, 19, 255), new Color32(244, 33, 22, 255));
            _powerSlideGrayPalette = CreatePalette("Revline Powerslide Gray Palette", new Color32(38, 39, 45, 255), new Color32(92, 96, 108, 255), new Color32(155, 160, 171, 255), new Color32(92, 96, 108, 255));
            _reservePalette = CreatePalette("Revline Reserves Palette", new Color32(116, 32, 4, 255), new Color32(232, 83, 5, 255), new Color32(255, 166, 12, 255), new Color32(255, 224, 72, 255), new Color32(255, 166, 12, 255), new Color32(232, 83, 5, 255));
            _jumpRedPalette = CreatePalette("Revline Jump Red Palette", new Color32(111, 7, 8, 255), new Color32(235, 25, 20, 255), new Color32(255, 106, 12, 255), new Color32(235, 25, 20, 255));
            _jumpOrangePalette = CreatePalette("Revline Jump Orange Palette", new Color32(116, 32, 4, 255), new Color32(244, 92, 12, 255), new Color32(255, 184, 30, 255), new Color32(244, 92, 12, 255));
            _jumpGreenPalette = CreatePalette("Revline Jump Green Palette", new Color32(8, 84, 52, 255), new Color32(18, 205, 119, 255), new Color32(137, 230, 22, 255), new Color32(18, 205, 119, 255));
            _jumpLightBluePalette = CreatePalette("Revline Jump Light Blue Palette", new Color32(7, 83, 116, 255), new Color32(19, 204, 232, 255), new Color32(124, 242, 255, 255), new Color32(19, 204, 232, 255));
            _jumpBluePalette = CreatePalette("Revline Jump Blue Palette", new Color32(10, 34, 116, 255), new Color32(31, 97, 239, 255), new Color32(94, 207, 255, 255), new Color32(31, 97, 239, 255));

            var powerSlideWidth = (GaugeSize * (PowerSlideXMax - PowerSlideXMin)) + (2f * MeterBackgroundExpand);
            var powerSlideHeight = (GetGaugeHeight() * (PowerSlideYMax - PowerSlideYMin)) + (2f * MeterBackgroundExpand);
            var powerSlideAspect = powerSlideHeight > 0f ? powerSlideWidth / powerSlideHeight : 1f;
            _powerSlideSwirlMaterial = CreateSwirlMaterial(shader, "Revline Powerslide Swirl Material", new Vector2(0.125f * powerSlideAspect, 0.125f));
            _reserveSwirlMaterial = CreateSwirlMaterial(shader, "Revline Reserves Swirl Material", new Vector2(0.125f, 0.125f));
            _jumpSwirlMaterial = CreateSwirlMaterial(shader, "Revline Jump Swirl Material", new Vector2(0.125f, 0.125f));

        }

        private static Shader LoadBoostShader(string bundlePath)
        {
            if (_boostShader != null || _boostShaderLoadAttempted)
                return _boostShader;

            _boostShaderLoadAttempted = true;
            if (string.IsNullOrEmpty(bundlePath) || !File.Exists(bundlePath))
            {
                Debug.LogWarning("[Revline] Shader bundle was not found in assets/gfx: " + BoostShaderBundleFileName);
                return null;
            }

            try
            {
                _boostShaderBundle = AssetBundle.LoadFromFile(bundlePath);
                if (_boostShaderBundle == null)
                {
                    Debug.LogWarning("[Revline] Failed to load shader bundle: " + bundlePath);
                    return null;
                }

                _boostShader = _boostShaderBundle.LoadAsset<Shader>("assets/revline/shaders/revlineboostpad.shader");
                if (_boostShader == null)
                {
                    var shaders = _boostShaderBundle.LoadAllAssets<Shader>();
                    for (var index = 0; index < shaders.Length; index++)
                    {
                        if (shaders[index] != null && shaders[index].name == BoostShaderName)
                        {
                            _boostShader = shaders[index];
                            break;
                        }
                    }
                }

                if (_boostShader == null)
                    Debug.LogWarning("[Revline] Shader bundle does not contain " + BoostShaderName + ".");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Revline] Failed to load Revline shader bundle: " + exception.Message);
                _boostShader = null;
            }

            return _boostShader;
        }

        public static Material GetPlateShadowMaterial()
        {
            if (_plateShadowMaterial == null && LoadSwirlUiShader() != null)
                _plateShadowMaterial = new Material(_swirlUiShader) { name = "Revline UI Plate Shadow Material" };
            return _plateShadowMaterial;
        }

        private static Shader LoadSwirlUiShader()
        {
            if (_swirlUiShader != null || LoadBoostShader(ResolveAssetPath(BoostShaderBundleFileName, BoostShaderBundleFileName + ".bundle")) == null)
                return _swirlUiShader;
            var shaders = _boostShaderBundle.LoadAllAssets<Shader>();
            for (var index = 0; index < shaders.Length; index++)
            {
                if (shaders[index] != null && shaders[index].name == SwirlUiShaderName)
                    _swirlUiShader = shaders[index];
            }
            return _swirlUiShader;
        }

        public static Material GetColorSwirlMaterial(Color32 color)
        {
            var key = ((uint)color.r << 24) | ((uint)color.g << 16) | ((uint)color.b << 8) | color.a;
            if (_colorSwirlMaterials.TryGetValue(key, out var cachedMaterial) && cachedMaterial != null)
                return cachedMaterial;

            var shader = LoadSwirlUiShader();
            if (shader == null)
                return null;

            var dark = BlendColor(color, new Color32(0, 0, 0, color.a), 0.42f);
            var light = BlendColor(color, new Color32(255, 255, 255, color.a), 0.30f);
            var palette = CreatePalette("Revline UI Ink Palette " + key, dark, color, light, color);
            var material = CreateSwirlMaterial(shader, "Revline UI Ink Material " + key, new Vector2(0.125f, 0.125f));
            if (material == null)
            {
                UnityEngine.Object.Destroy(palette);
                return null;
            }

            material.SetTexture("_SwirlPalette", palette);
            _colorSwirlPalettes[key] = palette;
            _colorSwirlMaterials[key] = material;
            return material;
        }

        public static Material CreatePaletteSwirlMaterial(string name, Vector2 tiling, params Color32[] colors)
        {
            var shader = LoadBoostShader(ResolveAssetPath(BoostShaderBundleFileName, BoostShaderBundleFileName + ".bundle"));
            var material = CreateSwirlMaterial(shader, name, tiling);
            if (material != null)
                material.SetTexture("_SwirlPalette", CreatePalette(name + " Palette", colors));
            return material;
        }

        private static Color32 BlendColor(Color32 from, Color32 to, float t)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(from.r, to.r, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(from.g, to.g, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(from.b, to.b, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(from.a, to.a, t)));
        }

        private static Material CreateSwirlMaterial(Shader shader, string name, Vector2 tiling)
        {
            if (shader == null)
                return null;

            var material = new Material(shader);
            material.name = name;
            material.SetFloat("_SwirlStrength", 1.25f);
            material.SetVector("_SwirlTiling", new Vector4(tiling.x, tiling.y, 0f, 0f));
            material.SetFloat("_SwirlSpeed", 1f);
            material.SetFloat("_SwirlEmit", 1f);
            material.SetFloat("_AdditiveTextureAmount", 0f);
            return material;
        }

        private static Texture2D CreatePalette(string name, params Color32[] colors)
        {
            const int width = 64;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.name = name;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var colorIndex = Mathf.Min(colors.Length - 1, x * colors.Length / width);
                    pixels[(y * width) + x] = colors[colorIndex];
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static TMP_FontAsset GetDebugTrackFont()
        {
            if (_debugTrackFontLoadAttempted)
                return _debugTrackFont;
            _debugTrackFontLoadAttempted = true;
            try
            {
                var fontPath = ResolveFontPath(
                    "2051PLASTIC-ALP51.otf",
                    "2051PLASTIC-ALP51.ttf");
                if (fontPath == null)
                    return null;
                var sourceFont = new Font(fontPath);
                if (sourceFont == null)
                    return null;
                _debugTrackFont = TMP_FontAsset.CreateFontAsset(sourceFont);
                if (_debugTrackFont != null)
                    _debugTrackFont.name = "2051PLASTIC-ALP51";
            }
            catch
            {
                _debugTrackFont = null;
            }
            return _debugTrackFont;
        }

        public static TMP_FontAsset GetHudFont()
        {
            if (_hudFontLoadAttempted)
                return _hudFont;
            _hudFontLoadAttempted = true;
            try
            {
                var fontPath = ResolveFontPath(
                    "2051PLASTIC-ALP50.otf",
                    "2051PLASTIC-ALP50.ttf",
                    "2051PLASTIC-ALP51.otf",
                    "2051PLASTIC-ALP51.ttf");
                if (fontPath == null)
                    return null;
                var sourceFont = new Font(fontPath);
                if (sourceFont == null)
                    return null;
                _hudFont = RevlineTextOutline.CreateFontAsset(sourceFont);
                if (_hudFont != null)
                    _hudFont.name = Path.GetFileNameWithoutExtension(fontPath);
            }
            catch
            {
                _hudFont = null;
            }
            return _hudFont;
        }

        private static string ResolveFontPath(params string[] fileNames)
        {
            var directories = new List<string>();
            var assemblyDirectory = Path.GetDirectoryName(typeof(CarSpeedometerHud).Assembly.Location);
            if (!string.IsNullOrEmpty(assemblyDirectory))
                directories.Add(Path.Combine(assemblyDirectory, "assets", "fonts"));
            if (!string.IsNullOrEmpty(Paths.PluginPath))
                directories.Add(Path.Combine(Paths.PluginPath, "assets", "fonts"));

            foreach (var directory in directories)
            {
                foreach (var fileName in fileNames)
                {
                    var candidate = Path.Combine(directory, fileName);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            return null;
        }

        internal static Texture2D LoadTexture(string path, string name, TextureWrapMode wrapModeU = TextureWrapMode.Clamp, TextureWrapMode wrapModeV = TextureWrapMode.Clamp)
        {
            try
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(File.ReadAllBytes(path), true))
                {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                texture.name = name;
                texture.wrapModeU = wrapModeU;
                texture.wrapModeV = wrapModeV;
                texture.filterMode = FilterMode.Bilinear;
                return texture;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Revline] Failed to load speedometer asset: " + exception.Message);
                return null;
            }
        }

        private static string ResolveAssetPath(params string[] fileNames)
        {
            var directories = new List<string>();
            var assemblyDirectory = Path.GetDirectoryName(typeof(CarController).Assembly.Location);
            if (!string.IsNullOrEmpty(assemblyDirectory))
                directories.Add(Path.Combine(assemblyDirectory, "assets", "gfx"));
            if (!string.IsNullOrEmpty(Paths.PluginPath))
                directories.Add(Path.Combine(Paths.PluginPath, "assets", "gfx"));

            foreach (var directory in directories)
            {
                foreach (var fileName in fileNames)
                {
                    var candidate = Path.Combine(directory, fileName);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            var gfxRoot = string.IsNullOrEmpty(Paths.PluginPath) ? null : Path.Combine(Paths.PluginPath, "assets", "gfx");
            if (string.IsNullOrEmpty(gfxRoot) || !Directory.Exists(gfxRoot))
                return null;

            foreach (var fileName in fileNames)
            {
                try
                {
                    var matches = Directory.GetFiles(gfxRoot, fileName, SearchOption.AllDirectories);
                    if (matches.Length > 0)
                        return matches[0];
                }
                catch
                {
                }
            }

            return null;
        }

        private static void DestroyPalette(Texture2D texture)
        {
            if (texture != null)
                Destroy(texture);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_powerSlideSwirlMaterial != null)
                Destroy(_powerSlideSwirlMaterial);
            if (_reserveSwirlMaterial != null)
                Destroy(_reserveSwirlMaterial);
            if (_jumpSwirlMaterial != null)
                Destroy(_jumpSwirlMaterial);
            if (_meterFillSprite != null)
                Destroy(_meterFillSprite);

            DestroyPalette(_powerSlideGreenPalette);
            DestroyPalette(_powerSlideRedPalette);
            DestroyPalette(_powerSlideGrayPalette);
            DestroyPalette(_reservePalette);
            DestroyPalette(_jumpRedPalette);
            DestroyPalette(_jumpOrangePalette);
            DestroyPalette(_jumpGreenPalette);
            DestroyPalette(_jumpLightBluePalette);
            DestroyPalette(_jumpBluePalette);

        }

    }
}
#endif
