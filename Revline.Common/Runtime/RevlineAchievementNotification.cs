#if PLUGIN
using Reptile;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Common
{
    public sealed class RevlineAchievementNotification : MonoBehaviour
    {
        public static bool TestAchievement = false;
        private const float BannerWidth = 1060f;
        private const float BannerHeight = 66f;
        private const float BannerTopMargin = 15f;
        private const float SwirlWidth = 81f;
        private const float SwirlCornerRadius = 20f;
        private const float SlideDuration = 0.32f;
        private const float HoldDuration = 3f;
        private const int SortingOrder = 454;
        private static readonly Queue<KeyValuePair<string, string>> _queue = new Queue<KeyValuePair<string, string>>();
        private static RevlineAchievementNotification _instance;
        private UIManager _uiManager;
        private Canvas _canvas;
        private RectTransform _banner;
        private RevlineSwirlCrop _swirlCrop;
        private RectTransform _sourceSwirl;
        private TextMeshProUGUI _text;
        private TextMeshProUGUI _sourceText;
        private float _visibility;
        private float _timer;
        private int _state;
        private float _bannerHeight = BannerHeight;

        public static float TopOffset => _instance != null ? _instance._visibility * (BannerTopMargin + _instance._bannerHeight) : 0f;

        public static void Show(string message, string popup = null)
        {
            if (string.IsNullOrEmpty(message))
                return;
            if (CreateNotification())
            {
                _queue.Enqueue(new KeyValuePair<string, string>(message, popup));
                return;
            }
            var uiManager = Core.Instance != null ? Core.Instance.UIManager : null;
            if (uiManager == null)
                return;
            uiManager.ShowNotification(popup ?? message);
            PlayUnlockSound();
        }

        private static bool CreateNotification()
        {
            if (_instance != null)
                return true;
            var uiManager = Core.Instance != null ? Core.Instance.UIManager : null;
            var source = uiManager != null ? uiManager.gameNotificationUI : null;
            if (source == null || source.messageText == null)
                return false;
            var swirlTransform = source.transform.Find("NotificationSwirlRight");
            var sourceSwirl = swirlTransform != null ? swirlTransform.GetComponent<Image>() : null;
            if (sourceSwirl == null)
                return false;

            var root = new GameObject("Revline Achievement Notification");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var bannerObject = new GameObject("Banner", typeof(RectTransform));
            var banner = (RectTransform)bannerObject.transform;
            banner.SetParent(root.transform, false);
            banner.anchorMin = new Vector2(0.5f, 1f);
            banner.anchorMax = new Vector2(0.5f, 1f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.sizeDelta = new Vector2(BannerWidth, BannerHeight);
            banner.anchoredPosition = new Vector2(0f, BannerHeight);

            var background = CreateRoundedImage("Background", banner);
            background.color = RevlineYesNoNotification.BoxColor;

            var swirl = CopyImage(sourceSwirl, banner);
            swirl.anchorMin = Vector2.zero;
            swirl.anchorMax = new Vector2(0f, 1f);
            swirl.pivot = new Vector2(0f, 0.5f);
            swirl.offsetMin = Vector2.zero;
            swirl.offsetMax = new Vector2(SwirlWidth, 0f);
            var swirlCrop = swirl.gameObject.AddComponent<RevlineSwirlCrop>();
            swirlCrop.CornerRadius = SwirlCornerRadius;

            var text = Instantiate(source.messageText, banner, false);
            text.name = "Message";
            text.text = string.Empty;
            text.enableAutoSizing = false;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.pivot = new Vector2(0.5f, 0.5f);
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            bannerObject.SetActive(false);

            _instance = root.AddComponent<RevlineAchievementNotification>();
            _instance._uiManager = uiManager;
            _instance._canvas = canvas;
            _instance._banner = banner;
            _instance._swirlCrop = swirlCrop;
            _instance._sourceSwirl = sourceSwirl.rectTransform;
            _instance._text = text;
            _instance._sourceText = source.messageText;
            return true;
        }

        private static Image CreateRoundedImage(string name, RectTransform parent)
        {
            var imageObject = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)imageObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = imageObject.AddComponent<Image>();
            image.sprite = RevlineYesNoNotification.GetRoundedSprite();
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CopyImage(Image source, RectTransform parent)
        {
            var copyObject = new GameObject(source.name, typeof(RectTransform));
            var rect = (RectTransform)copyObject.transform;
            rect.SetParent(parent, false);
            var image = copyObject.AddComponent<Image>();
            image.sprite = source.sprite;
            image.material = source.material;
            image.color = source.color;
            image.raycastTarget = false;
            return rect;
        }

        private static void PlayUnlockSound()
        {
            var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
            if (audioManager != null)
                audioManager.PlaySfxGameplay(SfxCollectionID.MenuSfx, AudioClipID.unlockNotification);
        }

        private void Update()
        {
            if (_uiManager == null)
            {
                Destroy(gameObject);
                return;
            }
            var paused = Core.Instance != null && Core.Instance.IsCorePaused;
            if (_canvas.enabled == paused)
                _canvas.enabled = !paused;
            if (paused)
                return;
            if (_state == 0)
            {
                if (_queue.Count == 0)
                    return;
                var next = _queue.Dequeue();
                Begin(next.Key);
                if (next.Value != null)
                    _uiManager.ShowNotification(next.Value);
            }
            _timer += Time.unscaledDeltaTime;
            if (_state == 1)
            {
                var t = Mathf.Clamp01(_timer / SlideDuration);
                SetVisibility(1f - Mathf.Pow(1f - t, 3f));
                if (t >= 1f)
                    NextState(2);
            }
            else if (_state == 2)
            {
                if (_timer >= HoldDuration)
                    NextState(3);
            }
            else
            {
                var t = Mathf.Clamp01(_timer / SlideDuration);
                SetVisibility(1f - t * t * t);
                if (t >= 1f)
                {
                    NextState(0);
                    _banner.gameObject.SetActive(false);
                }
            }
        }

        private void Begin(string message)
        {
            var scale = GetReferenceScale(_sourceText.GetComponentInParent<Canvas>(true));
            _text.fontSize = _sourceText.fontSize * scale;
            _text.text = message;
            _bannerHeight = BannerHeight + Mathf.Max(0f, _text.GetPreferredValues(message).y - _text.GetPreferredValues("A").y);
            _banner.sizeDelta = new Vector2(BannerWidth, _bannerHeight);
            _swirlCrop.SetNativeSize(_sourceSwirl.rect.size * scale, new Vector2(SwirlWidth, _bannerHeight));
            SetVisibility(0f);
            _banner.gameObject.SetActive(true);
            NextState(1);
            PlayUnlockSound();
        }

        private static float GetReferenceScale(Canvas sourceCanvas)
        {
            var scaler = sourceCanvas != null ? sourceCanvas.rootCanvas.GetComponent<CanvasScaler>() : null;
            if (scaler == null)
                return 1f;
            if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize)
                return scaler.scaleFactor;
            if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
                return 1f;
            var reference = scaler.referenceResolution;
            var widthScale = Mathf.Log(1920f / Mathf.Max(1f, reference.x), 2f);
            var heightScale = Mathf.Log(1080f / Mathf.Max(1f, reference.y), 2f);
            return Mathf.Pow(2f, Mathf.Lerp(widthScale, heightScale, scaler.matchWidthOrHeight));
        }

        private void NextState(int state)
        {
            _state = state;
            _timer = 0f;
        }

        private void SetVisibility(float visibility)
        {
            _visibility = visibility;
            _banner.anchoredPosition = new Vector2(0f, Mathf.Lerp(_bannerHeight, -BannerTopMargin, visibility));
        }
    }

    internal sealed class RevlineSwirlCrop : BaseMeshEffect
    {
        private const int ArcSteps = 8;
        internal float CornerRadius;
        private readonly List<Vector2> _points = new List<Vector2>();
        private Vector2 _visibleFraction = Vector2.one;

        internal void SetNativeSize(Vector2 nativeSize, Vector2 shownSize)
        {
            _visibleFraction = new Vector2(
                Mathf.Clamp01(shownSize.x / Mathf.Max(0.0001f, nativeSize.x)),
                Mathf.Clamp01(shownSize.y / Mathf.Max(0.0001f, nativeSize.y)));
            if (graphic != null)
                graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0)
                return;
            var vertex = new UIVertex();
            vh.PopulateUIVertex(ref vertex, 0);
            var color = vertex.color;
            var uvMinimum = new Vector2(float.MaxValue, float.MaxValue);
            var uvMaximum = new Vector2(float.MinValue, float.MinValue);
            var positionMinimum = new Vector2(float.MaxValue, float.MaxValue);
            var positionMaximum = new Vector2(float.MinValue, float.MinValue);
            for (var index = 0; index < vh.currentVertCount; index++)
            {
                vh.PopulateUIVertex(ref vertex, index);
                uvMinimum = Vector2.Min(uvMinimum, vertex.uv0);
                uvMaximum = Vector2.Max(uvMaximum, vertex.uv0);
                positionMinimum = Vector2.Min(positionMinimum, vertex.position);
                positionMaximum = Vector2.Max(positionMaximum, vertex.position);
            }
            var size = Vector2.Max(positionMaximum - positionMinimum, new Vector2(0.0001f, 0.0001f));
            var radius = Mathf.Min(CornerRadius, size.x, size.y * 0.5f);
            _points.Clear();
            _points.Add(new Vector2(positionMaximum.x, positionMaximum.y));
            _points.Add(new Vector2(positionMaximum.x, positionMinimum.y));
            AddArc(new Vector2(positionMinimum.x + radius, positionMinimum.y + radius), radius, 270f, 180f);
            AddArc(new Vector2(positionMinimum.x + radius, positionMaximum.y - radius), radius, 180f, 90f);

            vh.Clear();
            var center = (positionMinimum + positionMaximum) * 0.5f;
            AddVertex(vh, center, positionMinimum, size, uvMinimum, uvMaximum, color);
            for (var index = 0; index < _points.Count; index++)
                AddVertex(vh, _points[index], positionMinimum, size, uvMinimum, uvMaximum, color);
            for (var index = 0; index < _points.Count; index++)
                vh.AddTriangle(0, index + 1, (index + 1) % _points.Count + 1);
        }

        private void AddArc(Vector2 center, float radius, float fromDegrees, float toDegrees)
        {
            for (var step = 0; step <= ArcSteps; step++)
            {
                var angle = Mathf.Lerp(fromDegrees, toDegrees, step / (float)ArcSteps) * Mathf.Deg2Rad;
                _points.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        }

        private void AddVertex(VertexHelper vh, Vector2 position, Vector2 positionMinimum, Vector2 size, Vector2 uvMinimum, Vector2 uvMaximum, Color32 color)
        {
            var local = (position - positionMinimum) / size;
            var uvSize = uvMaximum - uvMinimum;
            var uv = new Vector2(
                uvMaximum.x - local.x * _visibleFraction.x * uvSize.x,
                (uvMinimum.y + uvMaximum.y) * 0.5f + (local.y - 0.5f) * _visibleFraction.y * uvSize.y);
            vh.AddVert(position, color, uv);
        }
    }
}
#endif
