using Revline.Common;
using Revline.AllCityNetwork;
using Reptile;
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private const float RaceIntroMinimumDuration = 2.5f;
        private const float RaceIntroStartLineDuration = 1.5f;
        private const int RaceIntroSegmentCount = 3;
        private const float RaceIntroSegmentDuration = 2.5f;
        private const float RaceIntroFadeOutDuration = 0.35f;
        private const float RaceIntroFadeInDuration = 1f;
        private const float RaceIntroTitleSlideDuration = 0.7f;
        private const float RaceIntroTitleLeft = 96f;
        private const float RaceIntroTitleDriftDistance = 21f;
        private const float RaceIntroTitleOffscreenPadding = 60f;
        private const float RaceIntroNameY = -126f;
        private const float RaceIntroAuthorY = -174f;
        private const float RaceIntroLapsRight = 96f;
        private const float RaceIntroLapsY = 126f;
        private const float RaceIntroLapsDelay = 1.456f;
        private const float RaceIntroZoomNearDistance = 1.9f;
        private const float RaceIntroZoomNearHeight = 0.7f;
        private const float RaceIntroZoomMinimumDistance = 5f;
        private const float RaceIntroZoomMaximumDistance = 8.5f;
        private const float RaceIntroZoomLinePadding = 3f;
        private const float RaceIntroZoomHeightRatio = 0.3f;
        private const float RaceIntroZoomLookHeight = 0.45f;
        private const float RaceIntroZoomLookShift = 0.35f;
        private const float RaceIntroZoomLookShiftMaximum = 2.5f;
        private static readonly CameraBlocker RaceIntroCameraBlocker = new CameraBlocker();
        private static bool _raceIntroBlockerRegistered;
        private static bool _raceIntroMapStationResolved;
        private static FieldInfo _raceIntroApiField;
        private static MethodInfo _raceIntroGetStageMethod;
        private static PropertyInfo _raceIntroDisplayNameProperty;
        private static PropertyInfo _raceIntroAuthorNameProperty;
        private TextMeshProUGUI _raceIntroNameText;
        private TextMeshProUGUI _raceIntroAuthorText;
        private TextMeshProUGUI _raceIntroLapsText;
        private Image _raceIntroFade;
        private RectTransform _raceIntroRootRect;
        private GameObject _raceIntroTextRoot;
        private bool _raceIntroActive;
        private bool _raceIntroCameraActive;
        private bool _raceIntroHasTitle;
        private bool _raceIntroHasAuthor;
        private bool _raceIntroSkipReported;
        private double _raceIntroStartTime;
        private double _raceIntroFadeInStart;
        private double _raceIntroEnd;
        private float _raceIntroFlyByDuration;
        private float _raceIntroShotDuration;
        private float _raceIntroNameStartX;
        private float _raceIntroAuthorStartX;
        private float _raceIntroTitleTargetX;
        private float _raceIntroLapsStartX;
        private float _raceIntroLapsTargetX;
        private float _raceIntroFadeAlpha = -1f;
        private Vector3 _raceIntroZoomFrom;
        private Vector3 _raceIntroZoomTo;
        private Vector3 _raceIntroZoomLook;
        private Vector3 _raceIntroZoomLookEnd;
        private bool _raceIntroHasSpawnCenter;
        private Vector3 _raceIntroSpawnCenter;
        private int _raceIntroPointsStage = int.MinValue;
        private bool _raceIntroPointsFound;
        private readonly Transform[] _raceIntroStarts = new Transform[RaceIntroSegmentCount];
        private readonly Transform[] _raceIntroEnds = new Transform[RaceIntroSegmentCount];
        private readonly Transform[] _raceIntroMids = new Transform[RaceIntroSegmentCount];
        private readonly float[] _raceIntroSegmentEnds = new float[RaceIntroSegmentCount];
        private int _raceIntroInfoStage = int.MinValue;
        private string _raceIntroInfoName;
        private string _raceIntroInfoAuthor;

        private void CreateRaceIntroUi()
        {
            if (_raceIntroFade != null)
                return;
            var root = new GameObject("Revline Race Intro UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            _raceIntroRootRect = (RectTransform)root.transform;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 501;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _raceIntroTextRoot = new GameObject("Race Intro Text", typeof(RectTransform));
            _raceIntroTextRoot.transform.SetParent(root.transform, false);
            StretchRaceIntroRect((RectTransform)_raceIntroTextRoot.transform);
            var textRoot = _raceIntroTextRoot.transform;
            var font = GetPlasticFont();
            _raceIntroNameText = CreateText("Race Intro Track Name", textRoot, font, 52f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(1600f, 110f), new Vector2(0f, 1f));
            _raceIntroAuthorText = CreateText("Race Intro Track Author", textRoot, font, 30.25f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(1600f, 80f), new Vector2(0f, 1f));
            _raceIntroLapsText = CreateText("Race Intro Laps", textRoot, font, 52f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(800f, 110f), new Vector2(1f, 0f));
            ConfigureRaceIntroText(_raceIntroNameText);
            ConfigureRaceIntroText(_raceIntroAuthorText);
            ConfigureRaceIntroText(_raceIntroLapsText);
            SetTextCharacterSpacing(_raceIntroNameText, 3f);
            SetTextCharacterSpacing(_raceIntroAuthorText, 3f);
            SetTextCharacterSpacing(_raceIntroLapsText, 3f);
            ApplyGradient(_raceIntroNameText, "#ffba00", "#ff1000");
            ApplyGradient(_raceIntroLapsText, "#c7c7ff", "#9292d6");
            _raceIntroAuthorText.enableVertexGradient = false;
            _raceIntroAuthorText.color = Color.white;
            SetTextVisible(_raceIntroNameText, false);
            SetTextVisible(_raceIntroAuthorText, false);
            SetTextVisible(_raceIntroLapsText, false);

            var fadeObject = new GameObject("Race Intro Fade", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fadeObject.transform.SetParent(root.transform, false);
            StretchRaceIntroRect((RectTransform)fadeObject.transform);
            _raceIntroFade = fadeObject.GetComponent<Image>();
            _raceIntroFade.color = new Color(0f, 0f, 0f, 0f);
            _raceIntroFade.raycastTarget = false;
            fadeObject.SetActive(false);
        }

        private static void StretchRaceIntroRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void ConfigureRaceIntroText(TextMeshProUGUI text)
        {
            if (text == null)
                return;
            text.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        }

        private void BeginRaceIntro(double countdownStartMonotonic)
        {
            StopRaceIntro();
            var now = GetMonotonicSeconds();
            var available = (float)(countdownStartMonotonic - now);
            var carCamera = CarCamera.Instance;
            if (!OnlineRaceManager.ShowTrackIntro || available < RaceIntroMinimumDuration || carCamera == null || _car == null || _timeTrialCanvas == null || _raceIntroFade == null)
                return;

            var stageId = (int)Core.Instance.BaseModule.CurrentStage;
            ResolveRaceIntroPoints(stageId);
            if (!_raceIntroPointsFound)
                return;
            var shotDuration = available - RaceIntroFadeInDuration;
            var shotLength = GetRaceIntroShotLength();
            _raceIntroShotDuration = shotLength;
            var segmentEnd = 0f;
            for (var i = 0; i < RaceIntroSegmentCount; i++)
            {
                if (HasRaceIntroSegment(i))
                    segmentEnd += RaceIntroSegmentDuration;
                _raceIntroSegmentEnds[i] = segmentEnd;
            }
            _raceIntroFlyByDuration = segmentEnd;
            _raceIntroStartTime = now - Math.Max(0f, shotLength - shotDuration);
            _raceIntroSkipReported = false;
            _raceIntroFadeInStart = _raceIntroStartTime + shotLength;
            _raceIntroEnd = Math.Min(countdownStartMonotonic, _raceIntroFadeInStart + RaceIntroFadeInDuration);
            PrepareRaceIntroStartLineShot();
            PrepareRaceIntroTitles(stageId);

            if (!_raceIntroBlockerRegistered)
            {
                CarCamera.Blockers.Add(RaceIntroCameraBlocker);
                _raceIntroBlockerRegistered = true;
            }
            RaceIntroCameraBlocker.Enabled = true;
            CarSpeedometerHud.RaceIntroHudHidden = true;
            _timeTrialCanvas.gameObject.SetActive(false);
            _raceIntroActive = true;
            _raceIntroCameraActive = true;
            DrivableCar.TrackIntroEngineWorldAudio = true;
            RevlineRaceEvents.RaiseTrackIntroMusicChanged(true);
            OnlineRaceManager.TimeOutChat();
            UpdateRaceIntro();
        }

        private float GetRaceIntroLeadSeconds()
        {
            var core = Core.Instance;
            if (core == null || core.BaseModule == null)
                return 0f;
            ResolveRaceIntroPoints((int)core.BaseModule.CurrentStage);
            return _raceIntroPointsFound ? GetRaceIntroShotLength() + RaceIntroFadeInDuration : 0f;
        }

        private float GetRaceIntroShotLength()
        {
            var length = RaceIntroStartLineDuration;
            for (var i = 0; i < RaceIntroSegmentCount; i++)
            {
                if (HasRaceIntroSegment(i))
                    length += RaceIntroSegmentDuration;
            }
            return length;
        }

        private bool HasRaceIntroSegment(int index)
        {
            return _raceIntroStarts[index] != null && _raceIntroEnds[index] != null;
        }

        private void UpdateRaceIntro()
        {
            if (!_raceIntroActive)
                return;
            var textVisible = !CarSpeedometerHud.DebugHudToggleHidden;
            if (_raceIntroTextRoot != null && _raceIntroTextRoot.activeSelf != textVisible)
                _raceIntroTextRoot.SetActive(textVisible);
            var now = GetMonotonicSeconds();
            if (ReadRaceIntroSkipInput())
                SkipRaceIntro(now);
            if (now >= _raceIntroEnd)
            {
                if (!_raceIntroSkipReported)
                {
                    _raceIntroSkipReported = true;
                    OnlineRaceManager.Instance?.NotifyRaceIntroSkipped();
                }
                StopRaceIntro();
                return;
            }

            if (_raceIntroCameraActive)
            {
                if (now >= _raceIntroFadeInStart)
                {
                    RestoreRaceIntroCamera();
                    SetTextVisible(_raceIntroNameText, false);
                    SetTextVisible(_raceIntroAuthorText, false);
                    SetTextVisible(_raceIntroLapsText, false);
                }
                else
                {
                    var elapsed = (float)(now - _raceIntroStartTime);
                    UpdateRaceIntroCamera(elapsed);
                    UpdateRaceIntroTitles(elapsed);
                }
            }

            float alpha;
            if (now >= _raceIntroFadeInStart)
                alpha = 1f - Mathf.Clamp01((float)(now - _raceIntroFadeInStart) / RaceIntroFadeInDuration);
            else
                alpha = Mathf.Clamp01((float)(now - (_raceIntroFadeInStart - RaceIntroFadeOutDuration)) / RaceIntroFadeOutDuration);
            SetRaceIntroFade(alpha);
        }

        private void SkipRaceIntro(double now)
        {
            if (now >= _raceIntroFadeInStart - RaceIntroFadeOutDuration)
                return;
            if (!_raceIntroSkipReported)
            {
                _raceIntroSkipReported = true;
                RevlineRaceEvents.RaiseTrackIntroMusicSkipped();
                OnlineRaceManager.Instance?.NotifyRaceIntroSkipped();
            }
            _raceIntroFadeInStart = now + RaceIntroFadeOutDuration;
            _raceIntroEnd = Math.Min(_raceIntroEnd, _raceIntroFadeInStart + RaceIntroFadeInDuration);
        }

        private void AdjustRaceIntroEnd(double countdownStartMonotonic)
        {
            if (!_raceIntroActive)
                return;
            var now = GetMonotonicSeconds();
            _raceIntroEnd = Math.Min(_raceIntroEnd, countdownStartMonotonic);
            _raceIntroFadeInStart = Math.Min(_raceIntroFadeInStart, now + RaceIntroFadeOutDuration);
        }

        private void StopRaceIntro()
        {
            DrivableCar.TrackIntroEngineWorldAudio = false;
            if (!_raceIntroActive)
                return;
            _raceIntroActive = false;
            RestoreRaceIntroCamera();
            SetTextVisible(_raceIntroNameText, false);
            SetTextVisible(_raceIntroAuthorText, false);
            SetTextVisible(_raceIntroLapsText, false);
            SetRaceIntroFade(0f);
        }

        private static bool ReadRaceIntroSkipInput()
        {
            var core = Core.Instance;
            if (core == null || core.IsCorePaused || CarController.RaceMenuInputLocked)
                return false;
            var gameInput = core.GameInput;
            return gameInput != null && (gameInput.GetButtonNew((int)TRInputId.jump, 0) || gameInput.GetButtonNew((int)TRInputId.trick1, 0) || gameInput.GetButtonNew((int)TRInputId.trick2, 0) || gameInput.GetButtonNew((int)TRInputId.trick3, 0));
        }

        private void UpdateRaceIntroCamera(float elapsed)
        {
            var carCamera = CarCamera.Instance;
            if (carCamera == null)
                return;
            var cameraTransform = carCamera.transform;
            if (elapsed < _raceIntroFlyByDuration)
            {
                var segmentStart = 0f;
                for (var i = 0; i < RaceIntroSegmentCount; i++)
                {
                    var segmentEnd = _raceIntroSegmentEnds[i];
                    if (segmentEnd <= segmentStart)
                        continue;
                    if (elapsed < segmentEnd)
                    {
                        var start = _raceIntroStarts[i];
                        var end = _raceIntroEnds[i];
                        if (start == null || end == null)
                            break;
                        var t = Mathf.Clamp01((elapsed - segmentStart) / (segmentEnd - segmentStart));
                        var fromAngles = start.rotation.eulerAngles;
                        var toAngles = end.rotation.eulerAngles;
                        var mid = _raceIntroMids[i];
                        if (mid != null)
                        {
                            var midAngles = mid.rotation.eulerAngles;
                            cameraTransform.SetPositionAndRotation(
                                GetRaceIntroCurvePoint(start.position, mid.position, end.position, t),
                                Quaternion.Euler(GetRaceIntroCurveAngle(fromAngles.x, midAngles.x, toAngles.x, t), GetRaceIntroCurveAngle(fromAngles.y, midAngles.y, toAngles.y, t), GetRaceIntroCurveAngle(fromAngles.z, midAngles.z, toAngles.z, t)));
                            return;
                        }
                        cameraTransform.SetPositionAndRotation(
                            Vector3.Lerp(start.position, end.position, t),
                            Quaternion.Euler(Mathf.LerpAngle(fromAngles.x, toAngles.x, t), Mathf.LerpAngle(fromAngles.y, toAngles.y, t), Mathf.LerpAngle(fromAngles.z, toAngles.z, t)));
                        return;
                    }
                    segmentStart = segmentEnd;
                }
            }

            var duration = Mathf.Max(0.01f, _raceIntroShotDuration - _raceIntroFlyByDuration);
            var progress = Mathf.Clamp01((elapsed - _raceIntroFlyByDuration) / duration);
            var eased = 1f - Mathf.Pow(1f - progress, 3f);
            var position = Vector3.Lerp(_raceIntroZoomFrom, _raceIntroZoomTo, eased);
            var look = Vector3.Lerp(_raceIntroZoomLook, _raceIntroZoomLookEnd, eased) - position;
            if (look.sqrMagnitude < 0.0001f)
                look = Vector3.forward;
            cameraTransform.SetPositionAndRotation(position, Quaternion.LookRotation(look, Vector3.up));
        }

        private static Vector3 GetRaceIntroCurvePoint(Vector3 start, Vector3 mid, Vector3 end, float t)
        {
            var control = mid * 2f - (start + end) * 0.5f;
            return Vector3.Lerp(Vector3.Lerp(start, control, t), Vector3.Lerp(control, end, t), t);
        }

        private static float GetRaceIntroCurveAngle(float start, float mid, float end, float t)
        {
            var control = mid + Mathf.DeltaAngle(start + Mathf.DeltaAngle(start, end) * 0.5f, mid);
            return Mathf.LerpAngle(Mathf.LerpAngle(start, control, t), Mathf.LerpAngle(control, end, t), t);
        }

        private void RestoreRaceIntroCamera()
        {
            if (!_raceIntroCameraActive)
                return;
            _raceIntroCameraActive = false;
            CarSpeedometerHud.RaceIntroHudHidden = false;
            RevlineRaceEvents.RaiseTrackIntroMusicChanged(false);
            var carCamera = CarCamera.Instance;
            var target = carCamera != null ? carCamera.Target : null;
            if (target != null)
            {
                var forward = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
                if (forward.sqrMagnitude < 0.0001f)
                    forward = Vector3.forward;
                var rotation = Quaternion.Euler(carCamera.Pitch, Quaternion.LookRotation(forward, Vector3.up).eulerAngles.y, 0f);
                var focus = target.transform.position + Vector3.up * carCamera.Height;
                var distance = Mathf.Max(carCamera.Radius, carCamera.Distance + carCamera.CameraDistanceAdjustment);
                carCamera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
                carCamera.SetTarget(target);
            }
            RaceIntroCameraBlocker.Enabled = false;
        }

        private void SetRaceIntroFade(float alpha)
        {
            if (_raceIntroFade == null || Mathf.Approximately(alpha, _raceIntroFadeAlpha))
                return;
            _raceIntroFadeAlpha = alpha;
            var visible = alpha > 0f;
            if (_raceIntroFade.gameObject.activeSelf != visible)
                _raceIntroFade.gameObject.SetActive(visible);
            if (visible)
                _raceIntroFade.color = new Color(0f, 0f, 0f, alpha);
        }

        private void PrepareRaceIntroStartLineShot()
        {
            var carPosition = _car.transform.position;
            var forward = Vector3.ProjectOnPlane(_car.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            forward.Normalize();
            var lineDistance = 0f;
            if (_checkpointColliders.Count > 0 && _checkpointColliders[0] != null)
                lineDistance = Mathf.Max(0f, Vector3.Dot(_checkpointColliders[0].bounds.center - carPosition, forward));
            var far = Mathf.Clamp(lineDistance + RaceIntroZoomLinePadding, RaceIntroZoomMinimumDistance, RaceIntroZoomMaximumDistance);
            _raceIntroZoomFrom = carPosition + forward * RaceIntroZoomNearDistance + Vector3.up * RaceIntroZoomNearHeight;
            _raceIntroZoomTo = carPosition + forward * far + Vector3.up * (far * RaceIntroZoomHeightRatio);
            _raceIntroZoomLook = carPosition + Vector3.up * RaceIntroZoomLookHeight;
            _raceIntroZoomLookEnd = _raceIntroZoomLook;
            if (_raceIntroHasSpawnCenter)
            {
                var toGrid = Vector3.ProjectOnPlane(_raceIntroSpawnCenter - carPosition, Vector3.up);
                _raceIntroZoomLookEnd += Vector3.ClampMagnitude(toGrid * RaceIntroZoomLookShift, RaceIntroZoomLookShiftMaximum);
            }
        }

        private void UpdateRaceIntroLapsText()
        {
            SetText(_raceIntroLapsText, CarController.OnlineRaceItemsEnabled ? _totalLaps + " Laps" : _totalLaps + " Laps, No Items");
            _raceIntroLapsText.ForceMeshUpdate(true, true);
            var lapsWidth = _raceIntroLapsText.preferredWidth;
            _raceIntroLapsTargetX = -RaceIntroLapsRight - lapsWidth * 0.5f;
            _raceIntroLapsStartX = lapsWidth * 0.5f + RaceIntroTitleOffscreenPadding;
        }

        private void PrepareRaceIntroTitles(int stageId)
        {
            SetTextVisible(_raceIntroNameText, false);
            SetTextVisible(_raceIntroAuthorText, false);
            UpdateRaceIntroLapsText();
            SetTextPosition(_raceIntroLapsText, new Vector2(_raceIntroLapsStartX, RaceIntroLapsY));
            SetTextVisible(_raceIntroLapsText, true);
            ResolveRaceIntroTrackInfo(stageId, out var trackName, out var authorName);
            if (string.IsNullOrWhiteSpace(trackName))
            {
                _raceIntroHasTitle = false;
                return;
            }
            _raceIntroHasTitle = true;
            _raceIntroHasAuthor = !string.IsNullOrWhiteSpace(authorName);

            SetText(_raceIntroNameText, trackName);
            _raceIntroNameText.ForceMeshUpdate(true, true);
            var nameWidth = _raceIntroNameText.preferredWidth;
            var authorWidth = 0f;
            if (_raceIntroHasAuthor)
            {
                SetText(_raceIntroAuthorText, authorName);
                _raceIntroAuthorText.ForceMeshUpdate(true, true);
                authorWidth = _raceIntroAuthorText.preferredWidth;
            }

            var canvasWidth = _raceIntroRootRect.rect.width;
            _raceIntroTitleTargetX = RaceIntroTitleLeft + nameWidth * 0.5f;
            _raceIntroNameStartX = canvasWidth + nameWidth * 0.5f + RaceIntroTitleOffscreenPadding;
            _raceIntroAuthorStartX = -authorWidth * 0.5f - RaceIntroTitleOffscreenPadding;
            SetTextPosition(_raceIntroNameText, new Vector2(_raceIntroNameStartX, RaceIntroNameY));
            SetTextVisible(_raceIntroNameText, true);
            if (!_raceIntroHasAuthor)
                return;
            SetTextPosition(_raceIntroAuthorText, new Vector2(_raceIntroAuthorStartX, RaceIntroAuthorY));
            SetTextVisible(_raceIntroAuthorText, true);
        }

        private void UpdateRaceIntroTitles(float elapsed)
        {
            var t = Mathf.Clamp01(elapsed / RaceIntroTitleSlideDuration);
            var eased = 1f - Mathf.Pow(1f - t, 4f);
            var drift = RaceIntroTitleDriftDistance * Mathf.Clamp01(elapsed / Mathf.Max(0.01f, _raceIntroShotDuration));
            var lapsElapsed = elapsed - RaceIntroLapsDelay;
            if (lapsElapsed > 0f)
            {
                var lapsEased = 1f - Mathf.Pow(1f - Mathf.Clamp01(lapsElapsed / RaceIntroTitleSlideDuration), 4f);
                var lapsDrift = RaceIntroTitleDriftDistance * Mathf.Clamp01(lapsElapsed / Mathf.Max(0.01f, _raceIntroShotDuration - RaceIntroLapsDelay));
                SetTextPosition(_raceIntroLapsText, new Vector2(Mathf.Lerp(_raceIntroLapsStartX, _raceIntroLapsTargetX, lapsEased) - lapsDrift, RaceIntroLapsY));
            }
            if (!_raceIntroHasTitle)
                return;
            SetTextPosition(_raceIntroNameText, new Vector2(Mathf.Lerp(_raceIntroNameStartX, _raceIntroTitleTargetX, eased) - drift, RaceIntroNameY));
            if (_raceIntroHasAuthor)
                SetTextPosition(_raceIntroAuthorText, new Vector2(Mathf.Lerp(_raceIntroAuthorStartX, _raceIntroTitleTargetX, eased) + drift, RaceIntroAuthorY));
        }

        private void ResolveRaceIntroPoints(int stageId)
        {
            if (_raceIntroPointsStage == stageId && RaceIntroPointsIntact())
                return;
            _raceIntroPointsStage = stageId;
            for (var i = 0; i < RaceIntroSegmentCount; i++)
            {
                _raceIntroStarts[i] = null;
                _raceIntroEnds[i] = null;
                _raceIntroMids[i] = null;
            }
            var spawnSum = Vector3.zero;
            var spawnCount = 0;
            var transforms = FindObjectsOfType<Transform>();
            for (var i = 0; i < transforms.Length; i++)
            {
                var candidate = transforms[i];
                var candidateName = candidate.name;
                if (candidateName.Length == 2 && (candidateName[0] == 'P' || candidateName[0] == 'p') && candidateName[1] >= '1' && candidateName[1] <= '8')
                {
                    spawnSum += candidate.position;
                    spawnCount++;
                }
                else if (TryGetRaceIntroPointIndex(candidateName, "INTROSTART", out var startIndex))
                {
                    if (_raceIntroStarts[startIndex] == null)
                        _raceIntroStarts[startIndex] = candidate;
                }
                else if (TryGetRaceIntroPointIndex(candidateName, "INTROEND", out var endIndex))
                {
                    if (_raceIntroEnds[endIndex] == null)
                        _raceIntroEnds[endIndex] = candidate;
                }
                else if (TryGetRaceIntroPointIndex(candidateName, "INTROMID", out var midIndex))
                {
                    if (_raceIntroMids[midIndex] == null)
                        _raceIntroMids[midIndex] = candidate;
                }
            }
            _raceIntroHasSpawnCenter = spawnCount > 0;
            _raceIntroSpawnCenter = spawnCount > 0 ? spawnSum / spawnCount : Vector3.zero;
            _raceIntroPointsFound = false;
            for (var i = 0; i < RaceIntroSegmentCount; i++)
            {
                if (HasRaceIntroSegment(i))
                    _raceIntroPointsFound = true;
            }
        }

        private static bool TryGetRaceIntroPointIndex(string name, string prefix, out int index)
        {
            index = -1;
            if (name.Length != prefix.Length + 1 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            index = name[prefix.Length] - '1';
            return index >= 0 && index < RaceIntroSegmentCount;
        }

        private bool RaceIntroPointsIntact()
        {
            for (var i = 0; i < RaceIntroSegmentCount; i++)
            {
                if (IsRaceIntroPointDestroyed(_raceIntroStarts[i]) || IsRaceIntroPointDestroyed(_raceIntroEnds[i]) || IsRaceIntroPointDestroyed(_raceIntroMids[i]))
                    return false;
            }
            return true;
        }

        private static bool IsRaceIntroPointDestroyed(Transform point)
        {
            return !ReferenceEquals(point, null) && point == null;
        }

        private void ResolveRaceIntroTrackInfo(int stageId, out string trackName, out string authorName)
        {
            if (_raceIntroInfoStage != stageId)
            {
                try
                {
                    if (!_raceIntroMapStationResolved)
                    {
                        _raceIntroMapStationResolved = true;
                        var apiManagerType = FindRaceIntroType("MapStation.API.APIManager");
                        var apiType = FindRaceIntroType("MapStation.API.IMapStationAPI");
                        var stageType = FindRaceIntroType("MapStation.API.ICustomStage");
                        if (apiManagerType != null && apiType != null && stageType != null)
                        {
                            _raceIntroApiField = apiManagerType.GetField("API", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                            _raceIntroGetStageMethod = apiType.GetMethod("GetCustomStageByID", BindingFlags.Instance | BindingFlags.Public);
                            _raceIntroDisplayNameProperty = stageType.GetProperty("DisplayName");
                            _raceIntroAuthorNameProperty = stageType.GetProperty("AuthorName");
                        }
                    }
                    var api = _raceIntroApiField?.GetValue(null);
                    var customStage = api != null ? _raceIntroGetStageMethod?.Invoke(api, new object[] { stageId }) : null;
                    if (customStage != null)
                    {
                        _raceIntroInfoStage = stageId;
                        _raceIntroInfoName = _raceIntroDisplayNameProperty?.GetValue(customStage) as string;
                        _raceIntroInfoAuthor = _raceIntroAuthorNameProperty?.GetValue(customStage) as string;
                    }
                }
                catch
                {
                }
            }
            trackName = _raceIntroInfoStage == stageId ? _raceIntroInfoName : null;
            authorName = _raceIntroInfoStage == stageId ? _raceIntroInfoAuthor : null;
        }

        private static Type FindRaceIntroType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if (type != null)
                    return type;
            }
            return null;
        }
    }
}
