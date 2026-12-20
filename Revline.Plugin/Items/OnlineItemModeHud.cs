using Reptile;
using Revline.AllCityNetwork;
using Revline.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    internal sealed class OnlineItemModeHud : MonoBehaviour
    {
        internal enum ItemMode
        {
            Speed,
            Attack,
            Trap,
            Defense
        }

        private const float StickThreshold = 0.62f;
        private const float StickReleaseThreshold = 0.32f;
        private const float TextLeft = 26f;
        private const float TextTop = -188f;
        private const float TextSize = 31.25f;
        private const float ModeValueGapEm = 0.46f;
        private const float ModeHideDuration = 0.045f;
        private const float ModePopDuration = 0.075f;
        private static OnlineItemModeHud _instance;
        private Canvas _canvas;
        private TextMeshProUGUI _modeLabelText;
        private TextMeshProUGUI _modeValueText;
        private ItemMode _mode = ItemMode.Speed;
        private bool _stickLatched;
        private bool _raceWasActive;
        private int _modeAnimationPhase;
        private float _modeAnimationTimer;
        private AudioClip _modeSelectSfxClip;
        private AudioSource _modeSelectSfxSource;
        private EngineType _displayedEngine = (EngineType)(-1);

        internal static void Initialize()
        {
            if (_instance != null)
                return;
            var gameObject = new GameObject("Revline Online Item Mode HUD");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<OnlineItemModeHud>();
            _instance._modeSelectSfxClip = RevlineSfx.Get("itemmodeselect");
        }

        private void Update()
        {
            var manager = OnlineRaceManager.Instance;
            var raceActive = manager != null && manager.RaceActive;
            var timeTrialActive = TimeTrialManager.IsTimeTrialSessionActive;
            if (!raceActive && !timeTrialActive)
            {
                _raceWasActive = false;
                _stickLatched = false;
                _modeAnimationPhase = 0;
                _modeAnimationTimer = 0f;
                SetVisible(false);
                return;
            }

            if (!_raceWasActive)
            {
                _raceWasActive = true;
                _mode = ItemMode.Speed;
                _stickLatched = false;
                _modeAnimationPhase = 0;
                _modeAnimationTimer = 0f;
                UpdateModeText();
                SetModeValueVisual(1f, 1f);
            }

            CreateUi();
            var visible = RacerPortraitHud.ShouldDisplayPortraitUi() && !CarSpeedometerHud.DebugHudHidden;
            SetVisible(visible);
            if (!visible || CarSpeedometerHud.DebugItemMenuVisible)
                return;

            if (Plugin.UseRandomItems || timeTrialActive)
            {
                if (_modeAnimationPhase != 0)
                {
                    _modeAnimationPhase = 0;
                    _modeAnimationTimer = 0f;
                    SetModeValueVisual(1f, 1f);
                }
                UpdateModeText();
                return;
            }

            UpdateModeAnimation();
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                SetMode(ItemMode.Speed);
                return;
            }
            if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                SetMode(ItemMode.Attack);
                return;
            }
            if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                SetMode(ItemMode.Trap);
                return;
            }
            if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                SetMode(ItemMode.Defense);
                return;
            }

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var stick = car != null ? car.ItemModeSelectionAxis : Vector2.zero;
            if (_stickLatched)
            {
                if (stick.magnitude <= StickReleaseThreshold)
                    _stickLatched = false;
                return;
            }

            if (stick.magnitude < StickThreshold)
                return;

            if (Mathf.Abs(stick.x) > Mathf.Abs(stick.y))
                SetMode(stick.x < 0f ? ItemMode.Attack : ItemMode.Trap);
            else
                SetMode(stick.y > 0f ? ItemMode.Speed : ItemMode.Defense);
            _stickLatched = true;
        }

        private void SetMode(ItemMode mode)
        {
            _mode = mode;
            _modeAnimationPhase = 1;
            _modeAnimationTimer = 0f;
            PlayModeSelectSfx();
        }

        private void CreateModeSelectSfx()
        {
            if (_modeSelectSfxSource != null)
                return;
            _modeSelectSfxSource = gameObject.AddComponent<AudioSource>();
            _modeSelectSfxSource.playOnAwake = false;
            _modeSelectSfxSource.loop = false;
            _modeSelectSfxSource.spatialBlend = 0f;
            _modeSelectSfxSource.volume = 1f;
            _modeSelectSfxSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
        }

        private void PlayModeSelectSfx()
        {
            if (_modeSelectSfxClip == null)
                return;
            CreateModeSelectSfx();
            _modeSelectSfxSource.PlayOneShot(_modeSelectSfxClip);
        }

        private void UpdateModeAnimation()
        {
            if (_modeAnimationPhase == 0)
                return;

            _modeAnimationTimer += Time.unscaledDeltaTime;
            if (_modeAnimationPhase == 1)
            {
                var t = Mathf.Clamp01(_modeAnimationTimer / ModeHideDuration);
                float scale;
                float alpha;
                if (t < 0.30f)
                {
                    scale = Mathf.Lerp(1f, 1.10f, t / 0.30f);
                    alpha = 1f;
                }
                else
                {
                    var shrinkT = (t - 0.30f) / 0.70f;
                    scale = Mathf.Lerp(1.10f, 0f, shrinkT);
                    alpha = 1f - shrinkT;
                }
                SetModeValueVisual(scale, alpha);
                if (t >= 1f)
                {
                    UpdateModeText();
                    _modeAnimationPhase = 2;
                    _modeAnimationTimer = 0f;
                    SetModeValueVisual(0f, 0f);
                }
                return;
            }

            var popT = Mathf.Clamp01(_modeAnimationTimer / ModePopDuration);
            float popScale;
            if (popT < 0.75f)
                popScale = Mathf.Lerp(0f, 1.08f, popT / 0.75f);
            else
                popScale = Mathf.Lerp(1.08f, 1f, (popT - 0.75f) / 0.25f);
            SetModeValueVisual(popScale, Mathf.Clamp01(popT / 0.35f));
            if (popT >= 1f)
            {
                _modeAnimationPhase = 0;
                _modeAnimationTimer = 0f;
                SetModeValueVisual(1f, 1f);
            }
        }

        private void SetModeValueVisual(float scale, float alpha)
        {
            if (_modeValueText == null)
                return;
            _modeValueText.rectTransform.localScale = Vector3.one * scale;
            _modeValueText.alpha = alpha;
        }

        private void CreateUi()
        {
            if (_canvas != null)
                return;

            var canvasObject = new GameObject("Revline Online Item Mode", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 451;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var font = TimeTrialManager.GetPlasticFont();
            var dimensions = new Vector2(420f, 48f);

            var labelPosition = new Vector2(TextLeft, TextTop);
            _modeLabelText = CreateModeText("Online Item Mode Label", font, labelPosition, dimensions);
            ApplyGradient(_modeLabelText, "#ffba00", "#ff1000");
            _modeLabelText.text = Plugin.UseRandomItems ? "Engine:" : "Mode:";

            _modeLabelText.ForceMeshUpdate();
            var valuePosition = new Vector2(TextLeft + _modeLabelText.preferredWidth + TextSize * ModeValueGapEm, TextTop);
            _modeValueText = CreateModeText("Online Item Mode Value", font, valuePosition, dimensions);
            UpdateModeText();
        }

        private TextMeshProUGUI CreateModeText(string name, TMP_FontAsset font, Vector2 position, Vector2 dimensions)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RevlineOutlinedText));
            textObject.transform.SetParent(_canvas.transform, false);
            var text = textObject.GetComponent<RevlineOutlinedText>();
            if (font != null)
                text.font = font;
            text.fontSize = TextSize;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.characterSpacing = 3f;
            text.color = Color.white;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            text.SetOutline(3f, new Vector2(3f, -4f));
            return text;

        }

        private void UpdateModeText()
        {
            if (_modeValueText == null)
                return;

            if (Plugin.UseRandomItems || TimeTrialManager.IsTimeTrialSessionActive)
            {
                var engine = EngineTypeTuning.Current;
                if (_displayedEngine == engine && _modeLabelText != null && _modeLabelText.text == "Engine:")
                    return;
                _displayedEngine = engine;
                _modeLabelText.text = "Engine:";
                _modeValueText.text = engine.ToString();
                switch (engine)
                {
                    case EngineType.Speed:
                        ApplyGradient(_modeValueText, "#ff6a5a", "#c01010");
                        break;
                    case EngineType.Acceleration:
                        ApplyGradient(_modeValueText, "#ffb347", "#e06700");
                        break;
                    case EngineType.Drift:
                        ApplyGradient(_modeValueText, "#fff36a", "#d2a900");
                        break;
                    case EngineType.Balanced:
                        ApplyGradient(_modeValueText, "#70ff70", "#10b030");
                        break;
                    case EngineType.Turning:
                        ApplyGradient(_modeValueText, "#7fd8ff", "#2875d9");
                        break;
                    default:
                        ApplyGradient(_modeValueText, "#ffffff", "#b0b0b0");
                        break;
                }
                return;
            }

            _displayedEngine = (EngineType)(-1);
            _modeLabelText.text = "Mode:";
            var value = _mode.ToString();
            _modeValueText.text = value;
            switch (_mode)
            {
                case ItemMode.Speed:
                    ApplyGradient(_modeValueText, "#70ff70", "#10b030");
                    break;
                case ItemMode.Attack:
                    ApplyGradient(_modeValueText, "#ff6a5a", "#c01010");
                    break;
                case ItemMode.Trap:
                    ApplyGradient(_modeValueText, "#f08cff", "#8a35c7");
                    break;
                case ItemMode.Defense:
                    ApplyGradient(_modeValueText, "#7fd8ff", "#2875d9");
                    break;
            }

        }

        private static void ApplyGradient(TextMeshProUGUI text, string topHex, string bottomHex)
        {
            if (text == null)
                return;
            if (!ColorUtility.TryParseHtmlString(topHex, out var topColor))
                topColor = Color.white;
            if (!ColorUtility.TryParseHtmlString(bottomHex, out var bottomColor))
                bottomColor = topColor;
            text.enableVertexGradient = true;
            text.colorGradient = new VertexGradient(topColor, topColor, bottomColor, bottomColor);
        }

        private void SetVisible(bool visible)
        {
            if (_canvas != null && _canvas.gameObject.activeSelf != visible)
                _canvas.gameObject.SetActive(visible);
        }

    }
}
