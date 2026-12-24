using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Common
{
    public struct MinimapMarkerInfo
    {
        public ushort PlayerID;
        public Vector3 WorldPosition;
        public FavoriteColor Color;
        public Characters Character;
        public int Position;
    }

    public struct MinimapNpcMarkerInfo
    {
        public Vector3 WorldPosition;
        public Characters Character;
        public bool Silhouette;
    }

    public sealed class MinimapHud : MonoBehaviour
    {
        public static MinimapHud Instance { get; private set; }
        public float MapSize = 330f;
        public Vector2 MapGap = new Vector2(0f, 18f);
        public float MarkerSize = 14f;
        public float LocalMarkerSize = 16f;
        public float SprayIconScale = 2f;
        public float MapAlphaDefault = 0.5f;
        public float MarkerAlphaDefault = 0.5f;
        public float MarkerAlphaChatFocused = 0.25f;
        public float GhostMarkerAlpha = 0.7f;

        public static Color32 GetMarkerColor(FavoriteColor color)
        {
            return MarkerColors[Mathf.Clamp((int)color, 0, MarkerColors.Length - 1)];
        }

        private static readonly Color32[] MarkerColors =
        {
            new Color32(0x97, 0x31, 0x31, 0xff),
            new Color32(0x9a, 0x6b, 0x2f, 0xff),
            new Color32(0xb3, 0x92, 0x1c, 0xff),
            new Color32(0x99, 0xa8, 0x3f, 0xff),
            new Color32(0x4b, 0x88, 0x49, 0xff),
            new Color32(0x45, 0x80, 0x6e, 0xff),
            new Color32(0x3b, 0x53, 0x7b, 0xff),
            new Color32(0x1b, 0x26, 0x3a, 0xff),
            new Color32(0x58, 0x3f, 0x6b, 0xff),
            new Color32(0xab, 0x7f, 0x92, 0xff),
            new Color32(0xa3, 0xae, 0xa6, 0xff)
        };

        [Serializable]
        private sealed class MinimapCalibration
        {
            public float minX;
            public float minZ;
            public float maxX;
            public float maxZ;
            public bool flipHorizontal;
            public bool flipVertical;
            public int rotationDegrees;
        }

        private sealed class MarkerVisual
        {
            public GameObject Root;
            public RectTransform RectTransform;
            public Image DotImage;
            public RawImage SprayImage;
            public int Position;
        }

        private DrivableCar _target;
        private GameObject  _canvasObject;
        private Canvas      _canvas;
        private GameObject  _mapRoot;
        private GameObject  _mapImageObject;
        private CanvasGroup _mapImageCanvasGroup;
        private GameObject  _markersRoot;
        private CanvasGroup _markersCanvasGroup;
        private RawImage    _mapImage;
        private RectTransform _mapRectTransform;
        private float _mapWidth;
        private float _mapHeight;
        private Texture2D _mapTexture;
        private MinimapCalibration _calibration;
        private int _loadedStageId = int.MinValue;
        private static Texture2D _dotTexture;
        private static Sprite _dotSprite;
        private static readonly Dictionary<int, Sprite> SprayIconCache = new Dictionary<int, Sprite>();
        private readonly Dictionary<ushort, MarkerVisual> _remoteMarkers = new Dictionary<ushort, MarkerVisual>();
        private MarkerVisual _localMarker;
        private readonly List<MarkerVisual> _ghostMarkers = new List<MarkerVisual>();
        private readonly List<ushort> _staleMarkerIds = new List<ushort>();
        private readonly List<MarkerVisual> _orderedMarkers = new List<MarkerVisual>();
        private readonly List<MarkerVisual> _npcMarkers = new List<MarkerVisual>();
        private static Texture2D _silhouetteGraffTexture;
        private static bool _silhouetteGraffLoaded;

        private void Awake()
        {
            Instance = this;
            CarSpeedometerHud.LayoutChanged += ApplyMapPosition;
        }

        public void Show(DrivableCar target)
        {
            _target = target;
            CreateUi();
            LoadMapForCurrentStage();
            if (_mapRoot != null)
                _mapRoot.SetActive(target != null && _calibration != null && _mapTexture != null);
        }

        public void Hide()
        {
            _target = null;
            if (_mapRoot != null)
                _mapRoot.SetActive(false);
        }

        private void LateUpdate()
        {
            var shouldDisplay = _target != null && !CarSpeedometerHud.DebugHudHidden && CarSpeedometerHud.ShouldDisplay();
            if (shouldDisplay)
            {
                LoadMapForCurrentStage();
                UpdateChatTransparency();
            }

            var hasMap = _calibration != null && _mapTexture != null;
            var showMap = shouldDisplay && hasMap;
            if (_mapRoot != null && _mapRoot.activeSelf != showMap)
                _mapRoot.SetActive(showMap);

            if (!showMap)
                return;

            UpdateLocalMarker();
            UpdateGhostMarkers();
            UpdateRemoteMarkers();
            UpdateNpcMarkers();
        }

        private void UpdateNpcMarkers()
        {
            var markers = CarController.GetNpcMinimapMarkers != null ? CarController.GetNpcMinimapMarkers() : null;
            var count = 0;
            if (markers != null)
            {
                for (var i = 0; i < markers.Count; i++)
                {
                    var info = markers[i];
                    Texture texture = null;
                    if (info.Silhouette)
                        texture = GetSilhouetteGraffTexture();
                    else
                    {
                        var sprayIcon = GetSprayIconSprite(info.Character);
                        if (sprayIcon != null)
                            texture = sprayIcon.texture;
                    }
                    if (texture == null)
                        continue;
                    if (count >= _npcMarkers.Count)
                        _npcMarkers.Add(CreateMarkerVisual("NPC Marker " + count, MarkerSize));
                    var visual = _npcMarkers[count++];
                    visual.DotImage.gameObject.SetActive(false);
                    visual.SprayImage.gameObject.SetActive(true);
                    visual.SprayImage.texture = texture;
                    visual.SprayImage.color = Color.white;
                    visual.Root.SetActive(true);
                    visual.RectTransform.anchoredPosition = WorldToAnchoredPosition(info.WorldPosition);
                    visual.RectTransform.SetAsLastSibling();
                }
            }

            for (var i = count; i < _npcMarkers.Count; i++)
                _npcMarkers[i].Root.SetActive(false);
        }

        private static Texture2D GetSilhouetteGraffTexture()
        {
            if (!_silhouetteGraffLoaded)
            {
                _silhouetteGraffLoaded = true;
                _silhouetteGraffTexture = RevlineCommonAssets.GetTexture("silhouettegraff.png");
            }
            return _silhouetteGraffTexture;
        }

        private void UpdateChatTransparency()
        {
            var chatFocused = CarController.IsChatFocused != null && CarController.IsChatFocused();
            if (_mapImageCanvasGroup != null)
                _mapImageCanvasGroup.alpha = chatFocused ? MapAlphaDefault * 0.5f : MapAlphaDefault;
        }

        private void LoadMapForCurrentStage()
        {
            int stageId;
            try
            {
                var core = Core.Instance;
                if (core == null || core.BaseModule == null)
                    return;
                stageId = (int)core.BaseModule.CurrentStage;
            }
            catch
            {
                return;
            }

            if (stageId == _loadedStageId)
                return;

            _loadedStageId = stageId;
            LoadMapForStage(stageId);
        }

        public static bool HasMinimap(int stageId)
        {
            if (!MinimapMapResolver.TryGetCurrentMapDirectory(stageId, out var directory, out var mapName))
                return false;
            return File.Exists(Path.Combine(directory, mapName + ".minimap.png")) && File.Exists(Path.Combine(directory, mapName + ".minimap.json"));
        }

        private void LoadMapForStage(int stageId)
        {
            ClearMap();

            if (!MinimapMapResolver.TryGetCurrentMapDirectory(stageId, out var directory, out var mapName))
                return;

            var imagePath = Path.Combine(directory, mapName + ".minimap.png");
            var calibrationPath = Path.Combine(directory, mapName + ".minimap.json");
            if (!File.Exists(imagePath) || !File.Exists(calibrationPath))
                return;

            try
            {
                _calibration = JsonUtility.FromJson<MinimapCalibration>(File.ReadAllText(calibrationPath));
            }
            catch
            {
                _calibration = null;
            }

            if (_calibration == null || _calibration.maxX <= _calibration.minX || _calibration.maxZ <= _calibration.minZ)
            {
                _calibration = null;
                return;
            }

            _mapTexture = CarSpeedometerHud.LoadTexture(imagePath, "Revline Minimap " + mapName);
            if (_mapTexture == null)
            {
                _calibration = null;
                return;
            }

            if (_mapImage != null)
                _mapImage.texture = _mapTexture;

            ApplyMapDimensions();
            RevlineChallenges.RecordTrackVisit(mapName);
        }

        private void ApplyMapDimensions()
        {
            if (_mapRectTransform == null || _calibration == null)
                return;

            var worldWidth = _calibration.maxX - _calibration.minX;
            var worldHeight = _calibration.maxZ - _calibration.minZ;
            var rotated = _calibration.rotationDegrees == 90 || _calibration.rotationDegrees == 270;
            var displayWidth = rotated ? worldHeight : worldWidth;
            var displayHeight = rotated ? worldWidth : worldHeight;
            var aspect = displayHeight > 0f ? displayWidth / displayHeight : 1f;
            if (aspect >= 1f)
            {
                _mapWidth = MapSize;
                _mapHeight = MapSize / aspect;
            }
            else
            {
                _mapHeight = MapSize;
                _mapWidth = MapSize * aspect;
            }

            _mapRectTransform.sizeDelta = new Vector2(_mapWidth, _mapHeight);
        }

        private void ClearMap()
        {
            _calibration = null;
            if (_mapTexture != null)
            {
                Destroy(_mapTexture);
                _mapTexture = null;
            }
            if (_mapImage != null)
                _mapImage.texture = null;
            foreach (var marker in _remoteMarkers.Values)
                if (marker.Root != null)
                    marker.Root.SetActive(false);
            for (var i = 0; i < _ghostMarkers.Count; i++)
                _ghostMarkers[i].Root.SetActive(false);
            for (var i = 0; i < _npcMarkers.Count; i++)
                _npcMarkers[i].Root.SetActive(false);
        }

        private Vector2 WorldToAnchoredPosition(Vector3 worldPosition)
        {
            var u = Mathf.Clamp01((worldPosition.x - _calibration.minX) / (_calibration.maxX - _calibration.minX));
            var v = Mathf.Clamp01((worldPosition.z - _calibration.minZ) / (_calibration.maxZ - _calibration.minZ));
            if (_calibration.flipHorizontal)
                u = 1f - u;
            if (_calibration.flipVertical)
                v = 1f - v;

            float rotatedU;
            float rotatedV;
            switch (_calibration.rotationDegrees)
            {
                case 90:
                    rotatedU = 1f - v;
                    rotatedV = u;
                    break;
                case 180:
                    rotatedU = 1f - u;
                    rotatedV = 1f - v;
                    break;
                case 270:
                    rotatedU = v;
                    rotatedV = 1f - u;
                    break;
                default:
                    rotatedU = u;
                    rotatedV = v;
                    break;
            }

            return new Vector2((rotatedU - 0.5f) * _mapWidth, (rotatedV - 0.5f) * _mapHeight);
        }

        private void UpdateLocalMarker()
        {
            if (_target == null)
                return;
            if (_localMarker == null)
                _localMarker = CreateMarkerVisual("Local Player Marker", LocalMarkerSize);

            var color = CarController.Config != null ? CarController.Config.PlayerIconColor : FavoriteColor.Red;
            var character = ResolveLocalCharacter();
            ApplyMarkerVisual(_localMarker, color, character);
            _localMarker.RectTransform.anchoredPosition = WorldToAnchoredPosition(_target.transform.position);
            _localMarker.Position = CarController.GetLocalRacePosition != null ? CarController.GetLocalRacePosition() : 0;
        }

        private void UpdateGhostMarkers()
        {
            var markers = CarController.GetGhostMinimapMarkers != null ? CarController.GetGhostMinimapMarkers() : null;
            var count = markers != null ? markers.Count : 0;
            for (var i = 0; i < count; i++)
            {
                var info = markers[i];
                if (i >= _ghostMarkers.Count)
                    _ghostMarkers.Add(CreateMarkerVisual("Ghost Marker " + i, MarkerSize));
                var visual = _ghostMarkers[i];
                ApplyMarkerVisual(visual, info.Color, info.Character, GhostMarkerAlpha);
                visual.Root.SetActive(true);
                visual.RectTransform.anchoredPosition = WorldToAnchoredPosition(info.WorldPosition);
                visual.Position = info.Position;
            }

            for (var i = count; i < _ghostMarkers.Count; i++)
                _ghostMarkers[i].Root.SetActive(false);
        }

        private void UpdateRemoteMarkers()
        {
            var markers = CarController.GetOnlineMinimapMarkers != null ? CarController.GetOnlineMinimapMarkers() : null;
            var chatFocused = CarController.IsChatFocused != null && CarController.IsChatFocused();
            var remoteAlpha = chatFocused ? MarkerAlphaChatFocused : MarkerAlphaDefault;
            _staleMarkerIds.Clear();
            foreach (var id in _remoteMarkers.Keys)
                _staleMarkerIds.Add(id);

            if (markers != null)
            {
                for (var i = 0; i < markers.Count; i++)
                {
                    var info = markers[i];
                    if (!_remoteMarkers.TryGetValue(info.PlayerID, out var visual))
                    {
                        visual = CreateMarkerVisual("Remote Player Marker " + info.PlayerID, MarkerSize);
                        _remoteMarkers[info.PlayerID] = visual;
                    }
                    ApplyMarkerVisual(visual, info.Color, info.Character, remoteAlpha);
                    visual.Root.SetActive(true);
                    visual.RectTransform.anchoredPosition = WorldToAnchoredPosition(info.WorldPosition);
                    visual.Position = info.Position;
                    _staleMarkerIds.Remove(info.PlayerID);
                }
            }

            for (var i = 0; i < _staleMarkerIds.Count; i++)
            {
                if (_remoteMarkers.TryGetValue(_staleMarkerIds[i], out var visual) && visual.Root != null)
                    visual.Root.SetActive(false);
            }

            UpdateMarkerOrdering();
        }

        private void UpdateMarkerOrdering()
        {
            _orderedMarkers.Clear();
            if (_localMarker != null && _localMarker.Root.activeSelf)
                _orderedMarkers.Add(_localMarker);
            for (var i = 0; i < _ghostMarkers.Count; i++)
            {
                if (_ghostMarkers[i].Root.activeSelf)
                    _orderedMarkers.Add(_ghostMarkers[i]);
            }
            foreach (var visual in _remoteMarkers.Values)
            {
                if (visual.Root != null && visual.Root.activeSelf)
                    _orderedMarkers.Add(visual);
            }

            _orderedMarkers.Sort((a, b) => RaceOrderKey(b.Position).CompareTo(RaceOrderKey(a.Position)));
            for (var i = 0; i < _orderedMarkers.Count; i++)
                _orderedMarkers[i].RectTransform.SetSiblingIndex(i);
        }

        private static int RaceOrderKey(int position)
        {
            return position > 0 ? position : int.MaxValue;
        }

        private static Characters ResolveLocalCharacter()
        {
            try
            {
                var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
                return player != null ? player.character : Characters.dj;
            }
            catch
            {
                return Characters.dj;
            }
        }

        private void ApplyMarkerVisual(MarkerVisual visual, FavoriteColor color, Characters character, float alpha = 1f)
        {
            var useSpray = CarController.Config != null && CarController.Config.UseSprayIconsForMinimap;
            var sprayIcon = useSpray ? GetSprayIconSprite(character) : null;
            var sprayTexture = sprayIcon != null ? sprayIcon.texture : null;
            if (sprayTexture != null && sprayTexture != Texture2D.whiteTexture)
            {
                visual.DotImage.gameObject.SetActive(false);
                visual.SprayImage.gameObject.SetActive(true);
                visual.SprayImage.texture = sprayTexture;
                Color sprayColor = Color.white;
                sprayColor.a = alpha;
                visual.SprayImage.color = sprayColor;
            }
            else
            {
                visual.SprayImage.gameObject.SetActive(false);
                visual.DotImage.gameObject.SetActive(true);
                var colorIndex = Mathf.Clamp((int)color, 0, MarkerColors.Length - 1);
                Color dotColor = MarkerColors[colorIndex];
                dotColor.a = alpha;
                visual.DotImage.color = dotColor;
            }
        }

        private static Sprite GetSprayIconSprite(Characters character)
        {
            var key = (int)character;
            if (SprayIconCache.TryGetValue(key, out var cached))
            {
                var cachedTexture = cached != null ? cached.texture : null;
                if (cachedTexture != null && cachedTexture != Texture2D.whiteTexture)
                    return cached;
                if (cached != null)
                    UnityEngine.Object.Destroy(cached);
                SprayIconCache.Remove(key);
            }

            try
            {
                var worldHandler = WorldHandler.instance;
                if (worldHandler == null)
                    return null;
                var graffiti = worldHandler.graffitiArtInfo.FindByCharacter(character);
                var texture = graffiti != null && graffiti.graffitiMaterial != null ? graffiti.graffitiMaterial.mainTexture as Texture2D : null;
                if (texture == null || texture == Texture2D.whiteTexture)
                    return null;
                texture.wrapMode = TextureWrapMode.Clamp;
                var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                SprayIconCache[key] = sprite;
                return sprite;
            }
            catch
            {
                return null;
            }

        }

        private MarkerVisual CreateMarkerVisual(string name, float size)
        {
            var root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(_markersRoot.transform, false);
            var rectTransform = root.GetComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.sizeDelta = new Vector2(size, size);

            var dotObject = new GameObject("Dot", typeof(RectTransform), typeof(Image));
            dotObject.transform.SetParent(root.transform, false);
            var dotRect = dotObject.GetComponent<RectTransform>();
            dotRect.anchorMin = Vector2.zero;
            dotRect.anchorMax = Vector2.one;
            dotRect.sizeDelta = Vector2.zero;
            var dotImage = dotObject.GetComponent<Image>();
            dotImage.sprite = GetDotSprite();
            dotImage.raycastTarget = false;

            var sprayObject = new GameObject("Spray", typeof(RectTransform), typeof(RawImage));
            sprayObject.transform.SetParent(root.transform, false);
            var sprayRect = sprayObject.GetComponent<RectTransform>();
            sprayRect.anchorMin = new Vector2(0.5f, 0.5f);
            sprayRect.anchorMax = new Vector2(0.5f, 0.5f);
            sprayRect.pivot = new Vector2(0.5f, 0.5f);
            sprayRect.sizeDelta = new Vector2(size * SprayIconScale, size * SprayIconScale);
            var sprayImage = sprayObject.GetComponent<RawImage>();
            sprayImage.raycastTarget = false;
            sprayObject.SetActive(false);

            return new MarkerVisual
            {
                Root = root,
                RectTransform = rectTransform,
                DotImage = dotImage,
                SprayImage = sprayImage
            };
        }

        private static Sprite GetDotSprite()
        {
            if (_dotTexture == null)
            {
                const int size = 32;
                _dotTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                _dotTexture.name = "Revline Minimap Dot";
                var center = (size - 1) * 0.5f;
                var radius = size * 0.5f;
                for (var y = 0; y < size; y++)
                {
                    for (var x = 0; x < size; x++)
                    {
                        var dx = x - center;
                        var dy = y - center;
                        var distance = Mathf.Sqrt((dx * dx) + (dy * dy));
                        var alpha = Mathf.Clamp01(radius - distance);
                        _dotTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                _dotTexture.Apply();
            }
            if (_dotSprite == null)
                _dotSprite = Sprite.Create(_dotTexture, new Rect(0f, 0f, _dotTexture.width, _dotTexture.height), new Vector2(0.5f, 0.5f));
            return _dotSprite;
        }

        private void CreateUi()
        {
            if (_canvasObject != null)
                return;

            _canvasObject = new GameObject("Revline Minimap Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _canvasObject.transform.SetParent(transform, false);
            _canvas = _canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 448;
#if PLUGIN
            RevlineYesNoNotification.LiftGameNotificationAboveHud();
#endif

            var scaler = _canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            _mapRoot = new GameObject("Minimap", typeof(RectTransform));
            _mapRoot.transform.SetParent(_canvasObject.transform, false);
            _mapRectTransform = _mapRoot.GetComponent<RectTransform>();
            _mapRectTransform.anchorMin = new Vector2(1f, 0f);
            _mapRectTransform.anchorMax = new Vector2(1f, 0f);
            _mapRectTransform.pivot = new Vector2(1f, 0f);
            _mapWidth = MapSize;
            _mapHeight = MapSize;
            _mapRectTransform.sizeDelta = new Vector2(MapSize, MapSize);
            ApplyMapPosition();

            _mapImageObject = new GameObject("Minimap Image", typeof(RectTransform), typeof(CanvasGroup), typeof(RawImage));
            _mapImageObject.transform.SetParent(_mapRoot.transform, false);
            _mapImageCanvasGroup = _mapImageObject.GetComponent<CanvasGroup>();
            var imageRect = _mapImageObject.GetComponent<RectTransform>();
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.sizeDelta = Vector2.zero;
            _mapImage = _mapImageObject.GetComponent<RawImage>();
            _mapImage.raycastTarget = false;

            _markersRoot = new GameObject("Minimap Markers", typeof(RectTransform), typeof(CanvasGroup));
            _markersRoot.transform.SetParent(_mapRoot.transform, false);
            _markersCanvasGroup = _markersRoot.GetComponent<CanvasGroup>();
            var markersRect = _markersRoot.GetComponent<RectTransform>();
            markersRect.anchorMin = Vector2.zero;
            markersRect.anchorMax = Vector2.one;
            markersRect.sizeDelta = Vector2.zero;

            _mapRoot.SetActive(false);
        }

        private void ApplyMapPosition()
        {
            if (_mapRectTransform == null)
                return;
            var speedometer = CarSpeedometerHud.Instance;
            var speedometerGap = speedometer != null ? Mathf.Abs(speedometer.ScreenOffset.x) : MapGap.y;
            var gaugeHeight = speedometer != null ? speedometer.GaugeRenderedHeight : 0f;
            if (CarSpeedometerHud.Layout == SpeedometerLayout.PowerSlideOnly)
                gaugeHeight *= CarSpeedometerHud.PowerSlideFrameTopFraction;
            var verticalOffset = gaugeHeight + speedometerGap;
            var gaugeSize = speedometer != null ? speedometer.GaugeSize : 300f;
            var otherMeterInset = gaugeSize * (1f - CarSpeedometerHud.OtherMeterRightEdgeFraction);
            var speedometerOffset = speedometer != null ? speedometer.ScreenOffset : new Vector2(-24f, 24f);
            _mapRectTransform.anchoredPosition = new Vector2(speedometerOffset.x - otherMeterInset, speedometerOffset.y + verticalOffset);
        }

        private void OnDestroy()
        {
            CarSpeedometerHud.LayoutChanged -= ApplyMapPosition;
            if (Instance == this)
                Instance = null;
            if (_mapTexture != null)
                Destroy(_mapTexture);
        }

    }
}
