using Reptile;
using Revline.Common;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin
{
    internal sealed class RevlineCredits : MonoBehaviour
    {
        private const string BundleName = "revline-credits";
        private const string PrefabPath = "assets/revlinecredits/revlinecredits.prefab";
        private const float FadeOutDuration = 0.5f;
        private const float FadeInDuration = 1f;
        private const float SlideDuration = 8f;
        private const float FinalSlideFadeDuration = 1f;
        private const float SupportSlideHoldDuration = 10f;
        private const float SupportTextDuration = 5f;
        private const float ThanksTextDelay = 1f;
        private const float ThanksTextDuration = 8f;
        private const float TextBoldWeight = 0f;
        private const string DelayedTextName = "Text1";
        //private static readonly bool ILikeMyCreditsDrippyBruh = false;
        private static RevlineCredits _instance;

        private enum Phase
        {
            FadeOut,
            Slides,
            FadeIn
        }

        private sealed class SprayWindow
        {
            public RectTransform Rect;
            public Transform[] Children;
            public Vector3[] ChildPositions;
        }

        private sealed class Slide
        {
            public GameObject GameObject;
            public CanvasGroup Group;
            public CanvasGroup Delayed;
            public SprayWindow[] Windows;
        }

        private Canvas _canvas;
        private Image _fade;
        private AssetBundle _bundle;
        private GameObject _credits;
        private Material _textMaterial;
        private float _delayedTime;
        private readonly List<Slide> _slides = new List<Slide>();
        private Player _player;
        private bool _restoreInput;
        private Phase _phase;
        private float _timer;
        private int _slideIndex;
        private float _slideTimer;
        private float _slideLength;
        private float _slideFadeIn;
        private float _slideFadeOut;
        private bool _musicActive;
        private bool _gameAudioMuted;

        internal static void Play()
        {
            if (_instance != null)
                return;
            _instance = new GameObject("Revline Credits").AddComponent<RevlineCredits>();
        }

        private void Awake()
        {
            var canvasObject = new GameObject("Revline Credits Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 1000;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var fadeObject = new GameObject("Revline Credits Fade", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fadeObject.transform.SetParent(canvasObject.transform, false);
            var fadeRect = (RectTransform)fadeObject.transform;
            fadeRect.anchorMin = Vector2.zero;
            fadeRect.anchorMax = Vector2.one;
            fadeRect.offsetMin = Vector2.zero;
            fadeRect.offsetMax = Vector2.zero;
            _fade = fadeObject.GetComponent<Image>();
            _fade.raycastTarget = false;
            _fade.color = new Color(0f, 0f, 0f, 0f);

            var world = WorldHandler.instance;
            _player = world != null ? world.GetCurrentPlayer() : null;
            if (_player != null && _player.userInputEnabled)
            {
                _player.userInputEnabled = false;
                _restoreInput = true;
            }

            _musicActive = true;
            RevlineRaceEvents.RaiseCreditsMusicChanged(true);
            _gameAudioMuted = true;
            CarAudioSource.SetExternalMute(true);
            var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
            if (audioManager != null)
                audioManager.MuteSfx();
        }

        private void OnDestroy()
        {
            StopMusic();
            UnmuteGameAudio();
            UnloadCredits();
            if (_restoreInput && _player != null)
                _player.userInputEnabled = true;
            CarController.RaceMenuInputLocked = false;
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            CarController.RaceMenuInputLocked = true;
            if (_gameAudioMuted)
            {
                var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
                if (audioManager != null && !audioManager.IsChannelMuted(AudioChannelID.Sfx))
                    audioManager.MuteSfx();
            }
            var paused = ItemSprayPaint.IsPaused();
            if (_canvas.enabled == paused)
                _canvas.enabled = !paused;
            if (paused)
                return;

            var delta = Time.unscaledDeltaTime;
            switch (_phase)
            {
                case Phase.FadeOut:
                    _timer += delta;
                    SetFade(Mathf.Clamp01(_timer / FadeOutDuration));
                    if (_timer >= FadeOutDuration)
                        BeginSlides();
                    break;
                case Phase.Slides:
                    if (ReadSkipInput())
                        BeginFadeIn();
                    else
                        UpdateSlide(delta);
                    break;
                case Phase.FadeIn:
                    _timer += delta;
                    SetFade(1f - Mathf.Clamp01(_timer / FadeInDuration));
                    if (_timer >= FadeInDuration)
                        Destroy(gameObject);
                    break;
            }
        }

        private void SetFade(float alpha)
        {
            _fade.color = new Color(0f, 0f, 0f, alpha);
        }

        private void BeginSlides()
        {
            if (!LoadCredits())
            {
                BeginFadeIn();
                return;
            }
            _phase = Phase.Slides;
            ShowSlide(0);
        }

        private void StopMusic()
        {
            if (!_musicActive)
                return;
            _musicActive = false;
            RevlineRaceEvents.RaiseCreditsMusicChanged(false);
        }

        private void UnmuteGameAudio()
        {
            if (!_gameAudioMuted)
                return;
            _gameAudioMuted = false;
            CarAudioSource.SetExternalMute(false);
            var audioManager = Core.Instance != null ? Core.Instance.AudioManager : null;
            if (audioManager != null)
                audioManager.UnMuteSfx();
        }

        private void BeginFadeIn()
        {
            StopMusic();
            UnmuteGameAudio();
            UnloadCredits();
            SetFade(1f);
            _phase = Phase.FadeIn;
            _timer = 0f;
        }

        private bool LoadCredits()
        {
            var path = ResolveBundlePath();
            if (path == null)
            {
                Debug.LogWarning("[Revline] Credits bundle '" + BundleName + "' was not found in assets/gfx.");
                return false;
            }

            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null)
            {
                Debug.LogWarning("[Revline] Failed to load credits bundle at " + path + ".");
                return false;
            }

            var prefab = _bundle.LoadAsset<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Revline] Credits prefab '" + PrefabPath + "' was not found in " + path + ".");
                return false;
            }

            _credits = Instantiate(prefab, _canvas.transform, false);
            var font = TimeTrialManager.GetPlasticAlp50Font();
            if (font != null && font.material != null)
            {
                _textMaterial = new Material(font.material);
                if (_textMaterial.HasProperty("_WeightBold"))
                    _textMaterial.SetFloat("_WeightBold", TextBoldWeight);
            }
            var texts = _credits.GetComponentsInChildren<TMP_Text>(true);
            for (var i = 0; i < texts.Length; i++)
            {
                if (font != null)
                {
                    texts[i].font = font;
                    if (_textMaterial != null)
                        texts[i].fontSharedMaterial = _textMaterial;
                }
                texts[i].ForceMeshUpdate(true, true);
            }

            var root = _credits.transform;
            for (var i = 0; i < root.childCount; i++)
            {
                var slideObject = root.GetChild(i).gameObject;
                slideObject.SetActive(false);
                var group = slideObject.GetComponent<CanvasGroup>();
                if (group == null)
                    group = slideObject.AddComponent<CanvasGroup>();
                group.interactable = false;
                group.blocksRaycasts = false;

                var masks = slideObject.GetComponentsInChildren<Mask>(true);
                var windows = new SprayWindow[masks.Length];
                for (var m = 0; m < masks.Length; m++)
                {
                    var rect = (RectTransform)masks[m].transform;
                    var window = new SprayWindow
                    {
                        Rect = rect,
                        Children = new Transform[rect.childCount],
                        ChildPositions = new Vector3[rect.childCount]
                    };
                    for (var c = 0; c < rect.childCount; c++)
                    {
                        window.Children[c] = rect.GetChild(c);
                        window.ChildPositions[c] = window.Children[c].localPosition;
                    }
                    windows[m] = window;
                }
                _slides.Add(new Slide { GameObject = slideObject, Group = group, Windows = windows });
            }
            for (var i = Mathf.Max(0, _slides.Count - 2); i < _slides.Count; i++)
            {
                var delayed = _slides[i].GameObject.transform.Find(DelayedTextName);
                if (delayed == null)
                    continue;
                var delayedGroup = delayed.GetComponent<CanvasGroup>();
                if (delayedGroup == null)
                    delayedGroup = delayed.gameObject.AddComponent<CanvasGroup>();
                delayedGroup.interactable = false;
                delayedGroup.blocksRaycasts = false;
                delayedGroup.alpha = 0f;
                _slides[i].Delayed = delayedGroup;
            }
            return _slides.Count > 0;
        }

        private void UnloadCredits()
        {
            _slides.Clear();
            if (_textMaterial != null)
            {
                Destroy(_textMaterial);
                _textMaterial = null;
            }
            if (_credits != null)
            {
                _credits.SetActive(false);
                Destroy(_credits);
                _credits = null;
            }
            if (_bundle != null)
            {
                _bundle.Unload(true);
                _bundle = null;
            }
        }

        private void ShowSlide(int index)
        {
            _slideIndex = index;
            _slideTimer = 0f;
            var final = index == _slides.Count - 1;
            var support = index == _slides.Count - 2;
            _slideFadeIn = (final || support) && index > 0 ? FinalSlideFadeDuration : 0f;
            _slideFadeOut = index >= _slides.Count - 3 ? FinalSlideFadeDuration : 0f;
            _delayedTime = FinalSlideFadeDuration + (final ? ThanksTextDelay : SupportSlideHoldDuration);
            _slideLength = final ? _delayedTime + ThanksTextDuration + _slideFadeOut
                : support ? _delayedTime + SupportTextDuration + _slideFadeOut
                : SlideDuration;
            var slide = _slides[index];
            slide.Group.alpha = _slideFadeIn > 0f ? 0f : 1f;
            if (slide.Delayed != null)
                slide.Delayed.alpha = 0f;
            //UpdateWindows(slide);
            slide.GameObject.SetActive(true);
        }

        private void UpdateSlide(float delta)
        {
            _slideTimer += delta;
            var slide = _slides[_slideIndex];
            var fadeIn = _slideFadeIn > 0f ? Mathf.Clamp01(_slideTimer / _slideFadeIn) : 1f;
            var fadeOut = _slideFadeOut > 0f ? Mathf.Clamp01((_slideLength - _slideTimer) / _slideFadeOut) : 1f;
            slide.Group.alpha = Mathf.Min(fadeIn, fadeOut);
            //UpdateWindows(slide);
            if (slide.Delayed != null)
                slide.Delayed.alpha = Mathf.Clamp01((_slideTimer - _delayedTime) / FinalSlideFadeDuration);
            if (_slideIndex == _slides.Count - 1 && _slideTimer >= _slideLength - _slideFadeOut)
                StopMusic();
            if (_slideTimer < _slideLength)
                return;

            slide.GameObject.SetActive(false);
            if (_slideIndex + 1 >= _slides.Count)
                BeginFadeIn();
            else
                ShowSlide(_slideIndex + 1);
        }

        /*
        private void UpdateWindows(Slide slide)
        {
            if (slide.Windows.Length == 0)
                return;

            var splat = ItemSprayPaint.GetSplatScale(_slideTimer);
            var stretch = ILikeMyCreditsDrippyBruh ? Mathf.SmoothStep(1f, ItemSprayPaint.MaxVerticalStretch, Mathf.Clamp01(_slideTimer / _slideLength)) : 1f;
            var scale = new Vector3(splat.x, splat.y * stretch, 1f);
            var inverse = new Vector3(1f / scale.x, 1f / scale.y, 1f);
            for (var i = 0; i < slide.Windows.Length; i++)
            {
                var window = slide.Windows[i];
                window.Rect.localScale = scale;
                for (var c = 0; c < window.Children.Length; c++)
                {
                    window.Children[c].localScale = inverse;
                    window.Children[c].localPosition = Vector3.Scale(window.ChildPositions[c], inverse);
                }
            }
        }
        */

        private static bool ReadSkipInput()
        {
            var core = Core.Instance;
            var gameInput = core != null ? core.GameInput : null;
            return gameInput != null && (gameInput.GetButtonNew((int)TRInputId.jump, 0) || gameInput.GetButtonNew((int)TRInputId.trick1, 0) || gameInput.GetButtonNew((int)TRInputId.trick2, 0) || gameInput.GetButtonNew((int)TRInputId.trick3, 0));
        }

        private static string ResolveBundlePath()
        {
            var assemblyLocation = Assembly.GetExecutingAssembly().Location;
            if (string.IsNullOrEmpty(assemblyLocation))
                return null;
            var assemblyDirectory = Path.GetDirectoryName(assemblyLocation);
            if (string.IsNullOrEmpty(assemblyDirectory))
                return null;

            var path = Path.Combine(assemblyDirectory, "assets", "gfx", BundleName);
            if (File.Exists(path))
                return path;

            var bundlePath = path + ".bundle";
            return File.Exists(bundlePath) ? bundlePath : null;
        }
    }
}
