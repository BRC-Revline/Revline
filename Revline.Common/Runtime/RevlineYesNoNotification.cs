#if PLUGIN
using Reptile;
using Rewired;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Revline.Common
{
    public sealed class RevlineYesNoNotification : MonoBehaviour
    {
        public static bool TestYesNoNotification = false;
        private const float BoxWidthScale = 0.53f;
        private const float BoxOverlap = 4f;
        private const float BoxVisibleHeightScale = 2.1f;
        private const int BoxCornerRadius = 20;
        internal static readonly Color32 BoxColor = new Color32(13, 13, 13, 255);
        private static Sprite _roundedSprite;
        private const float NavigationThreshold = 0.5f;
        private const int NotificationSortingOrder = 454;
        private static RevlineYesNoNotification _instance;
        private UIManager _uiManager;
        private GameNotificationUI _menu;
        private readonly TextMeshProUGUI[] _optionTexts = new TextMeshProUGUI[2];
        private readonly string[] _optionLabels = new string[2];
        private static readonly Color32 SelectedColor = new Color32(255, 255, 255, 255);
        private static readonly Color32 DeselectedColor = new Color32(128, 128, 128, 255);
        private RewiredControllerHandler.GameInputLastActiveControllerChangedDelegate _controllerChanged;
        private int _selection;
        private int _lastDirection;
        private Action _onYes;
        private Action _onNo;
        private bool _allowCancel;
        private GameplayCamera _lockedCamera;
        private bool _cameraInputWasIgnored;

        public static bool IsShowing => _instance != null && _instance.gameObject.activeInHierarchy;

        public static bool Show(string message, string yesLabel, string noLabel, Action onYes = null, Action onNo = null, bool allowCancel = false)
        {
            if (!CreateNotification())
                return false;
            if (CarController.IsPhoneOut())
            {
                var phone = WorldHandler.instance.GetCurrentPlayer().phone;
                phone.ReturnToHome();
                phone.TurnOff(false);
            }
            _instance.Open(message, yesLabel, noLabel, onYes, onNo, allowCancel);
            return true;
        }

        private static bool CreateNotification()
        {
            if (_instance != null)
                return true;
            var uiManager = Core.Instance != null ? Core.Instance.UIManager : null;
            var source = uiManager != null ? uiManager.gameNotificationUI : null;
            if (source == null || source.messageText == null)
                return false;

            LiftAboveHud(source.gameObject);
            var root = Instantiate(source.gameObject, source.transform.parent, false);
            root.name = "Revline Yes No Notification";
            root.SetActive(false);
            var menu = root.GetComponent<GameNotificationUI>();
            menu.Init(source.gameInput, source.baseModule, source.localizer, uiManager);
            menu.allowPauseMenu = false;
            menu.allowMouseInput = true;
            menu.enabled = false;
            var messageText = menu.messageText;
            HideOriginalGlyphs(root, messageText);

            _instance = root.AddComponent<RevlineYesNoNotification>();
            _instance._uiManager = uiManager;
            _instance._menu = menu;
            _instance.CreateOptions((RectTransform)messageText.transform.parent, messageText);
            _instance._controllerChanged = _instance.OnControllerChanged;
            menu.gameInput.ListenToLastActiveControllerChanged(_instance._controllerChanged, 0);
            return true;
        }

        public static void LiftGameNotificationAboveHud()
        {
            var uiManager = Core.Instance != null ? Core.Instance.UIManager : null;
            if (uiManager != null && uiManager.gameNotificationUI != null)
                LiftAboveHud(uiManager.gameNotificationUI.gameObject);
        }

        private static void LiftAboveHud(GameObject root)
        {
            var canvas = root.GetComponent<Canvas>();
            if (canvas == null)
            {
                canvas = root.AddComponent<Canvas>();
                if (root.GetComponent<GraphicRaycaster>() == null)
                    root.AddComponent<GraphicRaycaster>();
            }
            canvas.overrideSorting = true;
            canvas.sortingOrder = NotificationSortingOrder;
        }

        private static void HideOriginalGlyphs(GameObject root, TextMeshProUGUI messageText)
        {
            foreach (var glyph in root.GetComponentsInChildren<UIButtonGlyphComponent>(true))
            {
                if (!messageText.transform.IsChildOf(glyph.transform))
                    glyph.gameObject.SetActive(false);
            }
            foreach (var text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (text != messageText && !messageText.transform.IsChildOf(text.transform))
                    text.gameObject.SetActive(false);
            }
        }

        internal static Sprite GetRoundedSprite()
        {
            if (_roundedSprite != null)
                return _roundedSprite;
            var size = BoxCornerRadius * 2 + 2;
            var inner = size * 0.5f - BoxCornerRadius;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size * 0.5f) - inner);
                    var dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size * 0.5f) - inner);
                    var alpha = Mathf.Clamp01(BoxCornerRadius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _roundedSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(BoxCornerRadius, BoxCornerRadius, BoxCornerRadius, BoxCornerRadius));
            return _roundedSprite;
        }

        private void CreateOptions(RectTransform panelRect, TextMeshProUGUI messageText)
        {
            var panelBounds = panelRect.rect;
            var messageRect = messageText.rectTransform;
            var messageCenter = panelRect.InverseTransformPoint(messageRect.TransformPoint(messageRect.rect.center));
            var visibleHeight = messageText.fontSize * BoxVisibleHeightScale;
            var boxHeight = visibleHeight + BoxOverlap;
            var boxWidth = panelBounds.width * BoxWidthScale;

            var boxObject = new GameObject("Options Box", typeof(RectTransform));
            var boxRect = (RectTransform)boxObject.transform;
            boxRect.SetParent(panelRect, false);
            boxRect.anchorMin = Vector2.zero;
            boxRect.anchorMax = Vector2.zero;
            boxRect.pivot = new Vector2(0.5f, 1f);
            boxRect.sizeDelta = new Vector2(boxWidth, boxHeight);
            boxRect.anchoredPosition = new Vector2(messageCenter.x - panelBounds.xMin, BoxOverlap + 16f);
            var box = boxObject.AddComponent<Image>();
            box.sprite = GetRoundedSprite();
            box.type = Image.Type.Sliced;
            box.color = BoxColor;
            box.raycastTarget = false;
            if (panelRect != transform)
            {
                boxRect.SetParent(panelRect.parent, true);
                boxRect.SetSiblingIndex(panelRect.GetSiblingIndex());
            }

            var optionAnchorY = (visibleHeight * 0.5f) / boxHeight;
            for (var index = 0; index < _optionTexts.Length; index++)
            {
                var option = Instantiate(messageText, boxRect, false);
                option.name = index == 0 ? "Yes Option" : "No Option";
                option.text = string.Empty;
                option.enableAutoSizing = false;
                option.enableWordWrapping = false;
                option.overflowMode = TextOverflowModes.Overflow;
                option.alignment = TextAlignmentOptions.Center;
                option.raycastTarget = true;
                var pointer = option.gameObject.AddComponent<RevlineYesNoOption>();
                pointer.Owner = this;
                pointer.Index = index;
                var rect = option.rectTransform;
                var anchor = new Vector2(index == 0 ? 0.25f : 0.75f, optionAnchorY);
                rect.anchorMin = anchor;
                rect.anchorMax = anchor;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(boxWidth * 0.5f, visibleHeight);
                _optionTexts[index] = option;
            }
        }

        private void Open(string message, string yesLabel, string noLabel, Action onYes, Action onNo, bool allowCancel)
        {
            _onYes = onYes;
            _onNo = onNo;
            _allowCancel = allowCancel;
            _optionLabels[0] = yesLabel;
            _optionLabels[1] = noLabel;
            _selection = 0;
            _lastDirection = 0;
            _menu.SetNotificationText(message);
            UpdateOptions();
            if (!_uiManager.menuNavigationController.IsMenuPartOfMenuStack(_menu))
                _uiManager.PushNewMenuInstant(_menu);
            LockCamera();
        }

        private void LockCamera()
        {
            var camera = GameplayCamera.instance;
            if (camera == null || camera == _lockedCamera)
                return;
            _lockedCamera = camera;
            _cameraInputWasIgnored = camera.ignoreInput;
            camera.ignoreInput = true;
        }

        private void UnlockCamera()
        {
            if (_lockedCamera != null)
                _lockedCamera.ignoreInput = _cameraInputWasIgnored;
            _lockedCamera = null;
        }

        private void UpdateOptions()
        {
            for (var index = 0; index < _optionTexts.Length; index++)
            {
                var option = _optionTexts[index];
                var selected = index == _selection;
                option.color = selected ? SelectedColor : DeselectedColor;
                if (!selected)
                {
                    option.text = _optionLabels[index];
                    continue;
                }
                var gameInput = _menu.gameInput;
                if (gameInput.IsPlayerControllerKeyboard(0))
                {
                    var elementId = gameInput.RewiredMappingHandler.GetCurrentControllerActionElementId(TRInputId.jump, ControllerType.Keyboard, 0);
                    option.text = _uiManager.buttonGlyphFormatter.CreateTagForControllerType(elementId, ControllerType.Keyboard) + " " + _optionLabels[index];
                    _uiManager.buttonSpriteHandler.SetUITextButtonKeyboardSpriteAsset(option);
                    continue;
                }
                _uiManager.ShowTextMeshProCurrentGamepadActionButtonGlyph(option, TRInputId.jump);
                option.text = option.text + " " + _optionLabels[index];
            }
        }

        public static void SetActionGlyphText(TextMeshProUGUI text, int actionId, string label)
        {
            var core = Core.Instance;
            var uiManager = core != null ? core.UIManager : null;
            var gameInput = core != null ? core.GameInput : null;
            if (uiManager == null || gameInput == null)
            {
                text.text = label;
                return;
            }
            if (gameInput.IsPlayerControllerKeyboard(0))
            {
                var elementId = gameInput.RewiredMappingHandler.GetCurrentControllerActionElementId(actionId, ControllerType.Keyboard, 0);
                text.text = uiManager.buttonGlyphFormatter.CreateTagForControllerType(elementId, ControllerType.Keyboard) + " " + label;
                uiManager.buttonSpriteHandler.SetUITextButtonKeyboardSpriteAsset(text);
                return;
            }
            uiManager.ShowTextMeshProCurrentGamepadActionButtonGlyph(text, actionId);
            text.text = text.text + " " + label;
        }

        private void OnControllerChanged(int playerId, ControllerType controllerType)
        {
            if (gameObject.activeInHierarchy)
                UpdateOptions();
        }

        private void LateUpdate()
        {
            if (!_uiManager.IsTopMenu(_menu))
                return;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || GetActionButtonDown(TRInputId.jump, ControllerType.Keyboard) || GetActionButtonDown(TRInputId.jump, ControllerType.Joystick))
            {
                Close(_selection == 0, AudioClipID.confirm);
                return;
            }
            if (_allowCancel && (Input.GetKeyDown(KeyCode.Escape) || GetActionButtonDown(TRInputId.trick3, ControllerType.Joystick)))
            {
                Close(false, AudioClipID.cancel);
                return;
            }
            var axis = _menu.gameInput.GetAxis(TRInputId.menuX, 0);
            var direction = axis > NavigationThreshold ? 1 : axis < -NavigationThreshold ? -1 : 0;
            if (direction != 0 && direction != _lastDirection)
                SelectOption(direction > 0 ? 1 : 0);
            _lastDirection = direction;
        }

        internal void SelectOption(int index)
        {
            if (index == _selection || !_uiManager.IsTopMenu(_menu))
                return;
            _selection = index;
            UpdateOptions();
            PlayMenuSfx(AudioClipID.selectionMove);
        }

        internal void ClickOption(int index)
        {
            if (!_uiManager.IsTopMenu(_menu))
                return;
            _selection = index;
            Close(index == 0, AudioClipID.confirm);
        }

        private void Close(bool accepted, AudioClipID sfx)
        {
            var callback = accepted ? _onYes : _onNo;
            _onYes = null;
            _onNo = null;
            PlayMenuSfx(sfx);
            _uiManager.PopCurrentMenuInstant();
            UnlockCamera();
            callback?.Invoke();
        }

        private static void PlayMenuSfx(AudioClipID clip)
        {
            var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
            if (audioManager != null)
                audioManager.PlaySfxUI(SfxCollectionID.MenuSfx, clip, 0f);
        }

        private static bool GetActionButtonDown(int actionId, ControllerType controllerType)
        {
            if (!ReInput.isReady)
                return false;
            foreach (var map in ReInput.players.GetPlayer(0).controllers.maps.ButtonMapsWithAction(actionId, false))
            {
                var controller = map.controllerMap != null ? map.controllerMap.controller : null;
                if (controller != null && controller.type == controllerType && controller.GetButtonDownById(map.elementIdentifierId))
                    return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            if (_menu != null && _menu.gameInput != null && _controllerChanged != null)
                _menu.gameInput.StopListenToLastActiveControllerChanged(_controllerChanged, 0);
        }
    }

    internal sealed class RevlineYesNoOption : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        internal RevlineYesNoNotification Owner;
        internal int Index;

        public void OnPointerEnter(PointerEventData eventData)
        {
            Owner.SelectOption(Index);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                Owner.ClickOption(Index);
        }
    }
}
#endif
